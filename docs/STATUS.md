# ProjectWAR Status

ProjectWAR is a C# private server emulator for Warhammer Online: Age of Reckoning. It targets .NET 4.8, x64. The solution is `ProjectWAR.sln`.

## Current state (2026-12-15)

| Area | Verified | Remaining work |
| --- | --- | --- |
| Branch promotion | [PR #183](https://github.com/Shmerrick/ProjectWAR/pull/183) merged at `49b9aca3`. The former master is archived at archive/master-2026-12-08 at 28e5fb24. | Publish through [topic branches and pull requests](../AGENTS.md#validation-and-publication). The historical commit inventory remains in the [branch audit](MASTER_TO_RESTART_AUDIT.md). |
| Release build and database installation | Release/x64 built with zero warnings. All 21 Full checks passed against their configured inputs. The isolated restore check imports the three tracked base inputs, applies migrations 00–38 twice and compares checksums. | The cutover backup was restored on an isolated 8.4.13 server. Keep subsequent private backups current. |
| SQL deployment | The local MySQL80 service now runs MySQL 8.4.13 on port 3306 with Connector/NET 26.10. All 209 application-table checksums matched before and after cutover. All 21 Release checks passed after the switch. The standalone Bot Template Viewer connected using its dedicated account. | Preserve the rollback copy and reconcile subsequent writes before any rollback. Confirm external consumers before changing the network binding. [Cutover and recovery record](handoffs/2026-12-10-mysql-cutover.md) |
| Bastion Stair and Mount Gunbad | Headless tests exercise implemented stages of all 19 Normal public quests for both realms, including objective credit and chest handling. | Complete rendered Normal runs and full boss fights. Windows Direct3D reached the world on December 13. The earlier DXVK crash remains open. Hard and Nightmare entrances remain planned. [Dungeon evidence and limits](DUNGEON_DIFFICULTY.md) |
| Other gameplay and tools | Full includes ability and item loading, persistence, public quests, runtime regressions, client data, Skaven forms, Thanquol and Tome checks. | Client retests include combat, economy and travel. Missing zone-area bitmaps (BUG-041), the unearnable Horse and Scorpion glyphs (BUG-134) and lobby framing (BUG-219) remain open. [Issue evidence](INTERNAL_BUG_TRACKER.md) |

[Migration 38](../Database/38_realm_character_starts.sql) uses the Empire and Chaos templates for all 24 careers. The December 14 Release diagnostic verified 12 careers per realm. Rendered Dwarf and Black Orc runs reached Nordland and Norsca. Intro camera obstructions remain open under [BUG-262](INTERNAL_BUG_TRACKER.md#new-character-starting-locations).

The [Gunbad party regression](../tools/playtest/PARTY.md#read-or-reproduce-a-result) passed synthetic OCR replays for party entry, a missed portal and three combat roles. On December 15, [Test-PartyPlaytest.ps1](../tools/playtest/Test-PartyPlaytest.ps1) reproduced a false heal target when the tank appeared only in the party list. The combat preset now uses separate screen regions and rejects rosters with zero or multiple tanks. The missing-target replay stopped before the ability key. Live HUD placement, party entry, damage, healing and loot still need in-game verification.

Before cutover on December 10, the Release connection returned **8.0.45** from `SELECT VERSION()`. The package manifest and the loaded Release DLL on disk identify Connector/NET **26.10**. Two independent fresh restores using the 8.4.13 server each applied the 38 migrations twice. Both reported 11 account tables, 36 character tables and 162 world tables. These runs used tracked installation data. The December 7 rehearsal used a private deployment backup.

The December 14 tracker has **260 rows**. Of these, 55 are open, 34 in progress, 90 awaiting retest, 74 resolved and 7 closed. Run the tracker summary for current counts. The [playtest checklist](PLAYTEST_CHECKLIST.md) covers the earlier October cohort.

Priorities are ordered in the [roadmap](ROADMAP.md) (proposed December 16).

On December 16, WorldServer's `System.Text.Json` and its companion packages (`System.Text.Encodings.Web`, `Microsoft.Bcl.AsyncInterfaces`, `System.IO.Pipelines`, `Microsoft.Extensions.DependencyModel`) moved from 10.0.3 to 10.0.16. Their assembly versions change with each patch (10.0.0.3 to 10.0.0.16), so the pinned `Version=` in each project reference must change with the package. Otherwise MSBuild silently keeps the old DLL. This closes the two high-severity denial-of-service alerts CVE-2026-136570 and CVE-2026-128145.

Run `./tools/validation/Invoke-AllValidation.ps1 -Build` and `./tools/validation/Get-BugTrackerSummary.ps1` from the repository root to reproduce the automated checks. Toolkit build and test results are maintained in the [sister repository checkpoint](https://github.com/Shmerrick/WAR-RE-Toolkit/blob/main/CHECKPOINT.md).

## Historical state (2026-10-29)

The [project analysis handoff](handoffs/2026-10-29-project-analysis.md) reviews the whole
repository and fixes four defects it found: WorldServer discarded client frames split across TCP
reads (BUG-215), the .NET Remoting hub and callback ports listened on every interface (BUG-216),
the bot editor API allowed any web origin (BUG-217), and per-packet logging allocated regardless of
level (BUG-218). LobbyServer's equivalent framing defect is recorded, not changed (BUG-219).
`tools/validation/Invoke-AllValidation.ps1 -Build` now runs the build and all checks in one
command; all pass. The four services boot and stop cleanly with the fixes. **55 tracker rows are
fixed but untested in the client** (`Get-BugTrackerSummary.ps1 -Status Retest`), which is now the
largest risk in the project. [`PLAYTEST_CHECKLIST.md`](PLAYTEST_CHECKLIST.md) turns them into five
play sessions for one person. On 2026-10-30, 15 more rows were moved to verified by automated
check, because the existing checks already cover them and playing cannot reproduce them.

## Previous state (2026-10-12)

The [economy review handoff](handoffs/2026-10-12-economy-review.md) follows up the sweep below:
14 more defects (BUG-201–214), including forged item-move duplication, talisman strings too long to
save (migration 13, applied and verified) and boot-time loss of expired mail attachments. Untested
in the client.

The [economy and duplication handoff](handoffs/2026-10-05-economy-and-duplication.md) records a
code-review sweep of every item and gold path between players: 24 bugs (BUG-177–200) fixed across
trade, mail, vendors, guild vault, loot, auction, repair, crafting, cultivation and the talisman
window. It also closes the crash window that let a hard crash keep both sides of a partial-stack or
gold transfer (verified against the Release database by `Test-CrashWindowPersistence.ps1`), adds
`logs/ITEMS_{date}.log` for player-to-player transfers, and gives GM characters rank 9 in the
system guilds. Release/x64 builds with zero warnings and `Test-RuntimeRegressions.ps1` passes. No
database migration; no in-client run was performed.

## Previous state (2026-09-24)

Start with the [repository audit](handoffs/2026-09-24-repository-audit.md) for fresh
measurements, repairs and verification. Release/x64 builds; all 14 existing
validation scripts passed, two after dependency-loader repairs, and the new Matrix
check passes. Migrations 00–10 were reapplied twice without changing the six affected
table checksums. No in-client run was performed.

World data still has 221 configured zones without area maps and 38 PQ definitions
without PQ maps, but zero area references to missing nonzero influence tracks.
The subsequent [cooldown migration](handoffs/2026-09-24-cooldown-milliseconds.md)
closes all 49 fractional cooldown gaps: 5,864 comparable cooldowns now agree.
Migration 11 is applied and idempotency checked; runtime and loader regressions pass.
The ability crosswalk still identifies 127 missing channels, 574 fractional-foot
ranges and unresolved damage/duration mappings. Migration 12 now persists item
cooldowns on the character independently of inventory rows; the
[database-backed persistence checks](handoffs/2026-09-24-item-cooldown-persistence.md)
pass. In-client relog acceptance remains pending. The preceding
[inventory repair](handoffs/2026-09-24-item-cooldown-reliability.md) fixes duplicate
updates and packet count overflow, with runtime regressions passing.
Skaven and Thanquol have partial runtime/data scaffolding; passing their data checks
does not establish playable features. Historical claims below are not current counts.

## Historical state (2026-09-05, after cd438227)

Current handoff: [Gunbad, Land of the Dead and public quests](handoffs/2026-09-05-gunbad-and-lotd.md).
It supersedes the three earlier 2026-09-05 handoffs for anything it covers.

Solution builds clean at Release x64 with **zero warnings**. `tools/validation/`
`Test-RuntimeRegressions.ps1`, `Test-PublicQuestData.ps1`, `Get-DungeonReadiness.ps1` and
`Get-WorldDataHealth.ps1` all pass against the configured Release database. Migrations 34-50
are applied locally, each twice to prove idempotency.

What this session changed, in one list:

- **Mount Gunbad** — RoR level edits reverted to the packet-capture levels (migration 36),
  PQ objective/entry columns un-transposed, boss maps enterable, wing-boss death crash fixed.
- **Land of the Dead** — travel restored (`PAIRING_LAND_OF_THE_DEAD` 4 -> 100; the client
  discards any pairing that is neither 1-3 nor >= 100), tracker UI shown to every player,
  access model corrected to holder-keeps-until-beaten, warcamp taxis unswapped, 30 kill
  objectives mapped to their creatures (migration 45).
- **Public quests** — ordinary creature kills now credit an attached public quest, which is
  what made Tomb of the Vulture Lord and most Land of the Dead quests advance at all; a
  per-objective `RespawnSeconds` override; 35 object prototypes recovered from captures.
- **Dungeons** — Tomb of the Vulture Lord entry crash and per-realm arrival, Bastion Stair
  Chaos Wastes entrance (BUG-062), the character-select drop (BUG-094), `_maxplayers` shared
  state (BUG-080), and `characters_value` being written to the world database.

**None of it has been verified in-client since the last round of fixes.** That, not the
remaining data gaps, is the largest blocker to `RESTART` replacing `master`. Items explicitly
waiting on a client test are marked "client retest pending" in the bug tracker.

### Preceding stabilization (2026-09-05)

Historical, kept for its evidence. Handoff: [commit summary and latest retest](handoffs/2026-09-05-commit-handoff.md).
User reports PQs seem fixed, but the Destruction entrance from Chaos Wastes to Bastion
Stair now lands incorrectly (BUG-062) — since fixed, see the current handoff. The blue-orb
explanation has been retracted (BUG-063); its identity is unverified. This is a partial
stabilization delivery, not a declaration that the dungeon backlog is fixed.

Latest follow-up: [dungeon retest handoff](handoffs/2026-09-05-dungeon-retest.md).
Migration 35 is applied locally. Dungeon login recovery, saved boss suppression, PQ counter/
completion updates, single chest serialization and Gunbad's enclosing influence area have
new regression coverage. User confirmed Bastion Destruction influence, the left-wing portal,
ward PQ counters and Holmsteinn supply visibility before this pass. Remaining failures are
listed in the handoff; these new changes still require an in-client retest.

Follow-up to the in-client test reports: [PQ/Gunbad handoff](handoffs/2026-09-05-pq-gunbad.md).
Migration 34 is applied locally; supply construction, deferred PQ startup and tracker/jump
packet checks pass. The affected PQs and Gunbad still need an in-client retest. Remaining
data/ability warnings are recorded rather than suppressed.

See [the current handoff](handoffs/2026-09-05-stabilization.md) for evidence and verification.
Migrations 32/33 restore client-verified influence tracks; the earlier dungeon repair used
chapter row keys instead of `InfluenceEntry`. Source: extracted client
`interface/interfacecore/maps/zone160/influenceids.csv:2-3`, `zone060/influenceids.csv:2-3`,
and the seven exact CSV bindings cited by migration 33. Influence arithmetic and packets now
preserve 32-bit totals/costs (live client `WAR.exe` `0x4C5359`, `0x4DDF60`).

Height sampling now caches immutable data and preserves unavailable results; region membership
publishes safe snapshots; dependency staging reads resolved source files. Reproducible checks
and a read-only Release database audit are in `tools/validation/`. The current audit finds
42 area rows with missing influence tracks, not the older 231 count based on the wrong key.
In-client dungeon testing and the documented restoration data gaps remain outstanding.

## Built Projects

All of the following produce binaries under `bin/Debug/` and `bin/Release/`:

| Project | Output |
|---------|--------|
| WorldServer | `WorldServer.exe` — main game server |
| AccountCacher | `AccountCacher.exe` — auth/account service |
| LauncherServer | `LauncherServer.exe` — patch/launcher auth |
| LobbyServer | `LobbyServer.exe` — lobby service |
| Launcher | `Launcher/Launcher.exe` — game launcher client |
| ServerLauncher | `ServerLauncher.exe` — WinForms server control panel |
| LosBuilder | `LosBuilder.exe` — LOS generation and inspection tool |
| ClientDataMatrix | `ClientDataMatrix.exe` — WAR client data analysis tool (GUI + CLI) |
| LosClientTester | `LosClientTester.exe` — unattended in-client LOS test on its own ports and database ([README](../LosClientTester/README.md)) |

The C++ runtime extension `WarZone64.dll` ships prebuilt in `WorldServer/`.

Build command:
```powershell
& 'C:\Program Files\Microsoft Visual Studio\18\Enterprise\MSBuild\Current\Bin\amd64\MSBuild.exe' ProjectWAR.sln /p:Platform=x64 /p:Configuration=Release /t:Build /m /nologo /verbosity:minimal
```

## LOS Generation Status

Scope clarification (September 8, 2026): the comparison results below are the recorded
zone 280 results, not a new full-install validation. Figleaf is partially decoded; see
[the toolkit evidence and limits](../../WAR-RE-Toolkit/RE_FINDINGS/world/figleaf_status.md)
and [the LOS dependency note](los/occ-re-notes.md). Historical extraction-availability
claims below have not been re-audited after the latest extraction.

On December 16 the September native-LOS work (about 1,050 lines, found uncommitted in a toolkit worktree) was merged to `main` with a rebuilt `WorldServer/WarZone64.dll`, completing [roadmap milestone M3](ROADMAP.md#m3-land-the-native-line-of-sight-work). The rebuild fixes terrain LOS in the 99 deployed zones without a holemap, which read an empty buffer, and stops a per-sample console `printf` on every LOS query. Geometry results are unchanged across 21,000 compared rays. The server still loads the prebuilt LOS files; generated data is not deployed. See the [LOS guide](los/README.md#runtime-dll-december-16-2026).

Later on December 16 the generator was corrected. It had reflected every fixture through its own
origin (Y handedness, BUG-004) and chose collision by NIF invisibility flags, with no door
surfaces. It now follows the client's `collidee`, `nopick` and `doorNNN` nodes. All 223 Figleaf
zones generate (BUG-006), the output matches the prebuilt files fixture by fixture apart from
three documented differences, and creature positions captured from the live server in Bastion Stair (1,601) and
Mount Gunbad (7,834) are supported as well by the generated floors as by the prebuilt ones. See
[the comparison](los/README.md#comparison-with-the-prebuilt-files).

The generated set is published as the `los-data-v1` release and installs from
`deps/los-generated/`; without it the build still uses the prebuilt files. Scored against 2,557 of
the client's own line-of-sight reports from the captures, the generated set agrees on 97.8% and
the prebuilt set on 96.9%; of the 31 reports where they differ, the client sides with the
generated set on 28. `Test-LosRelease.ps1` checks the installed data. Not yet checked in the
client; see the [playtest checklist](PLAYTEST_CHECKLIST.md#december-additions) and
[deployment](los/README.md#deployment).

Native LOS generation is implemented in `LosBuilder`. All four structural parity gaps vs. the shipped `bin/Release/los/*.bin` files are resolved for zone 280:

- Region offsets: match (figleaf.db cell size is 8192 units, shift is `<< 13`)
- Terrain height orientation: match (no X-axis flip)
- Holemap behavior: match (`0x0` when `holemap.pcx` absent)
- Collision geometry: match (invisible NiTriShape nodes inside fixture NIFs only; no separate `_collision.nif` files exist)

Zone 280 triangle hash matches shipped exactly (`0xBAAEA5D12555DEB1`).

Remaining gaps, as recorded then (all three were later closed; see the paragraph above):
- Vertex position precision: ~16-unit max Y error. This was a Y reflection of each fixture, not precision (BUG-004).
- Water generation: zone 280 has no `water.xml` in current extracted data; file-size difference vs. shipped is exactly one water chunk (136 bytes).
- Multi-zone coverage: only zone 280 has all required source files in the current extraction.

See `docs/los/occ-re-notes.md` for OCC format documentation and full per-chunk comparison details.

## ClientDataMatrix Tool

`ClientDataMatrix` is a read-only analysis tool that ingests extracted WAR client files and builds a provenance-tracked graph of ability, effect, and identity data. It produces per-ability reports, conflict ledgers, coverage summaries, and operation schema ledgers.

Source files it reads are all under `C:\Users\Admin\Downloads\myps`:
- `data/gamedata/abilities.csv`, `effects.csv`, `pregame_chars.xml`
- `data/strings/english/abilitynames.txt`, `abilitydesc.txt`, `abilityeffect.txt`, `careernames_m.txt`, `careerlines_m.txt`, `racenames_m.txt`
- `data/bin/abilityexport.bin`, `abilitycomponentexport.bin`, `abilityrequirementexport.bin`

Reports are generated at runtime to a local output directory. Selected snapshots
are committed under `docs/data-matrix`; consult their generation dates and regenerate
to a scratch directory when comparing current state.

Tool usage: `docs/client-data-matrix-usage.md`.

### Component Field Decode Status (as of commit b673271f, 2026-03-28)

All 18,526 component records across all operation types have been fully decoded. **Unknown = 0, Structural = 0.**

Every field in `abilitycomponentexport.bin` is at Confirmed or Inferred confidence:
- **ExtData Val1–Val4**: universal cross-op decode (ApplicationTarget, ComponentOperation type, ApplicationProfile, LayoutTag)
- **Values[0–7]**: per-operation semantics for all 40+ operation types including unnamed ops (29, 30, 32, 40, 41, 43, 47, 51)
- **Multipliers[0–7]**: scaling percentages per operation
- **FlagsRaw**: CrowdControlTypes bitmasks, bit-field flags, sequential enums per operation
- **Value08**: universal binary flag; **Value15**: universal CC gate (CrowdControlTypes bits, mask 0x8FF)

Confirmed resolves this session:
- `DAMAGE Value[1]` → **`MaxCounter`** (counter cap/tick limit) — from decompiled server `DAMAGE.cs`
- `DAMAGE FlagsRaw` → **`DamageFlag`** enum (NONE=0, UNMITIGATABLE=1) — same source

All 558 requirement rows decoded (Val1=AbilitySourceType, Val2=AbilityOperation, Val3=AbilityCondition, Val4=AbilityLogicOperator — from decompiled client `AbilityExport.cs`).

### Coverage Status (as of commit 6fb7cfa3)

| Status | Count | Notes |
|--------|------:|-------|
| MappedWithRequirements | 390 | Fully mapped with requirement links |
| Mapped | 1,984 | Fully mapped |
| Partial | 11,635 | Have BIN or CSV but missing some pieces |
| StringsOnly | 1,029 | Named in strings but no BIN/CSV/effect/component |
| BlankSlot | 13,963 | Empty sequential string-table slots — excluded from gap count as irrecoverable |
| **Coverage gap total** | **12,664** | Partial + StringsOnly only |

`BlankSlot` was introduced this session to filter the 13,963 empty placeholder IDs from the 29,001-entry string files that were inflating the gap count.

### Identity Domains (as of commit 2a4c1bd7)

- `Race.EntryId`: Confirmed — canonical race string IDs
- `CareerLine.EntryId`: Confirmed — canonical career IDs 0–24, used by `abilityexport.bin` CareerLine field
- `CareerName.EntryId`: Confirmed — **NOT CareerId**; 5 display-context groups × 24 careers (IDs 12–131). Duplicates are expected and structurally explained.

### Remaining Open Work

- **Coverage gaps (12,664)**: inherent data gaps — Partial abilities have broken effect chains or missing CSV rows; StringsOnly have names but no client BIN evidence
- **SERVER_COMMAND field mapping**: field that holds the command code needs reconciliation — BIN analysis says FlagsRaw (8 distinct), Londos DB (`War_AbilityComponentBin.sql`) shows Values[0] (72+ distinct), Flags=0 always; likely a Londos remapping; 72+ command codes with per-code argument patterns now documented
- **Unknown op names**: ops 29, 30, 32, 40, 41, 47, 51 remain unnamed — all server-side only (absent from client `ComponentOP` enum). Op=43 **resolved as MOVEMENT_AUTOATTACK** (commit b673271f; added to `DefinitionCatalog.ComponentOperations`). Full row counts and patterns documented in `docs/data-matrix/overview/path-forward.md`. No further naming possible without decompiled WarServer.dll.

See `docs/data-matrix/overview/path-forward.md` for full roadmap and source-search notes.

## External Data Locations

Verified 2026-09-04. `docs/CROSS_REPO.md` is the canonical map; this table is the subset that
matters for the analysis tooling above.

| Path | Contents |
|------|----------|
| `C:\Users\Admin\Downloads\myps` | Extracted WAR client files (gamedata CSV, strings TXT, BIN exports, zones, assetdb). The root `ClientDataMatrix` and native LOS generation read from |
| `C:\Users\Admin\Videos\Warhammer Online - Age of Reckoning` | Live 1.4.8 client install: `WAR.exe`, the `.myp` archives, `assetdb`, `Interface` |
| `D:\Repos\Shmerrick\WAR-RE-Toolkit` | RE toolkit: decoded findings (`RE_FINDINGS/`), 1,027 official packet captures (`libs/protocolservices/Packet Logs`), extraction and analysis apps |

Paths in earlier revisions of this table are gone and should not be reintroduced:
`C:\Users\Admin\Music\Warhammer` (MYP archives, PacketLogger, reference docs),
`C:\Users\Admin\source\repos\Shmerrick\WAR-RE-Toolkit` (the toolkit moved to `D:\Repos\`), and the
`C:\temp\*` extraction and LOS working areas (`world_extract`, `los`, `los_baseline`, `los_fix1`,
`col_extract`, `art*_extract`, `zone_fill`), which were transient scratch space rather than
durable inputs. Regenerate scratch areas from the extracted root when a task needs them.

## Bot System

A fully integrated, player-like Bot System populates the world with autonomous entities. They participate in RvR and Scenarios with zero network overhead and use player-style character, stat, and item systems. Bot gear is currently template-driven with per-bot override support. Bot movement and pathing are under active rework; the current build uses direct movement fallback rather than the earlier waypoint-guided route path. See `BOT_SYSTEM.md` for full architecture details and GM commands.

### Bot Editor API and Toolkit Integration (2026-04-05)

`WorldServer` now exposes a template-aware local HTTP JSON bot editor surface for external UI tooling. The API serves bot summaries, full bot sheets, slot-valid item search, direct base-template patching, explicit career-template routes, and persisted per-bot override updates. Per-bot edits remain stored in `war_characters.bot_gear_overrides` and can be reapplied live to loaded bots.

`WAR-RE-Toolkit` now has two active consumers for this surface: the embedded `Bot Editor` in `WarToolkitHub` for direct per-bot override work, and the standalone `Bot Template Armory` viewer for the paperdoll workflow, filter cascade, and base-template versus bot-result editing split. This is no longer just a planned integration milestone; it is the live working gear-edit path for the current toolkit. Remaining gap: tactic-slot and mastery-template editing are still not exposed by the API. See `docs/bot-editor-api.md` for the current route contract and toolkit integration details.

## System Guilds

A new automated guild system provides "Forces of Order" and "Forces of Destruction" as starter guilds for all new players. These guilds are automatically maintained at level 40. Players who leave are tracked to prevent re-entry via regular invites. See `docs/SYSTEM_GUILDS.md` for full details.

## Recently Resolved Issues

### Deadlock and Performance Pass (2026-03-30)

- **Region Update Loop**: `RegionMgr.UpdateActors` optimized to use a dense `HashSet<Object>` for active objects. This eliminates the 65,000-slot sparse array scan performed every 50ms, significantly reducing CPU overhead in empty or low-population zones.
- **Networking Deadlocks**: Replaced `lock(this)` with private `_syncLock` objects in `GameClient`, `LobbyClient`, `LauncherClient`, and `CellMgr`. This removes a widespread architectural risk where external callers could inadvertently cause deadlocks by locking on the public client objects.
- **NPC Waypoint System**: Fixed a critical 5-second stall in the waypoint system by removing a `Thread.Sleep(5000)` call from `AIInterface.AddWaypoint`. Waypoint ID generation migrated from synchronous DB `MAX(GUID)` queries to a thread-safe static counter in `WaypointService`.
- **Database Optimization**: Audited and removed redundant `ForceSave()` calls in hot paths (e.g., waypoint creation) to prevent synchronous game-thread stalls.
- **Internal Bug Tracker**: Established `docs/INTERNAL_BUG_TRACKER.md` as the central ledger for tracking known issues, including the Invader ward unlock bug and RvR zone transition crashes.

### Bot Cross-Zone Movement Snap-Back Fixed (2026-03-29)

`MovementInterface.UpdateMove()` was computing zone-pin coordinates with
`_unit.Zone.CalculPin()`. When a bot's interpolated position crossed into a new
zone, the source zone's pin offset was applied to destination-zone coordinates,
producing nonsensical values and snapping bots back to spawn after ~5 seconds
of movement. Fixed by using `destZone.CalculPin()` — the zone that owns the
current interpolated world position.

### Bot Item Equipping Restrictions Added (2026-03-29)

`BotLoadoutManager` lacked two item filters:

- **Realm** — Order bots (careers 1–12) were equipping Destruction-only items
  and vice versa. All item queries now include `Realm == 0 || Realm == realmByte`.
- **MinRenown cap** — RR40 bots were equipping Sovereign/Warpforged gear.
  New `GetMaxRenownForTier()` returns 40/70/80/90/100 for T4 sub-tiers (0 = no
  cap for T1–T3). All item queries filter `MinRenown <= maxRenown`.
- Sorting also corrected: `ThenByDescending(MinRenown)` was actively preferring
  the highest-renown item; replaced with `ThenByDescending(Rarity)`.

### Waypoint-Guided Bot Navigation Added (2026-03-29)

New `BotPathfinder` samples `WaypointService.TableWaypoints` (NPC patrol data
already in memory) to build intermediate waypoint lists between warcamp and
battlefield objectives. `BotBrain.MarchAlongPath()` replaces all direct
`Move(objectivePosition)` calls so bots follow existing NPC road waypoints
instead of walking straight through terrain. Falls back to direct movement
when the zone has no suitable patrol data.



### LOTD Flight Node and Taxi Coordinates Fixed

Zone 191 (Land of the Dead) had two data defects that prevented the flight-master from working:

1. **Unclickable flight node**: `zone_infos.Pairing` was shipped as `100`; the flight packet sends this value directly to the client, which expected `4` (PAIRING_LAND_OF_THE_DEAD). `ZoneService.NormalizeZoneInfoMetadata()` now corrects this at load time. The fix is baked into the current `war_world` dump (included in `Database/war_world.7z`).

2. **Wrong taxi destinations**: The `zone_taxis` rows for zone 191 stored local zone pins instead of world coordinates. `ZoneService.NormalizeTaxiWorldPosition()` now detects and converts pin-format rows at load time. The corrected Order/Destruction world coordinates are baked into the current `war_world` dump.

### Parallel Build Copy Stabilized

`Directory.Build.targets` now uses `DestinationFiles` (explicit per-file output paths) instead of `DestinationFolder`, adds an `Exists(...)` condition guard, and retries three times with a 100 ms delay. This prevents transient "file not found" failures during parallel MSBuild solution builds where shared output files may be momentarily locked or missing.

### T1 RvR Functionality Restored

`LowerTierCampaignManager.OpenActiveBattlefront()` now correctly calls `flag.OpenBattleFront()`. The FSM correctly starts, and flag captures now register as expected.

### Career Vendor Ability Purchase Fixed

The trainer packet handler has been updated to correctly map the 1-based index from the client to the list of unpurchased career abilities sorted by rank and name. Players now purchase the correct ability from vendors.

### System Guild Leader Validation Fixed (2026-03-29)

`CharMgr.LoadGuilds` logged `ERROR Missing Guild Leader Guild Leader 0` on every startup because the early-exit guard (`isSystemGuild && LeaderId == 0 && Members.Count == 0`) only bypassed leader validation when the guild had no members. Once players or bots joined the Forces of Order / Forces of Destruction guilds the guard no longer fired, triggering a spurious error. The condition now skips leader validation for any system guild with `LeaderId == 0` regardless of member count.

### BaseClient Shutdown NullReferenceException Fixed (2026-03-29)

`BaseClient.OnReceiveHandler` threw `System.NullReferenceException` on every clean shutdown. When `CloseConnections()` sets `_socket = null`, a pending async receive callback can fire before the socket reference is cleared, causing `baseClient.Socket.EndReceive(ar)` to dereference null. A null guard (`if (baseClient == null || baseClient.Socket == null) return;`) before the `EndReceive` call eliminates the race.

### rvr_player_contribution AUTO_INCREMENT Missing (2026-03-29)

The `rvr_player_contribution` table was created with `Id int NOT NULL PRIMARY KEY` but without `AUTO_INCREMENT`. The C# model has `[PrimaryKey(AutoIncrement = true)]`, so the ORM always inserts with `Id = 0`. The first insert per session succeeded (creating the Id=0 row), but every subsequent `SavePlayerContribution` call hit `MySqlException: Duplicate entry '0' for key PRIMARY`. Fixed with `ALTER TABLE rvr_player_contribution MODIFY Id int NOT NULL AUTO_INCREMENT`. If the database is re-imported from a dump, rerun this ALTER.

### Bot AI Performance Optimizations (2026-03-29)

`BotBrain` contained several hot-path inefficiencies identified by static analysis:

- **`UpdateScenarioObjective`**: was scanning `scenario.Region.Objects` (all region objects, potentially large) every 2 seconds for every group-anchor bot. Now maintains a `_cachedScenarioObjectives` list populated once per scenario instance, with incremental disposal pruning on subsequent ticks. Full region scan replaced by a tight foreach loop using squared distance (no `Math.Sqrt`).
- **`SelectCombatTarget`**: was making three separate LINQ `OrderBy(p => player.GetDistanceTo(p))` passes over `RangedEnemies`, each invoking `Math.Sqrt` per element. Replaced with a single pass tracking best healer, best ranged DPS, and best fallback simultaneously using inline squared-distance comparisons.
- **`UpdateObjectiveGoal`**: replaced `OrderBy(o => player.GetDistanceTo(o))` with a single-pass squared-distance loop.
- **`CheckForDeadGroupMembers`**: was calling `GetDistanceTo` twice per dead member (once in `Where`, once in `OrderBy`). Replaced with a single-pass loop computing distance once.
- **`GetLowestHealthAlly`**: replaced `Where(m => GetDistanceTo(m) <= range)` (sqrt per member) with `IsWithinRadiusFeet` (squared comparison, no sqrt) as the range pre-filter.


