using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Xml;
using Common;
using FrameWork;
using MySql.Data.MySqlClient;
using WorldServer.Services.World;
using WorldServer.World.Abilities;
using WorldServer.World.Abilities.Buffs;
using WorldServer.World.Abilities.Components;
using WorldServer.World.Map;
using WorldServer.World.Objects;
using WorldServer.World.Objects.PublicQuests;

// SELECT-only checks against Release data. No ORM registration, server threads or character writes.
internal static partial class PublicQuestDataChecks
{
    private static int Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libs", new AssemblyName(args.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try { Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run()
    {
        var xml = new XmlDocument();
        xml.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs", "World.xml"));
        var worldConfig = new WorldServer.Configs.WorldConfigs();
        worldConfig.ZoneFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, xml.DocumentElement["ZoneFolder"].InnerText);
        typeof(Player).Assembly.GetType("WorldServer.Program").GetField("Config").SetValue(null, worldConfig);
        XmlNode db = xml.DocumentElement.SelectSingleNode("WorldDatabase");
        if (db["ConnectionType"].InnerText != "DATABASE_MYSQL") throw new InvalidOperationException("MySQL required");
        var settings = new MySqlConnectionStringBuilder(db["Custom"].InnerText);
        settings.Server = db["Server"].InnerText;
        settings.Port = uint.Parse(db["Port"].InnerText);
        settings.Database = db["Database"].InnerText.Replace("%name%", "world");
        settings.UserID = db["Username"].InnerText;
        settings.Password = db["Password"].InnerText;
        using (var connection = new MySqlConnection(settings.ConnectionString))
        {
            connection.Open();
            CreatureService.CreatureProtos = Read<Creature_proto>(connection,
                "SELECT p.* FROM creature_protos p WHERE p.Entry IN (SELECT s.Entry FROM pquest_spawns s JOIN pquest_objectives o ON o.Guid=s.Objective WHERE o.Entry IN (188,264) AND s.Type=1)").ToDictionary(p => p.Entry);
            GameObjectService.GameObjectProtos = Read<GameObject_proto>(connection,
                "SELECT p.* FROM gameobject_protos p WHERE p.Entry IN (SELECT s.Entry FROM pquest_spawns s JOIN pquest_objectives o ON o.Guid=s.Objective WHERE o.Entry IN (188,264) AND s.Type=2)").ToDictionary(p => p.Entry);
            Zone_Info zoneInfo = Read<Zone_Info>(connection, "SELECT * FROM zone_infos WHERE ZoneId=100").Single();
            ZoneService._Zone_Info = new List<Zone_Info> { zoneInfo };
            foreach (PQuest_Info info in Read<PQuest_Info>(connection, "SELECT * FROM pquest_info WHERE Entry IN (188,264)"))
            {
                info.Objectives = Read<PQuest_Objective>(connection, "SELECT * FROM pquest_objectives WHERE Type<>0 AND Entry=" + info.Entry + " ORDER BY Guid");
                foreach (PQuest_Objective objective in info.Objectives)
                    objective.Spawns = Read<PQuest_Spawn>(connection, "SELECT * FROM pquest_spawns WHERE Objective=" + objective.Guid);
                var pq = new PublicQuest(info);
                pq.Start(); // Reproduces the original pre-load call with no Region available.
                if (pq.Stage != null) throw new InvalidOperationException("PQ started before region load");
                var region = (RegionMgr)FormatterServices.GetUninitializedObject(typeof(RegionMgr));
                region.ZonesInfo = ZoneService._Zone_Info;
                var queued = new List<RegionMgr.ObjectAdd>();
                typeof(RegionMgr).GetField("_objectsToAdd", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(region, queued);
                var zone = (ZoneMgr)FormatterServices.GetUninitializedObject(typeof(ZoneMgr));
                zone.ZoneId = 100; zone.Info = zoneInfo; zone.Region = region;
                pq.SetZone(zone);
                pq.Loaded = true;
                pq.Start();
                int expected = info.Entry == 264 ? 36 : 85;
                if (pq.Stage == null || queued.Count != expected)
                    throw new InvalidOperationException(info.Name + ": expected " + expected + " first-stage spawns, queued " + queued.Count);
                pq.Start();
                if (queued.Count != expected) throw new InvalidOperationException("Repeated Start duplicated spawns");
                Console.WriteLine("PASS: " + info.Name + " queues " + queued.Count + " first-stage objects after deferred load, without duplicates.");
            }
            GameObjectService.GameObjectProtos[188] = Read<GameObject_proto>(connection, "SELECT * FROM gameobject_protos WHERE Entry=188").Single();
            GameObjectService.GameObjectLoots[188] = Read<GameObject_loot>(connection, "SELECT * FROM gameobject_loots WHERE Entry=188");
            typeof(AbilityMgr).GetMethod("EnsureInteractionBuff", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            var chapters = Read<Chapter_Info>(connection, "SELECT * FROM chapter_infos WHERE InfluenceEntry IN (64,65,128,129)");
            typeof(ChapterService).GetField("_chaptersByInfluence", BindingFlags.Static | BindingFlags.NonPublic)
                .SetValue(null, chapters.ToDictionary(c => (uint)c.InfluenceEntry));
            CheckTrailOfCarnage(connection);
            CheckNormalFinales(connection);
            CheckGunbadBagChoices(connection);
            CheckDungeonEquipmentCoverage(connection);
            CheckGunbadPortals(connection);
            CheckDungeonColdLogins(connection);
        }
        Console.WriteLine("Headless checks use Release world data and in-process player actions. Rendering, pathfinding and network transport require separate coverage.");
    }

    private static void CheckDungeonEquipmentCoverage(MySqlConnection connection)
    {
        var missing = new HashSet<string>();
        string line;
        while ((line = Console.ReadLine()) != null)
            if (!missing.Add(line)) throw new Exception("Duplicate equipment pool in readiness report: " + line);
        var quests = Read<PQuest_Info>(connection, "SELECT * FROM pquest_info WHERE ZoneId IN (60,160) AND Entry<>501");
        var rewards = Read<PQuest_Loot>(connection, "SELECT * FROM pquest_loot");
        var careers = new List<int>();
        using (var query = new MySqlCommand("SELECT DISTINCT CareerLine FROM characterinfo", connection))
        using (var reader = query.ExecuteReader())
            while (reader.Read()) careers.Add(Convert.ToInt32(reader[0]));
        foreach (var quest in quests)
        {
            var pool = rewards.Where(r => r.PQType == quest.PQType && r.MatchesQuest(quest)).ToList();
            foreach (int career in careers)
            for (int bag = 1; bag <= 5; bag++)
            {
                string key = quest.Entry + "/" + career + "/" + bag;
                bool hasEquipment = pool.Any(r => r.Bag == bag && (r.Career & (1 << (career - 1))) != 0);
                if (hasEquipment == missing.Remove(key))
                    throw new Exception("Readiness report disagrees with chest eligibility: " + key);
            }
        }
        if (missing.Count != 0) throw new Exception("Readiness report includes an unexpected quest, career or bag");
        Console.WriteLine("PASS: Dungeon readiness matches runtime eligibility for " + quests.Count * careers.Count * 5 + " equipment pools.");
    }

    private static void CheckGunbadBagChoices(MySqlConnection connection)
    {
        // INSTANCE_GUNBAD_PART1 frames 306736 and 322168, payload offsets 374..588.
        const string figurine =
            "0100000DDE5F100D000000000000000000221514000000030000000000000000000000000145001400" +
            "0100000000000000000000000012416C61626173746572204669677572696E65080100000000000000" +
            "0300000000000000040000000000000005000000000000000600000000000000070000000000000008" +
            "00000000000000090000000000000000000205000608001300002654686973206669677572696E6520" +
            "686173206D75636820756E74617070656420706F7765722E0001000003020208000000000000000000" +
            "00000000000000000000";
        var quests = Read<PQuest_Info>(connection, "SELECT * FROM pquest_info WHERE Entry IN (512,514,515) ORDER BY Entry");
        if (!quests.Select(q => (int)q.Entry).SequenceEqual(new[] { 512, 514, 515 }))
            throw new Exception("Gunbad Lesser bag profile scope changed");
        PQuestService._PQLoot_Crafting = Read<PQuest_Loot_Crafting>(connection, "SELECT * FROM pquest_loot_crafting ORDER BY ItemID DESC");
        var inventory = new WorldServer.World.Interfaces.ItemsInterface();
        foreach (var quest in quests)
        {
            if (quest.GetCraftingProfile(9980) != quest.PQCraftingBag)
                throw new Exception("Gold bag lost its crafting profile");
            if (quest.Entry == 515)
            {
                if (quest.GetCraftingProfile(9941) != quest.PQCraftingBag) throw new Exception("Mad Mixas profile changed");
                var rows = Read<PQuest_Loot>(connection, "SELECT * FROM pquest_loot WHERE PQType=1 AND Bag=5 AND (Career & 1)<>0");
                var eligible = rows.Where(row => row.MatchesQuest(quest)).ToList();
                if (!eligible.Any() || eligible.Any(row => row.PQTier != quest.PQTier) ||
                    !rows.Any(row => row.Chapter == 0 && row.PQTier > quest.PQTier))
                    throw new Exception("Mad Mixas tier filter admitted unrelated equipment or missed its own tier");
                continue;
            }
            var choices = inventory.GetBagCraftingItems(quest.GetCraftingProfile(9941));
            if (!choices.Select(c => c.Key).SequenceEqual(new uint[] {184982, 84903, 908895, 908903}) || choices.Any(c => c.Value != 1))
                throw new Exception("Lesser bag crafting menu differs for " + quest.Name);
        }
        var rewards = Read<PQuest_Loot>(connection, "SELECT * FROM pquest_loot WHERE PQType=1");
        var moreQuests = Read<PQuest_Info>(connection, "SELECT * FROM pquest_info WHERE Entry IN (181,507,511)").ToDictionary(q => q.Entry);
        // Full Balsam Figurine option from sniff_h22m41 frame 35039.
        const string balsam = "0100000DDE57100E0000000000000000002215150000000300000000000000000000000001550014" +
            "00010000000000000000000000000F42616C73616D204669677572696E65084C000000000000004D" +
            "000000000000004E0000000000000059000000000000005000000000000000510000000000000052" +
            "000000000000005E0000000000000000000205000608001300002654686973206669677572696E65" +
            "20686173206D75636820756E74617070656420706F7765722E000100000302020800000000000000" +
            "000000000000000000000000";
        PQuestService._PQLoot = rewards;
        foreach (var row in PQuestService._PQLoot.Where(r => r.ItemID == 653414 || r.ItemID == 653486))
            if (row.Career != 16384 || row.MatchesQuest(new PQuest_Info { Entry = 999, ZoneId = 1 }))
                throw new Exception("Captured Lesser gear escaped its career or quest restriction");
        foreach (string table in new[] { "item_infos", "mythic_src_item_infos" })
        {
            ItemService._Item_Info = Read<Item_Info>(connection, "SELECT * FROM " + table +
                " WHERE Entry IN (184982,84903,908895,908903,908887,653486,653414,653466,654454,436094)").ToDictionary(i => i.Entry);
            PQuestService._PQLoot = rewards;
            foreach (var quest in quests.Where(q => q.Entry != 515))
                if (quest.Entry == 512)
                    CheckBagMenu(quest, 0x44, 9941, 15, 3125, new uint[] {653486}, figurine);
                else
                    CheckBagMenu(quest, 0x46, 9941, 15, 3250, new uint[] {653414}, figurine);
            CheckBagMenu(moreQuests[511], 0x42, 9942, 23, 3500, new uint[] {653466,654454}, figurine, balsam);
            // Condition the gold rolls on the recorded gorget so other eligible gear stays in the production pool.
            PQuestService._PQLoot = rewards.Where(row => row.ItemID == 436094).ToList();
            CheckBagMenu(moreQuests[181], 0x44, 9980, 23, 3625, new uint[] {436094}, figurine, balsam);
            CheckBagMenu(moreQuests[507], 0x33, 9980, 23, 2875, new uint[] {436094}, figurine);
        }
        var crestQuest = new PQuest_Info { PQType = 2, PQTier = 1 };
        var crestChest = (GoldChest)FormatterServices.GetUninitializedObject(typeof(GoldChest));
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(GoldChest).GetField("_publicQuestInfo", fields).SetValue(crestChest, crestQuest);
        typeof(GoldChest).GetField("_lootBags", fields).SetValue(crestChest, new Dictionary<uint, GoldBag> {
            { 1, new GoldBag(9941, 1, "TierOne") }, { 2, new GoldBag(9941, 1, "TierTwo") }
        });
        if (crestChest.GenerateBag(1).talisman.Any(t => t.Entry == 0))
            throw new Exception("Chest generated a reward option with item ID zero");
        crestQuest.PQTier = 2;
        if (!crestChest.GenerateBag(2).talisman.Any(t => t.Entry == 208470))
            throw new Exception("Chest lost its configured tier-two crest");
        Console.WriteLine("PASS: Five Gunbad bag rolls reproduce captured cash, option order and figurine payloads with both item sources.");
    }

    private static void CheckBagMenu(PQuest_Info quest, ushort slot, uint bagEntry, byte career,
        ushort cash, uint[] gear, string figurine, string balsam = null)
    {
        var player = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var client = (FireCaptureClient)FormatterServices.GetUninitializedObject(typeof(FireCaptureClient));
        player.Client = client;
        player.ItmInterface = new WorldServer.World.Interfaces.ItemsInterface { Items = new Item[128] };
        player.ItmInterface.SetOwner(player);
        // Generate both the cash and equipment through the winner's chest entry point.
        var chest = (GoldChest)FormatterServices.GetUninitializedObject(typeof(GoldChest));
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(GoldChest).GetField("_publicQuestInfo", flags).SetValue(chest, quest);
        typeof(GoldChest).GetField("_lootBags", flags).SetValue(chest, new Dictionary<uint, GoldBag> {
            { 1, new GoldBag(bagEntry, career, "GunbadFixture") }
        });
        var award = chest.GenerateBag(1);
        if (award == null || !award.talisman.Select(t => t.Entry).SequenceEqual(gear))
            throw new Exception("Gear differs from the observed award for " + quest.Name);
        var saved = new CharacterItem { Entry = award.id, PrimaryDye = award.primary_dye,
            SecondaryDye = award.secondary_dye, Counts = 1 };
        saved._Talismans.AddRange(award.talisman);
        player.ItmInterface.Items[slot] = new Item(player) { CharSaveInfo = saved };
        player.ItmInterface.SendMysteryBag(slot);
        string menu = client.BagMenu;
        var records = new List<string> { "0100" + 184982.ToString("X8"), "0100" + 84903.ToString("X8"),
            figurine, "0100" + 908903.ToString("X8") };
        if (balsam != null) records.Add(balsam);
        records.AddRange(gear.Select(item => "0100" + item.ToString("X8")));
        if (menu == null || !menu.StartsWith(slot.ToString("X8") + cash.ToString("X8") + records.Count.ToString("X2")))
            throw new Exception("Missing or incorrect bag header for " + quest.Name);
        int offset = 18;
        foreach (string record in records)
        {
            int start = menu.IndexOf(record, offset, StringComparison.Ordinal);
            if (start < 0 || start % 2 != 0) throw new Exception("Missing or out-of-order bag record for " + quest.Name);
            offset = start + record.Length;
        }
    }

    private static void CheckNormalFinales(MySqlConnection connection)
    {
        const string quests = "SELECT Entry FROM pquest_info WHERE ZoneId IN (60,160) AND Entry NOT IN (329,501)";
        const string scope = "SELECT Guid FROM pquest_objectives WHERE Entry IN (" + quests + ") AND Type<>0";
        foreach (var proto in Read<Creature_proto>(connection, "SELECT * FROM creature_protos WHERE Entry IN (SELECT Entry FROM pquest_spawns WHERE Type=1 AND Objective IN (" + scope + "))"))
            CreatureService.CreatureProtos[proto.Entry] = proto;
        foreach (var proto in Read<GameObject_proto>(connection, "SELECT * FROM gameobject_protos WHERE Entry IN (188,100515,100534,100536) OR (Name='Brazier Fire' AND DisplayID=1611)"))
        {
            GameObjectService.GameObjectProtos[proto.Entry] = proto;
            GameObjectService.GameObjectLoots[proto.Entry] = Read<GameObject_loot>(connection, "SELECT * FROM gameobject_loots WHERE Entry=" + proto.Entry);
        }
        foreach (var info in Read<PQuest_Info>(connection, "SELECT * FROM pquest_info WHERE Entry IN (" + quests + ")"))
        foreach (bool order in new[] { true, false })
        {
            info.Objectives = Read<PQuest_Objective>(connection, "SELECT * FROM pquest_objectives WHERE Type<>0 AND Entry=" + info.Entry);
            if (info.Entry == 511)
                info.Objectives = info.Objectives.OrderByDescending(o => o.Guid).ToList();
            foreach (var obj in info.Objectives)
            {
                PQuestService.GeneratePQuestObjective(obj, info);
                obj.Spawns = Read<PQuest_Spawn>(connection, "SELECT * FROM pquest_spawns WHERE Objective=" + obj.Guid);
            }
            var region = (RegionMgr)FormatterServices.GetUninitializedObject(typeof(RegionMgr));
            region.ZonesInfo = Read<Zone_Info>(connection, "SELECT * FROM zone_infos WHERE ZoneId=" + info.ZoneId);
            var queued = new List<RegionMgr.ObjectAdd>();
            typeof(RegionMgr).GetField("_objectsToAdd", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(region, queued);
            var zone = (ZoneMgr)FormatterServices.GetUninitializedObject(typeof(ZoneMgr));
            zone.ZoneId = info.ZoneId; zone.Info = region.ZonesInfo.Single(); zone.Region = region;
            var pq = new PublicQuest(info);
            pq.SetZone(zone);
            pq.Loaded = true;
            pq.Start();
            region.Cells = new CellMgr[RegionMgr.MaxCellID, RegionMgr.MaxCellID];
            region.LoadSpawns();
            if (info.Entry == 515)
            {
                typeof(RegionMgr).GetField("_objectsToRemove", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(region, new List<RegionMgr.ObjectRemove>());
                var trackers = pq.Stages.Select(s => s.Objectives[0].Objective.ClientObjectiveId);
                if (!trackers.SequenceEqual(new uint[] { 4347, 4349, 4354 }) ||
                    !pq.Stages.Select(s => (int)s.Time).SequenceEqual(new[] { 0, 600, 600 }) ||
                    pq.Stage.Objectives[0].Objective.Guid != 2306)
                    throw new Exception("Mad Mixas tracker order, identifiers or timers differ from retail");
            }
            if (info.Entry == 514 && !pq.Stages.Select(s => (int)s.StageId).SequenceEqual(new[] { 1, 2, 3 }) ||
                info.Entry == 333 && !pq.Stages.Select(s => (int)s.StageId).SequenceEqual(new[] { 1, 2, 3, 4, 6 }) ||
                info.Entry == 334 && !pq.Stages.Select(s => (int)s.StageId).SequenceEqual(new[] { 1, 2, 3, 4, 5, 6 }))
                throw new Exception("Stage sequence differs from retail for " + info.Name);
            Player nurseryPlayer = null;
            Player shadowwebPlayer = null;
            Player mixasPlayer = null;
            PQuestCreature firstMixa = null;
            if (info.Entry == 515)
            {
                LoadDungeonCombatData(connection, info.Entry);
                mixasPlayer = DungeonParticipant(pq, zone, order);
            }
            Player partner = null;
            if (info.Entry == 514)
            {
                LoadDungeonCombatData(connection, info.Entry);
                nurseryPlayer = DungeonParticipant(pq, zone, order);
            }
            if (info.Entry == 511)
            {
                LoadDungeonCombatData(connection, info.Entry);
                shadowwebPlayer = DungeonParticipant(pq, zone, order);
            }
            Player attacker = null;
            if (nurseryPlayer == null && shadowwebPlayer == null && mixasPlayer == null)
            {
                LoadDungeonCombatData(connection, info.Entry);
                attacker = DungeonParticipant(pq, zone, order, 44);
            }
            foreach (var stage in pq.Stages)
            {
                if (pq.Stage != stage) throw new Exception(info.Name + ": missing " + stage.StageName);
                if (info.Entry == 515 || info.Entry == 181 || info.Entry == 511)
                    CheckGunbadStagePacket(pq);
                if (queued.Any(q => q.ZoneId != info.ZoneId)) throw new Exception("Cross-zone stage spawn");
                foreach (var target in pq.Stage.Objectives)
                {
                    if (info.ZoneId == 60)
                        CheckGunbadBossImmunities(target);
                    var type = (Objective_Type)target.Objective.Type;
                    uint entry = uint.Parse(target.Objective.ObjectId);
                    if (shadowwebPlayer != null)
                    {
                        CheckShadowwebKills(connection, target, shadowwebPlayer, entry);
                        continue;
                    }
                    PQuestCreature nightmare = null;
                    if (target.Objective.Guid == 781)
                    {
                        if (target.Objective.Count != 50 || pq.Stages[1].Time != 720)
                            throw new Exception("Redeye Nightmare target or timer differs from retail");
                        pq.HandleEvent(null, type, 41619, 1, 0);
                        if (target.Count != 0) throw new Exception("Deceived Soul incorrectly credited the undead goal");
                        nightmare = target.ActiveCreatures.Single(c => c.Spawn.Entry == 15626);
                        LoadOpponent(connection, nightmare, attacker);
                        if (!nightmare.ReceiveDamage(attacker, nightmare.Health) || target.Count != 1)
                            throw new Exception("Deathshadow Nightmare kill missed");
                    }
                    if (mixasPlayer != null)
                    {
                        if (stage.StageId == 3)
                            CheckBrazierSpawns(target, mixasPlayer);
                        else if (target.ActiveGameObjects.Any(g => g.Name == "Brazier Fire"))
                            throw new Exception("Brazier fires appeared before the Herald");
                        var mobs = target.ActiveCreatures.ToList();
                        if (target.Objective.Guid == 2306)
                        {
                            var mixaTarget = stage.Objectives.Single(o => o.Objective.Guid == 2305);
                            firstMixa = mixaTarget.ActiveCreatures.First();
                            LoadOpponent(connection, firstMixa, mixasPlayer);
                            if (!firstMixa.ReceiveDamage(mixasPlayer, firstMixa.Health) || target.Count != 0 || mixaTarget.Count != 1)
                                throw new Exception("Redeye Mixa credited the wrong Mad Mixas objective");
                            if (!mobs.Select(m => m.Spawn.Entry).Distinct().OrderBy(id => id)
                                .SequenceEqual(new uint[] {36596, 36600, 36605, 36617}))
                                throw new Exception("Unexpected Mad Mixas undead spawns");
                        }
                        else
                            mobs = mobs.Where(m => m.Spawn.Entry == entry).ToList();
                        int needed = target.Objective.Count - target.Count;
                        foreach (var mob in mobs.Where(m => m != firstMixa).Take(needed))
                        {
                            LoadOpponent(connection, mob, mixasPlayer);
                            if (target.Objective.Guid == 2307)
                                CheckVerboomApproach(mob, mixasPlayer);
                            if (target.Objective.Guid == 2309)
                                CheckHeraldControlEffects(connection, mob, mixasPlayer);
                            int before = target.Count;
                            if (!mob.ReceiveDamage(mixasPlayer, mob.Health) || target.Count != before + 1)
                                throw new Exception("Mad Mixas death credit differs for " + mob.Name);
                        }
                        if (!target.IsDone()) throw new Exception("Insufficient Mad Mixas spawns");
                        continue;
                    }
                    if (info.Entry == 334 && type == Objective_Type.QUEST_USE_GO)
                    {
                        var altars = Read<GameObject_spawn>(connection, "SELECT * FROM gameobject_spawns WHERE Guid IN (260340,260341) ORDER BY Guid");
                        foreach (var altar in altars)
                            altar.Proto = GameObjectService.GameObjectProtos[entry];
                        int correct = target.Objective.Guid == 1556 ? 1 : 0;
                        var altarObject = new GameObject(altars[correct]);
                        var participant = DungeonParticipant(pq, zone, order);
                        var wrongAltar = new GameObject(altars[1 - correct]);
                        foreach (var altar in new[] { altarObject, wrongAltar })
                        {
                            altar.SetZone(zone);
                            altar.OnLoad();
                            if (altar.CaptureDuration != 5) throw new Exception("Expected five-second altar channel");
                        }
                        CompleteChannel(wrongAltar, participant, false);
                        CompleteChannel(altarObject, participant, true);
                        if (target.ActiveGameObjects.Count != 8) throw new Exception("Wrong altar or missing ring at " + stage.StageName);
                        CheckSigilPackets(target, pq, correct == 1);
                        for (int remaining = 7; remaining >= 0; remaining--)
                        {
                            CompleteChannel(altarObject, participant, false);
                            if (target.ActiveGameObjects.Count != remaining || (remaining > 0 && pq.Stage != stage))
                                throw new Exception("Incorrect seal progression at " + stage.StageName);
                        }
                        CheckParticipantCredit(participant, order ? 129 : 128, correct == 0 ? new uint[] {100} : new uint[] {100, 350});
                        Console.WriteLine("PASS: " + participant.Name + " completed eight five-second altar channels and received one seal credit.");
                        pq.RemovePlayer(participant, true);
                        Player.PlayersByCharId.Remove(participant.CharacterId);
                        continue;
                    }
                    if (info.Entry == 514 && stage.StageId == 1)
                    {
                        foreach (var squig in target.ActiveCreatures.Take(target.Objective.Count).ToArray())
                        {
                            LoadOpponent(connection, squig, nurseryPlayer);
                            int before = target.Count;
                            if (!squig.ReceiveDamage(nurseryPlayer, squig.Health) || target.Count != before + 1)
                                throw new Exception("Nursery squig death did not credit its objective: " + squig.Spawn.Entry);
                        }
                        if (!target.IsDone()) throw new Exception("Insufficient Nursery squigs spawned");
                        continue;
                    }
                    if (type == Objective_Type.QUEST_KILL_GO)
                    {
                        CheckSlimeKills(target, nurseryPlayer, zone, order);
                        continue;
                    }
                    if (info.Entry == 514 && stage.StageId == 3)
                    {
                        partner = FightFoulMouf(connection, pq, target, entry, nurseryPlayer, order);
                        continue;
                    }
                    else if (type != Objective_Type.QUEST_KILL_MOB || !target.ActiveCreatures.Any(c => c.Spawn.Entry == entry))
                        throw new Exception("Missing kill target " + entry);
                    var objective = target.Objective;
                    var entries = new[] {objective.ObjectId, objective.ObjectId2, objective.ObjectId3,
                        objective.ObjectId4, objective.ObjectId5, objective.ObjectId6};
                    var opponents = target.ActiveCreatures.Where(c => c != nightmare && entries.Contains(c.Spawn.Entry.ToString()))
                        .Take(objective.Count - target.Count).ToArray();
                    foreach (var mob in opponents)
                    {
                        LoadOpponent(connection, mob, attacker);
                        int before = target.Count;
                        if (!mob.ReceiveDamage(attacker, mob.Health) || target.Count != before + 1)
                            throw new Exception(info.Name + ": death did not credit " + mob.Name);
                    }
                    if (!target.IsDone()) throw new Exception(info.Name + ": insufficient enemies for " + objective.Objective);
                }
            }
            if (queued.Count(q => q.Obj is GoldChest) != 1)
                throw new Exception(info.Name + ": expected one chest after final kill");
            CheckDungeonInfluence(attacker ?? nurseryPlayer ?? shadowwebPlayer ?? mixasPlayer, info.ZoneId, order);
            if (attacker != null)
            {
                Console.WriteLine("PASS: " + attacker.Realm + " completed the kill objectives of " + info.Name);
                pq.RemovePlayer(attacker, true);
                Player.PlayersByCharId.Remove(attacker.CharacterId);
            }
            if (nurseryPlayer != null)
            {
                var chest = queued.Select(q => q.Obj).OfType<GoldChest>().Single();
                PQuestService._PQLoot = Read<PQuest_Loot>(connection, "SELECT * FROM pquest_loot WHERE PQType=1 AND (Career & 1)<>0");
                ItemService._Item_Info = Read<Item_Info>(connection,
                    "SELECT * FROM mythic_src_item_infos WHERE Entry IN (9940,9941,9942,9943,9980)").ToDictionary(i => i.Entry);
                var chestSlots = new HashSet<byte>();
                foreach (var player in new[] { nurseryPlayer, partner })
                {
                    var award = chest.GenerateBag(player.CharacterId);
                    if (award == null || award.id != PublicQuest.GetBag(pq.Players[player.CharacterId].BagWon))
                        throw new Exception("Nursery winner's bag disagrees with the roll");
                    chest.SendInteract(player, new WorldServer.NetWork.Handler.InteractMenu());
                    var row = OutgoingPackets(player).Last(p => p.Opcode == (byte)WorldServer.NetWork.Opcodes.F_INTERACT_RESPONSE).ToArray();
                    if (row[3] != 4 || row[4] != 1 || row[5] > 1 || !chestSlots.Add(row[5]) ||
                        BitConverter.ToString(row, 6, 5).Replace("-", "") != "00" + award.id.ToString("X8"))
                        throw new Exception("Nursery chest did not show the winner's rolled bag in a distinct slot");
                    pq.RemovePlayer(player, true);
                    Player.PlayersByCharId.Remove(player.CharacterId);
                }
                Console.WriteLine("PASS: " + nurseryPlayer.Realm + " cleared all three Nursery stages and both contributors received chest awards.");
            }
            if (mixasPlayer != null)
            {
                var deaths = OutgoingPackets(mixasPlayer).Where(p => p.Opcode == (byte)WorldServer.NetWork.Opcodes.F_OBJECT_DEATH)
                    .Select(p => BitConverter.ToString(p.ToArray(), 3).Replace("-", ""))
                    .Where(s => s.StartsWith("2701") || s.StartsWith("2702")).OrderBy(s => s).ToArray();
                if (!deaths.SequenceEqual(new[] { "270100000000000000000000", "270200000000000000000000" }))
                    throw new Exception("Herald death did not extinguish both fires exactly once");
                // INSTANCE_GUNBAD_PART1 frames 163023, 164492 and 164909, excluding the frame header.
                var messages = OutgoingPackets(mixasPlayer).Where(p => p.Opcode == (byte)WorldServer.NetWork.Opcodes.F_LOCALIZED_STRING)
                    .Select(p => p.ToArray().Skip(3).ToArray()).Where(b => b.Length > 1 && b[0] == 3 && b[1] == 0x17);
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    if (!messages.Select(b => BitConverter.ToString(sha.ComputeHash(b)).Replace("-", ""))
                        .SequenceEqual(new[] { "55A2CF9B66A9FDBC49F8527F45F1EBB0BF7BA719A0E37E95066E2ACFF96E2F48",
                            "71793194682F0A7BC05616ED3B238E0E22883107D28A66A3F7090DFB80425270",
                            "390E05DE7D8AFE0B79E87EE8846E73F09A18DE627E91A3B8AAC3B3355F176F54" }))
                        throw new Exception("Mad Mixas stage announcements differ from the capture");
                pq.RemovePlayer(mixasPlayer, true);
                Player.PlayersByCharId.Remove(mixasPlayer.CharacterId);
                Console.WriteLine("PASS: " + mixasPlayer.Realm + " defeated the Mad Mixas undead, three Mixas and both bosses.");
            }
            if (info.Entry != 513)
                CheckRewardChest(pq, queued.Select(q => q.Obj).OfType<GoldChest>().Single());
            if (info.Entry == 515)
            {
                // The reward check reopened the quest. Interrupt a fresh Herald stage.
                pq.NextStage();
                pq.NextStage();
                var herald = pq.Stage.Objectives.Single();
                var fires = herald.ActiveGameObjects.ToArray();
                if (order) pq.Reset();
                else pq.Dispose();
                if (fires.Length != 2 || herald.ActiveGameObjects.Count != 0 ||
                    fires.Any(fire => !fire.IsDisposed && !fire.PendingDisposal))
                    throw new Exception("An interrupted Mad Mixas encounter left its fires behind");
            }
            if (shadowwebPlayer != null)
            {
                pq.RemovePlayer(shadowwebPlayer, true);
                Player.PlayersByCharId.Remove(shadowwebPlayer.CharacterId);
                Console.WriteLine("PASS: " + shadowwebPlayer.Realm + " defeated ten widows and both Shadowweb bosses.");
            }
            Console.WriteLine("PASS: " + info.Name + " normal stage sequence and single reward chest.");
        }
    }

    // Captured F_CREATE_STATIC from VFX through display ID, excluding the assigned OID.
    private static readonly Dictionary<uint, string> ChestPlacements = new Dictionary<uint, string> {
            { 512u, "0000037264F20000C6370001A281067A" },
            { 514u, "00000DF8694D0000C94B0001CCC3067A" },
            { 508u, "0000094E653C0000771D0001A6B1067A" },
            { 507u, "000005FE64F600006DB00001B890067A" },
            { 515u, "00000BF1640E00007BD00001C211067A" },
            { 510u, "00000C935D7C00009D850001DAD7067A" },
            { 511u, "00000B5548C100009DEE0001E4C2067A" },
            { 181u, "00000AA84F120000A5F60001B068067A" },
            { 538u, "000007301CC2000069F70003554B067A" },
            { 539u, "00000CE9190700005BC400035137067A" },
            { 329u, "00000CE91B0F0000423900034E59067A" },
            { 534u, "00000CE93565000108CB000352AF067A" },
            { 535u, "00000CD237E20000EDDC00035B0A067A" },
            { 333u, "0000052E36A80000CAB0000352B7067A" },
            { 536u, "000007D11E98000097060003B9F0067A" },
            { 537u, "000005DB2E580000925E0003AEFA067A" },
            { 334u, "0000052E45CD00009AB2000398D3067A" },
    };

    private static void CheckRewardChest(PublicQuest quest, GoldChest chest)
    {
        var info = quest.Info;
        var observer = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var client = (FireCaptureClient)FormatterServices.GetUninitializedObject(typeof(FireCaptureClient));
        client.Payloads = new List<string>();
        client.Stages = new List<byte[]>();
        observer.Client = client;
        observer.ObjectsInRange = new List<WorldServer.World.Objects.Object>();
        observer.QtsInterface = new WorldServer.World.Interfaces.QuestsInterface { PublicQuest = quest };
        observer.QtsInterface.SetOwner(observer);
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Player).GetField("_clientInstanceZoneId", fields).SetValue(observer, info.ZoneId);
        typeof(Player).GetField("_clientInstanceShiftX", fields).SetValue(observer, (ushort)1);
        typeof(Player).GetField("_clientInstanceShiftY", fields).SetValue(observer, (ushort)(info.ZoneId == 60 ? 9 : 25));
        ZoneService._Zone_Info = quest.Region.ZonesInfo;
        chest.SendMeTo(observer);
        string actual = client.Payloads.Single();
        string expected = ChestPlacements[info.Entry] + "1E00000000000000340000003264";
        if (!actual.StartsWith(expected) || actual.Substring(68) != "0000000005436865737400")
            throw new Exception(info.Name + " chest packet differs from retail: " + actual);
        quest.SendCurrentStage(observer);
        var stage = client.Stages.Single();
        int offset = 10 + stage[9];
        int seconds = (stage[offset] << 24) | (stage[offset+1] << 16) | (stage[offset+2] << 8) | stage[offset+3];
        int expectedReset = info.Entry == 333 || info.Entry == 334 ? 120 : 180;
        if (stage[4] != 1 || seconds < expectedReset - 1 || seconds > expectedReset)
            throw new Exception(info.Name + " sent unexpected completion countdown " + seconds);
        client.Interactions = new List<string>();
        foreach (byte menu in new byte[] { 12, 13 })
            chest.SendInteract(observer, new WorldServer.NetWork.Handler.InteractMenu { Menu = menu });
        if (!client.Interactions.SequenceEqual(new[] { "0400", "0400" }))
            throw new Exception("Empty chest claims should return an empty loot list");
        long tick = TCPManager.GetTimeStampMS();
        quest.EvtInterface.Update(tick);
        quest.EvtInterface.Update(tick + expectedReset * 1000 - 1);
        client.Stages.Clear();
        quest.SendCurrentStage(observer);
        if (client.Stages.Single()[4] != 1)
            throw new Exception(info.Name + " reopened before the captured deadline");
        quest.EvtInterface.Update(tick + expectedReset * 1000);
        client.Stages.Clear();
        quest.SendCurrentStage(observer);
        if (client.Stages.Single()[4] != 0 || quest.Stage != quest.Stages[0] || quest.Stage.Objectives.Any(o => o.Count != 0))
            throw new Exception(info.Name + " failed to reopen with fresh objectives");
    }

    private static void CheckGunbadBossImmunities(PQuestObjective target)
    {
        foreach (var mob in target.ActiveCreatures)
        {
            bool boss;
            switch (mob.Spawn.Entry)
            {
                case 36612: case 36615: case 36549: case 38234: case 38623: case 37964:
                    boss = true;
                    break;
                case 37966: // Verboom shares the encounter with the Herald.
                case 36617: // Deathshadow Bone Giant accompanies the Herald.
                    boss = false;
                    break;
                default:
                    continue;
            }
            foreach (var effect in new[] { GameData.CrowdControlTypes.Snare, GameData.CrowdControlTypes.Root,
                GameData.CrowdControlTypes.Silence, GameData.CrowdControlTypes.Knockdown })
                if (mob.ImmuneToCC((int)effect, null, 0) != boss)
                    throw new Exception(mob.Name + " has incorrect immunity to " + effect);
            if (mob.ImmuneToCC((int)GameData.CrowdControlTypes.Disarm, null, 0))
                throw new Exception(mob.Name + " inherited an unsupported disarm immunity");
        }
    }

    private static void CheckHeraldControlEffects(MySqlConnection connection, PQuestCreature herald, Player player)
    {
        BuffEffectInvoker.LoadBuffCommands();
        herald.PlayersInRange.Add(player);
        foreach (var table in new[] { "buff_commands", "mythic_src_buff_commands" })
        {
            var rows = Read<DBBuffCommandInfo>(connection, "SELECT * FROM " + table +
                " WHERE Entry IN (3012,3581,8024,8100) AND CommandName IN ('ModifySpeed','ApplyCC','Root') ORDER BY Entry");
            if (!rows.Select(row => (int)row.Entry).SequenceEqual(new[] {3012,3581,8024,8100}))
                throw new Exception("Expected four distinct control abilities in " + table);
            foreach (var row in rows)
            {
                var buff = new NewBuff();
                buff.Initialize(player, herald, 1, player.Level, 1, new BuffInfo { Entry = row.Entry }, herald.BuffInterface);
                var command = new BuffCommandInfo(row);
                var packets = OutgoingPackets(player);
                int before = packets.Count;
                BuffEffectInvoker.InvokeCommand(buff, command, herald);
                var effect = packets.Skip(before).Single(p => p.Opcode == (byte)WorldServer.NetWork.Opcodes.F_CAST_PLAYER_EFFECT).ToArray();
                if (command.CommandResult != 1 || (effect[7] << 8 | effect[8]) != row.Entry ||
                    effect[10] != (byte)GameData.CombatEvent.COMBATEVENT_IMMUNE)
                    throw new Exception("Herald did not report immunity to " + row.Name + " from " + table);
            }
        }
        herald.PlayersInRange.Remove(player);
    }

    private static void CheckVerboomApproach(PQuestCreature boss, Player player)
    {
        // Zone-local positions from INSTANCE_GUNBAD_PART1 F_OBJECT_STATE 163146 through 163739.
        int[,] pins = { {26447,43658,26372}, {26234,43477,26386}, {25825,43098,26336},
            {25828,42819,26334}, {25980,42468,26344}, {25902,42163,26342} };
        // At epoch-sized timestamps a float cannot distinguish nearby milliseconds.
        long tick = 1L << 40;
        var movementStart = typeof(WorldServer.World.Interfaces.MovementInterface)
            .GetField("_moveStartTime", BindingFlags.Instance | BindingFlags.NonPublic);
        boss.PlayersInRange.Add(player);
        for (int i = 0; i < pins.GetLength(0); ++i)
        {
            boss.AiInterface.ProcessNpcWaypoints(++tick);
            // The waypoint AI waits one tick after reaching a point before choosing the next.
            boss.AiInterface.ProcessNpcWaypoints(++tick);
            if (!boss.MvtInterface.IsMoving || boss.MvtInterface.MovementSpeed != 235)
                throw new Exception("Verboom did not start captured movement segment " + i);
            var move = OutgoingPackets(player).Last(p => p.Opcode == (byte)WorldServer.NetWork.Opcodes.F_OBJECT_STATE).ToArray();
            if (move.Length != 29 || (move[12] & 1) == 0 || move[19] != 235 || move[20] != 0 ||
                (move[22] | move[23] << 8) != pins[i,0] || (move[24] | move[25] << 8) != pins[i,1] ||
                (move[26] | move[27] << 8) != pins[i,2] || move[28] != 60)
                throw new Exception("Verboom sent an incorrect movement destination for segment " + i);
            movementStart.SetValue(boss.MvtInterface, tick);
            boss.MvtInterface.Update(tick += 5000);
            if (boss.MvtInterface.IsMoving || boss.X != pins[i,0] || boss.Y != pins[i,1] || boss.Z != pins[i,2])
                throw new Exception("Verboom missed captured position " + i);
        }
        for (int i = 0; i < 3; ++i)
            boss.AiInterface.ProcessNpcWaypoints(++tick);
        if (boss.MvtInterface.IsMoving || boss.AiInterface.CurrentWaypoint != null ||
            boss.AiInterface.CurrentWaypointID != pins.GetLength(0) - 1)
            throw new Exception("Verboom did not stop at the cauldron: moving=" + boss.MvtInterface.IsMoving +
                ", waypoint=" + boss.AiInterface.CurrentWaypointID + ", active=" + (boss.AiInterface.CurrentWaypoint != null) +
                ", world=" + boss.WorldPosition + ", AI=" + boss.AiInterface.State);
        boss.PlayersInRange.Remove(player);
        player.WorldPosition.SetCoordsFrom(boss.WorldPosition);
        player.X = boss.X; player.Y = boss.Y; player.Z = boss.Z;
    }

    private static void CheckBrazierSpawns(PQuestObjective target, Player player)
    {
        // INSTANCE_GUNBAD_PART1 frames 164910 and 164911, minus the assigned object IDs.
        string[] expected = {
            "0000058265E000007D650001C5F7064B1E00000046F30000000000000064770CC3DB000000000C4272617A696572204669726500",
            "00000471663B00007FA60001C076064B1E00000046F30001000000000064770CC3DB000000000C4272617A696572204669726500"
        };
        var fires = target.ActiveGameObjects.OrderBy(g => g.Spawn.WorldX).ToArray();
        if (fires.Length != expected.Length) throw new Exception("Herald stage needs both Brazier Fires");
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Player).GetField("_clientInstanceZoneId", fields).SetValue(player, (ushort)60);
        typeof(Player).GetField("_clientInstanceShiftX", fields).SetValue(player, (ushort)1);
        typeof(Player).GetField("_clientInstanceShiftY", fields).SetValue(player, (ushort)9);
        ZoneService._Zone_Info = player.Region.ZonesInfo;
        for (int i = 0; i < fires.Length; ++i)
        {
            var fire = fires[i];
            fire.SetOid(0x2701 + i);
            fire.SetZone(player.Zone);
            fire.OnLoad();
            fire.PlayersInRange.Add(player);
            fire.SendMeTo(player);
            var packet = OutgoingPackets(player).Last(p => p.Opcode == (byte)WorldServer.NetWork.Opcodes.F_CREATE_STATIC);
            if (BitConverter.ToString(packet.ToArray(), 5).Replace("-", "") != expected[i])
                throw new Exception("Incorrect Mad Mixas brazier payload: " + BitConverter.ToString(packet.ToArray(), 5));
        }
    }

    private static void CheckSigilPackets(PQuestObjective target, PublicQuest quest, bool upper)
    {
        var observer = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var client = (FireCaptureClient)FormatterServices.GetUninitializedObject(typeof(FireCaptureClient));
        client.Payloads = new List<string>();
        observer.Client = client;
        observer.QtsInterface = new WorldServer.World.Interfaces.QuestsInterface { PublicQuest = quest };
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Player).GetField("_clientInstanceZoneId", fields).SetValue(observer, (ushort)160);
        typeof(Player).GetField("_clientInstanceShiftX", fields).SetValue(observer, (ushort)1);
        typeof(Player).GetField("_clientInstanceShiftY", fields).SetValue(observer, (ushort)25);
        ZoneService._Zone_Info = quest.Region.ZonesInfo;
        foreach (var stone in target.ActiveGameObjects)
            stone.SendMeTo(observer);
        // F_CREATE_STATIC payloads excluding the assigned OID, ordered independently of DB reads.
        string expected = upper ? "8D3F1F6770C1F0A9CA57AD0BD2E7033E0F1ADA7359835AEAE7A0A0551BF0A5FB"
            : "6F3F339EC0910E55D6BAB72748BD4314F8874116A20AEB5EA797A18384947A83";
        using (var hash = System.Security.Cryptography.SHA256.Create())
        {
            var rows = client.Payloads.OrderBy(s => s, StringComparer.Ordinal);
            var digest = BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.ASCII.GetBytes(string.Join("\n", rows)))).Replace("-", "");
            if (digest != expected) throw new Exception("Sigil Stone packets differ from the middle-wing capture");
        }
    }

    private static Player DungeonParticipant(PublicQuest pq, ZoneMgr zone, bool order, uint characterId = 0)
    {
        var player = CreateDungeonPlayer(zone, order, characterId);
        Player.PlayersByCharId.Add(player.CharacterId, player);
        pq.AddPlayer(player);
        if (player.QtsInterface.PublicQuest != pq || !pq.ActivePlayers.Contains(player.CharacterId))
            throw new Exception("Dungeon participant did not join " + pq.Info.Name);
        player.BuffInterface.Load();
        return player;
    }

    private static Player CreateDungeonPlayer(ZoneMgr zone, bool order, uint characterId = 0)
    {
        var info = new Character { CharacterId = order ? 41u : 42u, Name = order ? "OrderFixture" : "DestructionFixture",
            Realm = (byte)(order ? 1 : 2), CareerLine = 1, Value = new Character_value { Level = 35 } };
        if (characterId != 0) { info.CharacterId = characterId; info.Name += "Partner"; }
        info.Influences = new List<Characters_influence>();
        foreach (ushort track in new ushort[] {64,65,128,129})
            info.Influences.Add(new Characters_influence((int)info.CharacterId, track, 0));
        var client = (FireCaptureClient)FormatterServices.GetUninitializedObject(typeof(FireCaptureClient));
        client._Account = new Account();
        var player = new Player(client, info);
        player.IsVisible = true;
        player.MaxHealth = 100;
        player.Health = 100;
        player.SetZone(zone);
        client.Plr = player;
        return player;
    }

    private static void CompleteChannel(GameObject altar, Player player, bool interrupt)
    {
        player.WorldPosition.SetCoordsFrom(altar.WorldPosition);
        player.X = altar.X; player.Y = altar.Y; player.Z = altar.Z;
        long start = TCPManager.GetTimeStampMS();
        altar.SendInteract(player, new WorldServer.NetWork.Handler.InteractMenu());
        player.BuffInterface.Update(start);
        var channel = player.BuffInterface.GetBuff(60000, player);
        if (channel == null) throw new Exception("Altar interaction did not start a channel");
        var deadline = typeof(NewBuff).GetField("EndTime", BindingFlags.Instance | BindingFlags.NonPublic);
        long end = (long)deadline.GetValue(channel);
        if (end < start + 5000 || end > TCPManager.GetTimeStampMS() + 5000)
            throw new Exception("Altar channel used an incorrect deadline");
        if (interrupt)
            player.WorldPosition.X += 1000;
        else
            deadline.SetValue(channel, start - 1); // Advance the buff's deadline without sleeping for every stone.
        channel.Update(TCPManager.GetTimeStampMS());
        if (!channel.BuffHasExpired) throw new Exception("Altar channel failed to end");
        player.BuffInterface.Update(TCPManager.GetTimeStampMS());
    }

    private static void CheckParticipantCredit(Player player, int expectedTrack, uint[] balances)
    {
        uint expectedPoints = balances.Last();
        if (player.Info.Influences.Any(i => i.InfluenceCount != (i.InfluenceId == expectedTrack ? expectedPoints : 0)))
            throw new Exception(player.Name + " received incorrect dungeon influence, expected " + expectedPoints + " on " + expectedTrack);
        var updates = OutgoingPackets(player).Where(p => p.Opcode == (byte)WorldServer.NetWork.Opcodes.F_INFLUENCE_UPDATE)
            .Select(p => BitConverter.ToString(p.ToArray(), 3).Replace("-", "")).ToArray();
        if (!updates.SequenceEqual(balances.Select(value => "00" + expectedTrack.ToString("X2") + "0000" + value.ToString("X8") + "01000000")))
            throw new Exception(player.Name + " received incorrect influence update packets");
    }

    private static void CheckDungeonInfluence(Player player, ushort zone, bool order)
    {
        // Client maps/zone060/influenceids.csv and maps/zone160/influenceids.csv.
        int track = zone == 60 ? (order ? 64 : 65) : (order ? 129 : 128);
        var balance = player.Info.Influences.Single(i => i.InfluenceId == track).InfluenceCount;
        if (balance == 0 || player.Info.Influences.Any(i => i.InfluenceId != track && i.InfluenceCount != 0))
            throw new Exception(player.Name + " finished with incorrect influence in zone " + zone);
        var updates = OutgoingPackets(player).Where(p => p.Opcode == (byte)WorldServer.NetWork.Opcodes.F_INFLUENCE_UPDATE)
            .Select(p => BitConverter.ToString(p.ToArray(), 3).Replace("-", "")).ToArray();
        string prefix = "00" + track.ToString("X2") + "0000";
        if (updates.Length == 0 || updates.Any(p => !p.StartsWith(prefix, StringComparison.Ordinal)) ||
            updates.Last() != prefix + balance.ToString("X8") + "01000000")
            throw new Exception(player.Name + " received incorrect dungeon influence packets in zone " + zone);
    }

    private static List<PacketOut> OutgoingPackets(Player player)
    {
        return (List<PacketOut>)typeof(Player).GetField("_packetOut", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(player);
    }

    private static Player FightFoulMouf(MySqlConnection connection, PublicQuest pq, PQuestObjective target,
        uint entry, Player nurseryPlayer, bool order)
    {
        var boss = target.ActiveCreatures.Single(c => c.Spawn.Entry == entry);
        LoadOpponent(connection, boss, nurseryPlayer);
        var partner = DungeonParticipant(pq, nurseryPlayer.Zone, order, 43);
        var party = new Group();
        foreach (Player member in new[] {nurseryPlayer, partner})
        {
            if (!party.AddMember(member, false)) throw new Exception("Could not form Nursery party");
            member.WorldGroup = party;
            member.WorldPosition.SetCoordsFrom(boss.WorldPosition);
            member.X = boss.X; member.Y = boss.Y; member.Z = boss.Z;
        }
        if (!WorldServer.World.Interfaces.CombatInterface.CanAttack(partner, boss) ||
            boss.ReceiveDamage(nurseryPlayer, boss.Health / 2) ||
            !boss.ReceiveDamage(partner, boss.Health) || target.Count != 1 || boss.ReceiveDamage(partner, 1))
            throw new Exception("Foul Mouf's death did not finish the Nursery");
        if (!pq.Players.ContainsKey(partner.CharacterId) || pq.Players[partner.CharacterId].BaseContribution == 0)
            throw new Exception("Foul Mouf's second damage contributor missed the final roll");
        return partner;
    }

    private static void CheckShadowwebKills(MySqlConnection connection, PQuestObjective target, Player player, uint entry)
    {
        // sniff_h22m41: Webspinner 20622 and Venom 21666 give no widow credit.
        if (target.Objective.Guid == 2293)
        {
            foreach (uint other in new uint[] {38719, 38721})
            {
                var spider = target.ActiveCreatures.First(c => c.Spawn.Entry == other);
                LoadOpponent(connection, spider, player);
                if (!spider.ReceiveDamage(player, spider.Health) || target.Count != 0)
                    throw new Exception("A non-widow advanced Shadowweb's kill count");
            }
        }
        var opponents = target.ActiveCreatures.Where(c => c.Spawn.Entry == entry).Take(target.Objective.Count).ToArray();
        if (opponents.Length != target.Objective.Count)
            throw new Exception("Shadowweb spawned too few of target " + entry);
        foreach (var mob in opponents)
        {
            LoadOpponent(connection, mob, player);
            int before = target.Count;
            if (!mob.ReceiveDamage(player, mob.Health) || target.Count != before + 1 || mob.ReceiveDamage(player, 1))
                throw new Exception("Shadowweb death credit differs for " + mob.Name);
        }
    }

    private static void LoadDungeonCombatData(MySqlConnection connection, uint questEntry)
    {
        string entries = "SELECT Entry FROM pquest_spawns WHERE Type=1 AND Objective IN (SELECT Guid FROM pquest_objectives WHERE Entry=" + questEntry + " AND Type<>0)";
        CreatureService._CreatureItems = Read<Creature_item>(connection, "SELECT * FROM creature_items WHERE Entry IN (" + entries + ")")
            .GroupBy(i => i.Entry).ToDictionary(g => g.Key, g => g.ToList());
        CreatureService._CreatureStats = Read<Creature_stats>(connection, "SELECT * FROM creature_stats WHERE ProtoEntry IN (" + entries + ")")
            .GroupBy(s => s.ProtoEntry).ToDictionary(g => g.Key, g => g.ToList());
        byte career = (byte)GameData.CareerLine.CAREERLINE_SHADOW_WARRIOR;
        WorldServer.Managers.CharMgr.CharacterBaseStats[career] = Read<CharacterInfo_stats>(connection,
            "SELECT * FROM characterinfo_stats WHERE CareerLine=" + career);
        // This SELECT-only harness excludes character bestiary writes.
        TokService._ToksBestiary = new Dictionary<ushort, Tok_Bestiary>();
    }

    private static void LoadOpponent(MySqlConnection connection, PQuestCreature mob, Player player)
    {
        WaypointService.TableWaypoints = Read<Waypoint>(connection,
            "SELECT * FROM waypoints WHERE CreatureSpawnGUID=" + mob.Spawn.Guid);
        mob.SetZone(player.Zone);
        mob.OnLoad();
        player.WorldPosition.SetCoordsFrom(mob.WorldPosition);
        player.X = mob.X; player.Y = mob.Y; player.Z = mob.Z;
        if (mob.Health == 0 || !WorldServer.World.Interfaces.CombatInterface.CanAttack(player, mob))
            throw new Exception("Unattackable dungeon opponent: " + mob.Name);
    }

    private static void CheckSlimeKills(PQuestObjective target, Player attacker, ZoneMgr zone, bool order)
    {
        var slimes = target.ActiveGameObjects.Take(10).ToList();
        if (slimes.Count != 10 || target.Objective.Count != 10) throw new Exception("Expected ten Nursery Slimes");
        for (int i = 0; i < slimes.Count; i++)
        {
            var slime = slimes[i];
            slime.SetZone(zone);
            slime.OnLoad();
            if (!WorldServer.World.Interfaces.CombatInterface.CanAttack(attacker, slime))
                throw new Exception("Nursery Slime refused combat for " + attacker.Realm);
            if (slime.Health > 1 && (slime.ReceiveDamage(attacker, slime.Health - 1) || target.Count != i))
                throw new Exception("Nonlethal slime damage advanced the Nursery objective");
            if (!slime.ReceiveDamage(attacker, slime.Health) || target.Count != i + 1)
                throw new Exception("Slime death failed to advance the Nursery objective");
            if (slime.ReceiveDamage(attacker, 1) || target.Count != i + 1)
                throw new Exception("Dead slime credited twice");
        }
        CheckParticipantCredit(attacker, order ? 64 : 65,
            Enumerable.Range(1, 55).Select(n => (uint)(100 * n)).Concat(new uint[] {5750}).ToArray());
        Console.WriteLine("PASS: " + attacker.Name + " killed ten distinct Nursery Slimes and received ten influence awards.");
    }

    private static void CheckTrailOfCarnage(MySqlConnection connection)
    {
        var info = Read<PQuest_Info>(connection, "SELECT * FROM pquest_info WHERE Entry=329").Single();
        info.Objectives = Read<PQuest_Objective>(connection, "SELECT * FROM pquest_objectives WHERE Guid IN (2281,2282) ORDER BY Guid");
        var keeper = Read<Creature_proto>(connection, "SELECT * FROM creature_protos WHERE Entry=2000685").Single();
        CreatureService.CreatureProtos[keeper.Entry] = keeper;
        info.Objectives[0].Creature = keeper;
        info.Objectives[0].Spawns = Read<PQuest_Spawn>(connection, "SELECT * FROM pquest_spawns WHERE Objective=2281");
        foreach (var proto in Read<GameObject_proto>(connection, "SELECT * FROM gameobject_protos WHERE Entry IN (35,100530)"))
            GameObjectService.GameObjectProtos[proto.Entry] = proto;
        var zoneInfo = Read<Zone_Info>(connection, "SELECT * FROM zone_infos WHERE ZoneId=160").Single();
        var region = (RegionMgr)FormatterServices.GetUninitializedObject(typeof(RegionMgr));
        region.ZonesInfo = new List<Zone_Info> { zoneInfo };
        var queued = new List<RegionMgr.ObjectAdd>();
        typeof(RegionMgr).GetField("_objectsToAdd", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(region, queued);
        var zone = (ZoneMgr)FormatterServices.GetUninitializedObject(typeof(ZoneMgr));
        zone.ZoneId = 160; zone.Info = zoneInfo; zone.Region = region;
        typeof(RegionMgr).GetField("_objectsToRemove", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(region, new List<RegionMgr.ObjectRemove>());
        region.Cells = new CellMgr[RegionMgr.MaxCellID, RegionMgr.MaxCellID];
        region.LoadSpawns();
        foreach (bool order in new[] { true, false })
        {
            queued.Clear();
            CheckArena(connection, zone, queued, order);
        }
        queued.Clear();
        var pq = new PublicQuest(info);
        pq.SetZone(zone);
        pq.Loaded = true;
        pq.Start();
        var keepers = queued.Select(q => q.Obj).OfType<PQuestCreature>().Select(c => c.Spawn).OrderByDescending(s => s.WorldY).ToArray();
        if (keepers.Length != 3 || queued.Count != 3) throw new Exception("Expected three unlit caves at stage start");
        // Mix the population and stage spawns, in a different order from the first capture.
        keepers[1] = Read<Creature_spawn>(connection, "SELECT * FROM creature_spawns WHERE Guid=1081534 AND Entry=2000685").Single();
        int[] expectedFireY = { 222023, 219056, 209941 }; // Southern, western, northern cave, in client coordinates.
        for (int i = 0; i < keepers.Length; i++)
        {
            var spawn = keepers[i];
            pq.HandleEvent(null, Objective_Type.QUEST_KILL_MOB, keeper.Entry, 0, 0, null, spawn);
            if (queued.Count != 3 + i * 31) throw new Exception("Contribution without a kill lit a cave");
            pq.HandleEvent(null, Objective_Type.QUEST_KILL_MOB, keeper.Entry, 1, 0, null, spawn);
            int expected = i == 2 ? 184 : 31 * (i + 1);
            if (queued.Count != 3 + expected) throw new Exception("Wrong number of fires on keeper " + (i + 1));
            var first = (GameObject)queued[3 + i * 31].Obj;
            if (first.Spawn.DisplayID != 207 || first.Spawn.WorldY - 778240 != expectedFireY[i])
                throw new Exception("Keeper lit another cave's fire trail");
        }
        var fires = queued.Select(q => q.Obj).OfType<GameObject>().ToList();
        if (pq.Stage.StageName != "Stage III" || fires.Any(f => f.IsDisposed || f.VfxState != 0 || f.Flags != f.Spawn.GetUnk(3)))
            throw new Exception("Fires must remain active through the Bloodbeast transition with the captured flags");
        ZoneService._Zone_Info = region.ZonesInfo;
        foreach (uint entry in new uint[] { 35, 100530 })
            GameObjectService.GameObjectLoots[entry] = Read<GameObject_loot>(connection, "SELECT * FROM gameobject_loots WHERE Entry=" + entry);
        var observer = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var client = (FireCaptureClient)FormatterServices.GetUninitializedObject(typeof(FireCaptureClient));
        client.Payloads = new List<string>();
        observer.Client = client;
        observer.QtsInterface = new WorldServer.World.Interfaces.QuestsInterface { PublicQuest = pq };
        var fields = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Player).GetField("_clientInstanceZoneId", fields).SetValue(observer, (ushort)160);
        typeof(Player).GetField("_clientInstanceShiftX", fields).SetValue(observer, (ushort)1);
        typeof(Player).GetField("_clientInstanceShiftY", fields).SetValue(observer, (ushort)25);
        PacketOut.SizeLen = 2;
        foreach (var fire in fires)
            fire.SendMeTo(observer);
        var rows = client.Payloads.OrderBy(s => s, StringComparer.Ordinal);
        using (var hash = System.Security.Cryptography.SHA256.Create())
        {
            var digest = BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.ASCII.GetBytes(string.Join("\n", rows)))).Replace("-", "");
            if (digest != "48572173CA0794E91A93FE2CD726A846067DB21CF075C30441792B6AAD8696E3")
                throw new Exception("Flame packets differ from the Trail of Carnage and bastion_stairs captures");
        }
        pq.Failed();
        if (fires.Any(f => !f.IsDisposed)) throw new Exception("Failed quest left flames in the region");
        pq.Reset();
        pq.HandleEvent(null, Objective_Type.QUEST_KILL_MOB, keeper.Entry, 1, 0, null, keepers[0]);
        if (queued.Select(q => q.Obj).OfType<GameObject>().Count(f => !f.IsDisposed) != 31)
            throw new Exception("A fresh run did not relight the cave");
        pq.End();
        CheckRewardChest(pq, queued.Select(q => q.Obj).OfType<GoldChest>().Single());
        Console.WriteLine("PASS: Trail of Carnage lights 31 fires per credited cave, adds 91 in the chamber, and clears and rearms after failure.");
    }

    private static void CheckArena(MySqlConnection connection, ZoneMgr zone, List<RegionMgr.ObjectAdd> queued, bool order)
    {
        foreach (var proto in Read<Creature_proto>(connection,
            "SELECT * FROM creature_protos WHERE Entry IN (2000671,2000673,2000682,2000683,47389,2000684,2000687)"))
            CreatureService.CreatureProtos[proto.Entry] = proto;
        PQuestService._PQuests = Read<PQuest_Info>(connection, "SELECT * FROM pquest_info WHERE Entry IN (329,501)").ToDictionary(q => q.Entry);
        foreach (var quest in PQuestService._PQuests.Values)
        {
            quest.Objectives = Read<PQuest_Objective>(connection, "SELECT * FROM pquest_objectives WHERE Type<>0 AND Entry=" + quest.Entry);
            foreach (var obj in quest.Objectives)
            {
                PQuestService.GeneratePQuestObjective(obj, quest);
                obj.Spawns = Read<PQuest_Spawn>(connection, "SELECT * FROM pquest_spawns WHERE Objective=" + obj.Guid);
            }
        }
        var pq = new PublicQuest(PQuestService._PQuests[329]);
        var observer = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var client = (FireCaptureClient)FormatterServices.GetUninitializedObject(typeof(FireCaptureClient));
        observer.Client = client;
        observer.ObjectsInRange = new List<WorldServer.World.Objects.Object>();
        observer.QtsInterface = new WorldServer.World.Interfaces.QuestsInterface { PublicQuest = pq };
        observer.QtsInterface.SetOwner(observer);
        PacketOut.SizeLen = 2;
        pq.SetZone(zone);
        pq.Loaded = true;
        pq.Start();
        if (pq.Stage.StageId != 1 || pq.Stage.Objectives.Count != 2) throw new Exception("Missing Trail of Carnage Stage I");
        CheckStagePacket(pq, observer, client, 1, "90a83ddd3fdaa5310b6ea8fbd24003764e772f3260b47c927ead83fc2f7b70ef");
        LoadDungeonCombatData(connection, 329);
        var attacker = DungeonParticipant(pq, zone, order);
        Player.PlayersByCharId.Add(1, observer);
        pq.ActivePlayers.Add(1);
        client.Updates = new List<string>();
        queued.Clear();
        var beastmen = pq.Stage.Objectives[0].ActiveCreatures.Take(12).ToArray();
        if (beastmen.Length != 12) throw new Exception("Not enough beastmen to open the arena");
        foreach (var beastman in beastmen)
        {
            if (queued.Count != 0) throw new Exception("Arena opened before the twelfth kill");
            LoadOpponent(connection, beastman, attacker);
            if (!beastman.ReceiveDamage(attacker, beastman.Health))
                throw new Exception("Beastman survived lethal damage");
        }
        LoadDungeonCombatData(connection, 501);
        foreach (int expected in new int[] { 10, 5, 1 })
        {
            var wave = queued.Select(q => q.Obj).OfType<PQuestCreature>().ToList();
            if (wave.Count != expected) throw new Exception("Wrong arena wave size: " + wave.Count);
            CheckStagePacket(pq, observer, client, 2, expected == 10 ? "1d6ee9cd69dbc2a1c6d44ad156269e22c4bc30e0a50a2a994b761250811a5c1e" :
                expected == 5 ? "a987fd780c0d003762a6a4852f904e8e6e295a176bd62a00b91c49be9e406de3" :
                "eff05138fe925f1c94c1782fd838bafc30c0fc8f89b24235fa3e9e81c033a11d");
            queued.Clear();
            foreach (var mob in wave)
            {
                LoadOpponent(connection, mob, attacker);
                if (!mob.ReceiveDamage(attacker, mob.Health))
                    throw new Exception("Arena opponent survived lethal damage");
                if (expected == 10 && mob == wave[0])
                {
                    client.Stages.Clear();
                    pq.SendCurrentStage(observer);
                    if (client.Stages.Count != 2) throw new Exception("Late observer did not receive both quests");
                    byte[] arena = client.Stages[1];
                    int firstRow = 17 + arena[9];
                    if (arena[firstRow + 3] != 0 || arena[firstRow + 4] != 1)
                        throw new Exception("Late observer did not receive the first champion kill");
                }
            }
            if (expected > 1 && pq.Stage.Objectives[1].Count != (expected == 10 ? 1 : 2))
                throw new Exception("Wave completion did not credit its parent exactly once");
        }
        if (pq.Stage.StageId != 2 || queued.Count != 3 || queued.Any(q => ((PQuestCreature)q.Obj).Spawn.Entry != 2000685))
            throw new Exception("Arena completion did not open the three Ragekeeper caves");
        if (client.Updates.Count(p => p == "000001490102000006BF010000") != 3 ||
            client.Updates.Count(p => p == "000001F5010200000C59000000") != 10 ||
            client.Updates.Count(p => p == "000001F5010200000C5B000000") != 5 ||
            !client.Updates.Contains("000001490302000006BF0100000000") ||
            !client.Updates.Contains("000001F5030200000C5D0100000000"))
            throw new Exception("Arena progress and completion notices differ from the retail trace");
        pq.ActivePlayers.Remove(1);
        Player.PlayersByCharId.Remove(1);
        LoadDungeonCombatData(connection, 329);
        foreach (var keeper in queued.Select(q => (PQuestCreature)q.Obj).ToArray())
        {
            LoadOpponent(connection, keeper, attacker);
            if (!keeper.ReceiveDamage(attacker, keeper.Health))
                throw new Exception("Ragekeeper survived lethal damage");
        }
        if (pq.Stage.StageId != 3 || queued.Count(q => q.Obj is GameObject) != 184)
            throw new Exception("The continuous arena run failed to light the Bloodbeast chamber");
        var bloodbeast = pq.Stage.Objectives.Single().ActiveCreatures.Single();
        LoadOpponent(connection, bloodbeast, attacker);
        if (!bloodbeast.ReceiveDamage(attacker, bloodbeast.Health) || queued.Count(q => q.Obj is GoldChest) != 1)
            throw new Exception("Bloodbeast death failed to award one Trail of Carnage chest");
        CheckDungeonInfluence(attacker, zone.ZoneId, order);
        pq.RemovePlayer(attacker, true);
        Player.PlayersByCharId.Remove(attacker.CharacterId);
        CheckRewardChest(pq, queued.Select(q => q.Obj).OfType<GoldChest>().Single());
        pq.HandleEvent(null, Objective_Type.QUEST_KILL_MOB, 2000673, 1, 0);
        if (pq.Stage.Objectives[0].Count != 1)
            throw new Exception("The alternate beastman stopped counting after the Trail reopened");
        pq.Dispose();
        Console.WriteLine("PASS: " + attacker.Realm + " defeated all three Ragekeepers and the Bloodbeast after the arena waves.");
    }

    private static void CheckGunbadStagePacket(PublicQuest pq)
    {
        // INSTANCE_GUNBAD_PART1 frames 152460, 163027 and 164915 with the current
        // counts set to zero for a fresh run and the four elapsed-time-dependent bytes cleared.
        string[] digests = pq.Info.Entry == 181
            ? new[] { "3F15A9FEAC49A5C6F67440E0C6560B3ED4C096B007848172B272F76F30B35C33", "397E9EE761CC6AE29D60171C69345A7E4F2B7752F41FDECF6A0EBAD240D36A53" } // Frames 220711 and 245478.
            : new[] {
            "5CF02A3AAF1F234FA53D570CCF796DCDCEE8BEB85C570B2E692AF55C740B6828",
            "C510EE59AAB01F06FDA898EA2D570349AD694A89FA58995C45685E48212C4D8D",
            "443F6B90FDB160228BA452D21C1BCBF66F8AA9FE18FF6F66A07DC8F60271C860"
        };
        if (pq.Info.Entry == 511)
        {
            // sniff_h22m41, frames 76883 (zero widow kills) and 24428 (both bosses).
            digests = new[] { "1D93909B108AC20F5D88275EE615CE5D28CE09DF022C337CF1762DC0C7C559ED",
                "CB64094FB83EB73EBD5A77F82114678D5F49141C85B71E2C4743086478E2CC35" };
        }
        var observer = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        var client = (FireCaptureClient)FormatterServices.GetUninitializedObject(typeof(FireCaptureClient));
        observer.Client = client;
        observer.ObjectsInRange = new List<WorldServer.World.Objects.Object>();
        observer.QtsInterface = new WorldServer.World.Interfaces.QuestsInterface { PublicQuest = pq };
        observer.QtsInterface.SetOwner(observer);
        int remainingTimeOffset = pq.Info.Entry == 181 && pq.Stage.StageId == 2 ? 17 : 13;
        CheckStagePacket(pq, observer, client, 1, digests[pq.Stage.Number], remainingTimeOffset);
    }

    private static void CheckStagePacket(PublicQuest pq, Player observer, FireCaptureClient client, int expected, string digest, int remainingTimeOffset = 0)
    {
        client.Stages = new List<byte[]>();
        pq.SendCurrentStage(observer);
        if (client.Stages.Count != expected) throw new Exception("Missing tracker for a new observer");
        byte[] payload = client.Stages.Last();
        if (remainingTimeOffset > 0)
            Array.Clear(payload, payload.Length - remainingTimeOffset, 4);
        using (var hash = System.Security.Cryptography.SHA256.Create())
            if (!string.Equals(BitConverter.ToString(hash.ComputeHash(payload)).Replace("-", ""), digest, StringComparison.OrdinalIgnoreCase))
                throw new Exception("Stage info differs from retail: " + BitConverter.ToString(payload).Replace("-", ""));
    }

    private sealed class FireCaptureClient : WorldServer.NetWork.GameClient
    {
        public FireCaptureClient() : base(null) { }
        public List<string> Payloads;
        public List<byte[]> Stages;
        public List<string> Updates;
        public List<string> Interactions;
        public string BagMenu;
        public override void SendPacket(PacketOut packet)
        {
            byte[] bytes = packet.ToArray();
            if (bytes[2] == (byte)WorldServer.NetWork.Opcodes.F_MYSTERY_BAG)
                BagMenu = BitConverter.ToString(bytes, 3).Replace("-", "");
            if (bytes[2] == (byte)WorldServer.NetWork.Opcodes.F_INTERACT_RESPONSE && Interactions != null)
                Interactions.Add(BitConverter.ToString(bytes, 3).Replace("-", ""));
            if (bytes[2] == (byte)WorldServer.NetWork.Opcodes.F_OBJECTIVE_UPDATE && Updates != null)
                Updates.Add(BitConverter.ToString(bytes, 3).Replace("-", ""));
            if (bytes[2] == (byte)WorldServer.NetWork.Opcodes.F_OBJECTIVE_INFO && Stages != null)
                Stages.Add(bytes.Skip(3).ToArray());
            if (bytes[2] == (byte)WorldServer.NetWork.Opcodes.F_CREATE_STATIC)
                Payloads.Add(BitConverter.ToString(bytes, 5).Replace("-", ""));
        }
    }

    private static List<T> Read<T>(MySqlConnection connection, string sql) where T : new()
    {
        var result = new List<T>();
        using (var command = new MySqlCommand(sql, connection))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                var value = new T();
                for (int i = 0; i < reader.FieldCount; ++i)
                {
                    PropertyInfo property = typeof(T).GetProperty(reader.GetName(i));
                    if (property == null || !property.CanWrite || reader.IsDBNull(i)) continue;
                    object field = reader.GetValue(i);
                    if (property.PropertyType == typeof(ushort[]))
                        field = Utils.ConvertStringToArray<ushort>((string)field).ToArray();
                    else if (property.PropertyType == typeof(byte[]))
                        field = Utils.ConvertStringToArray<byte>((string)field).ToArray();
                    else
                        field = Convert.ChangeType(field, property.PropertyType);
                    property.SetValue(value, field, null);
                }
                result.Add(value);
            }
        }
        return result;
    }
}
