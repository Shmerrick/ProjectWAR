# Local Windows MySQL cutover, December 10

The configured ProjectWAR deployment moved from MySQL 8.0.45 to 8.4.13. Windows still calls the automatic service `MySQL80`. The service uses the Oracle 8.4.13.1 Windows package and the application uses Connector/NET 26.10. The service name is retained for existing consumers.

## Execution record

1. Verified administrator identity on loopback. Provisioned `war_bot_editor@localhost` with the [toolkit grants](https://github.com/Shmerrick/WAR-RE-Toolkit/blob/main/docs/reference/bot-editor.md#local-db-connection-defaults). Its generated credential is protected by the deploying Windows user's DPAPI under `%LOCALAPPDATA%/ProjectWAR/Deployment/bot-editor-local.dpapi`.
2. Backed up all three application databases under a global read lock, including routines, triggers and events. The application tables included 23 MyISAM and 186 InnoDB tables. Restored that dump to a fresh, network-disabled 8.4.13 instance. It contained 11 account tables, 36 character tables, 162 world tables and 91,203 item definitions.
3. Verified the downloaded ZIP against Oracle's published checksum and the installed server executable's Oracle Authenticode signature. Staged the new binaries in `C:/Program Files/MySQL/mysql-8.4.13.1-winx64` and validated a separate configuration before stopping the service. [Oracle Windows package](https://dev.mysql.com/downloads/mysql/8.4.html) · [Windows upgrade guide](https://dev.mysql.com/doc/refman/8.4/en/windows-upgrading.html)
4. Fenced writes, recorded all application-table checksums, performed a slow shutdown, and copied the offline data directory with its Windows permissions to `Data84`. The original `Data` and `my.ini` remain under `C:/ProgramData/MySQL/MySQL Server 8.0`. The 8.4 service uses `my-projectwar-8.4.ini` in that directory.
5. Started 8.4 with writes fenced. All 209 table checksums and the inventory of users, hosts and authentication plugins matched. Enabled writes and independently verified version 8.4.13, port 3306, both read-only flags off and automatic service startup. The editor authenticated with its own credential and read both configured schemas. The existing network binding was preserved.

Post-cutover Full validation passed all 21 checks with a warning-free Release/x64 build. The actual Bot Template Viewer also returned connected in Local Database mode and a healthy status from the upgraded server. Its probes read 91,203 item definitions and the character table, which was empty.

## Verification and recovery

The private backup, restore logs, before/after checksums and service transition log are under `%LOCALAPPDATA%/ProjectWAR/Deployment/cutover-20261210-160940`. The SHA-256 of `application-backup.sql` is `AC6834E3D0AFAA910E9D62478A0902A182BEAAB799F8FE1CE1E15A6C23912D5E`. Keep private backups and credentials outside Git.

To repeat the full suite against the configured Release database and use the deployed engine for the independent restore check:

```powershell
./tools/validation/Invoke-AllValidation.ps1 -Build -MySqlBin 'C:/Program Files/MySQL/mysql-8.4.13.1-winx64/bin'
```

The original service image was `"C:\Program Files\MySQL\MySQL Server 8.0\bin\mysqld.exe" --defaults-file="C:\ProgramData\MySQL\MySQL Server 8.0\my.ini" MySQL80`. It uses the preserved pre-cutover data. Because the new service now accepts writes, a later rollback requires a maintenance window and reconciliation of changes made since cutover. Preserve the 8.4 data and logs before any rollback.

## December 12 deployment recheck

A query through the configured Release endpoint returned MySQL 8.4.13 on port 3306 with both `@@global.read_only` and `@@global.super_read_only` equal to zero. Windows reported `MySQL80` running with automatic startup. Its registered service image points to the 8.4.13.1 executable and `my-projectwar-8.4.ini`.

Rehashing the private SQL backup reproduced the SHA-256 above. The archived pre-cutover and post-cutover checksum files each contain 209 rows and have the same SHA-256, `A5D3493936161F646CE80595225DE2D647060519A724D5270C6C88C614321531`. These manifests describe the December 10 cutover. The live server has accepted writes since then.

Both data directories and both service configuration files were present. A direct SQL login with the saved Bot Editor credential returned `war_bot_editor@localhost` from `CURRENT_USER()`, read 91,203 rows from `war_world.item_infos` and read zero rows from `war_characters.characters`. The most recent Bot Template Viewer UI check was December 10.

Running `./tools/validation/Invoke-AllValidation.ps1 -Build` with access to the protected Release configuration produced a warning-free build and passed all 21 checks. With automatic MySQL binary selection, the isolated restore reported 8.4.13, imported all three tracked base databases and applied migrations 00–37 twice with matching table checksums. The local report and per-check logs were in `%TEMP%/ProjectWAR-validation-20261212-121222-5919c589`. On December 16 they were archived into `%LOCALAPPDATA%/ProjectWAR/Archive/2026-12-16-housekeeping/temp-evidence.zip` under the same folder name, and the `%TEMP%` copy was removed.
