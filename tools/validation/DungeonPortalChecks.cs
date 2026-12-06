using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using Common;
using FrameWork;
using MySql.Data.MySqlClient;
using WorldServer.Managers;
using Opcodes = WorldServer.NetWork.Opcodes;
using WorldServer.NetWork.Handler;
using WorldServer.Services.World;
using WorldServer.World.Abilities;
using WorldServer.World.Abilities.Buffs;
using WorldServer.World.Abilities.Components;
using WorldServer.World.Map;
using WorldServer.World.Objects;
using WorldServer.World.Objects.Instances;

internal static partial class PublicQuestDataChecks
{
    // Use Release world settings for range cleanup, and keep membership
    // statistics in the fixture process.
    private sealed class PortalStatisticsStore : RealProxy
    {
        private readonly MySqlConnection _connection;
        public PortalStatisticsStore(MySqlConnection connection) : base(typeof(IObjectDatabase)) { _connection = connection; }
        public override IMessage Invoke(IMessage message)
        {
            var call = (IMethodCallMessage)message;
            if (call.MethodName == "SelectAllObjects")
            {
                var type = ((MethodInfo)call.MethodBase).GetGenericArguments().Single();
                object rows;
                if (type == typeof(World_Settings)) rows = Read<World_Settings>(_connection, "SELECT * FROM world_settings");
                else if (type == typeof(Instance_Info)) rows = Read<Instance_Info>(_connection, "SELECT * FROM instance_infos");
                else if (type == typeof(Instance_Object)) rows = Read<Instance_Object>(_connection, "SELECT * FROM instance_objects");
                else if (type == typeof(Instance_Spawn)) rows = Read<Instance_Spawn>(_connection, "SELECT * FROM instance_creature_spawns");
                else throw new InvalidOperationException("Unexpected portal table " + type.Name);
                return new ReturnMessage(rows, null, 0, call.LogicalCallContext, call);
            }
            if (call.MethodName == "ForceSave" ||
                (call.MethodName == "AddObject" || call.MethodName == "SaveObject") &&
                (call.Args[0] is Instances_Statistics || call.Args[0] is Instance_Lockouts))
                return new ReturnMessage(call.MethodName == "AddObject" ? (object)true : null, null, 0, call.LogicalCallContext, call);
            throw new InvalidOperationException("Unexpected portal database call " + call.MethodName);
        }
    }

