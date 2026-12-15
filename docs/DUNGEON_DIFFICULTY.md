# Dungeon difficulty work — 2026-09-05

User-requested custom content, after normal Mount Gunbad is complete. This is a design and
delivery checklist, not an implemented feature or a claim about official 1.4.8 difficulty modes.
First scope: Gunbad and Bastion Stair, including their boss maps. Eventually every dungeon
should support Normal, Hard and Nightmare.

September 24 readiness audit still finds missing Gunbad PQ prototype 387121
(24 spawn rows), missing exterior exit metadata and no new client acceptance run.
The normal-completion gate remains open; database level ranges are not a verified
baseline. See the [repository audit](handoffs/2026-09-24-repository-audit.md).

## Normal progression checkpoint

The [Gunbad party guide](../tools/playtest/PARTY.md) covers two scenarios. The December 14 synthetic replay verified synchronized Nursery entry, failure propagation and Foul Mouf targeting. Live runs need a shared directory and staged characters on separate desktops.

Before migration 38 on December 13 the rendered playtest signed in through the local launcher, created the Order Ironbreaker Warlhxvzps and entered Ekrund on the isolated rehearsal server. In the local run `%LOCALAPPDATA%/ProjectWAR/RenderedPlaytests/21acaedc1df6489b8b3c50beeb501994`, frames 27 and 28 bracket a 1.8-second forward input. The character's saved position in `war_characters.characters_value` changed from (760750, 885123, 8629) before movement to (760480, 885426, 8629) after WorldServer shutdown, both in zone 6. The client used Windows Direct3D. The run ended on the Ekrund map at its 30-decision limit. Mount Gunbad entrance and encounter acceptance remain outstanding.

On December 9 the disposable client reported an empty adapter and 0 MB. On December 10 the official x86 DXVK 3.2.1 DLL in the disposable copy identified the Radeon RX 9070 XT. The second check passed at 512 MB. During three authenticated launch attempts the client exited before lobby login. Windows Application Error event 1000 recorded the same WAR.exe fault offset (0x00060b61) at 16:16:15, 16:17:25 and 16:18:53. The final attempt used the original data.myp, whose login configuration resolves to 127.0.0.1:8048. All four private server processes started; the synthetic account check succeeded. Rendered Normal acceptance for both dungeons remains outstanding. See [current verification status](STATUS.md) for the headless results and the separate SQL deployment work.

The December 12 recovery check found all three December 10 crash dumps under `%LOCALAPPDATA%/CrashDumps`. The exception stream in each of `WAR.exe.8032.dmp`, `WAR.exe.19228.dmp` and `WAR.exe.9540.dmp` records Windows access violation `0xC0000005`. The disposable client and its graphics log survived under `%TEMP%/ProjectWAR-native-render-f5c35eba999f4d1ea8032cccd6f7741e`. The cause of the pre-lobby crash remains open.

The December 6 recheck verifies the Blood Stomp timer and the slot-1 start and stop packets for both realms. The client identifies that slot in effectvfx.csv under effect 3236. Full autonomous boss fights and rendered encounters remain outstanding. The custom Hard and Nightmare entrances remain planned.

The Release headless suite now advances the implemented stages of all nine Gunbad public quests and all ten Bastion Stair public quests for both Order and Destruction. It loads quest-owned creatures, applies combat damage and checks progression after death. In Bastion, twelve beastmen open Arena Challenges, three waves credit Trail of Carnage, and three Ragekeeper deaths light the chamber before the Bloodbeast fight. Arena Challenges credits its parent. The other eighteen quests each produce one chest per run.

For each of the eighteen completions, the suite checks the participant’s influence balance, the realm-specific track in every outgoing influence update, and the final packet balance against the character’s in-memory balance. The track IDs come from client `maps/zone060/influenceids.csv` and `maps/zone160/influenceids.csv`. The fixtures have no spatial area record and position the attacker next to each target. This covers quest progression under lethal damage. Travel, combat difficulty, missing encounter mechanics and relog persistence require separate tests.

### Equipment coverage

The December 6 Release inventory checks every standalone quest against 24 character-creation careers and five bag colours. For each dungeon that gives 1,080 quest/career/colour combinations. All 1,080 Bastion combinations have at least one matching equipment row. Gunbad has 327 populated combinations and 753 empty ones. The audit checks candidate rows under the server's eligibility rules. Drop frequency, item accuracy and which colours a given encounter actually awards require independent evidence. Arena Challenges credits its parent and has no chest of its own.

### Bastion Stair portal and boss replay

Migration 30 restores all eight wing landings from `bastion_stairs.txt.gz`. The entry/return initialization frames are 16866/18276 for Thar'lgnan, 47377/49052 for Lord Slaurith, 71533/72934 for Kaarn and 73825/77046 for Var'Ithrok. In the named Left Wing **Zone at Entrance and PQ Rise of Carnage** recording, frames 358/1197 establish the Chaos Wastes exit and Stair entrance. The exit shares an existing destination, so the migration retains the coordinate lookup index and keys each jump by its own ID.

