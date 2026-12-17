# Validation tools

`./tools/validation/Invoke-AllValidation.ps1 -Build` is the single entry point: it builds
Release/x64 and fails on any warning, then runs every `Test-*.ps1` here in a fresh Windows
PowerShell process plus `Get-BugTrackerSummary.ps1`, prints each PASS/FAIL result and exits 1 if
anything failed (logs go to a timestamped folder under `%TEMP%`). Omit `-Build` to test the
existing binaries. Passing is not in-client acceptance.

## Rendered playtests with local machine vision

Full checks all 24 creation templates against the realm starts from [migration 38](../../Database/38_realm_character_starts.sql). Run the [OCR party regression](../playtest/PARTY.md#read-or-reproduce-a-result) separately with Windows PowerShell 5.1.

For independent clients on multiple PCs or VMs, see the [networked dungeon playtest guide](../playtest/PARTY.md).

The default controller in [Invoke-RenderedPlaytest.ps1](../playtest/Invoke-RenderedPlaytest.ps1) uses Windows English OCR on the local CPU. Each plan step waits for visible text, optionally clicks or presses a key, and advances on a match. All screenshots and recognition stay on the machine. The built-in realm-start plan expects character selection with an existing character in its realm's starting zone. It clicks Play, recognizes the loading screen, then checks the zone label in the game HUD. The [Dwarf creation plan](../playtest/plans/create-dwarf.json) starts at race selection on an empty test account.

In Windows PowerShell 5.1, preview the default plan, or launch a test when the local stack is ready:

```powershell
./tools/playtest/Invoke-RenderedPlaytest.ps1 -Realm Order
./tools/playtest/Invoke-RenderedPlaytest.ps1 -Run -Realm Order -ClientRoot 'D:\Games\WAR-test' -Credential (Get-Credential)
```

For an on-the-fly test in an already running WAR window, supply your own JSON plan. The tool activates the selected WAR window. Keep it unobstructed during capture. To preview what would match, replay an ordered list of screenshots offline:

```powershell
$tool = './tools/playtest/Invoke-LocalVision.ps1'
& $tool -Game (Get-Process WAR) -Plan .\my-plan.json
$frames = (Get-ChildItem .\recording\turn-*.png | Sort-Object Name).FullName
& $tool -Frames $frames -Plan .\my-plan.json
```

A plan has a `name` and an ordered `steps` array. A text step matches literal `text` (case-insensitive). Optional `guard` and `absent` fields require or exclude other visible text. `region` restricts the target to normalized [left, top, right, bottom] coordinates. `click` and `rightClick` use the matched center, or an explicit normalized `point` [x, y] for a model or icon on that screen. `key` accepts a supported gameplay key and a duration of 30–2000 `milliseconds`. For animated menus, `settleMs` requires a continuous live match for the specified interval before acting. Finish with an `observe` step that checks the expected outcome. An ambiguous action target or unknown screen waits until the per-step timeout. Reports contain targets, click coordinates and evidence images. Use the recorded `Replay` or `Live` mode to distinguish recognition from executed input. Exploratory navigation and combat require suitable cues and actions.

For an icon without text, crop a distinctive control from a saved screenshot into your plan directory:

```powershell
Import-Module ./tools/playtest/LocalVision.psm1
Save-VisionTemplate -Frame .\reference.png -Region @(0.70,0.88,0.80,0.96) -Destination .\control.png
```

Use the same bounds in a plan step, for example `{"template":"control.png","region":[0.70,0.88,0.80,0.96],"action":"click"}`. The matcher compares the reference and the current crop on a 32×32 RGB grid. The default normalized RMS difference threshold is 0.08. Inspect the recorded `difference` to tune `maxDifference` for your control. Template checks expect the control to stay in the specified part of the window.

When ready to play, start the local test stack. In Windows PowerShell 5.1, supply `-Run -ClientRoot 'D:\path\to\disposable-client'`. The configured launcher can patch the selected client copy. Use `-LauncherPath` for an isolated Release installation. For automatic login, use a launcher built with `--local-playtest-login` support and supply `-Credential (Get-Credential)`. The runner passes the credentials through the launcher's standard input. The launcher signs in on loopback using its configured launcher port. With manual login, the LOCAL button is visible when the launcher configuration enables `LaunchLocal`.

For model-directed dungeon exploration, explicitly select `-Controller Agent` and `-Dungeon MountGunbad` or `BastionStair`. This controller requires an authenticated, image-capable Codex CLI on PATH. Each turn sends a screenshot, objective and recent decisions to Codex. Set `-MaxDecisions` to limit model calls (default 120). Both controllers save reports under `%LOCALAPPDATA%/ProjectWAR/RenderedPlaytests/<run-id>`. The game continues running after the controller ends.

For a human-driven run, select `-Controller Guided` and record each outcome at the console.

## Saved test reports

Run these commands from the checkout with the configured Release MySQL databases available, client exports in their configured locations, and the sister toolkit alongside ProjectWAR. The persistence tests write disposable fixture rows and check that the reserved keys are unused. Use the local testing databases. The runner starts no game client and uses no AI calls.

```powershell
# Keep reports somewhere durable instead of %TEMP%
$reports = Join-Path $env:LOCALAPPDATA 'ProjectWAR/TestReports'
./tools/validation/Invoke-AllValidation.ps1 -Build -Suite Dungeons -ReportRoot $reports
./tools/validation/Invoke-AllValidation.ps1 -Build -ReportRoot $reports
```

Each run writes a new directory under the report root. Open the newest directory's `summary.txt` for the result and paths to failing logs. `summary.json` includes exit codes, elapsed time and checkout HEAD. An on-demand run without `-ReportRoot` uses `%TEMP%`. Exit code 0 means every selected check passed. A build failure skips tests and records the reason. Runs under the same account share a lock so they cannot use the same fixture simultaneously.

There is no scheduled run. A daily task (`ProjectWAR-Full-Tests`, added December 6) was removed on December 16: it rebuilt into the `bin/Release` the server runs from, built whichever branch was checked out, and nothing reported its failures. Run the suite before and after each change instead (`AGENTS.md`).

The Dungeons profile replays public quests, transitions, combat effects and reward claims with headless server objects. It checks client exports and archived placements and exercises database persistence. The Full profile includes those checks and discovers every other `Test-*.ps1` in this directory. Neither profile currently drives the rendered client through login, navigation and complete autonomous lair fights.

## Branch promotion and SQL upgrade

To test the current checkout against the tracked database dumps, run the following command with the target MySQL binaries and 7-Zip installed.

```powershell
./tools/validation/Test-DatabaseRestore.ps1 -ValidateGame -MySqlBin 'C:/Program Files/MySQL/MySQL Server 8.4/bin'
```

This builds a fresh Release in a temporary directory, provisions a restricted game account on the restored databases, and runs the Full suite. The game fixtures connect over a unique Windows shared-memory channel. The temporary build and databases are removed after the run. The timestamped report survives under `%TEMP%` or the supplied `-ReportRoot`. Client and sister-toolkit checks use the usual external files.

For a MySQL upgrade rehearsal, set `-BuildRoot` to a private Release copy configured for the restored instance and `-MySqlBin` to the target server binaries. With an explicit `-BuildRoot`, `-Build` compiles into that directory before running the checks. The restore check records the version from its disposable SQL connection. Verify `SELECT VERSION(), @@port, CURRENT_USER()` separately using the copied service configuration. Run the existing driver first, then repeat with the candidate driver. `PROJECTWAR_LOOPBACK_ONLY=1` binds game TCP listeners to loopback for isolated startup tests.

`Test-DatabaseRestore.ps1` checks the three tracked base inputs and the continuous numbered SQL series. It needs MySQL Server and 7-Zip on Windows. By default the test uses the binary directory of the running MySQL Windows service. With no matching service it checks the standard 8.4 and 8.0 installation directories in that order. With multiple active installations select one explicitly. Use `-MySqlBin` and `-SevenZip` for custom installations. The test starts a fresh server with a unique shared-memory name and TCP disabled, imports the three databases, applies every migration twice, and compares table checksums across the two passes. A synthetic account, character and socketed inventory item must survive the upgrade. The named Bloodsnout placements, Blood Stomp durations and character schema have explicit assertions. This checks clean installation and repeatability. A database from an older deployed server needs its own migration rehearsal from a private backup.

On December 6, comparison with the configured Release world database found matching table checksums for 161 of 162 tables. Row comparison of `rvr_progression` found differences in `OrderVP` and `DestroVP` for one battlefront. Migration 37 supplies the four character tables and login flag missing from the base restore. Live accounts, character inventories and campaign state belong in the private deployment backup.

On December 7, a private backup of the three deployed databases restored on MySQL 8.4.13 (Windows package 8.4.13.1). SQL counted 11 account tables, 36 character tables and 162 world tables. Using Connector/NET 9.6, AccountCacher and WorldServer started on the isolated instance, and the same synthetic account authenticated twice over local RPC. A separate clean build with Connector/NET 26.10 passed the public quest, archive, client-data and persistence checks against a restore from Git. The 26.10 build then passed all 21 checks on the private restore. AccountCacher and WorldServer reached readiness, the RPC account fixture logged in twice, and all 2,099 inspected column definitions matched before and after startup. The isolated instance was shut down. At the time of that rehearsal the deployed database ran 8.0.45. The remaining deployment work at rehearsal time included identifying other database clients, provisioning the deployed toolkit Bot Editor account, rotating root and confirming network binding requirements. Rendered dungeon acceptance remains open.

The standalone Bot Editor and toolkit hub use the dedicated `war_bot_editor` account for direct database access. On the private 8.4 restore, the standalone editor rejected an omitted password, connected with the documented grants, and cloned and reopened a synthetic bot. Deployments using older editor builds still need their credentials migrated. See [Bot Editor account grants](https://github.com/Shmerrick/WAR-RE-Toolkit/blob/main/docs/reference/bot-editor.md#local-db-connection-defaults). The Figleaf analysis importer also used an administrator default in older builds. The current toolkit requires explicit importer credentials and a target schema.

GitHub now points HEAD at main (87d4b457 at promotion). The former master survives at archive/master-2026-12-08 (28e5fb24). To compare the histories after fetching, run git rev-list --left-right --count origin/archive/master-2026-12-08...origin/main.

The December 10 cutover upgraded the local deployment to 8.4.13. Full validation passed on the upgraded database and the standalone Bot Template Viewer authenticated with its dedicated account. See the [service configuration, backup verification and recovery record](../../docs/handoffs/2026-12-10-mysql-cutover.md).

`./tools/validation/Get-BugTrackerSummary.ps1` files every row of
`docs/INTERNAL_BUG_TRACKER.md` under Open / InProgress / Retest / Resolved / Closed and fails on a
malformed row or a status it cannot place. `-Status Retest` lists the fixes awaiting the client.
`docs/PLAYTEST_CHECKLIST.md` groups them into play sessions.

The December 6 dungeon checks cover all 19 implemented public quests on both realms. Blood Stomp checks its scheduled deadline, player control and both outgoing effect transitions. The reward checks exercise five capture-backed Gunbad menus and reject item ID zero in an unconfigured crest tier. See the [dungeon checkpoint](../../docs/DUNGEON_DIFFICULTY.md#normal-progression-checkpoint).

`Get-DungeonReadiness.ps1` returns the missing quest, career and bag keys in `EmptyDungeonEquipmentPoolsByCareer`. `Test-PublicQuestData.ps1` compares this SQL result against the server's equipment selector for all 2,160 combinations.

Earlier measured results and limits: [October 29 analysis](../../docs/handoffs/2026-10-29-project-analysis.md),
following the [September 24 audit](../../docs/handoffs/2026-09-24-repository-audit.md).
The PowerShell database audits use `Use-BuildAssemblies.ps1` to resolve staged
dependencies under Windows PowerShell 5.1 as well as PowerShell 7. Its resolver is
removed when each audit finishes; no machine-wide binding configuration is changed.

`Test-ClientDataMatrix.ps1` checks the real client's 138 upgrade-table records and
rejects corrupt counts/truncated/trailing data before allocation. It also verifies
the eight Skaven control-to-operation-51 links against raw `abilityexport.bin`
offsets and parsed `abilitycomponentexport.bin` records. It does not test the GUI
or prove the Skaven transformation protocol.

`./tools/validation/Test-WorldDiagnosticData.ps1` verifies migrations 52 and 53 against
the Release database using read-only queries: no missing area influence references,
42 peaceful-city areas without influence, zero city PQ fallbacks, all eight original
columns of the five archived taxi records, and that live routing still matches them
verbatim. This does not establish that the taxi destinations work.

`./tools/validation/Test-ItemLoaders.ps1` compares the reflected reference mapper with
the active compiled mapper using both Release item tables. It measures elapsed load
time and verifies every mapped property and persistence flag on all 88,727 items in
each table. It is SELECT-only and starts no ORM save thread. The slower reference
mapper may emit an expected slow-query warning in the test's own log.

`./tools/validation/Test-DatabaseNulls.ps1` tests the built MySQL writer against
session-local temporary tables in the configured Release database, including a copy
of the actual `lotd_resource_tracker` schema. Strict-mode INSERT/UPDATE checks cover
NULL and populated dates, nullable reads, optional numbers/booleans, empty strings,
required-string compatibility and escaping. It registers no ORM tables, starts no
services and changes no persistent rows. See the
[WorldServer diagnostic handoff](../../docs/handoffs/2026-09-06-worldserver-diagnostics.md).

`./tools/validation/Test-TomeTactics.ps1` verifies the bestiary kill counter repair
(migration 54) and the tome tactic data set (migrations 55-57) against the Release
database. It resolves each new `DataObject` through the real ORM binder and selects
exactly the bound columns, so a property with no column — or a NULL behind a
non-nullable value type, which is the bug that killed every bestiary counter — fails
here rather than as a `LoadingFunction` exception at boot. It then checks the data
against the 1.4.8 client files it came from: 136 distinct species counters with no
collisions, nine tactic lines with ascending thresholds, 138 fragments with the
client's per-line totals, every line's final tier reachable, 31 unambiguous creature
type bindings, and the 27 ability, Tome and buff rows. Included are the values read
off the live client's own Greenskin fragment tooltip (2 / 3 / 5). SELECT-only.

For the normal Gunbad/Bastion completion gate and planned custom difficulty work:

The portal replay in `Test-PublicQuestData.ps1` checks both realms using the Release database, instance selection, region queues, client statics requests and the boss exit object's interaction handler. The [route table](../../docs/DUNGEON_DIFFICULTY.md#normal-gunbad-portal-replay) identifies the official frames and the remaining client checks.

`(./tools/validation/Get-DungeonReadiness.ps1).EmptyNurseryEquipmentPools` lists each bag colour without a matching equipment row for the career-line-1 Nursery test characters. Use the adjacent `EmptyNurseryEquipmentPoolsByCareer` result to inspect all character-creation careers. This query covers all five colours on each run. The PublicQuestData regression generates both career-15 Lesser bags and compares their menus against `INSTANCE_GUNBAD_PART1` frames 306736 and 322168. It also checks the three recorded career-23 menus, including both gear choices on the Shadowweb Greater roll. Its Shadowweb replay fights through both stages for both realms with reversed objective input order (BUG-241). Its Mad Mixas replay checks real kills, Verboom’s one-way movement, the death announcement, both stage announcements, the two Herald fire creation and death packets, and cleanup after an interrupted encounter (BUG-242–243). For the Herald it invokes the four control commands against the live encounter object and checks the ability ID and immune result on the outgoing packet for both ability tables (BUG-246). The ordinary chest regression rolls random bags and checks that the winners can see them. Both realms now take the implemented stages of all 19 dungeon public quests through combat death or channel handling. Arena Challenges credits its parent, and each of the 18 standalone completions checks one chest and the realm-specific influence balance.

```powershell
./tools/validation/Get-DungeonReadiness.ps1 | ConvertTo-Json -Depth 5
```

This SELECT-only Release audit reports PQ coverage, missing prototypes, unattached/cross-zone
spawns, objectives without their own spawns, instance exits and stored level/ward ranges across
both dungeons and their boss maps. Ranges include friendly and utility NPCs; they are not
authoritative difficulty baselines. Empty objectives may have scripted sources. See
[difficulty requirements and retest gate](../../docs/DUNGEON_DIFFICULTY.md).

Build the Release/x64 solution before running:

```powershell
./tools/validation/Test-RuntimeRegressions.ps1
./tools/validation/Get-WorldDataHealth.ps1 | Format-List
```

Both scripts accept `-BuildRoot` (default `bin/Release`). The regression script compiles a
standalone .NET Framework executable beside the server and tests the actual built code using
temporary image fixtures and inert players. It starts no services and writes no database rows.
Expected missing/corrupt-fixture diagnostics appear before the final PASS line. Its uniquely
named temporary fixture directory is removed even if a check fails.

Coverage: height values/bounds, missing data, concurrent first loads and image disposal;
independent area/PQ map failures; immutable region membership under concurrent enumeration;
realm counts; influence key identity, overflow/capping and update/reward packet bytes;
all-or-nothing `CreateItem` stacking (BUG-179), trade offers refused when duplicated, moved
or equipped (BUG-178), out-of-range mail COD bytes (BUG-180), non-stackable creation (BUG-183),
equipped sales (BUG-185), vault prices (BUG-188), slot-targeted creation (BUG-189), repair
scope (BUG-195), and crafting locks and swapped ingredients for both crafting interfaces (BUG-196).

Ability coverage also exercises real channel ticks with a target beyond 25 feet:
zero range must not cancel the channel, and an explicit range containing the target
must continue. This checks the migration 09 range contract, not in-client channel
animations or the correctness of nonzero range tolerances.

Channel lifecycle checks also reject callbacks from cancelled/replaced casts,
including failed callbacks and stale buff-start notifications, without changing
the active cast's buff or resurrecting a finished channel.

The suite also checks Gunbad tracker packets against `INSTANCE_GUNBAD_PART1` packets 335/381,
realm-specific PQ influence, untimed-stage timers, instance jump coordinate conversion,
zero optional respawn-zone semantics, invalid flight input and deferred PQ startup.

Dungeon retest coverage adds the eight Gunbad painted pieces retaining area 31, real PQ
counter/completion packets, late-event rejection, jump-zero rejection, configured exit vs
realm-capital recovery, saved/expired/malformed lockout parsing and empty boss bonus cleanup.
The completion fixture deliberately has no live region, so its chest-creation diagnostic is
expected. It does not exercise a live lockout persistence transaction or client rendering.

`Get-GunbadLevelEvidence.ps1` reads Release instance spawns and both official Gunbad captures,
proposing only exact XYZ/name/model matches with one observed level. It changes no data;
the 2026-09-05 run found no matching placements. Broader identity/layout restoration remains
open, not permission to subtract a fixed level offset from the RoR data.

```powershell
./tools/validation/Test-PublicQuestData.ps1
```

This SELECT-only check uses the Release database to construct the actual first-stage objects
for Holmsteinn Revisited and Destruction of the Weak. It checks deferred startup and duplicate
prevention, with no region thread, AI tick or character writes. It does not test client visibility.

```powershell
./tools/validation/Test-ThanquolEncounter.ps1
```

This SELECT-only check verifies that Thanquol's Incursion (public quest 911, zone 410) still
matches the three official full-run captures it was decoded from: the Setup stage plus five
numbered stages in order, their tracker titles, objective texts, counts, object ids and
timers, all four Siphoning Contraption positions on both contraption stages, the 100517
prototype, and that Skeetk, Throt and Thanquol are spawned in the zone. It drives the real
`PublicQuest` constructor but starts no region, AI or networking, and is not an in-client test
of the encounter. See the [handoff](../../docs/handoffs/2026-09-07-four-systems.md).

`Read-OfficialPackets.ps1 -CapturePath <gzip log> -OpcodePattern <regex>` decodes the toolkit's
text capture format without writing files. `Index` is the 1-based ordinal across both directions;
`Bytes` includes the frame header (three bytes for server packets). See the
[PQ/Gunbad handoff](../../docs/handoffs/2026-09-05-pq-gunbad.md) for exact evidence references.

The health script loads connection settings and the zone folder from the selected build's
`Configs/World.xml` and executes SELECT queries. Credentials are never printed. It reports
missing influence references, shared tracks, caps above 65,535, missing zone/PQ maps and ward
bindings. To compare populated owning-realm bindings with available client CSV evidence:

```powershell
./tools/validation/Get-WorldDataHealth.ps1 -ExtractedRoot 'C:\Users\Admin\Downloads\myps' | Format-List
```

This comparison matches exact `(ZoneId, AreaId, Realm)` keys. NULL bindings and CSV keys with
multiple rows are excluded. Reported client-zero differences require further packet research;
the script never changes them. Source details and current measurements are in
[`docs/handoffs/2026-09-05-stabilization.md`](../../docs/handoffs/2026-09-05-stabilization.md).

Passing these tools is not an end-to-end game test. After migrations/build changes, use
ServerLauncher to start the stack and retest the affected gameplay in the client.

`Read-TaxiCaptureEvidence.ps1` scans the official gzip packet corpus for BUG-010's
five destination IDs in flight menus and for candidate travel arrivals. It writes
`ProjectWAR-taxi-capture-evidence.csv` to the temporary directory; use `-OutputPath`
to choose another report location. It never connects to the database. Findings and
the limits of interpreting scenario/siege coordinates as flight arrivals are recorded
in [the taxi evidence handoff](../../docs/handoffs/2026-09-06-taxi-evidence.md).

The September 6 review adds ordinary-creature PQ checks to the runtime suite: subtype-zero
targets, multiple contributors to one quest, independent realm quests, unmatched/cross-zone
quests, zero damage and exclusion of PQ-owned creatures. Lockout fixtures now use Gunbad
boss-map destinations 63-66 with shared InstanceID 60, matching the Release zone_jumps rows.

Against a current world database, run:

```powershell
./tools/validation/Test-ArchiveRecovery.ps1
```

This SELECT-only check verifies all 15 original columns of the 24 archived creature records,
their absence from the live spawn table, and the archive schema. It exercises migration 47's
corrected empty-objective count with derived-table fixtures containing an affected empty
objective, an affected populated objective and an unrelated empty objective. The archival
source is the untouched `Database/war_world.7z` creature_spawns records, reproduced in migration
51; these are preserved emulator data, not newly established retail placements.

Against a current world database, run:

```powershell
./tools/validation/Test-AbilityAlignment.ps1
```

SELECT-only. `AbilityMgr` loads `mythic_src_abilities`, not `abilities`, whenever
`UseMythicActionCoverageTables` is true — the shipped value — and that table carried another
ability's `Name`, `EffectID` and `IconId` on 1,007 of the entries it shares with `abilities`.
`EffectID` goes straight into the cast packets, so those rows told the client to play the wrong
visual. The check asserts the two server tables agree on identity and mechanics for every shared
entry, that no `mythic_src`-only row is mislabelled against the client, that no loaded ability lacks
a row in `mythic_bin_ability`, and that client-name agreement has not fallen below the 6,012
migration 76 left it at. It does not verify what a cast actually looks like in the client.
Background and the remaining coverage gap are in
[`docs/ABILITY_TABLE_ALIGNMENT.md`](../../docs/ABILITY_TABLE_ALIGNMENT.md).

Migration 77 extends that check: `EffectID` is now taken from the client as well, and the tool
asserts the agreement counts both migrations left (6,012 names, 8,349 `mythic_src` EffectIDs, 4,164
in `abilities`) plus a tripwire on the count of `EffectID` values still matching
`mythic_csv_abilities.AbilityId` — the join key that caused the corruption in the first place. Migrations 01 and 06 raised those floors
to 8,372 and 4,177 EffectIDs.

```powershell
./tools/validation/Test-AbilityLoaders.ps1
```

SELECT-only. Loads both ability tables through the server's own ORM, by reflection and by the
compiled binder WorldServer uses, and requires every mapped property on every row to agree, and the
non-NULL `TargetType` and non-zero `AICooldown` counts to match the table. Migrations 03 and 09
added those columns, migration 10 `ChannelDuration` and `ChannelInterval`, and migration 11
`CooldownMilliseconds`. `TargetType` is nullable -- NULL means the client has no record, and a
binder that read it as 0 would send those abilities to their caster -- so a column the ORM cannot
bind fails here rather than at boot.

Against a current world database, run:

`./tools/validation/Test-AbilityCooldownData.ps1` checks migration 11 in both ability
tables against legacy seconds and the raw fractional cooldown bytes from the extracted
client's `data/bin/abilityexport.bin`. It is SELECT-only. `Test-RuntimeRegressions.ps1`
also verifies modifier precision, NPC isolation, timer packet floors/expiry and item
rounding. See [cooldown handoff](../../docs/handoffs/2026-09-24-cooldown-milliseconds.md)
for evidence, units and the still-required in-client acceptance.

The runtime suite also checks duplicate-item deadlines, 255-entry packet batching,
reset and send-failure cleanup. These use in-memory `CharacterItem` fixtures;
`NextAllowedUseTime` is not persisted by the ORM. See the
[inventory follow-up](../../docs/handoffs/2026-09-24-item-cooldown-reliability.md).

`./tools/validation/Test-ItemCooldownPersistence.ps1` validates migration 12 and
the actual runtime persistence path against the configured Release character DB.
Unlike the read-only audits, it writes a reserved fixture character ID (4294967295),
refuses to use it if already owned, and removes its rows in `finally`. It tests
fresh-interface reload, empty inventories, exact milliseconds, shared groups,
resets and cached inventory display state. Apply migration 12 before running it.
See [persistence handoff](../../docs/handoffs/2026-09-24-item-cooldown-persistence.md).

`./tools/validation/Test-CrashWindowPersistence.ps1` checks BUG-199 against the same
database with the same fixture rules (reserved character ID 4294967295, refused if owned,
removed in `finally`). It inserts an item and a value row through the real ORM, lowers the
stack and the money without any player autosave, and requires both changes to reach the
database on the next persistence pass -- the property that stops a crash from keeping both
sides of a transfer. It also checks bag redemption and mail delivery. A Gunbad zone 65
login uses the Release capital terrain, persists the recovered position, then loads it
from SQL for a second login. Allow roughly 35 seconds for the persistence passes.


```powershell
./tools/validation/Test-LotdGlyphs.ps1
```

SELECT-only. Asserts that all twenty Land of the Dead glyph entries have a public quest awarding
them, that neither realm's quests award the other realm's glyphs, and that the four gated tombs
spend all ten glyphs between them exactly as `interface/interfacecore/maps/zone191/mappoints.xml`
assigns them — with the Tomb of the Vulture Lord left ungated, as the client has it. It cannot see
BUG-134: the roaming quests carry PQAreaId 0 and never activate, so Horse and Scorpion remain
unearnable even though their creatures are spawned.
Background in [`docs/LOTD_GLYPHS_AND_TOMBS.md`](../../docs/LOTD_GLYPHS_AND_TOMBS.md).

## Native LOS checks

`Test-LosBuilder.ps1` checks generator failure handling and every client NIF under `C:/Users/Admin/Downloads/myps/assetdb` (override with `-AssetDbRoot`; `-WorkRoot` holds its check program). `Test-NativeLos.ps1` runs `verify_native_los.py` with the committed `WorldServer/WarZone64.dll` against the deployed `bin/Release/los` files: synthetic edge cases, then blocked rays and height probes in six real zones. `Test-GeneratedLos.ps1` generates zones 60 and 160–169 with the built `bin/Release/LosBuilder.exe` from `C:/Users/Admin/Downloads/myps` (`-InputRoot`), then runs the strict structural check and native probes on that output. `Test-LosRelease.ps1` checks `bin/Release/los` against `deps/los-generated/SHA256SUMS` when the `los-data-v1` release is installed, then scores it against the client's own line-of-sight reports in the captures under `D:/Repos/Shmerrick/WAR-RE-Toolkit/libs/protocolservices/Packet Logs` (`-CaptureRoot`) with `score_los_client_verdicts.py`: at least 97.5% agreement with the release, 96.5% without it, and `-CompareRoot` for a head-to-head count. All four run in the Full suite. See the [LOS guide](../../docs/los/README.md) for commands, the December 16 runtime comparison, the fixture orientation and collision selection rules, and the canonical source evidence.