    private sealed class PortalMap
    {
        public Instance Copy;
        public ZoneMgr Zone;
        public List<RegionMgr.ObjectAdd> Transfers = new List<RegionMgr.ObjectAdd>();
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public PortalMap(Zone_Info zone, Instance_Info info, ushort id, byte realm)
        {
            var region = (RegionMgr)FormatterServices.GetUninitializedObject(typeof(RegionMgr));
            region.RegionId = (ushort)zone.Region;
            region.ZonesInfo = new List<Zone_Info> { zone };
            region.Cells = new CellMgr[RegionMgr.MaxCellID, RegionMgr.MaxCellID];
            region.LoadSpawns();
            typeof(RegionMgr).GetField("_objectsToAdd", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(region, Transfers);
            Zone = (ZoneMgr)FormatterServices.GetUninitializedObject(typeof(ZoneMgr));
            Zone.ZoneId = zone.ZoneId; Zone.Info = zone; Zone.Region = region;
            Zone.Players = new List<Player>();
            region.Objects = new WorldServer.World.Objects.Object[RegionMgr.MaxObjects];
            typeof(RegionMgr).GetField("_zonesLock", Private).SetValue(region, new object());
            typeof(RegionMgr).GetField("_zonesMgr", Private).SetValue(region, new List<ZoneMgr> { Zone });
            typeof(RegionMgr).GetField("_players", Private).SetValue(region, new List<Player>());
            typeof(RegionMgr).GetField("_playerSnapshot", Private).SetValue(region, Array.AsReadOnly(new Player[0]));
            typeof(RegionMgr).GetField("_activeObjects", Private).SetValue(region, new HashSet<WorldServer.World.Objects.Object>());
            typeof(RegionMgr).GetField("_objectsToRemove", Private).SetValue(region, new List<RegionMgr.ObjectRemove>());
            Copy = (Instance)FormatterServices.GetUninitializedObject(typeof(Instance));
            Copy.ID = id; Copy.Region = region; Copy.Info = info; Copy.ZoneID = zone.ZoneId;
            Copy.Players = new List<Player>();
            typeof(Instance).GetField("Realm").SetValue(Copy, realm);
            typeof(Instance).GetField("<ClientRegionInstanceId>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(Copy, (ushort)(id + 1));
        }
    }

    private static void CheckGunbadPortals(MySqlConnection connection)
    {
        // INSTANCE_GUNBAD_PART1: request/switch/init frames 65811/65823/65880
        // and 71401/71404/71467 (Nursery), 278849/278874/278931 and
        // 286780/286784/286846 (Barracks). Retail instance numbers are session-specific.
        ZoneService._Zone_Info = Read<Zone_Info>(connection, "SELECT * FROM zone_infos WHERE ZoneId BETWEEN 60 AND 66");
        InstanceService._InstanceInfo = Read<Instance_Info>(connection, "SELECT * FROM instance_infos WHERE ZoneID BETWEEN 60 AND 66")
            .ToDictionary(i => (uint)i.ZoneID);
        InstanceService._InstanceBossSpawns = Read<Instance_Boss_Spawn>(connection, "SELECT * FROM instance_boss_spawns WHERE InstanceID=60")
            .GroupBy(b => (uint)b.InstanceID).ToDictionary(g => g.Key, g => g.ToList());
        ZoneService.Zone_Jumps = Read<Zone_jump>(connection, "SELECT Entry, ZoneId AS ZoneID, WorldX, WorldY, WorldZ, WorldO, Enabled, Type, InstanceID FROM zone_jumps WHERE Entry IN (62915688,66061544,62915752,62915816,69207272,62915880,68158760)")
            .ToDictionary(j => j.Entry);
        typeof(Player).Assembly.GetType("WorldServer.Program").GetField("Rm").SetValue(null, new Realm { Name = "Fixture" });
        WorldMgr.Database = (IObjectDatabase)new PortalStatisticsStore(connection).GetTransparentProxy();
        WorldMgr.WorldSettingsMgr = new WorldServer.World.WorldSettings.WorldSettingsMgr();
        var exitProto = Read<GameObject_proto>(connection, "SELECT * FROM gameobject_protos WHERE Entry=98878").Single();
        GameObjectService.GameObjectProtos[exitProto.Entry] = exitProto;
        WorldMgr.LoadScripts(false);
        GameObjectService.GameObjectLoots[exitProto.Entry] = Read<GameObject_loot>(connection,
            "SELECT * FROM gameobject_loots WHERE Entry=98878");
        foreach (byte realm in new byte[] {1,2})
        {
            WorldMgr.InstanceMgr = new InstanceMgr();
            InstanceService._InstanceStatistics = new Dictionary<string, Instances_Statistics>();
            var copies = (Dictionary<ushort, Instance>)typeof(InstanceMgr).GetField("_instances", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(WorldMgr.InstanceMgr);
            var cave = new PortalMap(ZoneService.GetZone_Info(60), InstanceService._InstanceInfo[60], (ushort)(241 + realm), realm);
            CheckGunbadGroupRespawns(connection, cave);
            copies.Add(cave.Copy.ID, cave.Copy);
            var lair = new PortalMap(ZoneService.GetZone_Info(65), InstanceService._InstanceInfo[65], 2065, 0);
            copies.Add(lair.Copy.ID, lair.Copy);
            var underRank = CreateDungeonPlayer(cave.Zone, realm == 1);
            underRank._Value.Level = 18;
            lair.Copy.Players.Add(underRank);
            ExpectPortalRefusal(underRank, 62915880, lair);
            if (!OutgoingPackets(underRank).Any(p => System.Text.Encoding.ASCII.GetString(p.ToArray()).Contains("rank 19")))
                throw new Exception("Squig Boss portal failed to report the minimum rank");
            int beforeRank19 = OutgoingPackets(underRank).Count;
            underRank._Value.Level = 19;
            lair.Copy.EncounterInProgress = true;
            ExpectPortalRefusal(underRank, 62915880, lair);
            if (!OutgoingPackets(underRank).Skip(beforeRank19).Any(p =>
                System.Text.Encoding.ASCII.GetString(p.ToArray()).Contains("Encounter in progress")))
                throw new Exception("Rank 19 failed to reach the encounter check");
            Console.WriteLine("PASS: " + underRank.Realm + " Gunbad Squig Boss rank refusal");
            lair.Copy.EncounterInProgress = false;
            PreparePortalPlayer(underRank);
            TraversePortal(underRank, 62915880, lair);
            TraversePortal(underRank, 68158760, cave);
            TraversePortal(underRank, 62915880, lair);
            UseBossExit(underRank, cave, RunWingDeathScript(connection, lair));
            Console.WriteLine("PASS: " + underRank.Realm + " Gunbad Squig Boss portal round trip");
            foreach (ushort zone in new ushort[] {63,64,66})
            {
                var boss = new PortalMap(ZoneService.GetZone_Info(zone), InstanceService._InstanceInfo[zone], (ushort)(2000 + zone), 0);
                copies.Add(boss.Copy.ID, boss.Copy);
                var player = CreateDungeonPlayer(cave.Zone, realm == 1);
                PreparePortalPlayer(player);
                cave.Copy.Players.Add(player);
                boss.Copy.Players.Add(player); // A member returning to an existing boss copy.
                for (uint id = 100; id < 105; id++)
                    boss.Copy.Players.Add(CreateDungeonPlayer(boss.Zone, realm == 1, id));
                uint entrance = zone == 63 ? 62915688u : zone == 64 ? 62915752u : 62915816u;
                var visitor = CreateDungeonPlayer(cave.Zone, realm == 1, 106);
                var party = new Group();
                party.Initialize(player, visitor);
                ExpectPortalRefusal(visitor, entrance, boss);
                boss.Copy.EncounterInProgress = true;
                ExpectPortalRefusal(player, entrance, boss);
                boss.Copy.EncounterInProgress = false;
                TraversePortal(player, entrance, boss);
                if (boss.Copy.Players.Count != 6) throw new Exception("Re-entry changed the full boss roster");
                var returnPortal = RunWingDeathScript(connection, boss);
                if (zone == 64)
                {
                    UseBossExit(player, cave, returnPortal);
                }
                else
                    TraversePortal(player, zone == 63 ? 66061544u : 69207272u, cave);
                Console.WriteLine("PASS: " + player.Realm + " Gunbad portal round trip through zone " + zone);
            }
        }
    }

    private sealed class RecoverySaveStore : RealProxy
    {
        private readonly Action<Character_value> _onSave;
        public RecoverySaveStore(Action<Character_value> onSave) : base(typeof(IObjectDatabase)) { _onSave = onSave; }

        public override IMessage Invoke(IMessage message)
        {
            var call = (IMethodCallMessage)message;
            if (call.MethodName != "SaveObject" || !(call.Args[0] is Character_value))
                throw new InvalidOperationException("Unexpected cold login database call " + call.MethodName);
            _onSave((Character_value)call.Args[0]);
            return new ReturnMessage(null, null, 0, call.LogicalCallContext, call);
        }
    }

    private static void CheckDungeonColdLogins(MySqlConnection connection)
    {
        ushort[] dungeons = {60, 63, 64, 65, 66, 160, 163, 164, 165, 166};
        ZoneService._Zone_Info = Read<Zone_Info>(connection, "SELECT * FROM zone_infos");
        InstanceService.LoadInstance_Info();
        ZoneService.Zone_Jumps = Read<Zone_jump>(connection,
            "SELECT Entry, ZoneId AS ZoneID, WorldX, WorldY, WorldZ, WorldO, Enabled, Type, InstanceID FROM zone_jumps")
            .ToDictionary(j => j.Entry);
        var respawns = Read<Zone_Respawn>(connection, "SELECT * FROM zone_respawns WHERE ZoneID IN (161,162) ORDER BY RespawnID");
        typeof(ZoneService).GetField("_zoneRespawns", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, respawns);
        foreach (byte realm in new byte[] {1, 2})
        {
            ushort capital = realm == 1 ? (ushort)162 : (ushort)161;
            var zone = ZoneService.GetZone_Info(capital);
            var map = new PortalMap(zone, null, 1, realm);
            var respawn = respawns.First(r => r.ZoneID == capital && r.Realm == realm);
            WorldMgr._Regions.Add(map.Zone.Region);
            var previousDatabase = CharMgr.Database;
            try
            {
                foreach (ushort dungeon in dungeons)
                {
                    var player = CreateDungeonPlayer(map.Zone, realm == 1);
                    player.ClearZone();
                    player._Value.ZoneId = dungeon;
                    player._Value.RegionId = ZoneService.GetZone_Info(dungeon).Region;
                    int saves = 0;
                    CharMgr.Database = (IObjectDatabase)new RecoverySaveStore(value =>
                    {
                        if (value != player._Value || value.ZoneId != capital || value.RegionId != zone.Region ||
                            value.WorldX != (zone.OffX << 12) + respawn.PinX || value.WorldY != (zone.OffY << 12) + respawn.PinY ||
                            value.WorldZ != respawn.PinZ || value.WorldO != respawn.WorldO || map.Transfers.Count != 0)
                            throw new Exception("Incorrect saved recovery position or late save from zone " + dungeon);
                        saves++;
                    }).GetTransparentProxy();
                    MovementHandlers.F_INIT_PLAYER(player.Client, new PacketIn(new byte[0], 0, 0));
                    if (saves != 1 || map.Transfers.Count != 1 || map.Transfers[0].Obj != player || map.Transfers[0].ZoneId != capital)
                        throw new Exception("Cold login from zone " + dungeon + " failed to save and queue the player once");
                    map.Transfers.Clear();
                }
            }
            finally
            {
                CharMgr.Database = previousDatabase;
                WorldMgr._Regions.Remove(map.Zone.Region);
            }
            Console.WriteLine("PASS: cold login from ten dungeon zones saves and queues realm " + realm + " in capital " + capital);
        }
        CheckDungeonRespawns(connection);
        CheckBastionPortals(connection);
        CheckOtherInstancePlacements(connection);
    }

    private static void CheckOtherInstancePlacements(MySqlConnection connection)
    {
        GameObjectService.GameObjectSpawns = Read<GameObject_spawn>(connection,
            "SELECT * FROM gameobject_spawns WHERE Guid IN (258490,258492)").ToDictionary(s => s.Guid);
        foreach (var proto in Read<GameObject_proto>(connection, "SELECT * FROM gameobject_protos WHERE Entry IN (100272,2000576)"))
            GameObjectService.GameObjectProtos[proto.Entry] = proto;
        foreach (ushort zone in new ushort[] { 176, 260 })
        {
            var map = new PortalMap(ZoneService.GetZone_Info(zone), InstanceService._InstanceInfo[zone], zone, 0);
            LoadPortalMapObjects(map);
            int expected = zone == 260 ? 2 : 1;
            var objects = map.Transfers.Select(t => t.Obj).OfType<InstanceObject>().ToList();
            if (objects.Count != expected) throw new Exception("Missing instance placements in zone " + zone);
            foreach (var obj in objects)
            {
                obj.OnLoad();
                if (obj.Spawn.WorldX != obj.Info.WorldX || obj.Spawn.WorldY != obj.Info.WorldY || obj.Entry != obj.Info.Entry)
                    throw new Exception("Instance placement did not retain its own position and entry");
            }
            if (zone != 260) continue;
            var cell = new CellMgr(map.Zone.Region, 0, 0);
            cell.Spawns = new Common.Database.World.Maps.CellSpawns(zone, 0, 0);
            foreach (var source in GameObjectService.GameObjectSpawns.Values)
            {
                source.Proto = GameObjectService.GetGameObjectProto(source.Entry);
                cell.Spawns.AddSpawn(source);
            }
            cell.Load();
            if (map.Transfers.Count(t => t.Obj.GetType() == typeof(GameObject)) != 2)
                throw new Exception("Lost Vale source placements at separate coordinates must still load");
        }
    }

    private static void LoadPortalMapObjects(PortalMap map)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Instance).GetField("_Objects", flags).SetValue(map.Copy, new List<GameObject>());
        typeof(Instance).GetMethod("LoadObjects", flags).Invoke(map.Copy, null);
    }