The Release replay takes each realm through the Chaos Wastes gate, into all four wings, and back outside. It verifies the outgoing switch, position and heading, region placement and landing cell. Each wing loads its configured boss. Nonlethal and lethal damage exercise encounter progression. Five seconds after the kill, two players in the same copy receive the lockout and a player in another copy does not. The exit refuses travel during combat and works after the combat timer expires. These tests use existing instance copies, scripted damage and in-memory lockouts. Encounter timing and balance, original PQ boundaries and rendered effects still need verification. The unknown portal report BUG-073 concerns Gunbad.

Lord Slaurith's Release ability list contains only Terror. The original notes document Blood Pool and Bloodpulse, and the extracted client's English `abilitynames.txt` gives their entries as 5068 and 5066. BUG-252 tracks the missing effects and boss casting behavior. [Patch 1.0.4b](patch-notes/1.0.4b.md) and [patch 1.3.0b](patch-notes/1.3.0b.md).

Migration 31 restores all four bosses' initial positions and headings from `bastion_stairs.txt.gz` frames 17215, 47873, 71889 and 74956. Both that recording and frame 641 of the named **Lord Slaurith (Boss)** recording show rank 36, model 1255 and scale 85. Frames 1543 and 1888 of the named recording show other objects named Lord Slaurith at rank 40, model 999 and scale 50. Their gameplay role is unresolved. The replay checks each boss's outgoing create packet for both realms.

Frame 1477 of the named Lord Slaurith recording sends 129,206 remaining health and 99% for the boss (object 0x2EAB). The Release regression compares the outgoing hit packet with that frame (BUG-253). Two model-999 actors also receive hit credit against player 0x2D36. Across consecutive health reports for that player, frames 1712/1713 show a drop of 50 and frames 1728/1752 and 2030/2036 each show a drop of 40. The hit reports omit ability IDs, leaving the association with Blood Pool or Bloodpulse unresolved.

| Slaurith ability | Client cast and cooldown | Ordered component evidence |
|---|---|---|
| Bloodpulse (5066) | Instant cast, 20 s cooldown, effect 1093. `data/bin/abilityexport.bin` offset 1497336. | Component 5097 has duration 10000 and interval 2001 ms. Subsequent trigger-8 components are 13825 (operation 36), 13824 (damage, raw radius 55) and 233. |
| Blood Pool (5068) | 2 s cast, 10 s cooldown, effect 1095. Same file, offset 1497724. | Component 5100 has duration 45000 and interval 3000 ms. Component 5101 carries trigger 8, damage operation 1 and raw radius 40. Component 5095 carries trigger 1 and duration 45000 ms. |
| Slaurith Target Me (5091) and Slaurith Target (5810) | Both instant, effect 3245. Same file, offsets 1501798 and 1627225. | Component 5135 (offset 2107552 in `abilitycomponentexport.bin`) applies ability 5810. Its component 5800 (offset 2216256) forces a monster target for 7000 ms. The toolkit’s `AbilityEnums.cs` identifies operations 23 and 39. The client records give no encounter schedule or player selection rule. |

`Test-ClientDataMatrix.ps1` checks both records against the seven referenced rows in `data/bin/abilitycomponentexport.bin`. The toolkit's `docs/research/abilities-bin-file-exporter/AbilityEnums.cs` labels trigger 8 as a previous-component buff tick and operation 36 as a server command. The command behavior, encounter targeting and effective damage remain unverified.

The client art tables distinguish the two visuals. Under data/gamedata, effectvfx.csv maps effect 1093 slot 1 to list 2957 and effect 1095 slot 1 to list 2956. Following effectlists.csv, effectdef.csv and effectnifs.csv resolves these to vfx_mnst_aoe_bloodpulse.nif and vfx_mnst_aoe_bloodpool.nif under art/nifs/effects. The pool also has KF/KFM animation files and its NIF names IN, LOOP and OUT sequences. The binary component VFX slots for Bloodpulse are 0,0,2,1 and for Blood Pool are 1,2,0. The automated client-data check follows both asset chains. An archive scan of all 1,027 toolkit recordings found no server opcode 0xB3 packet carrying ability 5066, 5068, 5091 or 5810 among 717,794 such packets. This leaves attribution of the model-999 hits open.

A 2010 player account describes moving out of a damaging ground effect during Slaurith's fight and separately describes the boss changing targets. It gives no ability ID for either event. Treat these as observations to match against frames, especially before assigning either behavior to the model-999 actors. [Firsthand Bastion Stair account](https://ekaslime.wordpress.com/2010/10/04/t4-dungeon-bastion-stair/).

Five recorded spawns pair the static object “Combat and Career USE: Ground Target invisible” with a model-999 Lord Slaurith at the same X/Y. The marker appears one frame before the actor in every pair. See frames 1542/1543, 1887/1888 and 2194/2195 in the named boss recording and 47965/47966 and 48606/48607 in `bastion_stairs.txt.gz`. Their lifetimes differ. In the first pair the marker dies at 1716, the actor hits the player at 1752 and the actor dies at 1775. In the third pair the actor dies at 2298 and the marker at 2330. Removing both on the first death would lose recorded behavior.

