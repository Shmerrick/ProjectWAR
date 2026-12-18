# LOS client tester

`bin\Release\LosClientTester.exe` tests the server's line of sight against the real 1.4.8 client, with no
operator. It runs one throwaway copy of the server, logs the client in, plays it by reading the screen,
and reports PASS or FAIL. It is built with the solution.

## What a run does

1. **Checks first.** It refuses to start if any test port is taken or reserved by Windows, less than 24 GB
   of memory is free, or WAR is already running. It stops anything a crashed earlier run left behind,
   matching only processes that run from its own `ProjectWAR-losaudit-*` work folders.
2. **Database.** It restores a disposable MySQL from `Database\war_*.sql`, `war_world.7z` and every
   numbered migration, using shared memory only, with no TCP port. Then it adds a GM account, `losaudit`.
   Your Release databases are never opened.
3. **Server.** It copies `bin\Release` to `%TEMP%\ProjectWAR-losaudit-<id>` and moves every port to the test
   block. It starts AccountCacher, LauncherServer, LobbyServer and WorldServer in order.
4. **Client.** It uses a private copy of the client at `%LOCALAPPDATA%\ProjectWAR\TestClient`, copied once
   from `ClientSource`, which is never written to. That copy is marked DPI-aware and sized 1600x900. The
   launcher signs in, and Windows OCR then drives the game:
   - creates an Orc and enters Norsca;
   - turns on `.losaudit`;
   - teleports to each spot in `tools\playtest\plans\los-audit-spots.json`;
   - cycles Tab targets while turning.

   For every target the client sends its own LOS verdict, and WorldServer writes it to `logs\LOS_AUDIT_*.log`
   beside its own answer (`WorldServer/Managers/LosAudit.cs`).
5. **Cleanup and scoring.** It closes the client and stops each service with `.exit`, which is the normal
   save-and-shutdown. Then it stops MySQL and replays every report through `WarZone64.dll` on
   `deps\los`, the prebuilt set, and on `deps\los-generated`.

It **passes** only if all of these hold:
- at least `MinReports` distinct reports arrived;
- the replay reproduces the server's own logged answer for every report, which proves the replay matches
  the server;
- the generated set agrees with the client at least as often as the prebuilt set;
- no test process touched a port outside the block.

## Ports

The default `PortBase` of 26000 gives this block:

| Use | Port |
|---|---|
| RPC clients | 26000–26010 |
| RPC | 26800 |
| World | 27300 |
| Launcher | 28000 |
| Lobby | 28048 |
| Patch | 28080 |
| APIs | 29932–29933 |

A watchdog checks every process started from the work folder or the test client, twice a second. If any
of them listens on, or connects over loopback to, a port outside the block (8000, the standard 8048, a
server you already run), it closes the client and fails the run. Change `PortBase` if something of yours
uses the block.

The services start with `PROJECTWAR_LOOPBACK_ONLY=1`, so the game listeners bind 127.0.0.1, as the RPC
listeners already did. Windows Firewall only asks about programs that listen on the network. Each run's
server copy lives at a new path, so without this every run would stop at a permission prompt. No firewall
rule is needed. The watchdog also fails the run if any test process listens on anything but loopback.

## Using it

- **Start test** takes the desktop for 10–15 minutes. Leave the mouse and keyboard alone.
  **Ctrl+Shift+F12** stops it from anywhere, and cleanup still runs.
- **Check stack only** runs steps 1–3 and the cleanup without the client, so it does not need the desktop.
- **Open report** opens `%LOCALAPPDATA%\ProjectWAR\LosClientAudits\<id>`. That folder holds:
  - `tester.log`;
  - `summary.txt` and `summary.json`;
  - `vision.jsonl`, one line per step, with its click point and attempt number;
  - frames for key steps, and `recent-step*.png`, the last 8 frames, saved whenever a run fails or is
    stopped;
  - `server-logs\`;
  - `port-violation.txt`, if the watchdog fired.

### How the client is driven

- The game window is centred in the work area before every capture, because the client moves its own
  window when it changes screens.
- A click waits until its target is in the same place on two frames in a row, because screens slide in.
- Word positions are rotated back by the angle Windows OCR reports. It straightens text it judges
  tilted, and the character screen reads −8° to −12°.
- A click is checked. If the next step's screen has not appeared ten seconds later, the click is
  repeated, up to three times. A refused DONE goes back to Random Name and rolls a new name.
- A wait longer than 15 seconds writes the text it can see on screen to the log.

For Task Scheduler there are two headless modes. `LosClientTester.exe --run` runs the full test with the
saved settings, and `--check-stack` runs the stack check. Both exit 0 on a pass and 1 on a failure.
While a headless run is going, its log is written live to `%LOCALAPPDATA%\ProjectWAR\LosClientTester\last-run.log`.

Status and history are in [the December 17 handoff](../docs/handoffs/2026-12-17-los-client-tester.md).
No full client run has passed yet.

Settings are kept in `%LOCALAPPDATA%\ProjectWAR\LosClientTester\settings.xml`.

## Needs

- MySQL Server 8.x (found from the running MySQL service, or set `MySqlBin`).
- 7-Zip.
- The English Windows OCR language, which an English Windows install already has.
- The 1.4.8 client.
- `deps\los-generated` from the `los-data-v1` release, for the head-to-head comparison.