    private static void CheckBastionPortals(MySqlConnection connection)
    {
        InstanceService.LoadInstance_Creatures();
        uint[] entrances = {167782184,167782248,167782376,167772268};
        uint[] exits = {170923752,171972648,173020904,174063726};
        var bosses = Read<Instance_Boss_Spawn>(connection, "SELECT *,BossID AS bossId FROM instance_boss_spawns WHERE ZoneID BETWEEN 163 AND 166");
        // The packet check has no active player quests or quest-giver interactions.
        QuestService._CreatureStarter = new Dictionary<uint, List<Quest>>();
        QuestService._CreatureFinisher = new Dictionary<uint, List<Quest>>();
        InstanceService._InstanceBossSpawns = bosses.GroupBy(b => (uint)b.InstanceID).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var proto in Read<Creature_proto>(connection, "SELECT * FROM creature_protos WHERE Entry IN (SELECT Entry FROM instance_boss_spawns WHERE ZoneID BETWEEN 163 AND 166)"))
        {
            typeof(CreatureService).GetMethod("AssignProtoStates", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { proto });
            CreatureService.CreatureProtos[proto.Entry] = proto;
        }
        var outside = new PortalMap(ZoneService.GetZone_Info(103), null, 0, 0);
        WorldMgr._Regions.Add(outside.Zone.Region);
        try
        {
            foreach (byte realm in new byte[] {1, 2})
            {
                WorldMgr.InstanceMgr = new InstanceMgr();
                var copies = (Dictionary<ushort, Instance>)typeof(InstanceMgr).GetField("_instances", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(WorldMgr.InstanceMgr);
                var stair = new PortalMap(ZoneService.GetZone_Info(160), InstanceService._InstanceInfo[160], (ushort)(910 + realm), realm);
                copies.Add(stair.Copy.ID, stair.Copy);
                var player = CreateDungeonPlayer(outside.Zone, realm == 1);
                PreparePortalPlayer(player);
                TraversePortal(player, 108003624, stair);
                CheckBastionMailbox(connection, stair, player);
                for (int i = 0; i < entrances.Length; i++)
                {
                    ushort zone = (ushort)(163 + i);
                    var wing = new PortalMap(ZoneService.GetZone_Info(zone), InstanceService._InstanceInfo[zone], zone, 0);
                    copies.Add(wing.Copy.ID, wing.Copy);
                    wing.Copy.Players.Add(player);
                    TraversePortal(player, entrances[i], wing);
                    if (zone == 164)
                        CheckGroundTargetMarker(connection, player);
                    if (zone == 163 || zone == 164 || zone == 166)
                        CheckBastionGuards(connection, wing, player);
                    CheckBastionBoss(connection, wing, player, bosses.Single(b => b.ZoneID == zone));
                    ExpectPortalRefusal(player, exits[i], stair);
                    player.CbtInterface.Update(player.CbtInterface.CombatLeaveTime + 1);
                    TraversePortal(player, exits[i], stair);
                }
                TraversePortal(player, 168030760, outside);
                Console.WriteLine("PASS: realm " + realm + " Bastion Stair exterior and four wing portal round trips");
            }
        }
        finally { WorldMgr._Regions.Remove(outside.Zone.Region); }
    }

    private static void CheckGunbadGroupRespawns(MySqlConnection connection, PortalMap cave)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var rows = Read<Instance_Spawn>(connection, "SELECT * FROM instance_creature_spawns WHERE ZoneID=60 AND SpawnGroupID IN (11,12)");
        InstanceService._InstanceSpawns = new Dictionary<uint, List<Instance_Spawn>> { { 60, rows } };
        var proto = Read<Creature_proto>(connection, "SELECT * FROM creature_protos WHERE Entry=15626").Single();
        typeof(CreatureService).GetMethod("AssignProtoStates", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { proto });
        CreatureService.CreatureProtos[proto.Entry] = proto;
        var groups = new Dictionary<uint, List<InstanceSpawn>>();
        // Boss groups share the active combat list but do not have normal-spawn entries.
        var combat = new List<uint> {uint.MaxValue,11,12};
        var timers = new List<Respawn>();
        typeof(Instance).GetField("_Spawns", flags).SetValue(cave.Copy, groups);
        typeof(Instance).GetField("GroupsinCombat", flags).SetValue(cave.Copy, combat);
        typeof(Instance).GetField("Respawns", flags).SetValue(cave.Copy, timers);
        typeof(Instance).GetMethod("LoadSpawns", flags).Invoke(cave.Copy, null);
        var original = cave.Transfers.Select(t => (InstanceSpawn)t.Obj).ToList();
        if (original.Count != 2) throw new Exception("Expected one Gunbad guard in each timer fixture group");
        foreach (var mob in original)
        {
            mob.SetZone(cave.Zone);
            mob.Health = 0;
        }
        cave.Transfers.Clear();
        typeof(Instance).GetMethod("CheckCombatGroups", flags).Invoke(cave.Copy, null);
        if (timers.Count != 2 || !combat.SequenceEqual(new[] {uint.MaxValue}))
            throw new Exception("Dead groups were not scheduled once each");
        var check = typeof(Instance).GetMethod("CheckRespawns", flags);
        foreach (var timer in timers) timer.timer = long.MaxValue;
        check.Invoke(cave.Copy, null);
        if (cave.Transfers.Count != 0) throw new Exception("Gunbad guards respawned early");
        // A corpse can already have left the region before its replacement is due.
        original[0].ClearZone();
        foreach (var timer in timers) timer.timer = 0;
        check.Invoke(cave.Copy, null);
        check.Invoke(cave.Copy, null);
        if (timers.Count != 0 || cave.Transfers.Count != 2 ||
            !groups.Values.SelectMany(g => g).All(m => !original.Contains(m) && cave.Transfers.Any(t => t.Obj == m)))
            throw new Exception("Both expired groups must queue one replacement each in their own copy");
        foreach (var replacement in groups.Values.SelectMany(g => g))
        {
            replacement.SetZone(cave.Zone);
            replacement.OnLoad();
            if (replacement.IsDead || replacement.Health != replacement.TotalHealth)
                throw new Exception("Respawned Gunbad guard did not load at full health");
        }
        cave.Transfers.Clear();
        Console.WriteLine("PASS: two Gunbad groups respawn at full health once each after their timers expire");
    }

