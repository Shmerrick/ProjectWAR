# Native LOS generation

ProjectWAR's `LosBuilder` generates OCC files from extracted client Figleaf metadata,
terrain, fixture placements, NIF meshes and water XML. `WarZone64.dll` consumes the
result for server LOS queries.

The September 14–15 candidate generates **212 of 223 Figleaf zones**, up from 79.
The 226 source folders include three zones without Figleaf metadata; eleven other
zones fail on missing references. See the [canonical client-source finding](https://github.com/Shmerrick/WAR-RE-Toolkit/blob/main/RE_FINDINGS/world/native_los_20260914.md)
for exact assets, hashes, coverage, validation and unresolved interpretation limits.
Prebuilt OCC files are comparisons, not retail ground truth.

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

## Candidate status

All 8,218 client NIFs and 50,229 shapes passed static-read/index/finite-vertex checks.
All 212 outputs passed source terrain/hole/water-coordinate comparisons and OCC
structural checks. Native checks covered seven real zones, 195 blocked rays,
7 clear rays and 80 height probes, including 44 water hits. Synthetic tests cover
load, visibility, missing optional chunks, terrain holes and water coordinates.

The September work landed on `main` on December 16, 2026, after the outstanding checks
from the [resume checkpoint](https://github.com/Shmerrick/WAR-RE-Toolkit/blob/main/docs/checkpoints/2026-09-15-native-los.md)
were rerun on the merged tree: the generator checks passed 8,218 NIFs and 50,229 shapes
(84,263,090 assertions), all 212 generated outputs passed structural validation, and the
rebuilt DLL passed the synthetic tests and all seven real-zone probes against them. The full
suite now runs `Test-LosBuilder.ps1` and `Test-NativeLos.ps1`.

**Generated data is not deployed.** The server still loads the prebuilt `bin/Release/los`
files. Only the runtime changed: `WorldServer/WarZone64.dll` is rebuilt from `WarZone/`.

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
`Test-NativeLos.ps1` skips that zone. 26 prebuilt files lack a collision chunk entirely and are
not probed.

Static pose, invisibility-based collision selection, current LOD selection,
water material-name heuristics and dynamic door/instance handling remain limits.
The remaining zone-280 vertex difference is unresolved; do not attribute it to
minor floating-point error without further evidence. Its generated water now has
4 shared vertices and 2 triangles, versus 6 vertices and 2 triangles in the
prebuilt file; equal extents do not imply byte identity.

[OCC format and historical comparisons](occ-re-notes.md).