Migration 32 corrects the Release marker prototype (entry 23, display 863). At byte 43 of frame 1542, 0x2E encodes the 46-byte name length. Release had imported that byte as the first character as well. The two-realm fixture serializes the corrected prototype in zone 164 and checks its model and complete name field.

The first two markers in the named recording land at zone coordinates (37759, 17846), exactly where the recording player cast immediately before and after each spawn (1522/1548 and 1862/1895). For the third, the player still reports that position at 2179/2199, while the marker lands at (37715, 17964). These coordinates use the zone 164 atlas shifts from initialization frame 169 and the caster positions in F_DO_ABILITY. Placing every marker at the recording player would reproduce only two of the three placements.

Two Release gameobject_spawns rows preserve the named recording placements exactly. GUID 260480 matches frames 1542 and 1887 (45951, 157110, 14405, heading 4053). GUID 260481 matches frame 2194 (45907, 157228, 14407, heading 2935). Both rows use captured atlas coordinates. Neither GUID has an instance_objects reference. These transient placements do not establish permanent room positions.

The last boss health reports before those five spawns are 95%, 52%, 9%, 99% and 46% respectively (frames 1536, 1884, 2191, 47964 and 48604). The old disabled encounter stub proposed a single spawn below 20% health. These recordings rule out that rule for the observed actors. Their actual scheduling condition remains open.

A third recording, sniff_h14m37.txt.gz, enters zone 164 at frame 260355 and leaves at 262442. It has two further marker/Slaurith pairs at 261405/261406 and 261868/261869. The preceding boss health reports are 98% and 36% (261403 and 261861). The same ground marker appears with Daemonic Infestation at 261105/261106, so a marker alone cannot identify a boss ability. None of the three zone-164 recording segments contains F_USE_ABILITY, F_CAST_PLAYER_EFFECT or F_PLAY_EFFECT to identify these visual triggers.

### Bastion lair guards and boss abilities

Migration 33 restores five Rageborn Doomgor and three Rageborn Champions in zone 166. The named Var'Ithrok recording establishes the atlas shift at frame 117 and the eight placements at 490, 492, 494, 611, 613, 1019, 1021 and 1023. Frame 583 shows the Doomgor from 494 moving under the same object ID. Its configured placement uses the first observation. Migration 34 converts the eighteen existing Blood Flayerkin placements in zone 164 and restores the nineteenth (frame 562). Frames 548–566 of the named Slaurith recording show nineteen distinct object IDs. Both realms now check server world coordinates and outgoing model, scale, level, heading and position. Replaying the packet alone previously concealed the coordinate error.

Patch 1.3.0b names Bloodwrath and Volatile Injection as Var'Ithrok mechanics. The extracted client abilityexport.bin offsets 1495978 and 1627807 identify them as 5059 and 5813 with 15-second cooldowns. Bloodwrath component 5138 has an 18-second duration and 4-second interval. Injection component 5803 has a 10-second duration and 2.5-second interval. Its second component 5804 references Volatile Burst (5814, offset 1628001). The Release creature ability list for 64106 lacks 5059 and 5813. Combat timing, targets and damage remain open.

The toolkit decoder for F_ACTIVE_EFFECTS reads the ability and caster IDs little-endian. The zone 166 segments beginning at frame 117 of the named boss recording, 73825 of bastion_stairs.txt.gz and 284077 of sniff_h14m37.txt.gz contain no active-effect entry for 5059, 5813 or 5814. In the client component chain, trigger 7 marks the preceding component tick for Bloodwrath, and trigger 5 marks buff end for Volatile Burst. These trigger names come from the toolkit AbilityEnums.cs. The scheduling of the initial casts still needs a source.

For the left room, the named Thar'Ignan recording enters zone 163 at frame 2443 with atlas shift (1,17). Frames 2828–2851 match all 24 creature_spawns_unresolved rows by object ID, X/Y/Z and heading. Every packet names Frenzied Bloodsnout, model 1100, scale 50, level 33. Test-ArchiveRecovery.ps1 compares the decoded capture with the Release archive. Migration 35 restores those 24 placements with existing prototype 45088. The old linked row referenced nonexistent boss ID 1. Thar'lgnan is boss ID 160, and the recording supplies no per-actor lockout or group assignment. All 24 placements now pass the two-realm server and packet replay.

The headless client-data check also reads Blood Roots (5063, abilityexport.bin offset 1496754) and Blood Stomp (5092, offset 1501992). Roots component 5092 runs for 15000 ms at 3000 ms intervals. Stomp components 5134 and 13723 have raw radius 430, and 5134 lasts 4000 ms. Both spells appear in the Release ability list for Thar'lgnan. BUG-260 tracks their missing server commands and encounter verification.

