# LOS release and the in-client LOS tester, December 16–17

Branch `feature/los-client-tester`, [PR #193](https://github.com/Shmerrick/ProjectWAR/pull/193).
The PR is open and should stay **unmerged until one full in-client run passes**. That run has not
happened yet.

## Where things stand

| Item | State |
|---|---|
| Native LOS generator fix and data | Merged earlier: PRs #185 and #187–#191, then PR #192 (cd6307f3). Released as [`los-data-v1`](../los/README.md#deployment). |
| Generated vs legacy LOS | Offline, the generated set beats the legacy set: of the 31 reports where the two disagree, the client sides with generated more often. The in-client run is what confirms it in game. |
| `LosClientTester.exe` | Builds warning-free. `--check-stack` **passes**. The full client run has **not completed**: each attempt stopped on the character-creation screens (see below). |
| Server changes on the branch | `.losaudit` GM command and `LOS_AUDIT_*.log`. Console `.exit` now works in all four services (BUG-264). The Launcher skips a stdin byte-order mark. |
| Validation | `Invoke-AllValidation.ps1 -Build`: 25/25 pass with no warnings, at b3f97ca4. The later commits touch only `LosClientTester/`. |

## Rules the user set for this work

- **Testing is automated, by tools in this repository that the user runs themselves.** Claude does not
  drive the game client or take over the desktop. Auto mode also blocks Claude from starting
  `LosClientTester.exe --run`. Claude reads the report folder afterwards and fixes what it shows.
- **Never use port 8000 or an occupied port.** 8000 is the user's own website (scheduled task
  MortalAtlasHost), and the user runs other servers too. The tester uses its own port block, which
  starts at `PortBase` = 26000 and is described in the [tester README](../../LosClientTester/README.md#ports).
- **No firewall prompts.** The test services start with `PROJECTWAR_LOOPBACK_ONLY=1`, so every
  listener binds 127.0.0.1. The port watchdog fails a run if anything listens on another address.
- Publish under the user's name, with no AI attribution trailers in commits or PRs.

## What the tester does

1. Restores a private MySQL from the repository dumps and migrations. The MySQL has networking off and
   uses shared memory.
2. Copies the Release build and moves every port into the test block.
3. Starts the four services, then signs in through the Launcher and starts the game client.
   - The client is a copy in `%LOCALAPPDATA%`.
   - Its window is 1600x900, with a compatibility flag that stops Windows scaling it for high-DPI
     displays.
4. Drives the client from Windows OCR screenshots of the game window only. It creates a Squig Herder,
   enters Norsca and turns on `.invincible` and `.losaudit`. At the seven spots in
   `tools/playtest/plans/los-audit-spots.json` it teleports and Tab-targets while turning.
5. Replays every logged LOS check through `WarZone64.dll`, once against `deps/los` and once against
   `deps/los-generated`.
   - The run passes when all four hold:
     - there are at least 20 reports;
     - the replay matches the server;
     - generated scores at least as well as legacy;
     - the port watchdog did not fire.

Reports go to `%LOCALAPPDATA%\ProjectWAR\LosClientAudits\<id>`. Each report holds the log, the step
log, screenshots, server logs and the verdict.

## Client-run failures found and fixed, in order

| Symptom the user reported | Cause | Fix (commit) |
|---|---|---|
| Random Name click opened the Face list | The button was read while the panel was still sliding in. | A click target must be in the same place on two frames in a row (6cd2a5e3). |
| Windows Firewall prompt for every server on every run | Listeners bound 0.0.0.0, and each run's copy of the servers is a new path. | Loopback-only listeners, enforced by the watchdog (6b611aab). |
| Stuck after DONE, so it never reached Play | Windows OCR straightened text it judged tilted (−12° and −8.4° on the character screen) and reported word boxes in that rotated space. DONE read 120 px off. | Rotate word centres back by `OcrResult.TextAngle` (e551c215). Checked against every saved frame. |
| Window not centred; sometimes it never got into the game | The window was moved once, to the top-left corner, but the client moves its own window between screens. A click with no effect was never noticed. | f8fd5ef8: centre the window before every capture; check each click; repeat it up to three times, re-rolling the name if DONE is refused; save the last 8 frames on any failure or Stop. |

f8fd5ef8 compiles but **has not been run in the client**. One 14:24 run on December 17 stopped after
the race click with no evidence of why. The build at that time saved no frames on a stall.
f8fd5ef8 adds those frames.

## Next session

1. Ask the user to run **Start test** in `bin\Release\LosClientTester.exe`, after rebuilding if
   `bin\Release` predates f8fd5ef8.
2. If the run stops, read the newest report folder:
   - `tester.log`;
   - `vision.jsonl`;
   - `recent-step*.png`, the last 8 frames;
   - the "still waiting … Screen shows:" lines.

   Fix from that evidence. To check OCR offline, run `WindowsOcr.Read`/`Find` against the saved PNGs;
   a small console program that references `LosClientTester.exe` is enough.
3. Once a run passes:
   - record its verdict in `docs/los/README.md` and in the December LOS item of
     `docs/PLAYTEST_CHECKLIST.md`;
   - then merge PR #193.
   - If generated LOS wins in the client too, the next step is making `deps/los-generated` the
     default LOS source.

## Not done, deliberately

- The PowerShell route, `tools/playtest/Invoke-LocalVision.ps1` and its siblings, still exists. It
  received small fixes on this branch, but the C# tester replaces it for LOS work.
- Free memory at least `MinFreeMemoryGb` (24 GB) is required. WorldServer ran out of memory once while
  the user's Unreal build was running.