    private static void CheckBastionGuards(MySqlConnection connection, PortalMap wing, Player player)
    {
        ushort zone = wing.Zone.ZoneId;
        foreach (var proto in Read<Creature_proto>(connection, "SELECT * FROM creature_protos WHERE Entry IN (45088,2000695,2000696,2000697)"))
        {
            typeof(CreatureService).GetMethod("AssignProtoStates", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { proto });
            CreatureService.CreatureProtos[proto.Entry] = proto;
        }
        var privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(Instance).GetField("_Spawns", privateInstance).SetValue(wing.Copy, new Dictionary<uint, List<InstanceSpawn>>());
        typeof(Instance).GetMethod("LoadSpawns", privateInstance).Invoke(wing.Copy, null);
        HashSet<string> expected;
        int scale = 60, level = 40;
        if (zone == 163)
        {
            // Test-ArchiveRecovery independently links these rows to frames 2828-2851.
            var archive = Read<Creature_spawn>(connection,
                "SELECT WorldX,WorldY,WorldZ,WorldO FROM creature_spawns_unresolved WHERE ZoneId=163 AND Entry=2000689");
            expected = new HashSet<string>(archive.Select(s => string.Join(":", 1100, s.WorldX-8192, s.WorldY-139264, s.WorldZ, s.WorldO)));
            if (expected.Count != 24) throw new Exception("Expected 24 distinct recorded Bloodsnout placements");
            scale = 50;
            level = 33;
        }
        else if (zone == 164)
        {
            scale = 62;
            level = 34;
            expected = new HashSet<string> {
                // Lord Slaurith frames 548-566 in packet order, with the frame 169 atlas shift removed.
                "1108:38566:18088:14378:129", "1108:38398:18323:14378:868", "1108:38376:17800:14378:3604",
                "1108:38051:17585:14388:3697", "1108:38167:17907:14400:1538", "1108:37943:17279:14380:2719",
                "1108:37617:17661:14396:2036", "1108:37718:17294:14382:1672", "1108:37889:17641:14392:2647",
                "1108:37323:17550:14384:2036", "1108:37149:18310:14376:3718", "1108:37148:18763:14380:2536",
                "1108:37442:18564:14418:3379", "1108:37184:18148:14376:1144", "1108:37497:18813:14402:2070",
                "1108:38922:17535:14864:592", "1108:38854:17714:14864:2477", "1108:36615:17784:14864:364",
                "1108:36758:17586:14864:2145"
            };
        }
        else
        {
            expected = new HashSet<string> {
                // Var'Ithrok frames 490/492/494/611/613 and 1019/1021/1023.
                "1164:29765:29917:19286:11", "1164:29397:29919:19286:11", "1164:29598:28513:19286:19",
                "1164:33294:28349:19542:22", "1164:32210:28346:19542:22", "1222:32025:21511:22028:3982",
                "1222:33563:21485:22028:159", "1222:32770:21489:22028:11"
            };
        }
        var guards = wing.Transfers.Select(t => t.Obj).OfType<InstanceSpawn>().ToList();
        foreach (var guard in guards)
        {
            guard.SetZone(wing.Zone);
            guard.OnLoad();
            int before = OutgoingPackets(player).Count;
            guard.SendMeTo(player);
            var packet = OutgoingPackets(player).Skip(before).Single(p => p.Opcode == (byte)Opcodes.F_CREATE_MONSTER).ToArray();
            int x = (U16(packet, 11) << 16) + U16(packet, 13) - 8192;
            int y = (U16(packet, 15) << 16) + U16(packet, 17) - (ExpectedClientShiftY(zone) << 13);
            string key = string.Join(":", U16(packet, 21), x, y, U16(packet, 9), U16(packet, 7));
            if (!expected.Remove(key) || packet[23] != scale || packet[24] != level ||
                guard.WorldPosition.X != (wing.Zone.Info.OffX << 12) + x ||
                guard.WorldPosition.Y != (wing.Zone.Info.OffY << 12) + y)
                throw new Exception("Unexpected guard spawn in zone " + zone + ": " + key);
        }
        if (expected.Count != 0 || zone == 166 && Read<Creature_spawn>(connection,
            "SELECT Guid FROM creature_spawns WHERE ZoneID=166 AND Guid IN (1081730,1081731,1081732,1081733,1081734,1081735,1081736,1081737,1215739) AND Enabled=1").Count != 0)
            throw new Exception("Missing instance guard or duplicate ordinary spawn in zone " + zone);
        wing.Transfers.RemoveAll(t => t.Obj is InstanceSpawn);
        Console.WriteLine("PASS: " + player.Realm + " server and packet placement for " + guards.Count + " guards in zone " + zone);
    }

