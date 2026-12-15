param(
    [string]$MySqlBin,
    [string]$SevenZip = "$env:ProgramFiles/7-Zip/7z.exe",
    [switch]$ValidateGame,
    [string]$ReportRoot = [IO.Path]::GetTempPath()
)
# Rebuild a standalone MySQL instance over Windows shared memory. No Release credentials or TCP port.
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$dbDir = Join-Path $repo 'Database'
if (!$MySqlBin) {
    # Use the server binary behind the running service, including after a service-preserving upgrade.
    $runningBins = @(foreach ($service in Get-Service -Name 'MySQL*' -ErrorAction SilentlyContinue) {
        if ($service.Status -ne 'Running') { continue }
        $image = (Get-ItemProperty -LiteralPath "HKLM:/SYSTEM/CurrentControlSet/Services/$($service.Name)" -Name ImagePath).ImagePath
        if ($image -match '^\s*(?:"([^"]+\\mysqld\.exe)"|(.+?\\mysqld\.exe))(?:\s|$)') {
            Split-Path -Parent ([Environment]::ExpandEnvironmentVariables($Matches[1] + $Matches[2]))
        }
    })
    $runningBins = @($runningBins | Sort-Object -Unique)
    if ($runningBins.Count -gt 1) { throw 'Multiple MySQL server installations are running. Select one with -MySqlBin.' }
    if ($runningBins.Count -eq 1) {
        $MySqlBin = $runningBins[0]
    } else {
        foreach ($version in '8.4','8.0') {
            $candidate = "$env:ProgramFiles/MySQL/MySQL Server $version/bin"
            if (Test-Path -LiteralPath "$candidate/mysqld.exe") { $MySqlBin = $candidate; break }
        }
        if (!$MySqlBin) { throw 'Could not locate MySQL Server. Supply -MySqlBin.' }
    }
}
$mysql = (Get-Item -LiteralPath (Join-Path $MySqlBin 'mysql.exe')).FullName
$daemon = (Get-Item -LiteralPath (Join-Path $MySqlBin 'mysqld.exe')).FullName
$zip = (Get-Item -LiteralPath $SevenZip).FullName
$id = [guid]::NewGuid().ToString('N')
$root = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) "ProjectWAR-sql-$id")).FullName
$data = Join-Path $root 'data'
$server = $null
$clientArgs = @('--no-defaults', '--protocol=MEMORY', "--shared-memory-base-name=WAR$id", '--user=root', '--batch', '--skip-column-names')
function Import-SqlFile($path, $schema) {
    $stderr = Join-Path $root 'import.err'
    $proc = Start-Process -WindowStyle Hidden -FilePath $mysql -ArgumentList ($clientArgs + $schema) -RedirectStandardInput $path -RedirectStandardOutput (Join-Path $root 'import.out') -RedirectStandardError $stderr -Wait -PassThru
    if ($proc.ExitCode -ne 0) { throw "Import failed in $(Split-Path $path -Leaf): $(Get-Content $stderr -Tail 3)" }
}
function Read-Sql($sql) {
    $result = & $mysql @clientArgs "--execute=$sql"
    if ($LASTEXITCODE) { throw 'Validation query failed' }
    return $result
}
try {
    $tracked = @(git -C $repo ls-files -- 'Database/*')
    if ($LASTEXITCODE) { throw 'Could not inventory tracked SQL inputs' }
    $updates = @(Get-ChildItem -LiteralPath $dbDir -File | Where-Object Name -match '^\d{2}_.*\.sql$' | Sort-Object Name)
    $trackedUpdates = @($tracked -match '^Database/\d{2}_.*\.sql$')
    if ($updates.Count -lt 39 -or $updates.Count -ne $trackedUpdates.Count) { throw 'Numbered migrations are incomplete or untracked' }
    for ($i=0; $i -lt $updates.Count; $i++) {
        if ([int]$updates[$i].Name.Substring(0,2) -ne $i) { throw "Missing or duplicate migration $i" }
    }
    foreach ($name in @('war_accounts.sql','war_characters.sql','war_world.7z') + $updates.Name) {
        if ($tracked -notcontains "Database/$name") { throw "Database/$name is not tracked" }
    }
    & $zip e "-o$root" (Join-Path $dbDir 'war_world.7z') 'war_world.sql' | Out-Null
    if ($LASTEXITCODE) { throw 'World dump extraction failed' }
    & $daemon --no-defaults --initialize-insecure "--datadir=$data"
    if ($LASTEXITCODE) { throw 'MySQL initialization failed' }
    $server = Start-Process -WindowStyle Hidden -FilePath $daemon -ArgumentList @('--no-defaults', "--datadir=`"$data`"", '--skip-networking', '--mysqlx=OFF', '--shared-memory', "--shared-memory-base-name=WAR$id", '--max-allowed-packet=256M') -PassThru
    for ($i=0; $i -lt 60; $i++) {
        if ($server.HasExited) { throw 'Disposable MySQL exited during startup' }
        $ErrorActionPreference = 'Continue'
        $actual = & $mysql @clientArgs '--execute=SELECT @@datadir' 2>$null
        $ErrorActionPreference = 'Stop'
        if (!$LASTEXITCODE) { break }
        Start-Sleep -Seconds 1
    }
    if (!$actual -or [IO.Path]::GetFullPath($actual).TrimEnd('\') -ne $data) { throw 'Disposable MySQL identity check failed' }
    Write-Host ("Restore server version from SQL: " + (Read-Sql 'SELECT VERSION()'))
    Read-Sql 'CREATE DATABASE war_accounts; CREATE DATABASE war_characters; CREATE DATABASE war_world;'
    foreach ($schema in 'war_accounts','war_characters','war_world') {
        $path = if ($schema -eq 'war_world') { Join-Path $root 'war_world.sql' } else { Join-Path $dbDir "$schema.sql" }
        Import-SqlFile $path $schema
        Write-Host "Imported $schema"
    }
    # Exercise the upgrade on existing player data, including a socketed inventory item.
    Read-Sql @'
INSERT INTO war_accounts.accounts (AccountId,Username,GmLevel,Banned,InvalidPasswordCount,noSurname)
VALUES (2147483646,'restore_fixture',0,0,0,0);
INSERT INTO war_characters.characters
(CharacterId,Name,Surname,RealmId,AccountId,SlotId,ModelId,Career,CareerLine,Realm,HeldLeft,Race,Traits,Sex,
 Anonymous,Hidden,OldName,PetName,PetModel,HonorPoints,HonorRank)
VALUES (4294967294,'RestoreFixture','',1,2147483646,0,1,1,1,1,0,1,'',0,0,0,'','',0,0,0);
INSERT INTO war_characters.characters_items
(Guid,CharacterId,Entry,SlotId,ModelId,Counts,Talismans,PrimaryDye,SecondaryDye,BoundtoPlayer,Alternate_AppereanceEntry,characters_items_ID)
VALUES (1,4294967294,208470,40,0,2,'123:0:0:0;',0,0,0,0,'restore_fixture');
'@
    foreach ($pass in 1,2) {
        foreach ($file in $updates) { Import-SqlFile $file.FullName war_world }
        $tables = Read-Sql "SELECT CONCAT(TABLE_SCHEMA,'.',TABLE_NAME) FROM information_schema.tables WHERE TABLE_SCHEMA IN ('war_accounts','war_characters','war_world') AND TABLE_TYPE='BASE TABLE' ORDER BY TABLE_SCHEMA,TABLE_NAME"
        $checksums = Read-Sql ("CHECKSUM TABLE " + ($tables -join ','))
        if (@($checksums).Count -ne @($tables).Count -or @($checksums -match '\sNULL$').Count) { throw 'Incomplete table checksums' }
        if ($pass -eq 1) { $original = $checksums } else {
            $changed = @(Compare-Object $original $checksums)
            if ($changed) { throw "Second migration pass changed table contents: $($changed.InputObject -join ', ')" }
        }
        Write-Host "Applied $($updates.Count) updates, pass $pass"
    }
    $stun = Read-Sql 'SELECT Duration FROM war_world.buff_infos WHERE Entry=5092 UNION ALL SELECT Duration FROM war_world.mythic_src_buff_infos WHERE Entry=5092'
    if (($stun -join ',') -ne '4,4') { throw 'Blood Stomp duration missing after restore' }
    if ((Read-Sql 'SELECT COUNT(*) FROM war_world.instance_creature_spawns WHERE ZoneID=163 AND Entry=45088') -ne 24) { throw 'Expected 24 Bloodsnouts after migration 35' }
    $playerRows = Read-Sql @'
SELECT COUNT(*) FROM war_accounts.accounts a
JOIN war_characters.characters c ON c.AccountId=a.AccountId
JOIN war_characters.characters_items i ON i.CharacterId=c.CharacterId
WHERE a.Username='restore_fixture' AND c.Name='RestoreFixture' AND c.FirstConnect=0
  AND i.characters_items_ID='restore_fixture' AND i.Counts=2 AND i.SlotId=40 AND i.Entry=208470 AND i.Talismans='123:0:0:0;'
'@
    if ($playerRows -ne 1) { throw 'Fixture account, character or inventory changed during upgrade' }
    if ((Read-Sql "SELECT COUNT(*) FROM information_schema.tables WHERE TABLE_SCHEMA='war_characters' AND TABLE_NAME IN ('bot_gear_overrides','bot_template_profiles','characters_action_counters','characters_tome_tactics')") -ne 4 -or
        (Read-Sql "SELECT COUNT(*) FROM information_schema.columns WHERE TABLE_SCHEMA='war_characters' AND TABLE_NAME='characters' AND COLUMN_NAME='FirstConnect' AND COLUMN_TYPE='tinyint unsigned' AND IS_NULLABLE='NO'") -ne 1) {
        throw 'Incomplete character schema after migration 37'
    }
    Read-Sql "SELECT table_schema,COUNT(*) FROM information_schema.tables WHERE table_schema IN ('war_accounts','war_characters','war_world') GROUP BY table_schema"
    if ($ValidateGame) {
        $build = Join-Path $root 'Release'
        $configs = [IO.Directory]::CreateDirectory((Join-Path $build 'Configs')).FullName
        $password = [guid]::NewGuid().ToString('N')
        Read-Sql "CREATE USER 'war_runtime'@'localhost' IDENTIFIED BY '$password'"
        foreach ($schema in 'war_accounts','war_characters','war_world') {
            Read-Sql "GRANT SELECT,INSERT,UPDATE,DELETE ON $schema.* TO 'war_runtime'@'localhost'"
        }
        Read-Sql "GRANT CREATE TEMPORARY TABLES ON war_world.* TO 'war_runtime'@'localhost'"
        foreach ($name in 'World','Account') {
            [xml]$config = Get-Content -LiteralPath (Join-Path $repo "WorldServer/Configs/LocalDevelopment/$name.xml")
            foreach ($node in $config.SelectNodes('//*[Username and Password and Custom]')) {
                $node.Username = 'war_runtime'
                $node.Password = $password
                $node.Port = '1'
                $node.Custom += ";Protocol=SharedMemory;Shared Memory Name=WAR$id"
            }
            $config.Save((Join-Path $configs "$name.xml"))
        }
        & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Invoke-AllValidation.ps1') -Build -BuildRoot $build -MySqlBin $MySqlBin -SevenZip $SevenZip -ReportRoot $ReportRoot
        if ($LASTEXITCODE) { throw 'Full game validation on the restored databases failed. See the validation report.' }
    }
    Write-Host 'PASS: tracked database restore and migration replay'
} finally {
    if ($server -and !$server.HasExited) {
        & (Join-Path $MySqlBin 'mysqladmin.exe') @($clientArgs[0..3]) shutdown
        if (!$server.WaitForExit(15000)) { $server.Kill(); $server.WaitForExit() }
    }
    $expected = Join-Path ([IO.Path]::GetTempPath()) "ProjectWAR-sql-$id"
    if ((Resolve-Path -LiteralPath $root).Path -eq $expected) { Remove-Item -LiteralPath $root -Recurse -Force }
}
