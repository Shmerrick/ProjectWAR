# ProjectWAR Emulator Beginner Guide

This guide is written for complete beginners.

## What this project does

ProjectWAR is a local server emulator for Warhammer Online. It lets you run the game server stack on your own computer so you can test and play in a private local environment.

The current focus of the project is the **1.4.8 Restoration Plan**, which aims to restore the emulator's database and logic to the state of the final official patch (1.4.8) using authentic "Sources of Truth".

## How the emulator is organized

When you start the emulator, these services work together, managed by the **ServerLauncher**:

- `ServerLauncher`: The central GUI application to start, monitor, and stop all server services.
- `AccountCacher`: account/login data and RPC hub.
- `LauncherServer`: patch/login handoff service.
- `LobbyServer`: client lobby connection.
- `WorldServer`: game world and gameplay logic.

Your local launcher/client connects to these services on `127.0.0.1` (your own machine).

## Automated game and dungeon testing

From a configured checkout, run `./tools/validation/Invoke-AllValidation.ps1 -Build` for the full Release suite. Add `-Suite Dungeons` for a shorter run covering both realms, dungeon progression, rewards, client data and persistence. Each run writes a readable summary, JSON and per-check logs. See [saved test reports](tools/validation/README.md#saved-test-reports).

For rendered tests, see [local vision setup](tools/validation/README.md#rendered-playtests-with-local-machine-vision) and [multi-PC Gunbad scenarios](tools/playtest/PARTY.md).

## One-time checklist

Install these first:

- Windows
- Visual Studio 2022 with `.NET desktop development`
- .NET Framework 4.8 Developer Pack
- MySQL
- Warhammer Online client files

## Setup steps (follow in order)

### 1. Download zone and line-of-sight data

Zone files are too large for git and must be downloaded separately.

1. Download `zones.zip` from:
   - https://github.com/Shmerrick/ProjectWAR/releases/tag/zones-data-v1
2. Extract to `deps/zones/`
3. Download `los.zip` from:
   - https://github.com/Shmerrick/ProjectWAR/releases/tag/los-data-v1
4. Extract to `deps/los-generated/`

Checkpoint: you should see folders like `deps/zones/zone001/` and files like
`deps/los-generated/1.bin`. Without `los.zip` the server falls back to the older prebuilt
line-of-sight files committed in `deps/los/`, which the client disagrees with more often; see
[Deployment](docs/los/README.md#deployment).

### Optional: Generate LOS Data Natively

All 223 Figleaf zones generate from the current client extraction and reproduce the
prebuilt files fixture by fixture, with three documented differences. Captured creature
positions from the live server support the generated floors as well as the prebuilt ones,
in Bastion Stair and Mount Gunbad. See the [LOS guide](docs/los/README.md) for the
orientation and collision rules, the comparison and how to deploy generated data.


Figleaf supplies part of the metadata consumed by this pipeline; its format is only
partially decoded. Consult the [canonical Figleaf findings](../WAR-RE-Toolkit/RE_FINDINGS/world/figleaf_status.md)
and [LOS comparison scope](docs/los/occ-re-notes.md) before extending the generator.
The evidence note links the consumer code and distinguishes Figleaf metadata from
separate terrain/mesh inputs and creature packet fields.

The `los-data-v1` release is this generator's output for all 223 zones, so most setups
download it in step 1 instead. To generate `los/*.bin` yourself from an extracted WAR client:

1. Make sure your extracted client root contains:
   - `assetdb/figleaf.db`
   - `assetdb/`
   - `zones/`
   - zone inputs `terrain.pcx`, `offset.pcx`, `sector.dat`, `nifs.csv`, `fixtures.csv` and `water.xml` for every requested zone; `holemap.pcx` is optional
2. Set these environment variables before building:
   - `PROJECTWAR_GENERATE_LOS=1`
   - `PROJECTWAR_EXTRACTED_ROOT=C:\path\to\WAR_extracted`
   - optional: `PROJECTWAR_LOS_ZONE=280` to generate one zone while testing
3. Build `WorldServer` or the full solution.

This will:
- build `LosBuilder`
- copy `deps/los` and `deps/los-generated` into `bin/Release/los/` as usual, then overwrite
  the zones it generates from the extracted client data

Generation reports actual coverage and fails if any requested zone cannot be generated. Missing source data is not filled from prebuilt water. The build integration explicitly overwrites generated files; direct CLI replacement requires `--overwrite`. Review isolated output before deploying a partial set.

Manual example:

```powershell
$env:PROJECTWAR_GENERATE_LOS = '1'
$env:PROJECTWAR_EXTRACTED_ROOT = 'C:\Users\Admin\Downloads\myps'
msbuild ProjectWAR.sln /p:Configuration=Release /p:Platform=x64
```

Direct tool usage:

```powershell
bin\Release\LosBuilder.exe generate --input-root C:\Users\Admin\Downloads\myps --output-root C:\temp\los
```

Inspect shipped or generated LOS binaries:

```powershell
bin\Release\LosBuilder.exe inspect --input-bin bin\Release\los\280.bin
bin\Release\LosBuilder.exe compare --left-bin bin\Release\los\280.bin --right-bin C:\temp\los\280.bin
```

`compare` returns 0 for byte-identical files and 2 for differences. Prebuilt OCC files are comparison evidence, not retail ground truth.

Reverse-engineering notes for the prebuilt `OCC` format are tracked in [docs/los/occ-re-notes.md](docs/los/occ-re-notes.md).

### 2. Create and import databases

Create three databases:

- `war_accounts`
- `war_characters`
- `war_world`

Import the SQL files. `war_world` is shipped as a compressed archive — extract it first:

```powershell
# Extract war_world.sql from the 7z archive
7z e Database\war_world.7z -oDatabase\

mysql -u root -p -e "CREATE DATABASE war_accounts; CREATE DATABASE war_characters; CREATE DATABASE war_world;"
mysql -u root -p war_accounts -e "source Database/war_accounts.sql"
mysql -u root -p war_characters -e "source Database/war_characters.sql"
mysql -u root -p war_world -e "source Database/war_world.sql"
```

After importing the base dumps, apply the current numbered SQL scripts in `Database/`
from `00_` through `38_` in numeric order before starting the server. The earlier
series was folded into the base dumps; this newer series must still be applied.
Each script selects its target database and is safe to rerun. For an existing
installation, apply these updates without importing base dumps over character data.

Checkpoint: all three databases exist and contain tables.

Run `./tools/validation/Test-DatabaseRestore.ps1` to rehearse a fresh install from the tracked dumps and replay the migrations twice in an isolated MySQL instance. The Full test profile runs this check automatically. A Git branch rename carries these installation files forward. Existing accounts, characters and changes made directly to a running server live in MySQL. For a host move, take a separate private backup of all three databases and verify its restore before switching servers. The Release database includes MyISAM as well as InnoDB tables, so use a consistent backup covering both engines.

Pass `-ValidateGame` to build the checkout and run the full game regression suite against that fresh restore. Select the MySQL installation with `-MySqlBin`. This rehearsal uses shared memory and leaves website and game TCP ports available. See [validation commands](tools/validation/README.md).

### 3. Build the solution

1. Open `ProjectWAR.sln` in Visual Studio.
2. Set build configuration to `Release` and platform to `x64`.
3. Build the solution.

Checkpoint: build output is in `bin/Release/`.

Command-line example:

```powershell
& 'C:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\amd64\MSBuild.exe' ProjectWAR.sln /p:Configuration=Release /p:Platform=x64 /v:minimal
```

### 4. Verify local config files

Check these files in `bin/Release/Configs/`:

- `Account.xml`
- `Launcher.xml`
- `Lobby.xml`
- `World.xml`
- `mythloginserviceconfig.xml`

Default local values:

- host `127.0.0.1`
- DB port `3306`
- DB user `war_runtime`, restricted to `localhost`
- Set its password in the local Release configs. A build seeds missing database configs and preserves existing ones.

Networking note:

- ProjectWAR currently expects legacy launcher/client traffic over raw TCP.
- `PROJECTWAR_ENABLE_TLS` is retired and should not be set.

After applying migrations as the database administrator, provision the local runtime account. MySQL returns its generated password to the administrator. Use a private session.

```sql
CREATE USER 'war_runtime'@'localhost' IDENTIFIED BY RANDOM PASSWORD;
GRANT SELECT, INSERT, UPDATE, DELETE ON war_accounts.* TO 'war_runtime'@'localhost';
GRANT SELECT, INSERT, UPDATE, DELETE ON war_characters.* TO 'war_runtime'@'localhost';
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE TEMPORARY TABLES ON war_world.* TO 'war_runtime'@'localhost';
```

The validation suite uses temporary world tables. Apply permanent schema changes with the migration account before starting the game. Restrict the local credential files to the service user and administrators. Set the generated password for each database connection in:

- `bin/Release/Configs/Account.xml`
- `bin/Release/Configs/World.xml`

### 5. Start server services

**IMPORTANT**: ALWAYS use `ServerLauncher.exe` to start the server stack. Do NOT start individual executables separately, as they will not initialize correctly.

1. Navigate to `bin/Release/`.
2. Run `ServerLauncher.exe`.
3. Leave all four services checked and click **Start Selected**. Wait for WorldServer to log that its TCP listener is ready.

### 6. Start the game launcher

Account creation and login use TCP port `18000`. For a different port, set
`LauncherServerPort` in both `bin/Release/Configs/Launcher.xml` and
`bin/Release/Launcher/Launcher.exe.config`, then restart the launcher service and client.

From the repository root, point the game launcher at the folder containing `WAR.exe` and start it:

```powershell
$env:PROJECTWAR_CLIENT_ROOT = 'C:\path\to\Warhammer Online - Age of Reckoning'
& .\bin\Release\Launcher\Launcher.exe
```

The launcher defaults to the parent of its own folder when the variable is unset. Use a
working copy of the game install for testing. The shipped launcher enables executable patching.

## Quick health checks

Check running emulator services:

```powershell
Get-Process | Where-Object { $_.Name -match 'AccountCacher|LauncherServer|LobbyServer|WorldServer|ServerLauncher' } | Select-Object Name, Id
```

## Stop all services

Use the "Stop All" button in `ServerLauncher.exe`, or force stop via PowerShell:

```powershell
Get-Process | Where-Object { $_.Name -match 'AccountCacher|LauncherServer|LobbyServer|WorldServer|ServerLauncher' } | Stop-Process -Force
```

## Troubleshooting

- Build fails or package errors:
  - restore NuGet packages in Visual Studio, then rebuild.
- Database connection failures:
  - verify credentials in `Account.xml` and `World.xml`.
  - verify MySQL/MariaDB is running on `127.0.0.1:3306`.
- Client cannot connect:
  - verify all services are running via `ServerLauncher`.
  - verify config files still point to localhost values.
  - verify `PROJECTWAR_ENABLE_TLS` is not set in your shell or system environment.
- Missing terrain/zone data:
  - verify `deps/zones/` extraction.
  - rebuild so assets are copied into `bin/Release/zones/`.
- Server startup races or cascading dependency failures:
  - use `ServerLauncher.exe` and let it bring services up in sequence.
  - do not manually start `AccountCacher`, `LauncherServer`, `LobbyServer`, and `WorldServer` in parallel.
- Characters stuck after a failed teleport or zone move:
  - update to the current `WorldServer` build.
  - the server now repairs invalid saved login positions and falls back to safe realm locations instead of leaving the character in a load loop.
- GM `.teleport center` or `.teleport entry` lands in a bad spot:
  - the command now prefers respawns, taxis, rally points, chapter pins, and validated portal arrivals before using `zone_infos`-derived fallbacks.
  - if a zone still has no reliable anchors, curate its respawn/taxi/rally/chapter data rather than relying on geometric center points.
- Scenario starts are missing, College of Corruption starts in the wrong place, or capital fallback teleports are unsafe:
  - update to the current `WorldServer` build and re-import `war_world.sql` from the latest `Database/war_world.7z`.
  - the stable scenario pool, missing scenario respawns, College of Corruption starts, and capital spawn data are all baked into the current `war_world` dump.
- Land of the Dead expedition flights never appear or never unlock:
  - the LOTD tracker, taxi data, and zone pairing fixes are all included in the current `war_world` dump — re-import from `Database/war_world.7z` if upgrading from an older dump.
  - the LOTD tracker uses T4 battlefront locks to award realm points, unlocks expedition access for one realm at a time, then resets after the configured ownership window.
  - RoR refers to the visible LOTD bar as the `expedition tracker`, but current client evidence still points at the Tomb Kings `F_RRQ` / RRQ tracker container for that UI.
  - if the `lotd_resource_tracker` table is missing, the server now keeps the LOTD flights hidden instead of exposing them to both realms.
  - if a realm owns LOTD but the client still cannot see the zone `191` flight path, update to the current `WorldServer` build; LOTD taxis now bypass the generic T4 Tome-token gate once `LotdService` has unlocked them for that realm.
  - `WorldServer` normalizes zone `191` to pairing `100` (`Common/Database/GameData.cs`, `ZoneService.NormalizeZoneInfoMetadata`). The earlier value `4` was wrong; client dispatch evidence is recorded in [the LOTD guide](docs/LAND_OF_THE_DEAD.md).
  - `WorldServer` also normalizes malformed LOTD taxi rows on load; zone `191` taxi destinations previously stored as local pins are converted to world coordinates at boot.
  - if the expedition tracker is still invisible, confirm the server log reaches `Loaded Land of the Dead resource tracker` on the current build before debugging packet display behavior.
- Live event tables are missing or the live-event UI is empty because `war_world.liveevent_*` was dropped or truncated:
  - re-import from the current `Database/war_world.7z`; the dump includes the live event tables with all events disabled by default (`Allowed = 0`).
- The active T4 battlefront opens, but its objectives still behave as `ZoneLocked` or Praag immediately aborts domination checks:
  - update to the current `WorldServer` build.
  - battlefront objective lock/open calls now drive the FSM consistently and force a neutral-safe reset if an objective stays stuck in `ZoneLocked`.
- Battlefield objectives can be clicked, but flags never capture:
  - the `buff_infos.Entry = 60000` (`Interaction`) row is included in the current `war_world` dump.
  - the server also installs a runtime fallback for buff `60000`, so BO capture no longer depends entirely on the DB row being present.
- Entering a warcamp incorrectly RvR-flags the player or counts as being in the lake:
  - update to the current `WorldServer` build.
  - lake state is now computed separately from raw `zone_areas` so warcamp entrances suppress RvR-lake behavior until the player actually leaves the warcamp buffer.
- Greenskin starters appear in the wrong Mt Bloodhorn position:
  - re-import from the current `Database/war_world.7z`; the corrected Greenskin `characterinfo` templates are included.
- Random name suggestions repeat, are sequential, or offer taken names:
  - update to the current `WorldServer` build.
  - random suggestions still draw from `war_world.random_names`, but they are now shuffled per request, checked against existing character names, and replaced with generated valid names only if the curated pool is exhausted.
- `.boot` does not preserve the live campaign or leaves the server in a bad shutdown state:
  - update to the current `WorldServer` build.
  - `.boot` now saves player state and active RvR progression, blocks new connections, disconnects players cleanly, updates realm population to zero, then exits.
- Need a clean rebuild:
  - delete generated directories such as `.vs/`, `bin/`, `*/obj/`, and `packages/`, then restore/build again.

## Developer Documentation

See [current build, SQL deployment and playtest status](docs/STATUS.md). Base changes on `main` and push a topic branch for review. ProjectWAR accepts updates to protected `main` through pull requests. See [validation and publication](AGENTS.md#validation-and-publication). The former master is archived at archive/master-2026-12-08.
Apply incremental scripts 00–38 in order before starting the updated server. Migration 38 gives new Order characters the Empire start in Nordland and new Destruction characters the Chaos start in Norsca, including their facing and initial rally point. WorldServer loads these templates at startup. See [Mythic's New User Journey notes](docs/patch-notes/1.3.2.md#new-user-journey).

Migration 14 restores
Arena Challenges inside Trail of Carnage. Migration 15 corrects Normal Gunbad quest objectives
and the Path of Fury finale. Migration 16 restores the Brass Legion's upper altar objective.
Migration 17 restores Gunbad tracker rows, boss timers and Mad Mixas kill credit.
Migration 18 restores captured dungeon chest placements, quest reset times and Redeye Nightmare objectives.
Migration 19 restores the Lesser bag crafting choices for Squig Crazy and Squig Nursery from INSTANCE_GUNBAD_PART1 frames 306736 and 322168.
Migration 20 restores the equipment in those two bags for career line 15, identified in the same capture at frame 659.
Migration 21 restores the two recorded cash amounts. Migration 22 orders the Shadowweb stages and boss tracker using `sniff_h22m41` frames 76883, 24428, 26373 and 26633.
Migration 23 restores the Mad Mixas stage announcements. Migration 24 restores the two Brazier Fires at the Herald encounter from `INSTANCE_GUNBAD_PART1` frames 164910–164911 and 167262–167263.
Migration 25 restores Verboom’s death announcement from `INSTANCE_GUNBAD_PART1` frame 164492. Migration 26 restores the six Gunbad boss immunities specified under “Gunbad Public Quest Adjustments” in Mythic’s 1.3.0 notes.
Migration 27 restores three career-23 reward menus from `sniff_h22m41` frames 34982 and 35039 and `sniff_h17m28` frame 86958.
Migration 28 restores the Squig Boss lair entrance landing from `sniff_h22m41` frames 94848, 94856 and 94923.
Migration 29 restores six more wing landings from `INSTANCE_GUNBAD_PART1` frames 65880, 71467, 168313, 278931 and 286846 and `sniff_h22m41` frames 92071 and 93818.
Migration 30 restores ten Bastion Stair portal landings from `bastion_stairs.txt.gz` and the named Left Wing entrance recording. Both portal IDs that lead to the same Chaos Wastes coordinates remain usable. See the [Bastion Stair checkpoint](docs/DUNGEON_DIFFICULTY.md#bastion-stair-portal-and-boss-replay).
Migration 31 restores the four wing boss starting positions and Slaurith's model scale from `bastion_stairs.txt.gz` frames 17215, 47873, 71889 and 74956.
Migration 32 corrects the ground marker name from frames 1542, 1887 and 2194 of the named Lord Slaurith recording. Migration 33 places the eight Rageborn guards from the Var'Ithrok recording (frames 490–494, 611/613 and 1019–1023). Migration 34 restores all nineteen Blood Flayerkin from Lord Slaurith frames 548–566. Migration 35 restores the 24 Frenzied Bloodsnouts from the named left-wing boss recording, frames 2828–2851. Restart WorldServer after applying the scripts to reload the updated placements, prototypes and quest data.
Migration 36 restores Blood Stomp's four-second stun using client ability 5092 at abilityexport.bin offset 1501992 and component 5134 at abilitycomponentexport.bin offset 2107386. Restart WorldServer to reload the ability tables.

Migration 37 supplies four character tables and the `characters.FirstConnect` column found in the configured Release schema and its `Common/Database/Character` mappings.

Migration 12 adds character-owned item cooldown persistence; see the
[persistence handoff](docs/handoffs/2026-09-24-item-cooldown-persistence.md) for verification and limits.
The subsequent [millisecond cooldown migration](docs/handoffs/2026-09-24-cooldown-milliseconds.md)
records runtime units, source evidence and item compatibility limits.
The historical Chaos Wastes entrance repair still needs client retesting; successful
builds and database checks do not establish complete gameplay correctness.

For contributors and AI agents, please refer to the following architectural documents:

- **[Latest stabilization handoff](docs/handoffs/2026-09-05-stabilization.md)**: Corrects the earlier dungeon-influence diagnosis, records client evidence, and lists what remains unverified.
- **[Validation tools](tools/validation/README.md)**: Repeatable runtime regression checks and a read-only audit of the configured Release world database and zone assets.
- **[Normal dungeon checkpoint](docs/DUNGEON_DIFFICULTY.md#normal-gunbad-portal-replay)** covers the headless Gunbad portal routes, supporting captures and open spawn and reward data gaps.
- **[Cross-Repo Map](docs/CROSS_REPO.md)**: Where the 1.4.8 evidence lives — the toolkit repo, the client installs, the packet corpus, and which repo answers which question. Start here for protocol/asset/game-data work.
- **[System Guilds](docs/SYSTEM_GUILDS.md)**: Details the automated guild experience for new players.
- **[Bot System](BOT_SYSTEM.md)**: Details the architecture, logic, and GM commands for the integrated player-like Bot System.
- **[Internal Bug Tracker](docs/INTERNAL_BUG_TRACKER.md)**: Live ledger of known issues and regressions.
- **[Ward System](docs/WARD_SYSTEM.md)**: Confirmed 1.4.8 ward progression and damage-scaling target, historical changes, and remaining evidence gaps.
- **[AI Agent Rules](AGENTS.md)**: Single source of truth for repository-specific AI instructions.

## Recent Optimizations & Fixes (2026-03-30)

- **Performance**: `RegionMgr` update loop optimized using a dense `HashSet` for active objects, eliminating the 65k sparse array scan per tick.
- **Concurrency**: `lock(this)` deadlocks resolved in all networking clients and `CellMgr` using private sync objects.
- **NPC Waypoints**: Critical `Thread.Sleep(5000)` removed from waypoint creation; implemented thread-safe static ID generation.
- **Database**: Synchronous `ForceSave()` calls audited and reduced to prevent game-thread stalls.

## Development Resources

ProjectWAR is a restoration project, so nearly every change needs an authority outside this
repository. **[docs/CROSS_REPO.md](docs/CROSS_REPO.md) is the canonical map of where that evidence
lives** — read it before doing protocol, asset, or game-data work.

The short version:

- **WAR-RE-Toolkit** — `D:\Repos\Shmerrick\WAR-RE-Toolkit` (private GitHub repo
  `Shmerrick/WAR-RE-Toolkit`). Decoded findings in `RE_FINDINGS/{combat,network,world,evidence}`,
  1,027 official packet captures in `libs/protocolservices/Packet Logs`, ~26 extraction and
  analysis apps under `apps/` (`warclient`, `assethashhunter`, `warmyptool`, `warprotoextract`,
  `geom2fbx`, `zone2unreal`, ...), all fronted by the `WarToolkitHub` desktop app. It builds with
  .NET 10, **not** this repo's net48 MSBuild command.
- **Live 1.4.8 client** — `C:\Users\Admin\Videos\Warhammer Online - Age of Reckoning`. `WAR.exe`
  and the `.myp` archives; the ground truth for client behavior.
- **Extracted client tree** — `C:\Users\Admin\Downloads\myps`. The root `ClientDataMatrix` and
  native LOS generation read from.

Search `RE_FINDINGS/` before decoding anything yourself, and cite the evidence path when
explaining a change.

### Database Modification Rules

**CRITICAL RULE FOR ALL CONTRIBUTORS AND AI AGENTS:**

1. **NEVER modify** the base `.sql` files located in the `Database/` folder (`war_accounts.sql`, `war_characters.sql`, `war_world.sql`). These are meant for the initial setup by end-users.
2. If a source code change requires a database schema or data modification, you **MUST create a new update script**, named `NN_short_description.sql` with the next free number in the series. The previous series was folded into the base dumps and the numbering restarted at `00_`; take the number after the highest script currently in `Database/`. Each script must select its own database with a `USE` statement and be safe to re-run.
3. These update scripts should be provided alongside the code changes, and end-users must be prompted to apply them to their database prior to loading the emulator for the server to run correctly.
4. Apply the script to your own local Release database and verify the resulting schema and data before handing the work off. A clean compile is not verification of database-backed behavior (`AGENTS.md` rule 6).
5. Note that the ORM auto-provisions unknown tables (`ObjectDatabase.CheckOrCreateTable` issues `CREATE TABLE IF NOT EXISTS` on registration), so a brand-new `DataObject` entity works without a script. Write one when **existing rows** need changing.

## RvR Terminology

### Global Concepts
- **Battlefield Objective (BO)**: A location on the RvR section of a map (zone) that players must control. Typically represented by a flag.
- **Keep**: A large-scale BO with deeper capture and hold mechanics (guards, doors, lords).
- **Faction**: The two opposing sides: **Order** (Dwarf, Empire, High Elf) and **Destruction/Chaos** (Greenskin, Chaos, Dark Elf).
- **Race**: Specific ethnic groups within factions (e.g., Dwarf vs Greenskin).
- **Pairing**: A specific conflict between an Order race and its corresponding Destruction rival (e.g., Dwarf vs Greenskin).
- **Tier**: Level-bracketed gameplay areas (1-4) consisting of one or more zones.
- **Zone**: An individual map with a unique ID.
- **Battlefront**: The active RvR area of a pairing and its associated tier. A battlefront can span one or multiple zones.

### Flag States
- **Unclaimed**: The default state; no faction holds the flag.
- **Contested**: A faction has interacted with the flag, triggering a countdown timer. The opposing faction can attempt to reclaim it during this period.
- **Captured**: The countdown timer has reached zero. The claiming faction now owns the flag. It enters a **lockout state** where the opposing faction cannot interact with it. This triggers a lockout countdown timer.
- **Secured**: The lockout timer has reached zero. The faction still controls the flag, but it is now open for conflict and can be assaulted by the opposing faction.

### Domination
- **Domination Status**: Occurs when a single faction controls **all** Battlefield Objectives within a battlefront, and all those objectives are in the **Secured** state.
- **Domination Victory**: Domination supersedes the Victory Point (VP) requirement for controlling and locking a battlefront.
- **Rewards & Progression**: Achieving domination awards RvR lock rewards to the winning faction. The battlefront locks for 30 minutes before shifting to a new battlefront within the same tier.
