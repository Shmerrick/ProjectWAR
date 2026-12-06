using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Threading;
using System.Xml;
using Common;
using FrameWork;
using MySql.Data.MySqlClient;
using WorldServer.Managers;
using WorldServer.NetWork.Handler;
using WorldServer.Services.World;
using WorldServer.World.Interfaces;
using WorldServer.World.Map;
using WorldServer.World.Objects;
using WorldServer.World.Objects.PublicQuests;

// Verifies that a stack-count change and a money change reach the database on the next ORM pass,
// without the owner's 60s autosave. Writes only rows under a reserved, unowned fixture character
// key and removes them in finally.
internal static class CrashWindowPersistenceChecks
{
    private const uint Fixture = uint.MaxValue;

    private static void Main()
    {
        AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libs", new AssemblyName(args.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        int result = 0;
        try { Run(); }
        catch (Exception error) { Console.Error.WriteLine(error); result = 1; }
        // The ORM's persistence pump is a foreground thread.
        Environment.Exit(result);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static long Scalar(MySqlConnection connection, string sql)
    {
        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            object value = command.ExecuteScalar();
            return value == null || value is DBNull ? -1 : Convert.ToInt64(value);
        }
    }

    // The pump wakes every 5s; ForceSave makes that wake-up a save pass. Poll rather than sleep a fixed time.
    private static bool WaitFor(MySqlConnection connection, string sql, long expected)
    {
        for (int i = 0; i < 30; i++)
        {
            if (Scalar(connection, sql) == expected)
                return true;
            Thread.Sleep(500);
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run()
    {
        var config = new XmlDocument();
        config.Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs", "World.xml"));
        var settings = new WorldServer.Configs.WorldConfigs();
        settings.ZoneFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, config.DocumentElement["ZoneFolder"].InnerText);
        typeof(Player).Assembly.GetType("WorldServer.Program").GetField("Config").SetValue(null, settings);
        XmlNode db = config.DocumentElement.SelectSingleNode("CharacterDatabase");
        var builder = new MySqlConnectionStringBuilder(db["Custom"].InnerText);
        builder.Server = db["Server"].InnerText;
        builder.Port = uint.Parse(db["Port"].InnerText);
        builder.Database = db["Database"].InnerText.Replace("%name%", "characters");
        builder.UserID = db["Username"].InnerText;
        builder.Password = db["Password"].InnerText;

        using (var connection = new MySqlConnection(builder.ConnectionString))
        {
            connection.Open();
            Assert(Scalar(connection, "SELECT GET_LOCK('ProjectWAR_CrashWindowPersistenceChecks',0)") == 1, "Another persistence check is running");
            Assert(Scalar(connection, "SELECT (SELECT COUNT(*) FROM characters WHERE CharacterId=4294967295) + " +
                "(SELECT COUNT(*) FROM characters_items WHERE CharacterId=4294967295) + " +
                "(SELECT COUNT(*) FROM characters_mails WHERE CharacterId=4294967295 OR Guid=-10001) + " +
                "(SELECT COUNT(*) FROM characters_value WHERE CharacterId=4294967295)") == 0, "Reserved fixture key must be unused");
            try
            {
                var orm = new MySQLObjectDatabase(new MySqlDataConnection(builder.ConnectionString, builder.Database));
                orm.RegisterDataObject(typeof(CharacterItem));
                orm.RegisterDataObject(typeof(Character_value));
                orm.RegisterDataObject(typeof(Character_mail));
                CharMgr.Database = orm;

                // Fixture rows, inserted the way the server inserts them.
                var row = new CharacterItem { Guid = long.MaxValue - 1, CharacterId = Fixture, Entry = 208470, SlotId = 40, Counts = 20 };
                var value = new Character_value { CharacterId = Fixture, Money = 1000, ZoneId = 65, RegionId = 65 };
                orm.AddObject(row);
                orm.AddObject(value);
                orm.ForceSave();
                Assert(WaitFor(connection, "SELECT Counts FROM characters_items WHERE CharacterId=4294967295", 20), "Fixture item inserted");
                Assert(WaitFor(connection, "SELECT Money FROM characters_value WHERE CharacterId=4294967295", 1000), "Fixture value inserted");
                Assert(row.IsValid && value.IsValid, "Inserted rows are valid for update");

                var player = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
                player.Info = new Character { CharacterId = Fixture };
                player._Value = value;

                // A stack drop, as when part of it is traded, mailed or crafted. No player autosave runs.
                var item = new Item(player) { CharSaveInfo = row };
                item.Count = 12;
                // Money, as when gold is mailed, deposited or paid for an auction.
                Assert(player.RemoveMoney(300), "Fixture has the money to remove");

                // The receiving side of such a transfer calls ForceSave (CharMgr.CreateItem) or is a mail
                // flushed on the same pass; the changes above must ride that pass, not the 60s autosave.
                orm.ForceSave();
                Assert(WaitFor(connection, "SELECT Counts FROM characters_items WHERE CharacterId=4294967295", 12),
                    "A stack count change is written on the next pass, not the owner's autosave");
                Assert(WaitFor(connection, "SELECT Money FROM characters_value WHERE CharacterId=4294967295", 700),
                    "A money change is written on the next pass, not the owner's autosave");

                // Writing the same count again queues nothing new and changes nothing.
                item.Count = 12;
                Assert(Scalar(connection, "SELECT Counts FROM characters_items WHERE CharacterId=4294967295") == 12, "Unchanged count is stable");

                Console.WriteLine("PASS: stack counts and money reach the database on the next ORM pass, closing the crash window.");
                CheckRewardClaim(connection, player);
                CheckPersistentDungeonRecovery(connection);
            }
            finally
            {
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "DELETE FROM characters_items WHERE CharacterId=4294967295; " +
                        "DELETE FROM characters_mails WHERE CharacterId=4294967295; " +
                        "DELETE FROM characters_value WHERE CharacterId=4294967295; " +
                        "SELECT RELEASE_LOCK('ProjectWAR_CrashWindowPersistenceChecks')";
                    command.ExecuteNonQuery();
                }
            }
        }
    }

