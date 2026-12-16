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
Results, scripts and hashes are kept under
`%LOCALAPPDATA%/ProjectWAR/Evidence/2026-12-16-los-generation/`.

## Deployment

`deps/los` is still the prebuilt set, and a default build copies it to `bin/<Configuration>/los`.
To run the server on generated data, build WorldServer with `PROJECTWAR_GENERATE_LOS=1` and
`PROJECTWAR_EXTRACTED_ROOT` pointing at the extracted client. This copies the prebuilt set
first and then overwrites the zones it generates, so the 26 placeholders and a run limited by
`PROJECTWAR_LOS_ZONE` keep the rest. Before December 16 this path deleted the folder first.
A later default build copies the prebuilt files back. Replacing the committed set is a
separate decision: it adds about 1.9 GB to the repository history.

`Test-GeneratedLos.ps1` generates zones 60 and 160–169 and verifies them natively in the
Full suite.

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
