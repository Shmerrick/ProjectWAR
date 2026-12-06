# Tomb of the Vulture Lord trap animations

The extracted 1.4.8 client supplies the animation events. Under
`C:\Users\Admin\Downloads\myps\art\nifs\fixtures`, the KFM gives the model,
event code, keyframe file and index. The matching KF contains the named sequences.
The reader follows the local NifSkope schema in
`D:\Repos\nifskope\build\docsys\kfmxml\kfm.xml` (Kfm, Animation and Transition).
It consumed all 23 fixture KFM files to their footers and recovered 93 event records.

| Fixture stem | Client evidence | Server change |
|---|---|---|
| `qi_tk_darttrap01` | Event 0 is static. Events 1–8 and 9–16 select the eight clockwise and counterclockwise phases. KF sequence names begin at offsets 0x489 and 0x15C9 respectively. | Rotate within the trap's current direction and send one state per step. The southern trap near world X 339469 now starts at the captured state 1. |
| `vfx_tk_traproom_fire` | KF names `IN`, `LOOP`, `OUT` at 0x1CF, 0x79E, 0xBEA. KFM events and indices are 0, 1, 2. | Broadcast each transition once. Subsequent damage checks during LOOP leave the visual running. |
| `qi_tk_pendulum02_swing01` | KFM events 4 and 5 select KF sequences named `5swingLeft` and `5swingRight` at 0xA76 and 0x1063. | Remove redundant broadcasts and retain the state when the instance updates a pendulum so later observers receive it in the spawn packet. |

The toolkit capture `TOMB OF THE VULTURE LORD DOK LVL 40 RR 100 PQ HALL OF AWAKENING.log.txt.gz`
contains adjacent dart trap spawns in `F_CREATE_STATIC` packets 7571 and 7573. Both use
display 7471 and the same X; the northern placement carries state 9 and the southern one state 1.
Client `data/gamedata/objects.csv` row ID 7471 names `qi_tk_dartTrap01`.
The placement comparison uses zone 179's coordinate conversion documented in the
[dungeon handoff](2026-09-05-gunbad-and-lotd.md).

To inspect a fixture, run:

```powershell
.\tools\validation\Read-FixtureAnimationEvents.ps1 'C:\Users\Admin\Downloads\myps\art\nifs\fixtures\qi_tk_darttrap01.kfm'
```

The runtime regression drives two complete rotations in each direction with an observer,
checks the idle state, and checks the three fire packets over an activation cycle.
It also checks that a pendulum update retains the state used for a later spawn.
The isolated client playtest reached Norsca on a newly created character. The server
denied that session's GM teleport to zone 179, so the trap room was never visible.
In-client visual acceptance for BUG-220 remains open, including entry into a trap room
mid-cycle. Trigger timing and damage require separate gameplay evidence.
