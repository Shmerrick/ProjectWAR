# Trail of Carnage flame triggers

The 1.4.8 client names displays 205 and 207 `vfx_FIRE_house_small` and
`vfx_FIRE_house_huge` in `data/gamedata/objects.csv`. Retail spawned static
objects with state 0 to light the trails. The trigger was the individual
Ragekeeper kill during Stage II of PQ 329.

## Capture evidence

Both files are under `WAR-RE-Toolkit/libs/protocolservices/Packet Logs/`.
Packet ordinals include both directions, as in `Read-OfficialPackets.ps1`.

| Capture | Packet sequence |
|---|---|
| `BASTION STAIR - LEFT WING DOK LVL 40 RR 100 PQ TRAIL OF CARNAGE.log.txt.gz` | Objective updates 3686, 4792 and 5831 credit the Ragekeepers. Each death produces a skull message and 31 fixtures, beginning at 3688, 4794 and 5848. The first central chamber fires appear at 5917, before the Stage III announcement at 5926. |
| `bastion_stairs.txt.gz` | The three cave groups begin at 12997, 13987 and 14864. The last two caves are killed in reverse order. Chamber fixtures appear at 14968 before Stage III at 15052. Cave fires are still visible after the quest completion message at 15505. |

Across the two captures there are 93 distinct cave placements and 91 in the
central chamber. Each placement uses the recorded coordinates, heading, display
and spawn fields. Region-owned objects allow players entering range later to see
the current fires. The quest releases them on failure, reset or disposal.

## Release data and verification

Objective 2281 requests three kills of creature 2000685. Its three stage spawns
and their counterparts in `creature_spawns` identify the caves by home position.
The cell loader excludes the 114 old zone-160 fire rows in GUID ranges
260138–260196 and 2067934–2067992, restricted to displays 205 and 207.

`Test-PublicQuestData.ps1` starts at Stage II using Release data, exercises
an alternate kill order, crosses into Stage III, and checks failure and restart.
It serializes every fire for a later observer and compares the sorted payloads
with the retail fixtures after skipping the locally assigned object ID.
Visual confirmation in a running 1.4.8 client remains open.

## Arena Challenges prerequisite

`bastion_stairs.txt.gz` frame 9456 lists “Complete Arena Challenges” under
Stage I of Trail of Carnage. In the left-wing capture, 271, 1742 and 2350
announce three challenges under PQ 501. Frames 2755–2791 update both quests.
Before migration 14, Release attached objectives 1518, 1520, 1521, 100042
and 100043 to 329 and had no objectives under 501.

Migration 14 restores the three playable arena waves under 501. Each instance of
Trail of Carnage owns its arena progress and sends both quest IDs to an arriving
observer. The extracted client tracker refreshes its objective list from
`GetActiveObjectivesData()` in `interface/default/ea_objectivetrackers/source/publicquesttrackerwindow.lua`.

| Progress in `bastion_stairs.txt.gz` | Evidence |
|---|---|
| Twelve Bloodherd Ungor or Gor kills open the arena | Death and objective-update pairs from 9614–9619 through 10390–10396. Frame 9456 gives the two parent targets, 12 beastmen and 3 challenges. |
| Ten Bloodherd Champions | Monster spawns 10432–10459. Stage announcement 10462. Parent credit 11414. |
| Four Khornegor Champions and Grakhaz Bloodtusk | Spawns 11463–11477. Grakhaz dies at 11638 and credits the same objective at 11643. Parent credit 11802. |
| Krakthar | Spawn 11846, stage announcement 11848, death 12180 and final parent credit 12186. Stage II appears at 12292. |

The new spawn keys retain their capture frame numbers. Obsolete wave spawns
are inactive. The 14 matching fixed population rows were already disabled in Release.
`Test-PublicQuestData.ps1` also runs from Stage I through all three waves and
all three keepers in one quest instance. It compares the four opening stage-info
payloads with retail, checks parent and child progress packets, and verifies the
184 fires appear by Stage III. This run uses the server's kill-credit handler and
an in-memory packet recipient. Combat AI and the rendered tracker await a client playtest.
