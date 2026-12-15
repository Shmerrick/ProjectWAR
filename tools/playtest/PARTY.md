# Networked dungeon playtests

Each character runs in its own foreground WAR window on a separate Windows PC or VM. Each worker reads its own screen with local English Windows OCR and sends keyboard and mouse input to that window. Workers synchronize through an SMB directory. The playtest loop makes no model calls.

## Run the Nursery entrance test

1. Put the same revision of `tools/playtest` on each machine. Use Windows PowerShell 5.1 with English OCR installed. Give each machine a distinct computer name and each worker read/write access to the same shared directory. Keep its desktop unlocked and visible.
2. Log distinct same-realm characters into the same test server. Start ungrouped, in Mount Gunbad, facing the Nursery portal within a short forward walk. Close chat input and other dialogs. The preset expects the zone name at upper right, party frames at left, and the invitation dialog near the center. Adjust the fractional screen regions in a copy of the scenario if your HUD differs.
3. On one machine, from the checkout, create a run. Use the actual character names in party order. The first character sends the invitations.

   ~~~powershell
   $run = .\tools\playtest\New-PartyPlaytest.ps1 -SharedRoot '\\QA-PC\WARTests' -Characters Thorgrim,Alrika,Borin -Roles Tank,Healer,Damage
   $run
   ~~~

4. On every machine, set `$run` to that same printed UNC path and run the worker with its local character name. Keep a single WAR process on each desktop.

   ~~~powershell
   .\tools\playtest\Join-PartyPlaytest.ps1 -Run $run -Character Thorgrim -Game (Get-Process WAR)
   ~~~

The workers confirm their own names and staging zone, invite each guest in turn, confirm party frames, walk forward for 1.2 seconds and check the Nursery zone and party frames on every screen. Each phase waits for the entire roster. A missing worker or unmatched screen condition fails the run within the configured timeout (default 300 seconds per phase).

## Run the Foul Mouf combat smoke test

Stage an existing party within targeting and ability range of Foul Mouf in the Stage III public quest **The Squig Nursery** in Mount Gunbad. This is a separate test from the Gunbad Nursery portal. Face the tank toward Foul Mouf so one Tab selects him. Assign one tank and bind hotbar key 1 to an appropriate offensive ability for tank and damage characters and a friendly heal for the healer. The preset looks for party names in the left 35% of the screen and the selected target in the upper 35%, between 35% and 75% of the screen width. Keep those regions separate when adapting the preset to your HUD. Create a fresh run, then join from each desktop as above.

~~~powershell
$run = .\tools\playtest\New-PartyPlaytest.ps1 -SharedRoot '\\QA-PC\WARTests' -Characters Thorgrim,Alrika,Borin -Roles Tank,Healer,Damage -Scenario .\tools\playtest\plans\gunbad-combat.json
~~~

Damage workers assist only after the tank sees Foul Mouf. The healer selects the tank through the party frame. After every worker confirms its target, each presses its ability key once and checks that the target remains visible. A pass covers target selection and input dispatch. Damage, healing amounts, boss death, shared credit and loot require additional observable assertions.

## Read or reproduce a result

Open `result.json` in the run directory for the verdict and run mode. A failure records the first reporting character, phase and reason. Match roster indices in `manifest.json` to each phase's `evidence-N/vision.jsonl` and screenshots. After a failure, restage the characters and create a fresh run. Preserve failed runs for comparison.

Run the following from the checkout for the lightweight regression. It starts independent PowerShell workers, generates synthetic HUD frames and exercises the actual OCR path. It covers a delayed join, party formation, one guest missing the destination, three combat roles, and a healer with the tank visible only in the party list. It prints the evidence paths.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/playtest/Test-PartyPlaytest.ps1
~~~

For captured HUD replay, create a run with `-Replay` and join each worker with `-FramesDirectory <character-recording>`. Supply PNGs sorted by filename under `phase-01`, `phase-02`, and so on. Each successful step consumes its matching frame. Phases in which a slot is idle need no frames for that slot.

Scenario references include the extracted client's `ea_playermenu/source/playermenuwindow.lua` (invite and follow), `ea_battlegrouphud/source/battlegrouphud.lua` (assist), and `easystem_dialogmanager/source/dialogs.lua` (group invitation). The portal and encounter are documented from `INSTANCE_GUNBAD_PART1`, including encounter frames 59671–59673 and 64502–64520 and entrance frames 65811/65823/65880. [Mount Gunbad](../../docs/MOUNT_GUNBAD.md) · [Dungeon difficulty and portal replay](../../docs/DUNGEON_DIFFICULTY.md)
