# Mount Gunbad (1.4.8 Restoration Target)

For the current completion gate, Release data audit and the user's planned Hard/Nightmare
extensions, see [Dungeon difficulty work](DUNGEON_DIFFICULTY.md). The custom modes are not
implemented; normal Gunbad still needs a complete client retest and the evidence gaps below.

The December 6 Release audit found empty equipment pools in all nine quests. Across the 24 careers, there are 108 empty white, 214 empty Lesser, 215 empty Greater and 216 empty Major combinations. Every Massive combination has at least one candidate. See [equipment coverage](DUNGEON_DIFFICULTY.md#equipment-coverage) for scope and interpretation.

What the live server's Mount Gunbad looked like, measured from the official capture, and what
this branch had instead. Written 2026-09-05.

November 26 correction to the historical Nursery counts below: Stage I requires 15 monstrous
and 30 small squigs. Ten breakable slimes and one Foul Mouf kill complete the remaining stages.
See `INSTANCE_GUNBAD_PART1`, frames 38968, 53171, 59671–59673 and 64502–64520, and
[migration 15](../Database/15_restore_normal_dungeon_finales.sql).

Zone **60**, realm-instanced (`zone_infos.Type` 4), with four boss maps: **63** Gunbad Nursery,
**64** Gunbad Lab, **65** Squig Boss, **66** Gunbad Barracks.

## The capture

`WAR-RE-Toolkit/libs/protocolservices/Packet Logs/INSTANCE_GUNBAD_PART1.txt.gz` contains
**11,516 `F_CREATE_MONSTER` frames**, 11,303 of them inside Gunbad, covering 2,027 distinct
server object ids and 122 distinct creature names. It is the single best record of the dungeon.

`F_CREATE_MONSTER` payload offsets used throughout this document, taken from
`Creature.SendMeTo`:

| Offset | Field |
|---|---|
| +0 | object id |
| +4 | heading |
| +6 | Z |
| +8 | client X (u32) |
| +12 | client Y (u32) |
| +18 | model |
| +21 | **level** |
| +44 | state-block length, then the NUL-terminated name |

### Converting capture coordinates

Gunbad is an instance, so the client works in an atlas-shifted frame. For zone 60, `OffX`/`OffY`
are 200/200 and the shift is **(1, 9)** (`S_PLAYER_INITTED` #286846):

```
world = client - (shift << 13) + (Off << 12)
      = clientX - 8192  + 819200
      = clientY - 73728 + 819200
```

Checked against a row nobody has touched: Brood Mother Szikalax sits at world
`843823, 857429, 28390` and is sighted at client `32801, 111986, 28390` — the same point to
within 32 units, with Z identical.

**This is the step the earlier BUG-058 audit missed.** Comparing world coordinates directly
against client coordinates finds nothing, which is why that audit reported no matches.

## Levels — what Return of Reckoning changed

Gunbad had been rescaled to a rank-40 dungeon:

| Where | Was | Rows |
|---|---|---|
| `instance_creature_spawns.Level` (zone 60) | 40 | 345 |
| `pquest_spawns.Level` (zone 60) | 42 | 723 |
| `instance_boss_spawns.Level` | 41, 42, 44, 43 | 4 |
| `creature_protos.MinLevel/MaxLevel` | 40-42 | ~55 Gunbad-exclusive prototypes |

The capture shows the dungeon ran at **ranks 21-33**. A representative slice:

| Creature | Was | Retail | Sightings |
|---|---|---|---|
| Kezzen | 40 | 21 | 27 |
| Blackfang Recluse | 40 | 23 | 228 |
| Blightbreath War Troll | 42 | 23 | 96 |
| Redeye Squig Herda | 0 → proto 40-42 | 25 | 193 |
| Oozespawn Nurgling | 42 | 26 | 357 |
| Deathshadow Archer | 42 | 29 | 424 |
| Wight Lord Solithex | 43 | 30 | 1 |
| 'Ard ta Feed | 44 | 33 | 13 |

Restored by `Database/36_restore_gunbad_retail_levels.sql`. Every level there is the single
distinct value observed for that creature, and the observation count is recorded inline so each
claim can be rechecked. Creatures the capture does not contain — the Order-side dwarf NPCs at the
entrance, `Da Nanny`, `Goontz the Maniacal` — were left alone rather than guessed at.

The greenskin warcamp NPCs at the entrance (the `^M`-suffixed Bloody Sun Boyz) are level **40** in
the capture too, so they are correctly unchanged. Caret suffixes are gender markers, not
corruption — see `CLAUDE.md`.

`instance_creature_spawns.Level` and `pquest_spawns.Level` both take precedence over the
prototype range (`Creature.cs`: `else if (Spawn.Level != 0) Level = Spawn.Level`), so the level
work is scoped to Gunbad and cannot alter a creature elsewhere. One prototype, Stonemaw War Troll
(36620), is deliberately excluded from the prototype pass because it has a Badlands spawn.

## Placement — already correct

Gunbad's layout was **not** changed, because measurement says it does not need to be:

- 460 of 525 instance spawns (88%) sit within 50 units of a sighting of the same creature;
  487 within 1,000.
- Reconstructing public-quest spawn points independently from the capture — one point per
  distinct object id, first sighting, de-duplicated at 60 units — yields 398 points, and **360 of
  them fall within 150 units of a `pquest_spawns` row already in the database**.

The second result is the stronger one: an independent reconstruction from the packet log
rediscovered the placements already stored. Gunbad's geometry matches the live server.

## Public quests

Nine, all in zone 60, all `PQType` 1 / `PQTier` 3, on chapter 65:

| Entry | Name | Area |
|---|---|---|
| 181 | Redeye Nightmare | 16 |
| 507 | Kizzig's Gobbo Place | 2 |
| 508 | Mangle the Wrangla | 1 |
| 510 | Redeye Stompin Grounds | 7 |
| 511 | Shadowweb Spawning Grounds | 9 |
| 512 | Squig Crazy! | 4 |
| 513 | A Taint from Below | 5 |
| 514 | The Squig Nursery | 6 |
| 515 | Mad Mixas | 3 |

Their creatures come from `pquest_spawns`, keyed on the **objective's `Guid`**, and are built as
`PQuestCreature`s — which matters, because `PQuestCreature` is the only class that reports a kill
back to the quest (`PQuestCreature.cs:113`). An ordinary creature with the same prototype credits
regular quests but never a public quest, so PQ targets cannot be supplied by adding
`instance_creature_spawns` rows.

### The transposed rows (BUG-065)

43 Gunbad rows had `Objective` and `Entry` **swapped**:

| Stored Objective | Stored Entry | Should be | Rows |
|---|---|---|---|
| 36556 (Skewerin' Squig) | 2296 (Slay Squigs) | 2296 / 36556 | 17 |
| 36555 (Stinkspewin' Squig) | 2296 (Slay Squigs) | 2296 / 36555 | 18 |
| 36545 (Oozespawn Plaguebearer) | 2299 (Oozespawn Plaguebearer) | 2299 / 36545 | 4 |
| 15099 (Blackfang Widow) | 2293 (Blackfang Spiders) | 2293 / 15099 | 4 |

Each pair identifies itself: the value in `Objective` is a creature entry whose name matches the
objective, and the value in `Entry` is the id of the objective that names it.

The effect was twofold. `PQuestService` keys its spawn dictionary on `Objective`, so these rows
attached to no objective at all — *Squig Crazy!* lost 35 of its 77 squigs. And the entry they did
carry resolved to unrelated creatures: 2296 is **Cleansing Flame Warrior**, 2293 **Silken^f**,
2299 **Henri Kopler^M** — Empire creatures with no business in a greenskin mine.

Migration 36 swaps the columns for zone 60 only. The same corruption exists in eleven other zones
(49 rows in zone 1, 21 in zone 8, smaller counts elsewhere) and is deliberately left for a
separate, separately evidenced change.

### After the repair

Every kill objective of all nine quests now has at least one spawn row naming a creature it
actually credits, and `NoRespawn` is 0 throughout, so the required counts are reachable through
respawns even where an objective has fewer spawn points than its target count.

## Three career-23 reward rolls

The character-info packets at `sniff_h22m41` frame 11002 and `sniff_h17m28` frame 77739 identify career line 23. Tracing the named chest, receipt slot and subsequent bag menu establishes these individual rolls.

| Quest | Recording | Receipt → menu | Bag and slot | Equipment options | Copper |
|---|---|---|---|---|---:|
| Shadowweb Spawning Grounds | sniff_h22m41 | 26710 → 35039 | Greater, 0x42 | Excavator’s Armscales and Prospector Bloodwades | 3500 |
| Redeye Nightmare | sniff_h22m41 | 34801 → 34982 | Massive, 0x44 | Redeye Gorget | 3625 |
| Kizzig’s Gobbo Place | sniff_h17m28 | 86946 → 86958 | Massive, 0x33 | Redeye Gorget | 2875 |

The first two menus include a fifth crafting choice, Balsam Figurine (908887). The Kizzig menu has four crafting choices. Migration 27 preserves both gear options on a single Shadowweb roll and scopes each gorget reward to its quest. Drop rates remain unknown. The regression selects the recorded gorget when exercising the two gold rolls and compares choice order, cash and the complete figurine records against the captures with both Release item tables.

## Mad Mixas fires

`INSTANCE_GUNBAD_PART1` frames 164910 and 164911 place display 1611 at server coordinates (843109, 861687, 26080) and (843686, 860278, 26171). The matching object deaths at 167262 and 167263 follow the Herald’s death at 167248. The extracted 1.4.8 client maps display 1611 to `WORLD OBJ ge_fire_flat01`, NIF 1165, in `data/gamedata/objects.csv`. In `assetdb/fixtures/fi.0.0.ge_fire_flat01.nif`, the string at 0x5ED names the ground-flame emitter and the string at 0x649 names its fire texture. Zone 60 also places a separate `go_gunbad_lab_cauldronFX` fixture (`zones/zone060/fixtures.csv`, row ID 12). Five separate `Mwyatt Invis Controller` creates at 164874–164882 have distinct object IDs. Their functions remain unknown. See [the combat replay](DUNGEON_DIFFICULTY.md#mad-mixas-combat-and-stage-effects).

### Verboom's approach

In `INSTANCE_GUNBAD_PART1`, Verboom is object 0x3899 from frame 163026. Each movement destination below is also the reported position in the next row. Coordinates are local to zone 60.

| Movement frame | Reported X, Y, Z | Destination X, Y, Z |
|---|---|---|
| 163146 | 26447, 43658, 26372 | 26234, 43477, 26386 |
| 163257 | 26234, 43477, 26386 | 25825, 43098, 26336 |
| 163434 | 25825, 43098, 26336 | 25828, 42819, 26334 |
| 163528 | 25828, 42819, 26334 | 25980, 42468, 26344 |
| 163586 | 25980, 42468, 26344 | 25902, 42163, 26342 |
| 163739 | 25902, 42163, 26342 | Stopped |

The server now uses a one-way route from the lab spawn through these six observed positions. The first leg connects the recorded spawn to the first reported position. Frames 163146–163586 carry destination speed 235. The Release replay advances the movement clock through each segment, verifies the stop, then defeats Verboom. His death announcement at frame 164492 matches `sniff_h22m41` frame 7234 byte for byte.

All six `F_OBJECT_STATE` packets report 100% health. His runner call follows at 163740. This identifies where Verboom stopped in this run. The Mixas' own routes and the outcome when ten reach the cauldron remain open under BUG-225.

## Open

- **BUG-069.** 24 rows on objective 2293 name creature prototype **387121**, which does not
  exist. Positional matching against the capture makes Blackfang Hatchling (38720, level 28) the
  most frequent nearest sighting — 8 of the 18 points with any sighting within 600 units — but
  the species remains unidentified. In `sniff_h22m41`, Widow deaths at 20976 and 21346 advance
  the opener. Webspinner 20622 and Venom 21666 give no credit. The Release replay completes
  the quest for both realms with ten distinct Blackfang Widows (15099) and both bosses.
  All 24 GUIDs, positions and the unresolved entry also appear in historical SQL blobs
  `4f5294c7` (2019), `3e145e8b` (2020) and `47afade0` (2021). A scan of all 1,027
  official archives checked 925,408 named monster-create packets. None matched any
  row's Z and both horizontal coordinates modulo the 8192-unit atlas shift.
  The upstream `ProjectWAR-SQL` import at `7cf5c65` already has all 24 placements in
  `PVEMay2019/pquest_spawns.sql` and no definition for 387121 in its companion `creature_protos.sql`.
  The generic captures `sniff_h22m41`
  and `sniff_h17m28` add sightings of several Blackfang species.
- **BUG-233.** The historical installer loot table in `ProjectWAR-SQL` (blob `f47afab4`) has 3,172 rows and none for quest 514. Its only chapter-zero PvE entries for career line 1 in bag types 2–4 are tier 4. The Release audit still finds all three Nursery equipment pools empty.
- One stray row places `Soul of Oswin Breitenbach` (6455) in zone 60 on objective 1536, which
  belongs to public quest 332. Not a Gunbad quest; left alone.
- The Order-side dwarf NPCs at the entrance (`creature_protos` entries in the 2000xxx range, plus
  `Drugni Deepblade`, `Monira Grimgold`, `Oathbearer Stormguard`) appear nowhere in the capture
  and look like Return of Reckoning additions. They were not removed — that is a content
  decision, not a level correction.
- BUG-058's painted-area work (Gunbad's eight pieces resolving one area row) is unchanged.
- **BUG-073.** Portal jump id 629156888, reported as refusing entry, has no `zone_jumps` row and
  appears in none of the 88 distinct client jump ids across the capture set. `F_ZONEJUMP` now logs
  the zone and pin coordinates of an unknown id, so the next report locates the portal instead of
  inviting a guessed destination row.
- **The Squig Nursery respawns as clusters.** The monstrous squigs are placed with small squigs
  around them, and the capture confirms it: reducing INSTANCE_GUNBAD_PART1/PART2 to one record per
  object id gives 40 distinct monstrous squigs (Deathspewin' 38630, Warchargin' 38629, Spikestabba
  38631) and 169 small squigs (Swarmin' Lit'l Squig 38628 and its Squigling form), and 13 of the 40
  bigs carry one to five smalls within 300 units at separations of 37-280. The database placement
  already matches -- 11 of the 30 objective-2301 rows have a 2302 row within 300 units -- so no
  position was changed.

  What was wrong was the timing. Objective 2301 "Monstrous Squigs" got `RespawnSeconds` 15 in
  migration 44; objective 2302 "Swarmin' Lit'l Squig" was left on the flat ten-minute dungeon
  default, so a cleared pack came back with the big squig alone and its swarm ten minutes behind.
  Migration 50 puts 2302 on 15 seconds too, so a pack returns together. Both values were set at the
  user's direction and are not capture-derived.

  The timers remain per-creature and independent -- a shared interval, not a linked cluster that
  waits for every member to die before respawning any of them. In practice a pack dies within a few
  seconds, so it returns within a few seconds. Strict lockstep would need a cluster grouping key,
  which nothing in `pquest_spawns` records.