    private static void CheckBastionMailbox(MySqlConnection connection, PortalMap stair, Player player)
    {
        var source = Read<GameObject_spawn>(connection, "SELECT * FROM gameobject_spawns WHERE Guid=260410").Single();
        GameObjectService.GameObjectSpawns = new Dictionary<uint, GameObject_spawn> { { source.Guid, source } };
        GameObjectService.GameObjectProtos[44] = Read<GameObject_proto>(connection, "SELECT * FROM gameobject_protos WHERE Entry=44").Single();
        GameObjectService.GameObjectLoots[44] = Read<GameObject_loot>(connection, "SELECT * FROM gameobject_loots WHERE Entry=44");
        LoadPortalMapObjects(stair);
        var mailbox = stair.Transfers.Select(t => t.Obj).OfType<InstanceObject>().Single();
        stair.Transfers.RemoveAll(t => t.Obj == mailbox);
        var cell = new CellMgr(stair.Zone.Region, mailbox.XOffset, mailbox.YOffset);
        cell.Spawns = new Common.Database.World.Maps.CellSpawns(160, mailbox.XOffset, mailbox.YOffset);
        source.Proto = GameObjectService.GetGameObjectProto(source.Entry);
        cell.Spawns.AddSpawn(source);
        int queued = stair.Transfers.Count;
        cell.Load();
        if (stair.Transfers.Count != queued)
            throw new Exception("Cell loading queued a duplicate instance mailbox");
        mailbox.OnLoad();
        if (mailbox.Entry != 44 || !mailbox.Interactable || ReferenceEquals(source, mailbox.Spawn))
            throw new Exception("Instance mailbox must load as an independently placed, interactable mailbox");
        int before = OutgoingPackets(player).Count;
        mailbox.SendMeTo(player);
        byte[] packet = OutgoingPackets(player).Skip(before).Single(p => p.Opcode == (byte)Opcodes.F_CREATE_STATIC).ToArray();
        // Step of Hatred 2, frame 622, model through the end of the non-door packet.
        if (BitConverter.ToString(packet, 19) != "11-90-1E-42-00-00-00-00-00-00-04-00-00-00-00-64-9A-A9-D2-AB-00-00-00-00-07-4D-61-69-6C-62-6F-78-00")
            throw new Exception("Bastion mailbox differs from its captured static object packet");
        before = OutgoingPackets(player).Count;
        mailbox.SendInteract(player, new InteractMenu());
        if (OutgoingPackets(player).Skip(before).Count(p => p.Opcode == (byte)Opcodes.F_MAIL) != 4)
            throw new Exception("Interacting with the instance mailbox must open the player's mail and auction lists");
    }

    private static void CheckGroundTargetMarker(MySqlConnection connection, Player player)
    {
        var proto = Read<GameObject_proto>(connection, "SELECT * FROM gameobject_protos WHERE Entry=23").Single();
        GameObjectService.GameObjectLoots[23] = Read<GameObject_loot>(connection, "SELECT * FROM gameobject_loots WHERE Entry=23");
        var spawn = new GameObject_spawn();
        spawn.BuildFromProto(proto);
        spawn.ZoneId = 164;
        var zone = ZoneService.GetZone_Info(spawn.ZoneId);
        spawn.WorldX = (zone.OffX << 12) + 37759;
        spawn.WorldY = (zone.OffY << 12) + 17846;
        spawn.WorldZ = 14405;
        spawn.WorldO = 4053;
        var marker = new GameObject(spawn);
        int before = OutgoingPackets(player).Count;
        marker.SendMeTo(player);
        byte[] packet = OutgoingPackets(player).Skip(before).Single(p => p.Opcode == (byte)Opcodes.F_CREATE_STATIC).ToArray();
        // Named Slaurith recording, frame 1542, model and complete length-prefixed name.
        var name = System.Text.Encoding.ASCII.GetBytes("Combat and Career USE: Ground Target invisible");
        if (U16(packet, 19) != 863 || packet.Length != 91 || packet[43] != 46 ||
            !packet.Skip(44).Take(46).SequenceEqual(name) || packet[90] != 0)
            throw new Exception("Ground marker model or name differs from the recorded spawn");
    }

    private static void CheckBloodStomp(MySqlConnection connection, InstanceBossSpawn boss, Player player, string prefix)
    {
        var infos = Read<DBBuffInfo>(connection, "SELECT * FROM " + prefix + "buff_infos WHERE Entry IN (5092," +
            (ushort)GameBuffs.Unstoppable + ")");
        var immunity = new BuffInfo(infos.Single(r => r.Entry == (ushort)GameBuffs.Unstoppable));
        AbilityMgr.BuffInfos[immunity.Entry] = immunity;
        player.BuffInterface.Load();
        BuffEffectInvoker.LoadBuffCommands();
        var info = new BuffInfo(infos.Single(r => r.Entry == 5092));
        info.CommandInfo = Read<DBBuffCommandInfo>(connection, "SELECT * FROM " + prefix +
            "buff_commands WHERE Entry=5092 ORDER BY CommandID,CommandSequence").Select(r => new BuffCommandInfo(r)).ToList();
        int firstPacket = OutgoingPackets(player).Count;
        long start = TCPManager.GetTimeStampMS();
        player.BuffInterface.QueueBuff(new BuffQueueInfo(boss, boss.Level, info));
        player.BuffInterface.Update(TCPManager.GetTimeStampMS());
        var buff = player.BuffInterface.GetBuff(5092, boss);
        if (buff == null || buff.Duration != 4 || buff.BuffHasExpired || player.CrowdControlType != 16)
            throw new Exception("Blood Stomp failed to apply its four-second stun: " + prefix);
        var deadline = typeof(NewBuff).GetField("EndTime", BindingFlags.Instance | BindingFlags.NonPublic);
        long end = (long)deadline.GetValue(buff);
        if (end < start + 4000 || end > TCPManager.GetTimeStampMS() + 4000)
            throw new Exception("Blood Stomp scheduled the wrong expiry: " + prefix);
        System.Threading.Thread.Sleep(4100);
        player.BuffInterface.Update(TCPManager.GetTimeStampMS());
        if (!buff.BuffHasExpired || player.CrowdControlType != 0)
            throw new Exception("Blood Stomp failed to release its target: " + prefix);
        var effects = OutgoingPackets(player).Skip(firstPacket).Where(p => p.Opcode == (byte)Opcodes.F_CAST_PLAYER_EFFECT)
            .Select(p => p.ToArray()).Where(p => U16(p, 7) == 5092 && p[9] == 1).ToList();
        if (!effects.Select(p => p[11]).SequenceEqual(new byte[] { 1, 0 }))
            throw new Exception("Blood Stomp stun visual did not start and stop: " + prefix);
        Console.WriteLine("PASS: " + player.Realm + " Blood Stomp stunned and released its target after four seconds");
    }

