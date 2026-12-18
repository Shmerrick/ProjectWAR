# Native LOS generation

ProjectWAR's `LosBuilder` generates OCC files from extracted client Figleaf metadata,
terrain, fixture placements, NIF meshes and water XML. `WarZone64.dll` consumes the
result for server LOS queries.

Since December 16 it generates **all 223 Figleaf zones**, and the output reproduces the
prebuilt files fixture by fixture. The three differences are listed under
[comparison with the prebuilt files](#comparison-with-the-prebuilt-files), and the captures
from the live server support the generated floors as well as the prebuilt ones. The other 26
prebuilt files are 32-byte headers with no geometry, for zones the client has no source for.
See the [canonical client-source finding](https://github.com/Shmerrick/WAR-RE-Toolkit/blob/main/RE_FINDINGS/world/native_los_20260914.md)
for the September assets, hashes and validation.

## Generate and verify

Use Visual Studio x64 MSBuild against `LosBuilder/LosBuilder.csproj`, with
`/p:Configuration=Release /p:Platform=x64` (.NET Framework 4.8).

```powershell
bin/Release/LosBuilder.exe generate --input-root C:/Users/Admin/Downloads/myps --output-root C:/temp/los --zone 280
bin/Release/LosBuilder.exe inspect --input-bin C:/temp/los/280.bin
bin/Release/LosBuilder.exe compare --left-bin deps/los/280.bin --right-bin C:/temp/los/280.bin
```

Each zone requires `terrain.pcx`, `offset.pcx`, `sector.dat`, `nifs.csv`,
`fixtures.csv` and `water.xml`; `holemap.pcx` is optional. An authored empty
`WaterSystem` is allowed. Missing water is an error and no prebuilt water is copied.
Existing output requires `--overwrite`; replacement is atomic per zone.
Generation exit 0 means every requested zone succeeded; exit 2 reports incomplete
coverage. `compare` now returns 0 only for byte-identical files, 2 for differences.
Inspection/structural similarity does not establish retail parity.

`PROJECTWAR_GENERATE_LOS=1` and `PROJECTWAR_EXTRACTED_ROOT` enable generation during
WorldServer builds; optional `PROJECTWAR_LOS_ZONE=280` limits it to one zone. That
explicit build path passes `--overwrite`. Default builds retain prebuilt LOS.
Use an isolated output folder to review a partial generation set before deployment.

```powershell
pwsh -File tools/validation/Test-LosBuilder.ps1 -AssetDbRoot C:/Users/Admin/Downloads/myps/assetdb -WorkRoot C:/temp/los-checks
py -3 tools/validation/verify_native_los.py --dll WorldServer/WarZone64.dll --los-root C:/temp/los --scratch-root C:/temp/los-checks --zone 280 --output C:/temp/los-checks/runtime.json
```

The Python check requires Windows x64/Python 3 and writes synthetic test fixtures
only below the scratch root. `--validate-all` structurally checks every OCC file
in the output folder; repeat `--zone` to select native runtime probes.

## Fixture orientation

A fixture's collision vertex is placed as

```
world  = translation + mirrorY( R(axis', angle) · (scale · v) )
stored = (65535 − world.X, world.Y, world.Z)
```

where `R` is the fixtures.csv `3D Angle` about `(−X, Y, Z)` of its `3D Axis` columns, and
`mirrorY` negates Y after rotating. With no 3D axis, the `A` column (degrees) turns the
model about Z by −A. NIF space and zone space differ in the handedness of Y. Until December 16 the
generator mirrored nothing and used the axis as written. That reflected every fixture through its own origin,
which was BUG-004. The "~16-unit Y error" was this reflection, seen on small props.

The rule fits every fixed-orientation fixture in the prebuilt files exactly: zone 1 has 2,923
of 2,923, 1,209 of them on tilted axes, and zone 280 has 77 of 77. Two cases need more:

- **A fixed NIF heading.** When nifs.csv gives a model `MinAngle` equal to a non-zero
  `MaxAngle`, that heading turns the model before the instance rotation; the instance rows do
  not include it. Only 296 client fixtures have one: Bastion Stair's 112 `em_sewer_candles`
  (334°) in zone 168, 13 bolt throwers in zone 201 and some non-colliding dust effects.
  The prebuilt files turn every candle by it.
- **A heading range** (`MinAngle` below `MaxAngle`, 239,008 fixtures, mostly foliage and
  rocks). The editor resolved the random heading into the instance's own angle. The generator
  applies it once. The prebuilt files apply it and then undo it, leaving these props unturned.
  That cannot be the client's behaviour: it would render every randomly turned tree unturned,
  which defeats the feature. Only the old tool's output disagrees.

## Collision selection

Mythic's fixture NIFs carry collision hulls under a node named `collidee`, beside a `visible`
branch. `CollisionSelector` takes:

- **static collision**: every shape under `collidee`, except a subtree named exactly `nopick`
  and except door nodes. `or_torch01`'s `nopick01` hull does collide.
- **doors**: a node named `door001`–`door008` is door *n*. All of its shapes, hull and visible
  leaves alike, are written as surface *n* (`(n << 24) | fixture id`), which
  `SetFixtureVisible` hides while the door is open. The number comes from the node name,
  not file order. Doors above 8 never open, and their hulls fold into static collision; no
  DoorId in the world database names one.
- **nothing** from a NIF without `collidee`: occluders, effects and decals. The visible mesh is
  never substituted.

A fixture collides when its own fixtures.csv `Collide` value is non-zero; 213 rows set 0
over a non-zero NIF default. `vfx_*` effect models never collide, though some carry
placeholder boxes. When `figleaf.db` names a separate collision model (`or_hut01` →
`or_hut01_collision`), its hulls replace the static collision. Those models carry no door
nodes, so doors still come from the source model. A fixture whose NIF the client lacks is
skipped and logged; 125 fixtures in ten zones fall in this group, and the prebuilt files lack
every one of them. The skip and the `vfx_` rule are what let the eleven zones that used to fail
now generate.

## Comparison with the prebuilt files

Comparing every fixture and door surface across all 223 zones by triangle count and by
position within one unit:

| Result | Fixture surfaces |
|---|---:|
| Identical | 136,718 |
| Differs only by the heading-range turn above | 158,618 |
| Uses the client's `_collision` model, prebuilt used the source model | 701 |
| Missing from, or extra to, the generated files | 0 |

Taking the redirected model is deliberate: `figleaf.db` is the client's own statement of which
model collides. All 750 doors that the database can open and the prebuilt files support are present as
surfaces, including Bastion Stair's: zone 160 fixture 4042 has doors 1–6, and zones 161, 162 and 168 have
doors up to 7. The other 223 DoorIds in the database point at nothing in either set, and most
do not decode to a door number at all.

**The captures support the generated floors as well as the prebuilt ones.** For each creature that the live server
placed (`F_CREATE_MONSTER` frames, minus the `S_PLAYER_INITTED` atlas shift), the test asks
whether collision lies within 40 units below it:

| Captured positions | Prebuilt | Generated (Dec 16) | Generated (Sept) |
|---|---:|---:|---:|
| Bastion Stair, 1,601 in nine segments | 1,601 | 1,601 | 894 |
| Mount Gunbad, 7,834 in five segments | 6,105 | 6,105 | 867 |

All 223 generated files pass `verify_native_los.py --validate-all`, including zone 160, whose
prebuilt file stores solid fixture 16 as two runs. Generation is byte-for-byte repeatable.

The other chunks were compared too. Terrain heights and the holemap are identical in all 223
zones. Water matches within one unit in the 129 zones that have it; in the other 94 the prebuilt
file carries an empty water chunk and the generated one none, which loads the same. The region
chunk matches in 221 zones. In the other two the prebuilt file is wrong and the generated one
matches `zone_infos`: zone 198 (Sigmar's Hammer) gives region 198 instead of 7, and zone 199
(Tomb Kings North Scenery) carries zone 198's offsets instead of (196608, 1425408).

**Open-world floors.** The same floor test over every capture that could be placed (143,264
creature positions) picks out creatures standing more than 40 units above the terrain, which must
stand on an object. Both sets have an object under 12,218 of them. 119 stand on collision only the
generated files have, 115 of them on heading-range rocks, cliffs and ledges (`tk_z_rock03`,
`de_sh_rock03`, `de_id_cliff`, ...). 4 stand on collision only the prebuilt files have, each on a
single prop or tree. 3,405 have nothing under them in either set, which is unexplained.

**The client's own line-of-sight verdicts.** While a target is selected the client sends
`F_PLAYER_INFO` (0x18) about once a second, and its fifth payload byte is the client's verdict from
its own geometry: 96 in sight, 32 out of sight (`CombatHandlers.F_PLAYER_INFO`). The captures hold
224,355 of them, beside the player's `F_PLAYER_STATE2` (0x62) position and the target's
`F_OBJECT_STATE` (0x09) position, both zone-local. `score_los_client_verdicts.py` turns each report
into the server's own `LOSHit` query (both ends +72, terrain and normal test on) through
`WarZone64.dll`. Positions go stale as both sides move, so it scores only reports whose two
positions arrived within 50 frames of the report:

| Reports | Generated agrees | Prebuilt agrees | Sets disagree | Client sides with generated | with prebuilt |
|---:|---:|---:|---:|---:|---:|
| 2,557 | 2,502 (97.8%) | 2,477 (96.9%) | 31 | 28 | 3 |

The direction holds at every limit tried: 5 of 6 at 10 frames, 53 of 65 at 100, and 206 of 325
with no limit at all, where stale positions make both sets miss about one report in five. In
two of the 28, our database spawns a creature exactly where the captured target stood, and the
prebuilt files block the line with a mis-turned object: `he_siege_chariot01` in Avelorn and
`he_el_tree01_var01` in Ellyrion. Both spots are in
`tools/playtest/plans/los-audit-spots.json`, which [`LosClientTester`](../../LosClientTester/README.md)
visits in the live client. There the client's own verdicts arrive with exact positions
(`.losaudit`, logged by `WorldServer/Managers/LosAudit.cs` to `logs/LOS_AUDIT_*.log`), so they are not
subject to the stale-position limit above.
Results, scripts and hashes are kept under
`%LOCALAPPDATA%/ProjectWAR/Evidence/2026-12-16-los-generation/`.

## Deployment

The generated set is published as the `los-data-v1` release: `los.zip`, 739 MB, holding the 223
zone files, `SHA256SUMS` and a README. It was produced by `LosBuilder` at c9630394 from the
1.4.8 client extraction, and regenerating zones 1, 160, 198 and 203 at that commit gives the same
hashes. It is a download rather than a commit because the set would add about 1.9 GB to the
repository history every time it changes.

Extract it to `deps/los-generated/` (gitignored). The WorldServer build copies `deps/los` to
`bin/<Configuration>/los`, minus every zone the release replaces, and then the release files.
The 26 header-only placeholders that have no client source therefore still come from
`deps/los`. Without the release the build uses the prebuilt set alone, as before.

`PROJECTWAR_GENERATE_LOS=1` with `PROJECTWAR_EXTRACTED_ROOT` still regenerates on build. It runs
after both copies and overwrites the zones it generates, so a run limited by
`PROJECTWAR_LOS_ZONE` keeps the rest.

`Test-LosRelease.ps1` checks the result in the Full suite. When `deps/los-generated/SHA256SUMS`
exists, every file it lists must be in `bin/Release/los` byte for byte. It then scores
`bin/Release/los` against the client's verdicts above and requires 97.5% with the release
installed, or 96.5% without it; `-CompareRoot deps/los` adds the head-to-head count.
`Test-GeneratedLos.ps1` generates zones 60 and 160–169 and verifies them natively.

To publish a new version, regenerate every zone, rerun both tests, and release it under a new
tag such as `los-data-v2` rather than replacing `los.zip` in place, so that a checkout keeps
matching the data it was tested with. Then update the tag in the root README.

## Runtime DLL (December 16, 2026)

The previous `WarZone64.dll` was committed in 2018 (`b9f77c58`) with no source change. Fired
the same server-style rays (`SegmentIntersect`, terrain and normal tests on, zone preloaded,
72 units above the ground at both ends) through it and through a fresh build of the unchanged
source: 21,000 rays over zones 1, 26, 60, 160, 201, 280 and 412 agreed on 20,992, and all
1,675 geometry hits named the same fixture. The committed binary is that source.
The rays, the three DLLs and the scripts are kept under
`%LOCALAPPDATA%/ProjectWAR/Evidence/2026-12-16-native-los/ray-comparison/`.

The rebuilt DLL agrees on every geometry hit and differs only on 73 rays, all in zone 280,
all from clear to blocked by terrain. Zone 280 has no holemap. The old `Pin` indexed the empty
holemap buffer anyway, so whatever memory it read decided whether terrain counted as a hole;
that is also why two builds of the same source disagreed on 8 rays. **99 of the 223 deployed
zones with terrain have no holemap**, so terrain LOS in those zones was undefined behaviour.
The rebuild treats a missing holemap as no holes. It also:

- returns success from the first `LoadZone` call (the old one returned false, so a first query
  reported `NotLoaded`; the server masked this by preloading in `Occlusion.EnsureZoneLoaded`);
- removes a `printf` that wrote one line to WorldServer's console for every terrain sample of
  every non-vertical LOS query, about 220,000 lines for those 21,000 rays;
- bounds zone ids, terrain edges and empty collision/water chunks, opens files read-only, and
  frees zones completely on unload.

The prebuilt zone 160 (Bastion Stair) stores solid fixture 16 as two triangle runs (12 and
5,168 triangles). Both still block; only the native fixture count differs, so
`Test-NativeLos.ps1` skips that zone. The generated file does not have this problem.

Remaining limits: fixtures are posed statically, LOD0 is always used, and water material is
chosen by name. Zone 280's generated water has 4 shared vertices and 2 triangles, against 6
vertices and 2 triangles in the prebuilt file. The extents are equal, but that does not make the files byte-identical.

[OCC format and historical comparisons](occ-re-notes.md).
