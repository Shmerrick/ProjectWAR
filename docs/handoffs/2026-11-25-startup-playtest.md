# Startup and client playtest checkpoint

Changes are in the working tree on `RESTART`.

## Reproduced and rechecked

- Imported all three base databases and migrations 00–13 into disposable MySQL on port 43316. Started the four copied Release services through ServerLauncher's startup workflow. The normal Release stack was excluded from this test because its startup resets campaign state.
- New-account registration reported success before the queued insert landed. An immediate login failed with “Invalid User / Pass.” The disposable AccountCacher log recorded “Failed to reload account record” after password verification. Creation now inserts synchronously and reloads the assigned ID. Fresh registration followed immediately by login passed twice after the repair.
- The launcher now accepts `PROJECTWAR_CLIENT_ROOT`. In the final run it started the copied 1.4.8 build 573, displayed the ProjectWAR realm, and entered Sturmvall in Norsca as the new character Jukdir. The server log and character row confirmed the login. Selecting a beginner help icon opened “Action Bar” with a populated description. This verifies the login tip path of BUG-028. Other tip triggers remain untested.
- ServerLauncher now waits for WorldServer's per-process ready event after realm initialization. The final paired builds started and shut down through the launcher. Release/x64 built without warnings and all 20 automated checks passed. Final validation logs are under `%TEMP%/ProjectWAR-validation-20261125-005159`.
- The working tree also corrects the world database provider selection and removes explicit password, login-hash and token values from several authentication log messages. Mixed database providers were not exercised.

## Resume point

The stopped test installation, test harness sources, logs and screenshot `verified-beginner-tip.png` are under `%TEMP%/WAR-boot-2c982ac3a5584a2a8710d8aeaeb0e341`. The MySQL data directory is `data`, copied binaries are under `Release`, and the copied game is under `client`. A `Release/Launcher/finish-test.flag` marks the paused GUI session. Keep this fixture on loopback and use its own database port.

## Resumed test on port 18000

The website held loopback port 8000 throughout the test. With the rebuilt launcher and LauncherServer on 18000, a new account registered and immediately logged in. The copied game client reached LobbyServer. Both launcher login modes also read an alternate port of 18001 in a configuration check. The installed game launcher was backed up and updated. The isolated services shut down after testing. Release/x64 built without warnings and all 20 checks passed.

The running toolkit viewer fetched item 2005091 through its API proxy, returned model 8334 and icon 30312, and delivered a PNG showing the purple talisman. The disposable database had zero bots, so the equipped-slot display and BUG-217 gear-save test remain pending. The remaining combat, economy and dungeon sessions are in [the playtest checklist](../PLAYTEST_CHECKLIST.md). The earlier icon work is recorded in [the icon handoff](2026-11-25-bot-editor-icons.md).
