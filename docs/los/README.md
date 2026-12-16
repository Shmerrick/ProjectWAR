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
pwsh -File tools/validation/Test-LosBuilder.ps1 -AssetDbRoot C:/Users/Admin/Downloads/myps/assetdb -BuildRoot C:/temp/los-checks
python tools/validation/verify_native_los.py --dll bin/Release/WarZone64.dll --los-root C:/temp/los --scratch-root C:/temp/los-checks --zone 280 --output C:/temp/los-checks/runtime.json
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

The latest CSV/comparison tests and native water-over-hole/zero-length follow-up
still require final validation. Work is uncommitted on the isolated branch
`codex/native-los-20260914`; generated data and DLLs are not deployed.
The [resume checkpoint](https://github.com/Shmerrick/WAR-RE-Toolkit/blob/main/docs/checkpoints/2026-09-15-native-los.md) records exact paths and outstanding work.

Static pose, invisibility-based collision selection, current LOD selection,
water material-name heuristics and dynamic door/instance handling remain limits.
The remaining zone-280 vertex difference is unresolved; do not attribute it to
minor floating-point error without further evidence. Its generated water now has
4 shared vertices and 2 triangles, versus 6 vertices and 2 triangles in the
prebuilt file; equal extents do not imply byte identity.

[OCC format and historical comparisons](occ-re-notes.md).