    private static void CheckBastionBoss(MySqlConnection connection, PortalMap wing, Player player, Instance_Boss_Spawn row)
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(Instance).GetField("_BossSpawns", flags).SetValue(wing.Copy, new Dictionary<uint, List<InstanceBossSpawn>>());
        typeof(Instance).GetField("_Objects", flags).SetValue(wing.Copy, new List<GameObject>());
        typeof(Instance).GetMethod("LoadBossSpawns", flags).Invoke(wing.Copy, null);
        var boss = (InstanceBossSpawn)wing.Transfers.Single().Obj;
        wing.Transfers.Clear();
        boss.SetZone(wing.Zone);
        boss.OnLoad();
        // bastion_stairs.txt.gz: 17215, 47873, 71889 and 74956.
        int[][] spawns = { new[] {15944,1900,9008,4073,1250,75,34}, new[] {37726,19248,14378,2059,1255,85,36},
            new[] {29317,17688,9438,4084,1251,55,39}, new[] {32856,18278,22008,0,1244,82,40} };
        int[] expected = spawns[row.ZoneID - 163];
        int beforeSpawn = OutgoingPackets(player).Count;
        boss.SendMeTo(player);
        byte[] create = OutgoingPackets(player).Skip(beforeSpawn).Single(p => p.Opcode == (byte)Opcodes.F_CREATE_MONSTER).ToArray();
        int pinX = (U16(create, 11) << 16) + U16(create, 13) - 8192;
        int pinY = (U16(create, 15) << 16) + U16(create, 17) - (ExpectedClientShiftY(row.ZoneID) << 13);
        if (pinX != expected[0] || pinY != expected[1] || U16(create, 9) != expected[2] || U16(create, 7) != expected[3] ||
            U16(create, 21) != expected[4] || create[23] != expected[5] || create[24] != expected[6])
            throw new Exception("Loaded Bastion boss differs from the recorded spawn in zone " + row.ZoneID);
        player.WorldPosition.SetCoordsFrom(boss.WorldPosition);
        player.X = boss.X; player.Y = boss.Y; player.Z = boss.Z;
        if (boss.BossId != row.bossId || boss.Health < 2 || !WorldServer.World.Interfaces.CombatInterface.CanAttack(player, boss))
            throw new Exception("Unattackable or unidentified Bastion boss in zone " + row.ZoneID);
        boss.AiInterface.ProcessCombatStart(player);
        if (row.ZoneID == 163)
            CheckBloodStomp(connection, boss, player, player.Realm == GameData.Realms.REALMS_REALM_ORDER ? "" : "mythic_src_");
        if (!wing.Copy.EncounterInProgress || wing.Copy.CurrentBossId != row.bossId)
            throw new Exception("Bastion encounter failed to start for " + boss.Name);
        var member = CreateDungeonPlayer(wing.Zone, player.Realm == GameData.Realms.REALMS_REALM_ORDER, 401);
        member.InstanceID = player.InstanceID;
        var outsider = CreateDungeonPlayer(wing.Zone, member.Realm == GameData.Realms.REALMS_REALM_ORDER, 402);
        outsider.InstanceID = row.ZoneID + ":9999";
        Player._Players.AddRange(new[] {player, member, outsider});
        try
        {
            if (boss.ReceiveDamage(player, 1) || !boss.ReceiveDamage(player, boss.Health) || !boss.IsDead ||
                wing.Copy.EncounterInProgress || boss.ReceiveDamage(player, 1))
                throw new Exception("Bastion encounter failed to complete exactly once for " + boss.Name);
            long now = TCPManager.GetTimeStampMS();
            boss.EvtInterface.Update(now);
            boss.EvtInterface.Update(now + 5000);
            if (!wing.Copy.IsBossKilled(row.bossId) || !player.HasLockout(row.ZoneID, row.bossId) ||
                !member.HasLockout(row.ZoneID, row.bossId) || outsider.HasLockout(row.ZoneID, row.bossId))
                throw new Exception("Bastion boss lockout did not match instance membership for " + boss.Name);
        }
        finally
        {
            Player._Players.Remove(player);
            Player._Players.Remove(member);
            Player._Players.Remove(outsider);
        }
        Console.WriteLine("PASS: " + player.Realm + " started and defeated " + boss.Name + " through combat damage");
    }

    private static void CheckDungeonRespawns(MySqlConnection connection)
    {
        var rows = Read<Zone_Respawn>(connection,
            "SELECT * FROM zone_respawns WHERE ZoneID IN (60,160,163,164,165,166) ORDER BY RespawnID");
        var fatigue = BuffInfo.Convert(Read<DBBuffInfo>(connection, "SELECT * FROM buff_infos WHERE Entry=14025")).Single();
        AbilityMgr.BuffInfos[fatigue.Entry] = fatigue;
        ZoneService._Zone_Area = Read<Zone_Area>(connection, "SELECT * FROM zone_areas WHERE ZoneId=60")
            .GroupBy(a => (int)a.ZoneId).ToDictionary(g => g.Key, g => g.ToList());
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        typeof(ZoneService).GetField("_zoneRespawns", flags).SetValue(null, rows);
        typeof(ZoneService).GetField("_zoneRespawnDic", flags).SetValue(null,
            rows.GroupBy(r => r.ZoneID).ToDictionary(g => g.Key, g => g.ToList()));
        foreach (byte realm in new byte[] {1, 2})
        {
            var cave = new PortalMap(ZoneService.GetZone_Info(60), InstanceService._InstanceInfo[60], 1, realm);
            cave.Zone.ClientInfo = ClientFileMgr.GetZoneInfo(60);
            cave.Zone.Region.PublicQuests = new Dictionary<uint, WorldServer.World.Objects.PublicQuests.PublicQuest>();
            var player = CreateDungeonPlayer(cave.Zone, realm == 1);
            player.Client.State = (int)WorldServer.NetWork.eClientState.Playing;
            player.CurrentArea = ZoneService.GetZoneAreas(60).Single(a => a.AreaId == 31);
            foreach (var row in rows.Where(r => r.Realm == realm && r.ZoneID == 60))
            {
                player.X = row.PinX;
                player.Y = row.PinY;
                player.Z = row.PinZ;
                var chosen = WorldMgr.GetZoneRespawn(60, realm, player);
                if (chosen.ZoneId != 60 || (row.InZoneID == 0 &&
                    (chosen.X != (cave.Zone.Info.OffX << 12) + row.PinX ||
                     chosen.Y != (cave.Zone.Info.OffY << 12) + row.PinY || chosen.Z != row.PinZ)))
                    throw new Exception("Gunbad cave death selected the wrong map or checkpoint at row " + row.RespawnID);
            }
            // PART1 326292/326294: jump to a cave checkpoint followed by clearing the player's death.
            var checkpoint = rows.Single(r => r.Realm == realm && r.ZoneID == 60 && r.PinX == 31283);
            player.X = checkpoint.PinX + 40;
            player.Y = checkpoint.PinY;
            player.Z = checkpoint.PinZ;
            player.Health = 0;
            int before = OutgoingPackets(player).Count;
            player.RespawnPlayer();
            var replies = OutgoingPackets(player).Skip(before).ToList();
            int jump = replies.FindIndex(p => p.Opcode == (byte)Opcodes.F_PLAYER_JUMP);
            int clear = replies.FindIndex(p => p.Opcode == (byte)Opcodes.F_PLAYER_CLEAR_DEATH);
            if (player.IsDead || player.Health != player.TotalHealth || player.X != checkpoint.PinX ||
                player.Y != checkpoint.PinY || player.Z != checkpoint.PinZ || jump < 0 || clear <= jump)
                throw new Exception("Gunbad release failed to move and revive the player at the cave checkpoint");
            player.CurrentArea = null;
            var withoutArea = WorldMgr.GetZoneRespawn(60, realm, player);
            if (withoutArea.ZoneId != 60 || withoutArea.X != (cave.Zone.Info.OffX << 12) + checkpoint.PinX ||
                withoutArea.Y != (cave.Zone.Info.OffY << 12) + checkpoint.PinY || withoutArea.Z != checkpoint.PinZ)
                throw new Exception("Gunbad checkpoint changed when the area record was unavailable");
            var stairMap = new PortalMap(ZoneService.GetZone_Info(160), InstanceService._InstanceInfo[160], (ushort)(900 + realm), realm);
            stairMap.Zone.ClientInfo = ClientFileMgr.GetZoneInfo(160);
            WorldMgr.InstanceMgr = new InstanceMgr();
            var copies = (Dictionary<ushort, Instance>)typeof(InstanceMgr).GetField("_instances", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(WorldMgr.InstanceMgr);
            copies.Add(stairMap.Copy.ID, stairMap.Copy);
            foreach (var row in rows.Where(r => r.Realm == realm && r.ZoneID >= 160))
            {
                var room = row.ZoneID == 160 ? stairMap : new PortalMap(ZoneService.GetZone_Info((ushort)row.ZoneID),
                    InstanceService._InstanceInfo[(uint)row.ZoneID], 1, realm);
                var fallen = CreateDungeonPlayer(room.Zone, realm == 1);
                fallen.Client.State = (int)WorldServer.NetWork.eClientState.Playing;
                fallen.Health = 0;
                fallen.RespawnPlayer();
                var value = fallen._Value;
                if (fallen.IsDead || value.WorldX != (stairMap.Zone.Info.OffX << 12) + row.PinX ||
                    value.WorldY != (stairMap.Zone.Info.OffY << 12) + row.PinY || value.WorldZ != row.PinZ ||
                    !OutgoingPackets(fallen).Any(p => p.Opcode == (byte)Opcodes.F_PLAYER_CLEAR_DEATH))
                    throw new Exception("Incorrect Bastion Stair release for row " + row.RespawnID);
                if (row.ZoneID != 160 && (stairMap.Transfers.Count != 1 || stairMap.Transfers[0].Obj != fallen ||
                    stairMap.Transfers[0].ZoneId != 160 || fallen.InstanceID != "160:" + stairMap.Copy.ID))
                    throw new Exception("Wing release did not queue the correct realm instance for row " + row.RespawnID);
                stairMap.Transfers.Clear();
            }
            Console.WriteLine("PASS: realm " + realm + " Gunbad cave death release and five Bastion Stair respawn destinations");
        }
    }

    private static void RequestPortal(Player player, uint jump)
    {
        byte[] body = {(byte)(jump >> 24), (byte)(jump >> 16), (byte)(jump >> 8), (byte)jump, 0};
        MovementHandlers.F_ZONEJUMP(player.Client, new PacketIn(body, 0, body.Length));
    }

    private static void ExpectPortalRefusal(Player player, uint jump, PortalMap destination)
    {
        int before = OutgoingPackets(player).Count;
        RequestPortal(player, jump);
        var replies = OutgoingPackets(player).Skip(before);
        if (destination.Transfers.Count != 0 || replies.Count(p => p.Opcode == (byte)Opcodes.F_ZONEJUMP_FAILED) != 1 ||
            replies.Any(p => p.Opcode == (byte)Opcodes.F_SWITCH_REGION))
            throw new Exception("Portal did not refuse entry to zone " + destination.Zone.ZoneId);
    }

    private static void TraversePortal(Player player, uint jump, PortalMap destination)
    {
        CheckTransfer(player, destination, jump, ZoneService.Zone_Jumps[jump], () => RequestPortal(player, jump));
    }

    private static void PreparePortalPlayer(Player player)
    {
        // The transfer starts with an online character. Career and inventory
        // service startup are outside this region-transfer fixture.
        player.Interfaces.Clear();
        typeof(Player).GetField("_initialized", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, true);
    }

    private static GameObject RunWingDeathScript(MySqlConnection connection, PortalMap room)
    {
        var row = Read<Instance_Boss_Spawn>(connection, "SELECT Entry,WorldX,WorldY,WorldZ,WorldO FROM instance_boss_spawns WHERE ZoneID=" + room.Zone.ZoneId).Single();
        var proto = Read<Creature_proto>(connection, "SELECT * FROM creature_protos WHERE Entry=" + row.Entry).Single();
        var spawn = new Creature_spawn();
        spawn.BuildFromProto(proto);
        spawn.WorldX = row.WorldX;
        spawn.WorldY = row.WorldY;
        spawn.WorldZ = row.WorldZ;
        var boss = new Creature(spawn);
        boss.SetZone(room.Zone);
        boss.WorldPosition.X = row.WorldX;
        boss.WorldPosition.Y = row.WorldY;
        boss.WorldPosition.Z = row.WorldZ;
        var brainType = typeof(Player).Assembly.GetType("WorldServer.World.AI.DummyBrain", true);
        boss.AiInterface.SetBrain((WorldServer.World.AI.ABrain)Activator.CreateInstance(brainType, boss));
        boss.ScrInterface.Load();
        boss.Health = 0;
        boss.ScrInterface.OnDie(boss);
        var portal = (GameObject)room.Transfers.Single(t => t.Obj is GameObject && ((GameObject)t.Obj).Entry == 98878).Obj;
        // Decoded pins from sniff_h22m41: 64842, 10511, 96529 and 38960 respectively.
        int[][] locations = {new[] {44877,46699,27233,1661}, new[] {27147,44404,26301,1558},
            new[] {32773,28294,20505,4061}, new[] {29259,38449,19214,3754}};
        int[] pin = locations[room.Zone.ZoneId - 63];
        if (portal.Spawn.ZoneId != room.Zone.ZoneId || portal.Spawn.WorldX != (room.Zone.Info.OffX << 12) + pin[0] ||
            portal.Spawn.WorldY != (room.Zone.Info.OffY << 12) + pin[1] || portal.Spawn.WorldZ != pin[2] || portal.Spawn.WorldO != pin[3])
            throw new Exception("Gunbad boss death created a misplaced portal in zone " + room.Zone.ZoneId);
        portal.SetZone(room.Zone);
        return portal;
    }

    private static void UseBossExit(Player player, PortalMap cave, GameObject portal)
    {
        // Both object clicks lead to the same client position. PART1 frame
        // 171205 and PART2 frame 1950 encode shifts (1,9) and heading 0x0FDD.
        var landing = new Zone_jump { ZoneID = 60, WorldX = (uint)((cave.Zone.Info.OffX << 12) + 0x9f56 - 8192),
            WorldY = (uint)((cave.Zone.Info.OffY << 12) + 0x1912e - 9 * 8192), WorldZ = 0x70e3, WorldO = 0xfdd };
        CheckTransfer(player, cave, portal.Entry, landing, () => portal.SendInteract(player, new InteractMenu()));
    }

    private static void CheckTransfer(Player player, PortalMap destination, uint jump, Zone_jump expected, Action request)
    {
        var source = player.Region;
        var sourceCell = player._Cell;
        int before = OutgoingPackets(player).Count;
        request();
        if (destination.Transfers.Count != 1 || destination.Transfers[0].Obj != player ||
            destination.Transfers[0].ZoneId != destination.Zone.ZoneId)
            throw new Exception("Portal " + jump + " queued " + destination.Transfers.Count + " transfers to zone " + destination.Zone.ZoneId);
        bool outside = destination.Zone.Info.Type == 0;
        if ((outside ? !string.IsNullOrEmpty(player.InstanceID) : player.InstanceID != destination.Zone.ZoneId + ":" + destination.Copy.ID) ||
            player._Value.ZoneId != expected.ZoneID || player._Value.WorldX != expected.WorldX || player._Value.WorldY != expected.WorldY ||
            player._Value.WorldZ != expected.WorldZ || player._Value.WorldO != expected.WorldO)
            throw new Exception("Portal " + jump + " lost its instance or landing position");
        player.SendInited(); // Loading can finish before the region drains its queue.
        var replies = OutgoingPackets(player).Skip(before);
        byte[] change = replies.Single(p => p.Opcode == (byte)Opcodes.F_SWITCH_REGION).ToArray();
        byte[] init = replies.Single(p => p.Opcode == (byte)Opcodes.S_PLAYER_INITTED).ToArray();
        if (U16(change, 3) != expected.ZoneID || U16(init, 31) != destination.Zone.Region.RegionId ||
            U16(change, 9) != destination.Copy.ClientRegionInstanceId || U16(init, 33) != U16(change, 9) ||
            U16(init, 27) != (outside ? 0 : 1) || U16(init, 29) != ExpectedClientShiftY(expected.ZoneID))
            throw new Exception("Portal " + jump + " sent inconsistent switch and initialization packets");
        CheckCapturedLanding(init, jump);
        if (player._Cell != sourceCell) throw new Exception("Portal replaced the source cell before placement");
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(RegionMgr).GetMethod("AddNewObjects", flags).Invoke(destination.Zone.Region, null);
        if (player.Zone != destination.Zone || destination.Transfers.Count != 0)
            throw new Exception("Destination region failed to place player");
        player.Load(); // Run the arriving actor's load without ticking unrelated players' sockets.
        typeof(RegionMgr).GetMethod("RemoveOldObjects", flags).Invoke(source, null);
        var pendingRemovals = (List<RegionMgr.ObjectRemove>)typeof(RegionMgr).GetField("_objectsToRemove", flags).GetValue(source);
        if (pendingRemovals.Count != 0 || source.Players.Contains(player) ||
            destination.Zone.Region.Players.Count(p => p == player) != 1)
            throw new Exception("Region cleanup failed after portal " + jump);
        var cell = destination.Zone.Region.GetCell((ushort)(expected.WorldX >> 12), (ushort)(expected.WorldY >> 12));
        if ((!outside && (player._Cell != cell || !cell.Loaded || cell.Players.Count(p => p == player) != 1)) ||
            (sourceCell != null && sourceCell.Players.Contains(player)))
            throw new Exception("Portal " + jump + " failed to place player in the landing cell: target=" +
                (player._Cell == cell) + ", loaded=" + cell.Loaded + ", players=" + cell.Players.Count(p => p == player) +
                ", retained by source=" + (sourceCell != null && sourceCell.Players.Contains(player)));
        // The captured client requests the 4096-unit cell containing its
        // S_PLAYER_INITTED coordinates (e.g. 65880 -> 66322 in the Nursery).
        byte[] dump = new byte[12];
        WriteCell(dump, 6, init, 15);
        WriteCell(dump, 10, init, 19);
        MovementHandlers.F_DUMP_STATICS(player.Client, new PacketIn(dump, 0, dump.Length));
        if (player.MoveBlock || player._Cell != cell || !cell.Loaded || cell.Players.Count(p => p == player) != 1 ||
            player.XOffset != cell.X || player.YOffset != cell.Y ||
            destination.Transfers.Count != 0)
            throw new Exception("Client statics request moved the player out of the landing cell for portal " + jump);
        if (outside) return;

        int step = cell.X == destination.Zone.Info.OffX ? 1 : -1;
        dump[7] = (byte)(dump[7] + step);
        MovementHandlers.F_DUMP_STATICS(player.Client, new PacketIn(dump, 0, dump.Length));
        var adjacent = destination.Zone.Region.GetCell((ushort)(cell.X + step), cell.Y);
        if (player._Cell != adjacent || cell.Players.Contains(player))
            throw new Exception("Client statics request failed to load the adjacent instance cell");
        dump[6] = 0xff;
        MovementHandlers.F_DUMP_STATICS(player.Client, new PacketIn(dump, 0, dump.Length));
        if (player._Cell != adjacent || destination.Transfers.Count != 0)
            throw new Exception("Out-of-zone statics request displaced the player");
    }

    private static void WriteCell(byte[] dump, int offset, byte[] init, int coordinate)
    {
        int cell = (U16(init, coordinate) << 4) | (U16(init, coordinate + 2) >> 12);
        dump[offset] = (byte)(cell >> 8);
        dump[offset + 1] = (byte)cell;
    }

    private static int ExpectedClientShiftY(ushort zone)
    {
        switch (zone)
        {
            case 103: return 0;
            case 65: case 166: return 1;
            case 60: case 63: case 66: return 9;
            case 64: case 163: case 164: return 17;
            case 160: case 165: return 25;
            default: throw new Exception("Unknown captured atlas for zone " + zone);
        }
    }

    private static void CheckCapturedLanding(byte[] init, uint jump)
    {
        int[] pin;
        switch (jump)
        {
            case 167782184: pin = new[] {15933,5469,8886,2048}; break;
            case 170923752: pin = new[] {15958,6211,8347,0}; break;
            case 167782248: pin = new[] {37765,15995,14618,4073}; break;
            case 171972648: pin = new[] {37774,15539,14598,2002}; break;
            case 167782376: pin = new[] {29330,19934,9205,2048}; break;
            case 173020904: pin = new[] {30194,31116,17849,2059}; break;
            case 167772268: pin = new[] {29159,31395,19246,2104}; break;
            case 174063726: pin = new[] {32785,48376,5858,0}; break;
            case 108003624: pin = new[] {32751,50978,4984,2048}; break;
            case 168030760: pin = new[] {1473094,817388,16240,773}; break; // Shared world coordinates.
            case 62915688: pin = new[] {43952,45440,26978,3709}; break; // PART1 65880
            case 66061544: pin = new[] {43613,44858,26958,1786}; break; // PART1 71467
            case 62915752: pin = new[] {26367,43574,26377,3561}; break; // PART1 168313
            case 62915816: pin = new[] {29979,39755,19170,1695}; break; // PART1 278931
            case 69207272: pin = new[] {30550,40849,19466,3572}; break; // PART1 286846
            case 62915880: pin = new[] {32786,32462,20165,2036}; break; // sniff_h22m41 94923
            case 68158760: pin = new[] {32849,36203,20365,63}; break;   // sniff_h22m41 92071
            case 98878: pin = new[] {32598,28974,28899,4061}; break;    // PART1 171205, PART2 1950
            default: throw new Exception("No captured landing for portal " + jump);
        }
        int x = (U16(init, 15) << 16) + U16(init, 17) - (U16(init, 27) << 13);
        int y = (U16(init, 19) << 16) + U16(init, 21) - (U16(init, 29) << 13);
        if (x != pin[0] || y != pin[1] || U16(init, 11) != pin[2] || U16(init, 23) != pin[3])
            throw new Exception("Client-bound landing differs from the recording for portal " + jump);
    }

    private static int U16(byte[] data, int offset) { return data[offset] << 8 | data[offset + 1]; }
}
