# Bot editor icons and repository checks

BUG-150 affected the item search, item detail and equipment responses. All three now
look up the item's model in the extracted client's `data/gamedata/objects.csv`. Row 8336
maps model 8334 to icon 30312. Line 6253 of
`interface/default/eatemplate_icons/source/icons.xml` maps that icon to
`Textures/tk_soultalisman_intelligence.dds`.

The toolkit's `apps/warclient/Services/BotEditorApiClient.cs` advertises PNG, and
`Services/ServerRPC.cs` passes through the response bytes. WorldServer now uses
the existing `ClientDataMatrix/Services/DdsImage.cs` decoder to serve PNG at the
same URL.

The regression check returned 4111 on the previous build for a test item with entry 1
and model 8334. On the repaired build both entry 1 and entry 70000 returned 30312.
A loopback request for icon 30312 decoded as a 64×64 PNG. Icon 65535 returned HTTP 404.
Visual acceptance in the toolkit editor remains on the [playtest checklist](../PLAYTEST_CHECKLIST.md).

The [setup guide](../../README.md) now includes migration 13 in the fresh-install sequence.
The Release world health audit found 419 area rows with zero missing influence tracks.
Thirteen zones with public quests lack a PQ map, affecting 38 quest definitions.
The [zone area tools](../../tools/pqarea/README.md) document which boundaries have
been reconstructed and how those estimates were evaluated.