    private static void CheckPersistentDungeonRecovery(MySqlConnection connection)
    {
        // Release zone_infos 65 and 161, instance_infos zone 65 (no exit), zone_respawns row 6.
        var lair = new Zone_Info { ZoneId = 65, Region = 65, Type = 6, OffX = 300, OffY = 300 };
        var capital = new Zone_Info { ZoneId = 161, Region = 17, OffX = 100, OffY = 24 };
        ZoneService._Zone_Info = new List<Zone_Info> { lair, capital };
        InstanceService._InstanceInfo = new Dictionary<uint, Instance_Info> { {65, new Instance_Info { ZoneID = 65 }} };
        var respawns = new List<Zone_Respawn> { new Zone_Respawn { RespawnID = 6, ZoneID = 161, Realm = 2,
            PinX = 30193, PinY = 44848, PinZ = 17384, WorldO = 562 } };
        Assert(ClientFileMgr.GetHeight(161, 30193, 44848) >= 0, "The capital landing must use the Release height map");
        typeof(ZoneService).GetField("_zoneRespawns", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, respawns);
        var region = (RegionMgr)FormatterServices.GetUninitializedObject(typeof(RegionMgr));
        region.RegionId = 17;
        region.ZonesInfo = new List<Zone_Info> { capital };
        var transfers = new List<RegionMgr.ObjectAdd>();
        typeof(RegionMgr).GetField("_objectsToAdd", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(region, transfers);
        WorldMgr._Regions.Add(region);
        try
        {
            var first = LoginFromStoredPosition(65, transfers);
            CharMgr.Database.ForceSave();
            Assert(WaitFor(connection, "SELECT COUNT(*) FROM characters_value WHERE CharacterId=4294967295 AND " +
                "ZoneId=161 AND RegionId=17 AND WorldX=439793 AND WorldY=143152 AND WorldZ=17384 AND WorldO=562", 1),
                "The complete capital position must reach the character database");
            transfers.Clear();
            var second = LoginFromStoredPosition(161, transfers);
            Assert(!ReferenceEquals(first, second) && second.WorldX == 439793 && second.WorldY == 143152 &&
                second.RegionId == 17 && second.WorldZ == 17384 && second.WorldO == 562,
                "A freshly loaded character must retain the recovered position on the second login");
            Console.WriteLine("PASS: Gunbad lair cold login persists the capital position and a second login loads it from SQL.");
        }
        finally { WorldMgr._Regions.Remove(region); }
    }

    private static Character_value LoginFromStoredPosition(ushort expectedZone, List<RegionMgr.ObjectAdd> transfers)
    {
        var value = CharMgr.Database.SelectObject<Character_value>("CharacterId=4294967295");
        Assert(value != null && value.ZoneId == expectedZone, "Cold login must load the expected starting zone");
        var client = (ClaimClient)FormatterServices.GetUninitializedObject(typeof(ClaimClient));
        var player = (Player)FormatterServices.GetUninitializedObject(typeof(Player));
        player.Info = new Character { CharacterId = Fixture, Realm = 2, Value = value };
        player.Realm = GameData.Realms.REALMS_REALM_DESTRUCTION;
        player._Value = value;
        player.Client = client;
        client.Plr = player;
        MovementHandlers.F_INIT_PLAYER(client, new PacketIn(new byte[0], 0, 0));
        Assert(transfers.Count == 1 && transfers[0].Obj == player && transfers[0].ZoneId == 161,
            "Each login must queue the player once in the Inevitable City");
        return value;
    }

    private static void CheckRewardClaim(MySqlConnection connection, Player winner)
    {
        // Normal Mad Mixas (515). A one-row loot pool makes a reroll on retry observable.
        var info = new PQuest_Info { Entry = 515, Name = "Mad Mixas", PQType = 1, PQDifficult = 3, PQTier = 3, PQCraftingBag = 3, CompletionResetSeconds = 180 };
        var proto = new GameObject_proto { Entry = 188, Name = "Chest" };
        var spawn = new GameObject_spawn();
        spawn.BuildFromProto(proto);
        winner.Info.CareerLine = 1;
        var eligible = new ContributionInfo(winner) { BaseContribution = 100, PlayerName = "RewardFixture" };
        var optedOut = new ContributionInfo(winner) { PlayerCharId = 1, PlayerName = "Passed", BaseContribution = 100, OptOutType = 1 };
        var participants = new Dictionary<uint, ContributionInfo> { { Fixture, eligible }, { 1, optedOut } };
        CheckGoldOptOut(winner, spawn, info);
        PacketOut.SizeLen = 2;
        var client = (ClaimClient)FormatterServices.GetUninitializedObject(typeof(ClaimClient));
        winner.Client = client;
        Player.PlayersByCharId.Add(Fixture, winner);
        GoldChest chest;
        try { chest = new GoldChest(spawn, info, ref participants, 1, null); }
        finally { Player.PlayersByCharId.Remove(Fixture); }
        Assert(eligible.BagWon == 5 && optedOut.BagWon == 0, "Only eligible entrant receives the guaranteed gold bag");
        var reward = new PQuest_Loot { PQType = 1, PQTier = 3, Career = 1, Bag = 5, ItemID = 431000, BagMoney = 3125 };
        PQuestService._PQLoot = new List<PQuest_Loot> { reward };
        var bagInfo = new Item_Info { Entry = 9980, MaxStack = 1, Name = "Massive Loot Bag", Unk27 = new byte[27] };
        ItemService._Item_Info = new Dictionary<uint, Item_Info> { { bagInfo.Entry, bagInfo } };
        var scoreboard = client.Scoreboard;
        Assert(scoreboard.Length == 1723 && scoreboard[34] == 2 &&
            scoreboard[1691] == 0 && scoreboard[1692] == 2 && scoreboard[1693] == 0xbf && scoreboard[1694] == 0x20,
            "Scoreboard reports two contributors and the 180000 ms reset");
        winner.TokInterface = new TokInterface();
        winner.QtsInterface = new QuestsInterface();
        winner.QtsInterface.SetOwner(winner);
        winner.ItmInterface = new ItemsInterface { Items = new Item[ItemsInterface.OVERFLOW_END_SLOT] };
        winner.ItmInterface.SetOwner(winner);
        typeof(ItemsInterface).GetField("_playerOwner", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(winner.ItmInterface, winner);
        ushort first = ItemsInterface.INVENTORY_START_SLOT;
        for (ushort slot = first; slot < first + 32; slot++)
            winner.ItmInterface.Items[slot] = new Item(winner) { Info = bagInfo, CharSaveInfo = new CharacterItem { Counts = 1 } };
        var single = new InteractMenu { Menu = 12 };
        var all = new InteractMenu { Menu = 13 };
        chest.SendInteract(winner, new InteractMenu());
        Assert(client.LootRows == 1 && client.LootSlot == scoreboard[1654] - 1, "Winner sees one bag in the slot for their roll position");
        chest.SendInteract(winner, single);
        Assert(client.LootRows == 1, "A full inventory leaves the bag in the chest window");
        Assert(chest.GenerateBag(Fixture).talisman[0].Entry == 431000, "Full inventory preserves the selected prize");
        reward.ItemID = 431012;
        winner.ItmInterface.Items[first] = null;
        client.FailInventoryPacket = true;
        bool failedDuringNotification = false;
        try { chest.SendInteract(winner, all); }
        catch (IOException) { failedDuringNotification = true; }
        Assert(failedDuringNotification, "Exercised failed inventory notification after grant");
        client.FailInventoryPacket = false;
        chest.SendInteract(winner, single);
        Assert(client.LootRows == 0, "Repeat claim shows an empty chest after failed notification");
        Assert(chest.GenerateBag(Fixture) == null, "A completed claim consumes the award");
        Assert(WaitFor(connection, "SELECT COUNT(*) FROM characters_items WHERE CharacterId=4294967295 AND Entry=9980 AND Talismans='431000:1:0:0;' AND PrimaryDye=3 AND SecondaryDye=3125", 1),
            "Retry inserts the original bag contents and crafting choice into the character database");
        Assert(Scalar(connection, "SELECT COUNT(*) FROM characters_items WHERE CharacterId=4294967295 AND Entry=9980") == 1,
            "Repeat claim grants exactly one bag");
        Console.WriteLine("PASS: winning PQ bag survives full inventory, retains its contents and persists once after retry.");

        // Let a second chest expire after the winner attempts to claim it with full bags.
        winner.Info.Mails = new List<Character_mail>();
        CharMgr.Chars.Add(Fixture, winner.Info);
        typeof(CharMgr).GetField("_maxMailGuid", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, -10002);
        chest.Dispose();
        var unclaimed = new GoldChest(spawn, info, ref participants, 1, null);
        unclaimed.SendInteract(winner, all);
        reward.ItemID = 431000;
        var region = (RegionMgr)FormatterServices.GetUninitializedObject(typeof(RegionMgr));
        var zone = (ZoneMgr)FormatterServices.GetUninitializedObject(typeof(ZoneMgr));
        zone.Region = region;
        typeof(RegionMgr).GetField("_objectsToRemove", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(region, new List<RegionMgr.ObjectRemove>());
        unclaimed.SetZone(zone);
        long tick = TCPManager.GetTimeStampMS();
        unclaimed.EvtInterface.Update(tick);
        unclaimed.EvtInterface.Update(tick + 179999);
        Assert(!unclaimed.PendingDisposal && winner.Info.Mails.Count == 0, "Prize remains available before chest expiry");
        unclaimed.EvtInterface.Update(tick + 180000);
        Assert(unclaimed.PendingDisposal, "Chest timer requests disposal at three minutes");
        unclaimed.Dispose();
        unclaimed.Dispose();
        unclaimed.TakeLoot(winner);
        Assert(winner.Info.Mails.Count == 1, "Expiry delivers one unclaimed bag and never mails the claimed bag");
        CharMgr.Database.ForceSave();
        const string mailRows = "SELECT COUNT(*) FROM characters_mails WHERE CharacterId=4294967295";
        Assert(WaitFor(connection, mailRows, 1), "Unclaimed bag reaches the mailbox database");
        Assert(Scalar(connection, mailRows + " AND ItemsString='9980:431012''1''0''0;!3-3125:1|'") == 1,
            "Mailed attachment retains the prize and crafting choice rolled before expiry");
        Console.WriteLine("PASS: unclaimed PQ bag keeps its roll through expiry and is mailed exactly once.");

        PQuestService._PQLoot_Crafting = new List<PQuest_Loot_Crafting>();
        uint initialMoney = winner.GetMoney();
        winner.ItmInterface.GetItemfromMysterybag(first, 255);
        winner.ItmInterface.GetItemfromMysterybag(first, 255);
        CharMgr.Database.ForceSave();
        Assert(WaitFor(connection, "SELECT Money FROM characters_value WHERE CharacterId=4294967295", initialMoney + 3125),
            "The cash choice credits the character once");
        Assert(WaitFor(connection, "SELECT COUNT(*) FROM characters_items WHERE CharacterId=4294967295 AND Entry=9980", 0),
            "The redeemed inventory bag is consumed");
        Console.WriteLine("PASS: cash survives inventory and mail persistence and the inventory choice pays once.");
    }

    private static void CheckGoldOptOut(Player winner, GameObject_spawn spawn, PQuest_Info info)
    {
        var pool = new Dictionary<uint, ContributionInfo>();
        // The Hard-rated normal PQ awards at most seven non-gold bags. All eight
        // gold opt-outs rank ahead of the eligible contributor, leaving gold available.
        for (uint i = 1; i <= 8; i++)
            pool.Add(i, new ContributionInfo(winner) { PlayerCharId = i, OptOutType = 2, BaseContribution = 100, PersistenceBonus = 5000 });
        pool.Add(Fixture, new ContributionInfo(winner) { BaseContribution = 100 });
        new GoldChest(spawn, info, ref pool, 1, null);
        Assert(pool[Fixture].BagWon == 5, "A gold opt-out cannot end the roll while eligible winners remain");
        for (uint i = 1; i <= 8; i++)
            Assert(pool[i].BagWon != 5, "A gold opt-out received gold");
    }

    private sealed class ClaimClient : WorldServer.NetWork.GameClient
    {
        public ClaimClient() : base(null) { }
        public bool FailInventoryPacket;
        public int LootRows = -1;
        public int LootSlot;
        public byte[] Scoreboard;
        public override void SendPacket(PacketOut packet)
        {
            if (FailInventoryPacket && packet.Opcode == (byte)WorldServer.NetWork.Opcodes.F_GET_ITEM)
                throw new IOException("Injected inventory packet failure");
            if (packet.Opcode == (byte)WorldServer.NetWork.Opcodes.F_INTERACT_RESPONSE)
            {
                byte[] bytes = packet.ToArray();
                LootRows = bytes[4];
                LootSlot = LootRows > 0 ? bytes[5] : -1;
            }
            if (packet.Opcode == (byte)WorldServer.NetWork.Opcodes.F_PQLOOT_TRIGGER)
                Scoreboard = packet.ToArray();
        }
    }
}
