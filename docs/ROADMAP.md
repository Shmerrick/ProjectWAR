# ProjectWAR Roadmap

The project goal is a faithful 1.4.8 server: where the client, the official captures and this
repository disagree, the client wins ([order of authority](../AGENTS.md#baseline-repository-rules)).
This file turns that goal into an ordered list of milestones so each session starts from the
same priorities instead of from the latest request.

**Status: proposed 2026-12-16, awaiting the owner's confirmation of the order.** Facts and counts
below come from [STATUS.md](STATUS.md) and `tools/validation/Get-BugTrackerSummary.ps1` on that
date. Update a milestone's line when its exit condition changes; do not add milestones without
the owner.

## How to use it

- Work on the lowest-numbered milestone that can make progress. If it cannot, say which
  milestone is waiting on what, and move to the next one. "Blocked" names a milestone and the
  thing it waits for; it is never a reason to stop the session.
- Tooling (test runners, vision, agents) is in scope only when it shortens a milestone below.
- A milestone is done when its exit condition is met and recorded in STATUS.md, not when code
  merges.

## Milestones

### M1. Clear the client-retest backlog

90 tracker rows are fixed in code but unconfirmed in the client (Retest), and 34 are In
Progress. Retest grows faster than it shrinks, so every new fix lands on an unverified base.

- Work through [PLAYTEST_CHECKLIST.md](PLAYTEST_CHECKLIST.md) and move each Retest row to
  Resolved or back to Open with what was seen.
- Give each In Progress row a next step or return it to Open.
- **Exit:** Retest under 20, every In Progress row has a written next step.
- **Needs:** the owner in the client. Agents prepare sessions and record results.

### M2. Normal dungeons playable end to end

Bastion Stair and Mount Gunbad pass headless checks for all 19 Normal public quests, but no
rendered run has finished a dungeon ([evidence and limits](DUNGEON_DIFFICULTY.md)).

- One rendered Normal run of each dungeon, including boss fights, chests and rewards.
- One live multi-client party run of the [Gunbad scenarios](../tools/playtest/PARTY.md). So far
  these have passed only synthetic replays.
- **Exit:** both runs recorded with evidence under `%LOCALAPPDATA%/ProjectWAR/Evidence/`.
- **Needs:** a client that reaches the world (Direct3D did on December 13; the DXVK crash is
  open) and, for the party run, separate desktops with staged characters.

### M3. Land the native line-of-sight work

LOS generation in `LosBuilder` matches the shipped files for zone 280 only. A further
1,050 lines of September work (Niflib static geometry, `Test-LosBuilder.ps1`,
`verify_native_los.py`, a handoff note) were never committed; they are now preserved on the
`codex/native-los-20260914` branch, based on a September 9 commit.

- Rebase onto `main`, review, build, and merge through a pull request.
- **Exit:** merged, and `Test-LosBuilder.ps1` runs in the Full suite.
- **Done December 16, 2026.** Merged with a rebuilt runtime DLL; `Test-LosBuilder.ps1` and
  `Test-NativeLos.ps1` run in the Full suite. See [the LOS guide](los/README.md#runtime-dll-december-16-2026).
  Deploying generated LOS data was not part of M3. On December 16 the generator was fixed
  to place and select collision as the prebuilt files do (BUG-004, BUG-006), and all 223 zones
  now generate. The generated set ships as the `los-data-v1` release download rather than a
  commit to `deps/los`, and scores closer than the prebuilt set to the client's own
  line-of-sight reports; the in-game check is in the [playtest checklist](PLAYTEST_CHECKLIST.md#december-additions).
  See [deployment](los/README.md#deployment).

### M4. Known open blockers

- BUG-041: missing zone-area bitmaps (blocks area-based influence and PQ bounds).
- BUG-134: unearnable Horse and Scorpion glyphs.
- BUG-219: lobby framing.
- BUG-262: intro camera obstructions after the realm-start change.
- **Exit:** each resolved or documented as not reproducible from client evidence.

### M5. Hard and Nightmare dungeon modes

Specified in [DUNGEON_DIFFICULTY.md](DUNGEON_DIFFICULTY.md) and
[CREATURE_LEVEL_SCALING.md](CREATURE_LEVEL_SCALING.md); not implemented, with open design
decisions. Starts after M2, because difficulty scaling on an unverified Normal run multiplies
the unknowns.

## Ongoing

- Database fidelity: the measured queue in [DATABASE_FIDELITY_PLAN.md](DATABASE_FIDELITY_PLAN.md).
- Security alerts on `main`: address Dependabot findings when they appear.