Migration 36 restores Blood Stomp's four-second stun on the recipient in both Release ability sources. Client component 5134 starts at abilitycomponentexport.bin offset 2107386. Its visual uses effect 3236 slot 1 in effectvfx.csv. The dungeon check queues the buff from the spawned boss on a player and verifies control returns after expiry. Both Release command tables already apply damage to one enemy before invoking the buff. The retail damage amount, area targeting, boss AI casting and client rendering still need encounter verification.

### Bastion mailbox

Startup now reads the instance object rows. The Bastion copy loads its configured mailbox (entry 44, source GUID 260410) with the prototype and script, and its cell skips the duplicate source at that position. Both realms open the player and auction mail lists in the headless replay. The outgoing static object packet matches frame 622 of the named Step of Hatred 2 recording from the model field through the final byte. Mail delivery, rendered placement and the client UI remain unverified by this test.

### Normal-creature group respawns

The Release replay exercises the configured Gunbad groups 11 and 12 (both contain entry 15626). Previously a fully defeated group left the combat list before its timer fired, and the respawn handler discarded it. Both realms now check that future timers produce no spawns, two simultaneous expirations load two full-health replacements in the same copy, and another tick produces no duplicates. The Release Gunbad setting is 5, which the existing scheduler interprets as five seconds. The fixture advances timer deadlines directly. The original gameplay interval still requires independent evidence.

### Death release

Gunbad's zone-wide influence area 31 assigns the entrance graveyard to both realms. Patch 1.3.0 describes checkpoints near the place of death. The server now chooses among the realm's nine cave checkpoints while that influence area is active or area data is missing. Four other rows per realm contain pins in separate boss maps. The cave replay checks all 26 Release rows and exercises the player's release action for each realm. It checks movement, restored health and the jump before the death-clear packet, as seen in `INSTANCE_GUNBAD_PART1` frames 326292 and 326294. The Release checkpoint coordinates have not been established as exact retail coordinates.

Both realms also release in Bastion Stair zone 160 and the four wings (163–166). The replay checks the destination against `zone_respawns` rows 600–609 and verifies each wing queues one transfer into its realm's Stair instance. Gunbad boss-lair death releases and client rendering still need verification.

Two further recordings show the same Gunbad cave landing. In `sniff_h22m41` frames 73757, 73882–73883 and `sniff_h17m28` frames 112405, 112471–112472, a death is followed by a jump and a death clear for the local player. Both jumps give client X/Y/Z `0x9f56/0x1912e/0x70e4` and heading zero. The recordings establish that landing point. Matching it to a specific Release respawn row and its activation conditions remains open.

### Cold login recovery

The Release test sends `F_INIT_PLAYER` for each realm from zones 60, 63–66, 160 and 163–166. All ten `instance_infos` rows lack exterior exit jumps. Order recovers at `zone_respawns.RespawnID=34` in Altdorf and Destruction at row 6 in the Inevitable City. For each login the test observes one character save with the expected coordinates and heading before the handler queues one placement in the capital region.

The persistence test also starts a Destruction fixture character in Gunbad zone 65. It verifies the complete zone 161 position in the Release character database, reads a fresh character value and sends a second login through the handler. Both logins queue one capital placement. The capital terrain comes from the Release zone folder. Process restart, network reconnect and the client load screen remain untested.

## Mad Mixas combat and stage effects

The Release replay takes both realms through 23 undead, three Redeye Mixas, Verboom and the Herald of Solithex using creature damage and death handling. It checks a single chest, Verboom’s approach and stop, his death announcement, both stage announcements, and the two Brazier Fires that appear with the Herald. The client-bound fire packets match `INSTANCE_GUNBAD_PART1` frames 164910–164911 apart from assigned object IDs. Frames 167262–167263 extinguish both fires. `sniff_h22m41` independently shows both placements at 7370–7371 and both deaths at 8356–8357. The two recordings differ in four trailing data bytes. Migration 24 uses the PART1 values. Forcing a quest reset and disposing a quest during a fresh Herald fight both release the fires. Client rendering and the cauldron runner behavior remain open.

Migration 26 restores immunity to snares, roots, silence and knockdown/stun on the six boss spawns named in Mythic’s [Gunbad public quest adjustments](patch-notes/1.3.0.md). The Release replay checks each effect against the spawned boss and checks Verboom and the accompanying Bone Giants independently. For the Herald, it also runs the Takedown, On Your Knees!, Shackle and Silence The Heretic buff commands from both Release ability tables and checks each outgoing immunity notification.

## Normal Gunbad portal replay

The November 28 Release database audit still finds 24 Shadowweb placements for missing prototype 387121. For Nursery quest 514 and career line 1, equipment pools for bag types 2, 3 and 4 are empty. Run `Get-DungeonReadiness.ps1` and inspect `MissingPQPrototypes` and `EmptyNurseryEquipmentPools` to reproduce both findings independently of the chest roll. See BUG-069 and BUG-233 in the [tracker](INTERNAL_BUG_TRACKER.md).

Migration 20 restores the two observed Lesser bag equipment rows for career line 15. In `INSTANCE_GUNBAD_PART1`, career packet 659 carries 0x0F, receipts 31202 and 65364 identify the bag slots and menus 306736 and 322168 identify the equipment. Migration 21 restores their cash options of 3125 and 3250. The test generates gear and cash through the chest and checks the inventory menu with each Release item table. A scan of all 1,027 capture archives also found Gunbad in `sniff_h17m28` and `sniff_h22m41`. Their observed in-zone bag menus are for career 23. They do not establish career-line-1 Nursery rewards.

Three career-23 rolls now have linked chest receipts and bag menus. Shadowweb grants a Greater bag with two equipment choices. Redeye Nightmare and Kizzig both offer a Redeye Gorget on the recorded Massive rolls, with different cash and crafting options. See [the packet frames](MOUNT_GUNBAD.md#three-career-23-reward-rolls). The Release Nursery audit across all 24 creation careers finds 83 empty equipment pools among 120 career/colour combinations: 12 white, 23 Lesser, 24 Greater and 24 Major. All 24 Massive pools have candidates.

The release-data test sends the portal request through the movement handler and drains the region queues. For Order and Destruction it checks the selected copy, configured landing coordinates, region switch and initialization packets, destination cell membership and roster capacity. It uses existing instance copies, empty spawn cells and an in-memory statistics store. Client rendering and fresh-copy startup remain untested by this replay.

The frame numbers below refer to request, switch and initialization in the sister toolkit's `libs/protocolservices/Packet Logs/INSTANCE_GUNBAD_PART1.txt.gz`.

| Route | Capture frames |
|---|---|
| Gunbad → Nursery → Gunbad | 65811 / 65823 / 65880 and 71401 / 71404 / 71467 |
| Gunbad → Barracks → Gunbad | 278849 / 278874 / 278931 and 286780 / 286784 / 286846 |
| Gunbad → Lab | 168202 / 168240 / 168313 |
| Lab → Gunbad via the Gunbad Entrance Portal object | 170992 / 171149 / 171205 (object created at 170806) |

Migration 29 restores the Nursery, Lab and Barracks entry landings, the Nursery and Barracks return jumps, and the Squig Boss return jump. For the last route, `sniff_h22m41` shows requests for jump 68158760 at 92002 and 93747 followed by identical landings at 92071 and 93818. Both realms exercise this route and the separate return portal created by the Squig Boss death script. The replay decodes the actual client-bound position, altitude and heading for all seven configured jumps and the spawned portal return.

The first client statics requests for the Nursery round trip are frames 66322 and 71931, for the Barracks 279360 and 287348, and for Lab entry 168730. For example, the Nursery client receives position `(0xCBB0, 0x1D180)` and requests cell `(12, 29)`. The replay checks the same conversion using the coordinates advertised by the local server.

In `INSTANCE_GUNBAD_PART2.txt.gz`, frame 1752 creates the Gunbad Entrance Portal in the Squig Boss lair. Frame 1827 clicks its object ID, 1837 switches to zone 60, and 1950 gives the same landing position and heading as the Lab return. In `sniff_h22m41`, request 94848 uses jump 62915880. Frames 94856 and 94923 enter zone 65 with client atlas shifts (1,1). Frames 91334 and 93351 independently give the same local landing using shifts (1,25). Migration 28 restores the position and heading. Both realms pass the server round trip. The separately reported jump ID `629156888` remains open under BUG-073.

All four lair boss death scripts used uninitialized portal coordinates. Each now places its exit from `sniff_h22m41` using the shift in the preceding player initialization packet. The initialization/object frame pairs are 61500/64842 (Nursery), 8931/10511 (Lab), 94923/96529 (Squig Boss), and 35595/38960 (Barracks). The headless test invokes each registered boss death script, checks its portal position and heading, and uses the spawned Lab and Squig Boss portals for the return trip. It does not simulate a complete boss fight.

The extracted client places the cave portal effect once in the Lab (`zones/zone064/fixtures.csv:5`, NIF 416) and three times in zone 65 (`zones/zone065/fixtures.csv:7–9`, NIF 413). These rows identify the art and its location. The destination of each effect still needs independent evidence.

For the zone 65 entrance, request 257961 receives a Squig Boss refusal at 257970–257971 listing minimum rank 19, an associated quest and being out of combat. The replay checks the rank refusal. The quest ID is unresolved. Official [patch 1.2.1](patch-notes/1.2.1.md) describes qualifying after repeated quest completions, and [patch 1.0.6](patch-notes/1.0.6.md) names the Mourkain Portal Gem as an exit appearing after 'Ard ta Feed dies.

Release `quests` entries 728 and 780 have the two boss quest titles listed under Gunbad rewards in [patch 1.2.0](patch-notes/1.2.0.md). Neither that reward list nor the refusal packet identifies them as the entrance prerequisites.

## Requirements supplied by the user

- Finish Normal in Bastion Stair and Mount Gunbad before enabling the custom modes. The proposed
  entrance is a conversation with an NPC inside each zone offering Hard and Nightmare teleports.
  Neither destination is available in the server yet.

- For a below-40 dungeon, Hard starts at 40 and preserves each creature's offset from that
  dungeon's original baseline: `hardLevel = 40 + originalLevel - originalBaseline`.
  The user's hypothetical 35–38 dungeon therefore becomes 40–43; its level-38 boss becomes 43.
- Each dungeon gets its own difficulty definition.
- **Dungeons already at rank 40 or above (specified 2026-09-05):** Hard is the existing rank
  **+1** for every creature and the existing ward tier **+1**. Nightmare is a further **+1**
  level and **+1** ward tier — so +2 and +2 against Normal.
- Investigate Lesser Ward on Gunbad and Bastion Stair hard-mode enemies.
- Nightmare's mechanics and rewards beyond the level/ward steps above are still unspecified.

### What the rank-40+ rule resolves against current data

Both offsets are relative to whatever a creature already carries, so no baseline has to be
chosen for these dungeons and no level or ward is invented. Applied to the ward tiers actually
stored today (0 none, 1 Lesser, 2 Greater, 3 Superior, 4 Excelsior, 5 Supreme):

Measured from `instance_creature_spawns` on 2026-09-05, for every dungeon whose stored creature
levels reach 40 or above:

| Dungeon | Zone | Stored levels | Ward | Hard ward | Nightmare ward |
|---|---|---|---|---|---|
| Tomb of the Vulture Lord | 179 | 1–47 | 0 none | 1 Lesser | 2 Greater |
| Bilerot Burrow | 196 | 1–43 | 1 Lesser | 2 Greater | 3 Superior |
| Warpblade Tunnels 2 | 154 | 40–43 | 0 none | 1 Lesser | 2 Greater |
| Lost Vale | 260 | 1–42 | 2 Greater | 3 Superior | 4 Excelsior |
| Sigmar Crypts | 176 | 1–42 | 1 Lesser | 2 Greater | 3 Superior |
| Warpblade Tunnels 1 | 177 | 1–42 | 0 none | 1 Lesser | 2 Greater |
| Bloodwrought Enclave | 195 | 40–42 | 1 Lesser | 2 Greater | 3 Superior |
| Hunter's Vale | 50 | 1–41 | 0 none | 1 Lesser | 2 Greater |
| Tombs of the Stars/Moon/Sky/Sun | 241–244 | none stored | 0 none | 1 Lesser | 2 Greater |

Four things this surfaces, all of which need a decision before any of it is coded.

1. **Several of these store level 0 or 1 on some rows**, and the four Tombs store no level at
   all, so the effective level comes from `creature_protos.MinLevel..MaxLevel` at spawn time.
   "+1" has nothing to add to on those rows. The mode must resolve the effective level first
   and scale that, which is the same requirement already listed under implementation.
2. The low end of most of these ranges is utility and friendly NPCs, not encounter creatures.
   Scaling must be scoped to the encounter, not applied to every row in the zone.
3. **A `+1` ward from a stored 0** gives Tomb of the Vulture Lord, both Warpblade Tunnels,
   Hunter's Vale and the four Tombs a Lesser ward on Hard. That follows from the rule as
   stated but may not be intended for dungeons that carry no ward at all today.
4. `+1` from a stored 5 (Supreme) has no representable result. Nothing stores 5 today so the
   case is unreachable, but the rule needs a defined ceiling before it is coded.

Whether Hunter's Vale and the Warpblade Tunnels belong in this list at all is a content
question: their stored maxima reach 41–43, but that may itself be Return of Reckoning inflation
of the kind migration 36 removed from Gunbad, rather than an authentic rank-40 dungeon. None of
them has been checked against a capture.

Gunbad (21–33 after migration 36) and Bastion Stair are **not** rank-40 dungeons, so they take
the `40 + offset` rule above, not `+1`.

The capture-backed Gunbad levels restored by migration 36 span 21–33, rather than the
hypothetical 35–38 example. Source: official `INSTANCE_GUNBAD_PART1.txt.gz`, monster payload
offset +21, with identity/sighting counts in `Database/36_restore_gunbad_retail_levels.sql`;
atlas initialization #286846. Choosing 21 as one dungeon baseline would produce 40–52.
The user has been asked whether they intend that or separate wing baselines; neither choice
is configured yet. Do not derive a baseline with SQL MIN: current rows include level-1 utility
creatures, friendly camp NPCs and unverified legacy levels.

## Implementation requirements established by code review

- Freeze difficulty when creating an instance. Include it in instance selection and allocation;
  `InstanceMgr.ZoneIn` currently selects realm copies by instance entry and realm only.
- Carry the mode through boss portals, return portals, death, group joining and reconnects.
  Gunbad boss maps share instance entry 60; Bastion's boss maps have separate entries 163–166
  in the Release database (reproduce with `Get-DungeonReadiness.ps1`). A mode cannot simply
  be selected independently at each portal.
- Copy concrete spawn data before applying a mode. Never mutate cached prototypes or shared
  world/PQ/instance spawn definitions. Normal and Hard must coexist without cross-contamination.
- Cover world creatures, instance trash, bosses, PQ stages, respawns and scripted adds.
  `Instance.LoadSpawns/LoadBossSpawns`, `PQuestObjective.Reset`, region creature creation and
  `InstanceBossSpawn.SpawnAdds` are separate creation paths.
- Resolve the original level once, then scale before `Creature.SetCreatureStats` and initial
  health/packet construction. Audit explicit ability damage, wounds/weapon overrides and
  level-dependent stat lookups; a higher displayed level alone is insufficient validation.
- Review lockout identity/persistence, mode selection, encounter population, rewards and
  group mismatch handling before exposing modes. Shared versus separate lockouts and hard-mode
  loot have not been decided. No new rewards are authorized by inference from level.

## Lesser Ward feasibility

Level scaling review: [Current creature level scaling](CREATURE_LEVEL_SCALING.md) documents
the existing NPC auto-attack bonus beyond a three-level gap. Against effective level 40,
level 44 adds 40% and level 52 adds 360% to DamageBonus, before considering other bonuses.
This emulator rule has not been independently established as retail behavior and needs review
before balancing Hard/Nightmare.

The existing server supports the requested combat behavior. `Creature_spawn.Ward` carries
the concrete tier; `CombatManager.ApplyWardDamageScalar` reads it and applies the player's
earned Tome fragment count, including pet-owner progress. `PQuestObjective.Reset` and instance
loaders already copy stored ward fields. A Hard-only runtime spawn override can set Lesser
without changing normal dungeon assignments. Exclude friendly/utility NPCs through explicit
encounter scope, not by blindly updating every row in the zone.

The combat path currently yields 300% incoming/40% outgoing with zero fragments and
100% incoming/115% outgoing with five. Client mechanic evidence and its limits are recorded in
`docs/WARD_SYSTEM.md`: extracted `data/bin/abilityexport.bin`, `abilitycomponentexport.bin`,
abilities 12975–12979, and `interface/interfacecore/tome/sigils/`. This supports reusing the
mechanic; the user's request is the authority for assigning it to custom Hard encounters.
`Instance_Info.WardsNeeded` is not the creature ward. No entrance requirement is implied.

## Normal Gunbad completion gate

Run `tools/validation/Test-PublicQuestData.ps1` against a built Release tree for
the headless encounters. Each realm runs in a fresh quest instance. A simulated
player kills 15 monstrous squigs, 30 small squigs and ten slimes through the
server damage and death handlers. A second player joins the group for Foul Mouf.
Both deal damage and the test checks one kill, one chest and both players' bag
assignments. The reference sequence is `INSTANCE_GUNBAD_PART1`, frames
38968–64520. Hits are scripted and bestiary persistence is outside this run.
In The Brass Legion the player attempts the wrong altar,
interrupts a channel by moving, and completes eight channels at each correct
altar. The test verifies the five-second deadline and advances it in memory.
It checks the character's influence and outgoing updates against the realm
tracks in the client's `zone060/influenceids.csv` and `zone160/influenceids.csv`,
lines 2–3. The other public quest kill objectives use damage against quest-owned creatures.

Use this as an end-to-end retest record; passing automated checks does not tick these off.

| Area | Required validation | Current state |
| --- | --- | --- |
| Nine PQs | Tracker, every stage, interaction, kill credit, reset and loot | Both realms reach one chest for each of the nine in the Release combat replay. BUG-229 still lacks the original chest placement and initial completion timer for A Taint from Below. |
| Squig Nursery | Both realms can break ten slimes and kill Foul Mouf at Stage III | Both realms clear all three stages headlessly. A player joining for the last fight shares in its chest roll (BUG-235). Travel, AI combat difficulty and rendering still need separate coverage. |
| Shadowweb | Restore 24 missing prototype-387121 rows from evidence | BUG-069 open; nearest-name/position guesses rejected |
| Boss routes | All four entries, fights, return portals and death release, both realms | Full sweep pending; reported jump 629156888 unresolved (BUG-073) |
| Influence | Own-realm bar and awards across all wings | All nine Gunbad completions send only the participant’s realm track without an area record. The final packet matches the in-memory balance. Ordinary population kills, spatial lookup and relog persistence still need their own coverage. |
| Rewards | Chest visible, winner can loot, inventory-full retry, unclaimed mail | Server allocation, pickup, inventory and mailbox persistence pass with a controlled reward pool. Scoreboard fields and winner slots are checked against captures (BUG-230–232). Gunbad Lesser bag crafting choices for quests 512 and 514 follow INSTANCE_GUNBAD_PART1 frames 306736 and 322168. Other career and bag combinations and on-screen play remain open (BUG-233). |
| Persistence | Relog recovery, group joining, kill lockout, expiry/reset | Automated coverage only for part of this; live round trip pending |
| Original population | Remaining uncaptured levels/identities and scripted mechanics | Gaps in `MOUNT_GUNBAD.md`; no inferred replacements |

## November 26 Normal dungeon recheck

On November 27 the isolated Release stack loaded migration 19 and the launcher
authenticated on port 18000. The test character had a Squig Crazy Lesser bag in
inventory slot 40. The copied client stopped before the lobby with “System video
card fails minimum specs”; its `logs/debug.log` at 11:25:02 reported 0 MB of
video memory. The on-screen reward choice still needs verification.

The server regression exercises `SendMysteryBag` using the gear and cash awarded by the chest.
The expected menus come from `INSTANCE_GUNBAD_PART1` frames 306736 and 322168. It
checks the five option positions and all 215 bytes of the figurine record with
both Release item tables. The extracted client's
`interface/default/ea_lootwindow/source/chooseonelootwindow.lua` keeps the
incoming list order in `UpdateLootData` (line 137). A separate persistence check uses a controlled reward with 3125 copper. It reads back the amount from the inventory row and mailed attachment, redeems the inventory bag twice, and verifies one payment and zero remaining bags in the character database.

Migration 15 follows the Gunbad and Path of Fury packet sequences cited in
[the SQL script](../Database/15_restore_normal_dungeon_finales.sql). Seventeen public quests now
have an automated Release-data replay through chest creation. Trail of Carnage and Arena Challenges
have separate coverage. Migration 16 restores both Brass Legion rings. Completing eight five-second
channels at each altar breaks its seal. The remaining visual and client checks are tracked under
[BUG-224](INTERNAL_BUG_TRACKER.md).

The November 26 isolated Release stack started with migrations 14–16 on port 43316.
The launcher authenticated the fixture account and launched the copied client. Its
`logs/debug.log` at 10:26:47 recorded an empty adapter name and 0 MB of video memory.
The client stopped before character selection. Neither dungeon received a visual pass in this run.
The separate Release/x64 build and all 20 automated checks passed.

Migration 17 restores six Gunbad tracker definitions and boss timers. Mad Mixas now starts
with 24 credited undead across four species for its 23-kill objective. Two Bone Giants are
stage spawns at their recorded sighting positions. The capture establishes that both died
during Stage I, while their original spawn ownership is unknown. Three tracker packets match
the official opening, Verboom and Herald frames after normalizing current progress and remaining
time. The intermediate cauldron runner phase still needs its own implementation.
See [the capture references and data changes](../Database/17_restore_gunbad_objective_trackers.sql).

Migration 18 restores chest positions and headings for eight Gunbad quests and nine Bastion
quests. Each placement comes from a chest spawn followed by the quest's completion packet.
Those packets also set the successful reset to 120 seconds for Path of Fury and The Brass Legion
and 180 seconds for the other fifteen. A Taint from Below has a remaining countdown at frame
84888 in `INSTANCE_GUNBAD_PART1`, but its initial countdown and chest location are still unknown.
Redeye Nightmare (181) is a Normal quest. Frames 220711 and 245478 show its 50-kill objective
and 12-minute boss timer. See [migration 18](../Database/18_restore_dungeon_reward_chests.sql).

## September 5 Release audit

`tools/validation/Get-DungeonReadiness.ps1` was re-run against the configured Release world
database on 2026-09-05 at commit cd438227, with migrations 34-49 applied. It changes no data.

- All nine Gunbad PQs have objectives and spawn rows, and every nonzero-type Gunbad objective
  has its own spawn rows. That is data completeness, not proof of playable stage progression.
- One missing PQ prototype is left in Gunbad: 387121, 24 rows on objective 2293 (BUG-069).
  It is not one of that objective's credited targets, so it does not gate completion.
- The Bastion gaps this section previously listed are closed by migration 46: PQ object
  100536 is the Khornite Altar, objective 1518 was re-targeted to creature 2000682, and the
  24 zone-163 rows for the non-existent prototype 2000689 were removed. Arena Challenges
  (501) still has no objectives or spawns.
- Two Bastion objectives have no spawn rows of their own -- 1550 Chorek the Unstoppable and
  1551 Juggernaut, both single-kill. Their targets (49164, 8530) exist; whether these are
  scripted adds is not established, so nothing was changed.
- All ten Gunbad/Bastion instance-info rows still have empty exit jump fields.
- Ward assignment now stands at Lesser (1) on all four city dungeons and Greater (2) on the
  two Warlord-tier ones, verified against the database: Bloodwrought Enclave (195) and Bilerot
  Burrow (196) from migration 18; Sigmar Crypts (176) already carried Lesser and was the parity
  reference for migration 42, which gave Warpblade Tunnels (154, 177) the same; The Lost Vale
  (260) from migration 18 and Tomb of the Vulture Lord (179) from migration 43, the latter by
  the user's direction rather than capture evidence. Gunbad and Bastion Stair remain unwarded,
  which is correct for their tier. **No Hard or Nightmare assignment has been made anywhere.**

Runtime regressions, the SELECT-only PQ construction checks and the read-only world data
health audit all pass against the current binaries. No server was started and no in-client
test was performed.
