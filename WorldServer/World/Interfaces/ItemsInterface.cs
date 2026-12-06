using Common;
using FrameWork;
using GameData;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;
using SystemData;
using WorldServer.Managers;
using WorldServer.NetWork.Handler;
using WorldServer.Services.World;
using WorldServer.World.Abilities;
using WorldServer.World.Abilities.Buffs;
using WorldServer.World.Abilities.Components;
using WorldServer.World.Abilities.Objects;
using WorldServer.World.Objects;
using Item = WorldServer.World.Objects.Item;
using Opcodes = WorldServer.NetWork.Opcodes;

namespace WorldServer.World.Interfaces
{
    public enum ItemResult
    {
        RESULT_OK = 0,
        RESULT_MAX_BAG = 1, // Sac Plein
        RESULT_ITEMID_INVALID = 2,// Item incorrect
    };

    public class ItemsInterface : BaseInterface
    {
        #region Define

        public static ushort MY_TRADE_SLOT = 232;
        public static ushort OTHER_TRADE_SLOT = 241;
        public static ushort TALISMAN_SLOT_WINDOW = 255;
        public static ushort BUY_BACK_SLOT = 20;
        public static ushort BASE_BAG_PRICE = 100;
        public static ushort MAX_TRADE_SLOT = 9;
        public static ushort INVENTORY_SLOT_COUNT = 16;
        public static ushort MAX_EQUIPMENT_SLOT = 40;
        public static ushort INVENTORY_START_SLOT = 40;
        public static ushort CRAFTING_START_SLOT = 400;
        public static ushort CURRENCY_START_SLOT = 500;
        public static ushort AUTO_EQUIP_SLOT = 600;
        public static ushort AUTO_BANK_SLOT = 603;
        public static ushort AUTO_GUILD_BANK_SLOT = 606;
        public static ushort BANK_START_SLOT = 800;
        public static ushort BANK_END_SLOT = 1039;
        public static ushort OVERFLOW_START_SLOT = 1100;
        public static ushort OVERFLOW_END_SLOT = 1150;
        public static ushort BANK_SLOT_COUNT = 8;
        public static ushort BASE_BANK_PRICE = 60000;
        public static ushort BASE_BANK_INTERVAL = 20000;
        public static ushort DELETE_SLOT = 1040;
        public static ushort QUEST_START_SLOT = 700;

        #endregion

        private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

        public float BolsterFactor;

        public Item[] Items;
        private long _movedItems = 0;
        private byte _bagBuy;
        public byte BagBuy
        {
            get
            {
                if (_playerOwner != null)
                    return _playerOwner._Value.BagBuy;
                return _bagBuy;
            }
            set
            {
                if (_playerOwner != null)
                    _playerOwner._Value.BagBuy = value;
                else
                    _bagBuy = value;
            }

        }

        private byte _bankBuy;
        public byte BankBuy
        {
            get
            {
                if (_playerOwner != null)
                    return _playerOwner._Value.BankBuy;
                return _bankBuy;
            }
            set
            {
                if (_playerOwner != null)
                    _playerOwner._Value.BankBuy = value;
                else
                    _bankBuy = value;
            }

        }

        private Player _playerOwner;

        public void Load(List<CharacterItem> playerItems)
        {
            if (IsLoad)
                return;

            _playerOwner = (Player)_Owner;

            Items = new Item[OVERFLOW_END_SLOT];

            foreach (CharacterItem item in playerItems)
                if (item.SlotId < Items.Length)
                {
                    Item itm = new Item(_Owner);
                    if (!itm.Load(item))
                        continue;

                    if (itm.SlotId == 0)
                    {
                        BuyBack.Add(itm);
                        continue;
                    }

                    // Because item restrictions can change in patches
                    if (IsEquipmentSlot(itm.SlotId) && (!CanUse(itm.Info, _playerOwner, false, false) /*|| (itm.Info.UniqueEquiped == 1 && _uniqueEquipped.Contains(item.Entry))*/ || (EquipSlot)itm.SlotId == EquipSlot.OFF_HAND && itm.Info.TwoHanded) && _playerOwner.GmLevel == 1)
                        SlotCollidingItems.Add(itm);

                    else if (Items[itm.SlotId] == null)
                    {
                        Items[itm.SlotId] = itm;

                        if (IsEquipmentSlot(itm.SlotId))
                            EquipItem(itm, false);
                    }

                    else
                        SlotCollidingItems.Add(itm);
                }

            int buyLen = BuyBack.Count;

            // Rescue items with no sell price from the buy back list...
            for (int i = 0; i < buyLen; ++i)
            {
                if (BuyBack[i].Info.SellPrice > 0)
                    continue;

                for (ushort slot = MAX_EQUIPMENT_SLOT; slot < GetMaxInventorySlot(); ++slot)
                {
                    if (Items[slot] != null)
                        continue;

                    Items[slot] = BuyBack[i];
                    Items[slot].SlotId = slot;
                    BuyBack.RemoveAt(i);
                    --buyLen;
                    --i;
                    goto Continue;
                }

                for (ushort slot = BANK_START_SLOT; slot < GetMaxBankSlot(); ++slot)
                {
                    if (Items[slot] != null)
                        continue;

                    Items[slot] = BuyBack[i];
                    Items[slot].SlotId = slot;
                    BuyBack.RemoveAt(i);
                    --buyLen;
                    --i;
                    goto Continue;
                }

                break;

            Continue:
                ;
            }

            HandleSlotCollisions();
            base.Load();
        }
        public void Load(List<Creature_item> creatureItems)
        {
            if (IsLoad)
                return;

            if (_playerOwner != null)
                Items = new Item[OVERFLOW_END_SLOT];
            else
                Items = new Item[MAX_EQUIPMENT_SLOT];


            foreach (Creature_item Item in creatureItems)
            {
                if (Item.SlotId < Items.Length)
                {
                    Item Itm = new Item(Item);

                    if (Itm.SlotId == 0)
                    {
                        BuyBack.Add(Itm);
                        continue;
                    }

                    Items[Itm.SlotId] = Itm;
                }
            }
        }

        public void AddCreatureItem(Creature_item item)
        {
            if (item.SlotId < Items.Length)
            {
                Item Itm = new Item(item);
                AddCreatureItem(Itm);
            }
        }

        public void AddCreatureItem(Item item)
        {
            if (item.SlotId < Items.Length)
            {
                if (item.SlotId == 0)
                {
                    BuyBack.Add(item);
                    return;
                }

                Items[item.SlotId] = item;
            }

            if (IsEquipmentSlot(item.SlotId))
                SendEquipped(null);
        }

        public Item RemoveCreatureItem(ushort slot)
        {
            Item item = Items[slot];

            Items[slot] = null;

            if (item != null)
            {
                if (IsEquipmentSlot(slot))
                    SendEquipped(null, slot);
            }

            return item;
        }

        /// <summary>Wall-clock of the next talisman decay sweep. See <see cref="Update"/>.</summary>
        private long _nextTalismanDecayCheck;

        /// <summary>
        /// How often the equipped items are swept for decayed talismans. A talisman lasts hours, so
        /// a ten-second granularity is far finer than anyone can perceive, and the sweep costs a
        /// walk of at most 40 equipment slots with no allocation unless something actually expired.
        /// </summary>
        private const long TALISMAN_DECAY_INTERVAL_MS = 10000;

        public override void Update(long tick)
        {
            if (tick < _nextTalismanDecayCheck)
                return;

            _nextTalismanDecayCheck = tick + TALISMAN_DECAY_INTERVAL_MS;
            RemoveDecayedTalismans();
        }

        /// <summary>
        /// Takes decayed talismans out of the player's equipped items, removes the stats they were
        /// granting and tells the client.
        ///
        /// Talismans carry a duration -- "Duration: 8h" on the Land of the Dead souls, twelve hours
        /// on some others -- which nothing enforced: the timer was written as 0 when the talisman
        /// was socketed, so every timed talisman lasted forever. <see cref="Item.AddTalisman"/> now
        /// stamps an expiry and this is what acts on it.
        ///
        /// Only equipped slots are swept. A talisman in a bagged item is granting nothing, and its
        /// stamp is absolute, so it is found to have decayed the moment the item is equipped.
        /// </summary>
        private void RemoveDecayedTalismans()
        {
            Player player = _playerOwner;
            if (player == null || Items == null || !IsLoad)
                return;

            long now = TCPManager.GetTimeStamp();
            List<ushort> changed = null;

            ushort lastSlot = MAX_EQUIPMENT_SLOT < Items.Length ? MAX_EQUIPMENT_SLOT : (ushort)Items.Length;

            for (ushort slot = 0; slot < lastSlot; ++slot)
            {
                Item item = Items[slot];
                if (item == null)
                    continue;

                List<uint> expired = item.RemoveExpiredTalismans(now);
                if (expired == null)
                    continue;

                for (int i = 0; i < expired.Count; ++i)
                {
                    Item_Info taliInfo = ItemService.GetItem_Info(expired[i]);
                    if (taliInfo == null)
                        continue;

                    foreach (KeyValuePair<byte, ushort> stat in taliInfo._Stats)
                        player.StsInterface.RemoveItemBonusStat((Stats)stat.Key, stat.Value);

                    RemoveItemEffects(taliInfo);

                    player.SendClientMessage(taliInfo.Name + " has decayed and crumbled away.",
                        ChatLogFilters.CHATLOGFILTERS_LOOT);
                }

                if (changed == null)
                    changed = new List<ushort>();

                changed.Add(slot);
            }

            if (changed == null)
                return;

            player.StsInterface.ApplyStats();
            SendItemsInSlots(player, changed);
            SendEquipped(null);
        }

        public override void Save()
        {
            if (_playerOwner == null || Items == null || !IsLoad)
                return;

            List<Item> itms = new List<Item>(Items);
            // Never in Items, so never listed twice: see HandleSlotCollisions.
            itms.AddRange(_unplacedItems);

            CharMgr.SaveItems(_playerOwner.Info.CharacterId, itms);
        }

        #region Slot Collisions

        /// <summary>
        /// Contains items which, upon loading, occupied the same slot as an existing item.
        /// </summary>
        public List<Item> SlotCollidingItems = new List<Item>();

        /// <summary>
        /// Moves, if possible, any displaced items into a free slot in the inventory.
        /// </summary>
        public void HandleSlotCollisions()
        {
            foreach (Item itm in SlotCollidingItems)
            {
                Log.Success("ItemInterface", "Found duplicated item " + itm.Info.Name);

                // With no free slot this used to place the item at slot 0, which is worn equipment at
                // runtime and the buyback list on the next load. Overflow first; failing that, leave
                // the row untouched so it is placed again at the next login rather than misfiled.
                ushort slot = GetFreeInventorySlot(itm.Info, true);
                if (slot == 0)
                {
                    Log.Error("ItemInterface", $"No free slot for colliding item {itm.Info.Entry} of {_playerOwner?.Name}; left in slot {itm.SlotId} for the next login.");
                    _unplacedItems.Add(itm);
                    continue;
                }

                itm.SlotId = slot;
                Items[slot] = itm;
            }

            SlotCollidingItems.Clear();
        }

        /// <summary>
        /// Colliding items no slot could take. They are not in <see cref="Items"/>, so <see cref="Save"/>
        /// adds them back: CharMgr.SaveItems replaces the character's cached item list with what it is
        /// given, and leaving them out would hide them until the next restart.
        /// </summary>
        private readonly List<Item> _unplacedItems = new List<Item>();

        #endregion

        private readonly HashSet<uint> _uniqueEquipped = new HashSet<uint>();

        #region Stats

        public static bool CanUseItemTypeForCareer(Item_Info item, byte career, byte race, long playerSkills, ushort slotId = 0, ISet<uint> uniqueEquipped = null)
        {
            if (item == null || career == 0)
                return false;

            // Career restrictions.
            if (item.Career != 0 && (item.Career & (1 << career - 1)) == 0)
                return false;

            // Race restrictions. 
            if (item.Race != 0 && race != 0 && (item.Race & (1 << race - 1)) == 0)
                return false;

            if (item.UniqueEquiped == 1 && uniqueEquipped != null && uniqueEquipped.Contains(item.Entry))
                return false;

            //check profession 

            // todo

            if (slotId >= 15 && slotId <= 19 || slotId == 27)
                return true;

            if (item.Type == 0 || item.Type == 21 || item.Type > 23)
                return true;

            uint skills = item.Skills << 1;
            if (skills != 0 && (playerSkills & skills) != skills)
                return false;

            // FIXME replace with check on Skills
            switch (career)
            {
                case 1:
                    if (slotId == 11 && item.Type != 5)
                        return false;
                    if (item.Type == 2 || item.Type == 5 || item.Type == 3 || item.Type == 20)
                        return true;
                    break;
                case 2:
                    if (slotId == 11 && !(item.SlotId == 13 || item.SlotId == 11))
                        return false;
                    if (item.Type == 2 || item.Type == 3 || item.Type == 19)
                        return true;
                    break;
                case 3:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 11 || item.Type == 6)
                        return true;
                    break;
                case 4:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 3 || item.Type == 9 || item.Type == 18)
                        return true;
                    break;
                case 5:
                    if (slotId == 11 && item.Type != 5)
                        return false;
                    if (item.Type == 1 || item.Type == 5 || item.Type == 2 || item.Type == 20)
                        return true;
                    break;
                case 6:
                    if (slotId == 11 && !(item.SlotId == 13 || item.SlotId == 11))
                        return false;
                    if (item.Type == 1 || item.Type == 2 || item.Type == 3 || item.Type == 19)
                        return true;
                    break;
                case 7:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 11 || item.Type == 6)
                        return true;
                    break;
                case 8:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 14 || item.Type == 7 || item.Type == 18)
                        return true;
                    break;
                case 9:
                    if (slotId == 11 && item.Type != 15)
                        return false;
                    if (item.Type == 1 || item.Type == 15 || item.Type == 18)
                        return true;
                    break;
                case 10:
                    if (slotId == 11 && item.Type != 5)
                        return false;
                    if (item.Type == 1 || item.Type == 5 || item.Type == 20)
                        return true;
                    break;
                case 11:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 11 || item.Type == 6)
                        return true;
                    break;
                case 12:
                    if (slotId == 11 && item.Type != 25)
                        return false;
                    if (item.Type == 3 || item.Type == 22 || item.Type == 25)
                        return true;
                    break;
                case 13:
                    if (slotId == 11 && item.Type != 5)
                        return false;
                    if (item.Type == 1 || item.Type == 2 || item.Type == 5 || item.Type == 20)
                        return true;
                    break;
                case 14:
                    if (slotId == 11 && !(item.SlotId == 13 || item.SlotId == 11))
                        return false;
                    if (item.Type == 3 || item.Type == 2 || item.Type == 19)
                        return true;
                    break;
                case 15:
                    if (slotId == 11 && item.Type != 25)
                        return false;
                    if (item.Type == 6 || item.Type == 12 || item.Type == 25)
                        return true;
                    break;
                case 16:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 11 || item.Type == 6)
                        return true;
                    break;

                case 17:
                    if (slotId == 11 && item.Type != 5)
                        return false;
                    if (item.Type == 1 || item.Type == 5 || item.Type == 20)
                        return true;
                    break;
                case 18:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 1 || item.Type == 7 || item.Type == 18)
                        return true;
                    break;
                case 19:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 2 || item.Type == 19)
                        return true;
                    break;
                case 20:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 11 || item.Type == 6)
                        return true;
                    break;
                case 21:
                    if (slotId == 11 && item.Type != 5)
                        return false;
                    if (item.Type == 1 || item.Type == 14 || item.Type == 5 || item.Type == 20)
                        return true;
                    break;
                case 22:
                    if (slotId == 11 && !(item.SlotId == 13 || item.SlotId == 11))
                        return false;
                    if (item.Type == 12 || item.Type == 18)
                        return true;
                    break;
                case 23:
                    if (slotId == 11 && !(item.SlotId == 13 || item.SlotId == 11 || item.SlotId == 25))
                        return false;
                    if (item.Type == 1 || item.Type == 25 || item.Type == 22)
                        return true;
                    break;
                case 24:
                    if (slotId == 11)
                        return false;
                    if (item.Type == 11 || item.Type == 6)
                        return true;
                    break;
            }
            return false;
        }

        public static bool CanUseForCharacter(Item_Info info, byte career, byte race, long playerSkills, byte level, byte renownRank)
        {
            if (info == null)
                return false;

            uint skills = info.Skills << 1;
            if (skills != 0 && (playerSkills & skills) != skills)
                return false;

            if (info.Career != 0)
            {
                int playerCareer = 1 << (career - 1);
                if ((info.Career & playerCareer) == 0)
                    return false;
            }

            if (info.Race != 0)
            {
                int playerRace = 1 << (race - 1);
                if ((info.Race & playerRace) == 0)
                    return false;
            }

            if (level < info.MinRank)
                return false;

            if (renownRank < info.MinRenown)
                return false;

            return true;
        }

        public bool CanUseItemType(Item_Info item, ushort slotId = 0, byte career = 0)
        {
            if (item == null || _playerOwner?.Info == null || _playerOwner._Value == null)
                return false;

            if (career == 0)
                career = _playerOwner.Info.CareerLine;

            return CanUseItemTypeForCareer(item, career, _playerOwner.Info.Race, _playerOwner._Value.Skills, slotId, _uniqueEquipped);
        }

        public void OpenBox(ushort slot, Item item)
        {
            uint contents;
            int count;
            bool warlordCrests = false;

            switch (item.Info.Entry)
            {
                case 208424:
                    contents = 208400; count = 5;
                    break;
                case 208425:
                    contents = 208400; count = 25;
                    break;
                case 208426:
                    contents = 208401; count = 5;
                    break;
                case 208427:
                    contents = 208401; count = 25;
                    break;
                case 208428:
                    contents = 208402; count = 5;
                    break;
                case 208447:
                    contents = 208431; count = 5;
                    break;
                case 208448:
                    contents = 208431; count = 25;
                    break;
                case 208449:
                    contents = 208432; count = 5;
                    break;
                case 208450:
                    contents = 208432; count = 25;
                    break;
                case 208451:
                    contents = 208433; count = 5;
                    break;
                case 1298378389:
                    contents = 208403; count = 5;
                    break;
                case 1298378390:
                    contents = 208434; count = 5;
                    break;
                case 1298378391:
                    contents = 208403; count = 25;
                    break;
                case 1298378392:
                    contents = 208434; count = 25;
                    break;
                case 1298378521:   // Black market warlord box

                    var random = StaticRandom.Instance.Next(0, 10000);
                    count = 0;
                    contents = 208454;
                    warlordCrests = true;

                    if (random >= 9950)
                    {
                        count = StaticRandom.Instance.Next(200, 235);
                    }
                    else
                    {
                        if (random >= 9900)
                            count = StaticRandom.Instance.Next(130, 160);
                        else
                        {
                            if (random >= 9700)
                                count = StaticRandom.Instance.Next(95, 105);
                            else
                            {
                                if (random >= 9400)
                                    count = StaticRandom.Instance.Next(75, 85);
                                else
                                {
                                    if (random >= 9100)
                                        count = StaticRandom.Instance.Next(65, 75);
                                    else
                                    {
                                        if (random >= 8500)
                                            count = StaticRandom.Instance.Next(55, 65);
                                        else
                                        { if (random >= 7500)
                                                count = StaticRandom.Instance.Next(45, 55);
                                            else
                                            {
                                                if (random >= 6500)
                                                    count = StaticRandom.Instance.Next(35, 45);
                                                else
                                                {
                                                    if (random >= 0)
                                                        count = StaticRandom.Instance.Next(15, 25);
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    break;

                case 1298378528:
                    contents = 208470; count = 5;
                    break;
                case 1298378529:
                    contents = 208454; count = 5;
                    break;
                case 1298378530:
                    contents = 208470; count = 25;
                    break;
                case 1298378531:
                    contents = 208453; count = 5;
                    break;
                case 1298378532:
                    contents = 208453; count = 25;
                    break;
                case 1298378533:
                    contents = 208470; count = 5;
                    break;
                case 1298378534:
                    contents = 208470; count = 25;
                    break;

                default:
                    return;
            }

            // The box is consumed only once its contents are in the bags (overflow included). It was
            // deleted whatever CreateItem returned, so a full inventory destroyed the box for nothing.
            if (CreateItem(contents, (ushort)count, true) != ItemResult.RESULT_OK)
            {
                _playerOwner.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_PLAYER_NOT_ENOUGH_INVENTORY_SPACE);
                return;
            }

            if (warlordCrests)
                _playerOwner.SendClientMessage($"The package contains {count} Warlord Crests!", ChatLogFilters.CHATLOGFILTERS_LOOT);

            DeleteItem(slot, 1);
        }

        public List<Chapter_Reward> GetChapterRewards(byte Tier, Chapter_Info Info)
        {
            List<Chapter_Reward> items = new List<Chapter_Reward>();

            if (Tier == 1)
            {
                if (Info.T1Rewards == null)
                    return items;

                foreach (Chapter_Reward CR in Info.T1Rewards)
                {
                    if (CR.Item.Race == 0 || ((CR.Item.Race & (1 << _playerOwner.Info.Race - 1)) > 0))
                        if (CR.Item.Career == 0 || ((CR.Item.Career & (1 << _playerOwner.Info.CareerLine - 1)) > 0))
                        {
                            if (CanUseItemType(CR.Item))
                            {
                                if (CR.InfluenceCount == (Info.Tier1InfluenceCount))
                                    items.Add(CR);
                            }
                        }
                }
            }
            if (Tier == 2)
            {
                if (Info.T2Rewards == null)
                    return items;

                foreach (Chapter_Reward CR in Info.T2Rewards)
                {
                    if (CR.Item.Race == 0 || ((CR.Item.Race & (1 << _playerOwner.Info.Race - 1)) > 0))
                        if (CR.Item.Career == 0 || ((CR.Item.Career & (1 << _playerOwner.Info.CareerLine - 1)) > 0))
                        {
                            if (CanUseItemType(CR.Item))
                            {
                                if (CR.InfluenceCount == (Info.Tier2InfluenceCount))
                                    items.Add(CR);
                            }
                        }
                }
            }
            if (Tier == 3)
            {
                if (Info.T3Rewards == null)
                    return items;

                foreach (Chapter_Reward CR in Info.T3Rewards)
                {
                    if (CR.Item.Race == 0 || ((CR.Item.Race & (1 << _playerOwner.Info.Race - 1)) > 0))
                        if (CR.Item.Career == 0 || ((CR.Item.Career & (1 << _playerOwner.Info.CareerLine - 1)) > 0))
                        {
                            if (CanUseItemType(CR.Item))
                            {
                                if (CR.InfluenceCount == (Info.Tier3InfluenceCount))
                                    items.Add(CR);
                            }
                        }
                }
            }
            return items;
        }

        public ushort GetAttackTime(EquipSlot slot)
        {
            if (((Unit)_Owner).IsPolymorphed)
                return 100;

            Item Itm = Items[(ushort)slot];
            if (Itm?.Info == null || Itm.Info.Speed == 0)
                return 200;
            return Itm.Info.Speed;
        }

        public ushort GetWeaponDamage(EquipSlot slot)
        {
            Creature owner = _Owner as Creature;
            if (owner != null)
                return (ushort)(owner.GetStrikeDamage() * 0.1f);

            Item Itm = Items[(ushort)slot];
            if (Itm?.Info == null)
                return 0;
            return (ushort)((Itm.Info.Dps + (Itm.Info.TwoHanded ? 15 : 10) * ((Unit)_Owner).StsInterface.BolsterFactor) * 0.1f);
        }

        public byte GetAttackSpeed()
        {
            Item OffHand = GetItemInSlot((ushort)EquipSlot.OFF_HAND);
            Item MainHand = GetItemInSlot((ushort)EquipSlot.MAIN_HAND);
            Item Distance = GetItemInSlot((ushort)EquipSlot.RANGED_WEAPON);

            byte Speed = 0;
            if (OffHand != null) Speed += (byte)(OffHand.Info.Speed * 0.1);
            if (MainHand != null) Speed += (byte)(MainHand.Info.Speed * 0.1);
            if (Distance != null) Speed += (byte)(Distance.Info.Speed * 0.1);

            return Speed;
        }

        public float GetWeaponDamage(WeaponDamageContribution weaponMod)
        {
            Creature crea = _Owner as Creature;
            if (crea != null)
                return (ushort)(crea.GetStrikeDamage() * 0.1f);

            Item offHand = GetItemInSlot((ushort)EquipSlot.OFF_HAND); // offhand
            Item mainHand = GetItemInSlot((ushort)EquipSlot.MAIN_HAND); // main
            Item distance = GetItemInSlot((ushort)EquipSlot.RANGED_WEAPON); // ranged

            float damage = 0;
            switch (weaponMod)
            {
                case WeaponDamageContribution.MainHand:
                    if (mainHand != null)
                    {
                        damage += mainHand.Info.Dps;
                        if (BolsterFactor > 0f) damage += (mainHand.Info.TwoHanded ? 15 : 10) * BolsterFactor;
                    }
                    break;

                case WeaponDamageContribution.OffHand:
                    if (offHand != null)
                    {
                        damage += offHand.Info.Dps;
                        if (BolsterFactor > 0f) damage += 10 * BolsterFactor;
                    }
                    break;

                case WeaponDamageContribution.Ranged:
                    if (distance != null)
                    {
                        damage += distance.Info.Dps;
                        if (BolsterFactor > 0f) damage += 10 * BolsterFactor;
                    }
                    break;

                case WeaponDamageContribution.DualWield:
                    if (mainHand != null)
                    {
                        damage += mainHand.Info.Dps;
                        if (BolsterFactor > 0f) damage += 10 * BolsterFactor;
                    }
                    if (offHand != null)
                    {
                        damage += offHand.Info.Dps * 0.45f;
                        if (BolsterFactor > 0f) damage += 4.5f * BolsterFactor;
                    }
                    break;

                case WeaponDamageContribution.MainAndRanged:
                    if (mainHand != null)
                    {
                        damage += mainHand.Info.Dps * 0.45f;
                        if (BolsterFactor > 0f) damage += 4.5f * BolsterFactor;
                    }
                    if (distance != null)
                    {
                        // The bolster term once, as in the Ranged case; it was also added
                        // unconditionally here, doubling it for every bolstered player.
                        damage += distance.Info.Dps;
                        if (BolsterFactor > 0f) damage += 10 * BolsterFactor;
                    }
                    break;
            }
            return damage / 10f;
        }

        /// <summary>
        /// Grants the Tome unlocks an equipped item carries: its own entry, which may also
        /// complete a set, and its ward fragment task.
        /// </summary>
        private void GrantEquipUnlocks(Item_Info info)
        {
            if (info == null || _playerOwner == null)
                return;

            // The second argument marks this as an equip, which lets AddTok resolve the
            // item's set-completion unlock as well.
            if (info.TokUnlock > 0)
                _playerOwner.TokInterface.AddTok(info.TokUnlock, true);

            if (info.TokUnlock3 > 0)
                _playerOwner.TokInterface.AddTok(info.TokUnlock3, true);
        }

        /// <summary>
        /// Re-grants the unlocks for everything already worn. Called once after the Tome
        /// interface has loaded, so a character wearing an item from before its unlock was
        /// mapped does not have to unequip and re-equip it.
        /// </summary>
        public void GrantEquippedItemUnlocks()
        {
            if (_playerOwner == null)
            {
                Log.Error("GrantEquippedItemUnlocks", "No player owner; equipped Tome unlocks were not granted.");
                return;
            }

            if (Items == null)
            {
                Log.Error("GrantEquippedItemUnlocks", _playerOwner.Name + " has no item array; equipped Tome unlocks were not granted.");
                return;
            }

            int equipped = 0;
            int wardItems = 0;

            for (ushort slot = 0; slot < Items.Length; ++slot)
            {
                Item itm = Items[slot];

                if (itm == null || !IsEquipmentSlot(slot))
                    continue;

                ++equipped;

                if (itm.Info != null && itm.Info.TokUnlock3 > 0)
                {
                    ++wardItems;
                    Log.Info("GrantEquippedItemUnlocks", _playerOwner.Name + " slot " + slot + " " + itm.Info.Name + " ward task " + itm.Info.TokUnlock3);
                }

                GrantEquipUnlocks(itm.Info);
            }

            Log.Info("GrantEquippedItemUnlocks", _playerOwner.Name + " scanned " + equipped + " equipped item(s), " + wardItems + " carrying a ward fragment task.");
        }

        public void EquipItem(Item Itm, bool grantUnlocks = true)
        {
            if (Itm == null || _playerOwner == null)
                return;

            if (grantUnlocks)
                GrantEquipUnlocks(Itm.Info);

            if (Itm.Info.Bind == 2 && !Itm.BoundtoPlayer)
                Itm.BoundtoPlayer = true;

            if (Itm.Info.UniqueEquiped == 1)
                _uniqueEquipped.Add(Itm.Info.Entry);

            Player Plr = _playerOwner;

            // A talisman's clock runs from the moment it is fused, whether or not the item is being
            // worn, so one can decay while the weapon sits in a bag. Clear those out before the
            // stats go on rather than granting them for up to a sweep interval -- and, more
            // importantly, so that equip and unequip agree about which talismans exist. Applying a
            // stat here that the sweep later removes would leave the player permanently short.
            Itm.RemoveExpiredTalismans(TCPManager.GetTimeStamp());

            foreach (KeyValuePair<byte, ushort> Stats in Itm.Info._Stats)
                Plr.StsInterface.AddItemBonusStat((Stats)Stats.Key, Stats.Value);

            for (byte i = 0; i < Itm.Info.TalismanSlots; i++)
            {
                Talisman tali = Itm.GetTalisman(i);
                // A talisman whose item row no longer exists grants nothing; it used to throw here.
                Item_Info taliInfo = tali != null ? ItemService.GetItem_Info(tali.Entry) : null;
                if (taliInfo != null)
                {
                    foreach (KeyValuePair<byte, ushort> Stats in taliInfo._Stats)
                        Plr.StsInterface.AddItemBonusStat((Stats)Stats.Key, Stats.Value);

                    ApplyItemEffects(taliInfo);
                }
            }

            if (Itm.Info.Armor > 0 && (Itm.Info.SlotId < 10 || Itm.Info.SlotId > 12))
                Plr.StsInterface.AddItemBonusStat(Stats.Armor, Itm.Info.Armor);

            ApplyItemEffects(Itm.Info);

            CheckItemSets();

            Plr.StsInterface.ApplyStats();

            if (Itm.SlotId == (byte)EquipSlot.MAIN_HAND)
                Plr.BuffInterface.NotifyItemEvent((byte)BuffCombatEvents.MainWeaponChanged, Itm.Info);
            else if (Itm.Info.Type == 5)
                Plr.BuffInterface.NotifyItemEvent((byte)BuffCombatEvents.ShieldChanged, Itm.Info);

            if (Plr.AdjustedLevel < Plr.Level)
                Plr.CheckDebolsterValid();
        }

        public void UnEquipItem(Item Itm, bool blockSetCheck = false)
        {
            if (Itm == null || _playerOwner == null)
                return;

            if (Itm.Info.UniqueEquiped == 1)
                _uniqueEquipped.Remove(Itm.Info.Entry);

            Player Plr = _playerOwner;

            foreach (KeyValuePair<byte, ushort> Stats in Itm.Info._Stats)
                Plr.StsInterface.RemoveItemBonusStat((Stats)Stats.Key, Stats.Value);

            for (byte i = 0; i < Itm.Info.TalismanSlots; i++)
            {
                Talisman tali = Itm.GetTalisman(i);
                Item_Info taliInfo = tali != null ? ItemService.GetItem_Info(tali.Entry) : null;
                if (taliInfo != null)
                {
                    foreach (KeyValuePair<byte, ushort> Stats in taliInfo._Stats)
                        Plr.StsInterface.RemoveItemBonusStat((Stats)Stats.Key, Stats.Value);

                    // The talisman's own effects, mirroring ApplyItemEffects(taliInfo) in EquipItem.
                    // This removed the host item's effects instead (removed again below anyway), so a
                    // talisman's effect buff stayed on after the item came off.
                    RemoveItemEffects(taliInfo);
                }
            }

            if (Itm.Info.Armor > 0 && (Itm.Info.SlotId < 10 || Itm.Info.SlotId > 12))
                Plr.StsInterface.RemoveItemBonusStat(Stats.Armor, Itm.Info.Armor);

            if (!blockSetCheck)
                CheckItemSets();

            RemoveItemEffects(Itm.Info);

            Plr.StsInterface.ApplyStats();

            if (Itm.SlotId == (byte)EquipSlot.MAIN_HAND)
                Plr.BuffInterface.NotifyItemEvent((byte)BuffCombatEvents.MainWeaponChanged, Itm.Info);
            else if (Itm.Info.Type == 5)
                Plr.BuffInterface.NotifyItemEvent((byte)BuffCombatEvents.ShieldChanged, null);
        }

        /// <summary>
        /// Iterates over the given item to apply its effects on player.
        /// </summary>
        /// <param name="item">Item to apply effects of</param>
        private void ApplyItemEffects(Item_Info item)
        {
            foreach (ushort effectEntry in item.EffectsList)
            {
                // Skip Intimidating Repent, visual only
                if (effectEntry == 8281)
                    continue;
                _playerOwner.BuffInterface.QueueBuff(new BuffQueueInfo(_playerOwner, _playerOwner.EffectiveLevel, AbilityMgr.GetBuffInfo(effectEntry)));
            }
        }

        /// <summary>
        /// Iterates over the given item to remove its effects on player.
        /// </summary>
        /// <param name="item">Item to remove effects of</param>
        private void RemoveItemEffects(Item_Info item)
        {
            foreach (ushort effectEntry in item.EffectsList)
            {
                // Skip Intimidating Repent, visual only
                if (effectEntry == 8281)
                    continue;
                _playerOwner.BuffInterface.RemoveBuffByEntry(effectEntry);
            }
        }
        #endregion

        #region Accessor

        public Item GetItemInSlot(ushort slotID)
        {
            if (Items == null || slotID >= Items.Length)
                return null;

            return Items[slotID];
        }

        public ushort GetItemCount(uint entry)
        {
            ushort count = 0;
            foreach (Item Itm in Items)
            {
                if (Itm?.Info != null && Itm.Info.Entry == entry)
                    count += Itm.Count;
            }
            return count;
        }

        /// <summary>
        /// The bags a requirement may be paid from: the main inventory, then the crafting bag, then
        /// the currency bag. <see cref="HasItemCountInInventory"/> and <see cref="RemoveItemsImpl"/>
        /// walk exactly these, so a passed check is always followed by a complete removal. The
        /// crafting bag, where crafting materials land by preference, used to be missing from both
        /// while <see cref="GetItemCount"/> counted every slot, so a removal could take less than
        /// asked yet report success.
        /// </summary>
        private void GetConsumableRange(int index, out ushort start, out ushort end)
        {
            switch (index)
            {
                case 0:
                    start = INVENTORY_START_SLOT;
                    end = GetMaxInventorySlot();
                    break;
                case 1:
                    start = CRAFTING_START_SLOT;
                    end = (ushort)(CRAFTING_START_SLOT + GetMaxCraftingItemSlots());
                    break;
                case 2:
                    start = CURRENCY_START_SLOT;
                    end = (ushort)(CURRENCY_START_SLOT + GetMaxCurrencyItemSlots());
                    break;
                default:
                    start = 0;
                    end = 0;
                    break;
            }
        }

        private const int CONSUMABLE_RANGE_COUNT = 3;

        public bool HasItemCountInInventory(uint entry, ushort soughtCount)
        {
            int count = 0;

            for (int range = 0; range < CONSUMABLE_RANGE_COUNT; ++range)
            {
                ushort start, end;
                GetConsumableRange(range, out start, out end);

                for (ushort slot = start; slot < end && slot < Items.Length; ++slot)
                {
                    if (Items[slot] == null || Items[slot].Info.Entry != entry)
                        continue;

                    count += Items[slot].Count;

                    if (count >= soughtCount)
                        return true;
                }
            }

            return false;
        }

        public bool HasMaxBag => BagBuy >= 3;
        public bool HasMaxBank => BankBuy >= 20;

        private byte GetTotalSlot() => (byte)(GetMaxInventorySlot() - INVENTORY_START_SLOT);
        private byte GetMaxInventorySlot() => (byte)(INVENTORY_START_SLOT + 32 + BagBuy * INVENTORY_SLOT_COUNT);
        private ushort GetTotalBankSlot() => (ushort)(GetMaxBankSlot() - BANK_START_SLOT);
        private ushort GetMaxBankSlot() => (ushort)(BANK_START_SLOT + 80 + BankBuy * BANK_SLOT_COUNT);

        public uint GetBagPrice()
        {
            double bag = BagBuy;
            double price = BASE_BAG_PRICE;

            price *= Math.Pow(10, bag);
            return (uint)price;
        }
        public uint GetBankPrice()
        {
            double bank = BankBuy;
            double price = BASE_BANK_PRICE;

            price += bank * BASE_BANK_INTERVAL;
            return (uint)price;
        }

        /// <summary>
        /// Returns the number of free inventory slots.
        /// </summary>
        /// <param name="info">If null then this will search only the main inventory; otherwise, this will also search the preferred bags (if any) for the item type 'info.Type'.</param>
        /// <param name="overflow">Whether or not to include the overflow slots.</param>
        public ushort GetTotalFreeInventorySlot(Item_Info info = null, bool overflow = false)
        {
            ushort count = 0;
            SlotRange range;

            if (info != null && GetItemPreferredRange(out range, info))
                for (ushort slot = range.Start; slot < range.End; ++slot)
                    if (Items[slot] == null)
                        ++count;

            for (ushort slot = MAX_EQUIPMENT_SLOT; slot < GetMaxInventorySlot(); ++slot)
                if (Items[slot] == null)
                    ++count;

            if (overflow)
                for (ushort slot = OVERFLOW_START_SLOT; slot < OVERFLOW_END_SLOT; ++slot)
                    if (Items[slot] == null)
                        ++count;

            return count;
        }

        ///<summary>
        /// Searches for a free inventory slot.
        /// </summary>
        public ushort GetFreeMainBagInventorySlot()
        {
            ushort slot;

            // main bag
            for (slot = MAX_EQUIPMENT_SLOT; slot < GetMaxInventorySlot(); ++slot)
                if (Items[slot] == null)
                    return slot;

            return 0;
        }

        public ushort GetFreeInventorySlot(Item_Info info, bool overflow = false)
        {
            ushort slot;

            if (info == null)
                return 0;

            // Check for a preferred range for this item, and if one
            // exists, try to find a free slot in that range
            SlotRange range;
            if (GetItemPreferredRange(out range, info))
                if ((slot = GetFreeItemSlotInRange(range.Start, range.End)) != 0)
                    return slot;

            // no slot found go to main bag
            for (slot = MAX_EQUIPMENT_SLOT; slot < GetMaxInventorySlot(); ++slot)
                if (Items[slot] == null)
                    return slot;

            // no slot found go to overflow
            if (overflow)
                for (slot = OVERFLOW_START_SLOT; slot < OVERFLOW_END_SLOT; ++slot)
                    if (Items[slot] == null)
                        return slot;

            return 0;
        }

        /*
         * AddStacksInRange
         *    Appends to 'stacks' all item stacks matching 'info' and in the range given
         *    by startIndex, SlotCount.
         */
        private void AddStacksInRange(List<ushort> stacks, Item_Info info, ushort startIndex, ushort stopIndex)
        {
            for (ushort slot = startIndex; slot < stopIndex; slot++)
                if (Items[slot] != null && Items[slot].Info.Entry == info.Entry)
                    if (Items[slot].Count < Items[slot].Info.MaxStack)
                        stacks.Add(slot);
        }

        private ushort GetMaxCurrencyItemSlots() => 32;
        public ushort GetMaxCraftingItemSlots()
        {
            Player player = (Player)_Owner;

            ushort space = 16;
            space += (ushort)(16 * player._Value.CraftingBags);
            return space;
        }
        private ushort GetMaxQuestItemSlots() => 100;

        private bool IsMainInventorySlot(ushort slot)
        {
            // GetMaxInventorySlot already counts from INVENTORY_START_SLOT; adding the equipment
            // slots to it again reached 40 slots past the last bought bag.
            return slot >= INVENTORY_START_SLOT && slot < GetMaxInventorySlot();
        }
        private bool IsCraftingInventorySlot(ushort slot)
        {
            return slot >= CRAFTING_START_SLOT && slot < CRAFTING_START_SLOT + GetMaxCraftingItemSlots();
        }
        private bool IsCurrencyInventorySlot(ushort slot)
        {
            return slot >= CURRENCY_START_SLOT && slot < CURRENCY_START_SLOT + GetMaxCurrencyItemSlots();
        }
        private bool IsQuestItemInventorySlot(ushort slot)
        {
            return slot >= QUEST_START_SLOT && slot < QUEST_START_SLOT + GetMaxQuestItemSlots();
        }
        private bool IsBankInventorySlot(ushort slot)
        {
            // Bought bank slots only. BANK_END_SLOT accepted every slot to 1039 whatever had been
            // paid for, so moving items into the unbought range was free bank space.
            return slot >= BANK_START_SLOT && slot < GetMaxBankSlot();
        }

        private ushort GetFreeItemSlotInRange(ushort startIndex, ushort count)
        {
            for (ushort Slot = startIndex; Slot < count; Slot++)
                if (Items[Slot] == null)
                    return Slot;
            return 0;
        }

        private struct SlotRange
        {
            public ushort Start, End;
        };

        ///<Summary>
        /// Some types of items go into specific inventory areas by default;
        /// this function tells which area (if any) is best for the given item.
        ///</Summary>
        private bool GetItemPreferredRange(out SlotRange range, Item_Info info)
        {
            if (info.Type == (byte)Item.ItemType.Currency)
            {
                range.Start = CURRENCY_START_SLOT;
                range.End = (ushort)(CURRENCY_START_SLOT + GetMaxCurrencyItemSlots());
                return true;
            }
            if (info.Type == (byte)Item.ItemType.Crafting)
            {
                range.Start = CRAFTING_START_SLOT;
                range.End = (ushort)(range.Start + GetMaxCraftingItemSlots());
                return true;
            }
            if (info.Type == (byte)Item.ItemType.Quest)
            {
                range.Start = QUEST_START_SLOT;
                range.End = (ushort)(QUEST_START_SLOT + GetMaxQuestItemSlots());
                return true;
            }
            range.Start = 0;
            range.End = 0;
            return false;
        }

        public bool EquippedGearAbove(byte level)
        {
            for (int i = 0; i < MAX_EQUIPMENT_SLOT; ++i)
            {
                if (Items[i] != null && Items[i].Info.MinRank > level)
                    return true;
            }

            return false;
        }

        public bool HasTalismansInGear()
        {
            for (int i = 0; i < MAX_EQUIPMENT_SLOT; ++i)
            {
                if (Items[i] != null && Items[i].CharSaveInfo?._Talismans?.Count > 0)
                    return true;
            }

            return false;
        }

        #endregion

        #region Packets

        public void BuildStats(ref PacketOut Out)
        {
            Out.WriteByte((byte)Stats.BaseStatCount);
            // This value controls the number of available tactic slots in the client.
            Out.WriteByte(GetPlayer().GetTacticSlotFlags());
            //Out.WriteByte(127);  shows 7 slots
            Out.WriteByte(1);
            Out.WriteByte(0xF4);
            Out.WriteUInt16((ushort)(GetPlayer().StsInterface.GetTotalStat(Stats.Armor)));
        }
        public void SendMaxInventory(Player plr) // 1.3.5
        {
            PacketOut Out = new PacketOut((byte)Opcodes.F_BAG_INFO, 18);
            Out.WriteByte(0x0F);
            Out.WriteUInt16R(GetTotalSlot());               // GameData.Player.numBackpackSlots
            Out.WriteUInt16R(INVENTORY_SLOT_COUNT);         // GameData.Player.backpackExpansionSlots
            Out.WriteUInt32R(GetBagPrice());                // GameData.Player.backpackExpansionSlotsCost

            Out.WriteUInt16R(GetTotalBankSlot());           // GameData.Player.numBankSlots
            Out.WriteUInt16R(BANK_SLOT_COUNT);              // GameData.Player.bankExpansionSlots
            Out.WriteUInt32R(GetBankPrice());               // GameData.Player.bankExpansionSlotsCost
            plr.SendPacket(Out);
        }
        private static void SendBuffer(Player plr, ref PacketOut buffer, ref byte Count)
        {
            // On Envoi le Packet des items
            byte[] ArrayBuf = buffer.ToArray();
            PacketOut Packet = new PacketOut((byte)Opcodes.F_GET_ITEM);
            Packet.WriteByte(Count);
            Packet.Fill(0, 3);
            Packet.Write(ArrayBuf, 0, ArrayBuf.Length);

            plr.SendPacket(Packet);

            // On Remet le compteur a zero
            Count = 0;

            // On Initalise un nouveau buffer
            buffer = new PacketOut(0);
            buffer.Position = 0;
        }

        public void SendItemInSlot(Player plr, ushort slot)
        {
            Item item = GetItemInSlot(slot);

            PacketOut Out = new PacketOut((byte)Opcodes.F_GET_ITEM);
            Out.WriteByte(1);
            Out.Fill(0, 3);
            Item.BuildItem(ref Out, item, null, null, slot, 0, plr);
            plr.SendPacket(Out);

            // If the item is in a set send its info
            if (item?.Info != null)
                SendItemSetInfo(plr, item.Info.ItemSet);
        }
        private void SendItemsInSlots(Player plr, List<ushort> slots)
        {
            if (slots.Count <= 0)
                return;

            PacketOut Out = new PacketOut((byte)Opcodes.F_GET_ITEM);
            Out.WriteByte((byte)slots.Count);
            Out.Fill(0, 3);
            for (int i = 0; i < slots.Count; ++i)
                Item.BuildItem(ref Out, GetItemInSlot(slots[i]), null, null, slots[i], 0, _Owner.GetPlayer());
            plr.SendPacket(Out);

            // If the item is in a set send its info
            for (int i = 0; i < slots.Count; ++i)
                SendItemSetInfo(plr, GetItemInSlot(slots[i]));
        }
        private void SendItemSwap(Player plr, ushort destination, ushort source)
        {
            PacketOut Out = new PacketOut((byte)Opcodes.F_GET_ITEM);
            Out.WriteByte(2);
            Out.Fill(0, 3);
            Item.BuildItem(ref Out, GetItemInSlot(destination), null, null, destination, 0, plr);
            Item.BuildItem(ref Out, GetItemInSlot(source), null, null, source, 0, plr);
            plr.SendPacket(Out);

            // If the item is in a set send its info
            SendItemSetInfo(plr, GetItemInSlot(destination));
            SendItemSetInfo(plr, GetItemInSlot(source));
        }
        public void SendAllItems(Player plr)
        {
            SendMaxInventory(plr); // 1.3.5

            // On Envoi les items 16 par 16
            byte count = 0;


            //item sets to send
            List<uint> itemSets = new List<uint>();

            PacketOut buffer = new PacketOut(0, Items.Length * 150) { Position = 0 };

            for (int i = 0; i < Items.Length; ++i)
            {
                if (count >= 8)
                    SendBuffer(plr, ref buffer, ref count);

                if (Items[i] != null)
                {
                    Item.BuildItem(ref buffer, Items[i], null, null, 0, 0, plr);
                    ++count;

                    // If the item is in a set send its info
                    if (Items[i].Info.ItemSet != 0)
                        if (!itemSets.Contains(Items[i].Info.ItemSet))
                            itemSets.Add(Items[i].Info.ItemSet);
                }
            }

            if (count > 0)
                SendBuffer(plr, ref buffer, ref count);

            // If the item is in a set send its info
            foreach (uint setId in itemSets)
                SendItemSetInfo(plr, setId);

        }
        private static void SendItemToTradeWindow(Player plr, ushort slot, Item info, ushort count)
        {
            PacketOut Out = new PacketOut((byte)Opcodes.F_GET_ITEM);
            Out.WriteByte(1);
            Out.Fill(0, 3);
            Item.BuildItem(ref Out, info, null, null, slot, count, plr);
            plr.SendPacket(Out);

            // If the item is in a set send its info
            SendItemSetInfo(plr, info.Info.ItemSet);
        }

        private static void SendItemSetInfo(Player plr, Item item)
        {
            if (item?.Info == null)
                return;

            SendItemSetInfo(plr, item.Info.ItemSet);
        }
        private static void SendItemSetInfo(Player plr, uint id)
        {
            if (id == 0)
                return;

            Item_Set set = ItemService.GetItem_Set(id);

            if (set == null)
                return;

            PacketOut Out = new PacketOut((byte)Opcodes.F_ITEM_SET_DATA);
            Out.WriteUInt32(set.Entry); // Item set id
            Out.WritePascalString(set.Name); // Item set name
            Out.WriteByte(set.Unk); // modifies the spell :S
            Out.WriteByte((byte)set.Items.Count); // Number of items in set
            foreach (KeyValuePair<uint, string> Item in set.Items)
            {
                Out.WriteUInt32(Item.Key); // Item Id
                Out.WritePascalString(Item.Value); // Item Name
            }

            Out.WriteByte((byte)set.Bonus.Count); // Bonus count - Spells/Stats
            foreach (KeyValuePair<byte, string> Bonus in set.Bonus)
            {
                Out.WriteByte(Bonus.Key); // bonus id
                if (Bonus.Key < 80) // If the bonus is below 80 it is a stat
                {
                    string[] bonusInfo = Bonus.Value.Split(',');
                    Out.WriteByte(byte.Parse(bonusInfo[0])); // stat id
                    Out.WriteUInt16(ushort.Parse(bonusInfo[1])); // value
                    Out.WriteByte(byte.Parse(bonusInfo[2])); // percentage?
                }
                else
                    Out.WriteUInt16(ushort.Parse(Bonus.Value)); // spell id
            }
            plr.SendPacket(Out);
        }

        public void SendItemSetInfoToPlayer(Player plr, uint id)
        {
            if (id == 0)
                return;

            Item_Set set = ItemService.GetItem_Set(id);

            if (set == null)
                return;

            PacketOut Out = new PacketOut((byte)Opcodes.F_ITEM_SET_DATA);
            Out.WriteUInt32(set.Entry); // Item set id
            Out.WritePascalString(set.Name); // Item set name
            Out.WriteByte(set.Unk); // modifies the spell :S
            Out.WriteByte((byte)set.Items.Count); // Number of items in set
            foreach (KeyValuePair<uint, string> Item in set.Items)
            {
                Out.WriteUInt32(Item.Key); // Item Id
                Out.WritePascalString(Item.Value); // Item Name
            }

            Out.WriteByte((byte)set.Bonus.Count); // Bonus count - Spells/Stats
            foreach (KeyValuePair<byte, string> Bonus in set.Bonus)
            {
                Out.WriteByte(Bonus.Key); // bonus id
                if (Bonus.Key < 80) // If the bonus is below 80 it is a stat
                {
                    string[] bonusInfo = Bonus.Value.Split(',');
                    Out.WriteByte(byte.Parse(bonusInfo[0])); // stat id
                    Out.WriteUInt16(ushort.Parse(bonusInfo[1])); // value
                    Out.WriteByte(byte.Parse(bonusInfo[2])); // percentage?
                }
                else
                    Out.WriteUInt16(ushort.Parse(Bonus.Value)); // spell id
            }
            plr.SendPacket(Out);
        }

        public void SendBackpack(Player plr, ushort slot, uint backpackModelId)
        {
            slot = 13; // Back

            PacketOut Out = new PacketOut((byte)Opcodes.F_PLAYER_INVENTORY, 32);
            Out.WriteUInt16(_Owner.Oid);
            Out.WriteByte((byte)(_playerOwner?.WeaponStance ?? 0));
            Out.WriteByte(1);

            Item curItem = Items[13];

            if (curItem == null)
            {
                // An empty back slot: the entry is complete, so finish the packet here. Falling
                // through dereferenced the missing item.
                Out.WriteByte(0);
                Out.WriteByte((byte)slot);
                Out.WriteUInt16(0);
                Out.WriteByte(0);

                if (plr != null)
                    plr.SendPacket(Out);
                else
                    _Owner.DispatchPacket(Out, false);
                return;
            }

            //use old color scheme handling for monsters. New scheme uses Pri/Seconday colors in creature_items table
            if (_playerOwner == null && (curItem._PrimaryColor == 0 && curItem._SecondaryColor == 0))
            {
                Out.WriteByte((byte)(curItem._EffectId > 0 ? 1 : 0));
                Out.WriteByte((byte)slot);
                if (backpackModelId == 0)
                    Out.WriteUInt16((ushort)plr.CloakModel); // backpackModelId
                else
                    Out.WriteUInt16((ushort)backpackModelId); // backpackModelId
                if (curItem._EffectId > 0)
                    Out.WriteUInt16((ushort)curItem._EffectId);

                //continue;
            }

            byte flags = curItem.GetInventoryFlags();
            Out.WriteByte(flags);
            Out.WriteByte((byte)slot);

            if (backpackModelId == 0)
                Out.WriteUInt16((ushort)plr.CloakModel); // backpackModelId
            else
                Out.WriteUInt16((ushort)backpackModelId); // backpackModelId

            if (Utils.HasFlag(flags, (byte)ItemFlags.ColorOverride))
            {
                if (Utils.HasFlag(flags, (byte)ItemFlags.PriColorExpansion))
                    Out.WriteUInt16(curItem.GetPrimaryColor());
                else
                    Out.WriteByte((byte)curItem.GetPrimaryColor());

                if (Utils.HasFlag(flags, (byte)ItemFlags.SecColorExpansion))
                    Out.WriteUInt16(curItem.GetSecondaryColor());
                else
                    Out.WriteByte((byte)curItem.GetSecondaryColor());
            }

            if (Utils.HasFlag(flags, (byte)ItemFlags.Heraldry))
            {
                if (_playerOwner.GldInterface.Guild != null && backpackModelId == 0)
                {
                    Out.WriteByte(2); // HasHeraldry
                    _playerOwner.GldInterface.Guild.BuildHeraldry(Out);
                    Out.WriteByte(1); // HeraldryUnk1
                    Out.WriteByte(2); // HeraldryUnk2
                }
                else
                    Out.WriteByte(0);
            }

            Out.WriteByte(0);

            if (plr != null)
                plr.SendPacket(Out);
            else
                _Owner.DispatchPacket(Out, false);
        }

        public void SendEquipped(Player plr)
        {
            if (_Owner is GameObject || _Owner is BuffHostObject || _Owner is GroundTarget || _Owner is Standard || Items == null)
                return;

            List<ushort> itms = new List<ushort>();
            for (ushort i = 0; i < MAX_EQUIPMENT_SLOT; ++i)
                if (Items[i] != null)
                    itms.Add(i);


            SendEquipped(plr, itms);
        }
        private void SendEquipped(Player plr, ushort slot)
        {
            if (!IsEquipmentSlot(slot))
                return;

            List<ushort> items = new List<ushort> { slot };

            SendEquipped(plr, items);
        }
        private void SendEquipped(Player plr, ushort destination, ushort source)
        {
            int Invalide = !IsEquipmentSlot(destination) ? 1 : 0;
            Invalide += !IsEquipmentSlot(source) ? 1 : 0;

            if (Invalide == 2)
                return;

            List<ushort> Itms = new List<ushort>();
            if (IsEquipmentSlot(destination))
                Itms.Add(destination);
            if (IsEquipmentSlot(source))
                Itms.Add(source);

            SendEquipped(plr, Itms);
        }
        private void SendEquipped(Player plr, List<ushort> items)
        {
            if (_Owner is Pet)
            {
                PacketOut petStance = new PacketOut((byte)Opcodes.F_PLAYER_INVENTORY, 5);
                petStance.WriteUInt16(_Owner.Oid);
                petStance.WriteHexStringBytes("01 01 00 0C 15 48 00".Replace(" ", ""));

                if (plr != null)
                    plr.SendPacket(petStance);
                else
                    _Owner.DispatchPacket(petStance, false);
                return;
            }

            items.RemoveAll(slot => !IsEquipmentSlot(slot));

            if (items.Count == 0)
                return;

            PacketOut Out = new PacketOut((byte)Opcodes.F_PLAYER_INVENTORY, 32 * items.Count);
            Out.WriteUInt16(_Owner.Oid);
            Out.WriteByte((byte)(_playerOwner?.WeaponStance ?? 0));
            Out.WriteByte((byte)items.Count);

            foreach (ushort slot in items)
            {
                Item curItem = Items[slot];

                if (curItem == null)
                {
                    Out.WriteByte(0);
                    Out.WriteByte((byte)slot);
                    Out.WriteUInt16(0);
                    continue;
                }

                //use old color scheme handling for monsters. New scheme uses Pri/Seconday colors in creature_items table
                if (_playerOwner == null && (curItem._PrimaryColor == 0 && curItem._SecondaryColor == 0))
                {
                    Out.WriteByte((byte)(curItem._EffectId > 0 ? 1 : 0));
                    Out.WriteByte((byte)slot);
                    Out.WriteUInt16((ushort)curItem.ModelId);
                    if (curItem._EffectId > 0)
                        Out.WriteUInt16((ushort)curItem._EffectId);

                    continue;
                }

                byte flags = curItem.GetInventoryFlags();
                Out.WriteByte(flags);
                Out.WriteByte((byte)slot);

                if (flags == (int)ItemFlags.Trophy)
                {
                    Out.WriteUInt16((ushort)curItem.ModelId);
                    Out.WriteUInt16((ushort)curItem.AltAppearanceEntry);
                }

                else
                {
                    Out.WriteUInt16(curItem.GetModel());

                    if (Utils.HasFlag(flags, (byte)ItemFlags.ColorOverride))
                    {
                        if (Utils.HasFlag(flags, (byte)ItemFlags.PriColorExpansion))
                            Out.WriteUInt16(curItem.GetPrimaryColor());
                        else
                            Out.WriteByte((byte)curItem.GetPrimaryColor());

                        if (Utils.HasFlag(flags, (byte)ItemFlags.SecColorExpansion))
                            Out.WriteUInt16(curItem.GetSecondaryColor());
                        else
                            Out.WriteByte((byte)curItem.GetSecondaryColor());
                    }

                    if (Utils.HasFlag(flags, (byte)ItemFlags.Heraldry))
                    {
                        if (_playerOwner.GldInterface.Guild != null)
                        {
                            Out.WriteByte(2); // HasHeraldry
                            _playerOwner.GldInterface.Guild.BuildHeraldry(Out);
                            Out.WriteByte(1); // HeraldryUnk1
                            Out.WriteByte(2); // HeraldryUnk2
                        }
                        else
                            Out.WriteByte(0);
                    }
                }
            }
            Out.WriteByte(0);

            if (plr != null)
                plr.SendPacket(Out);
            else
                _Owner.DispatchPacket(Out, false);
        }

        public void SendInspect(Player plr)
        {
            byte Count = 0;
            for (ushort i = 0; i < MAX_EQUIPMENT_SLOT; ++i)
                if (Items[i] != null)
                    ++Count;

            PacketOut Out = new PacketOut((byte)Opcodes.F_SOCIAL_NETWORK);
            Out.WriteUInt16(_Owner.Oid);
            Out.WriteByte(7); // Inspect Code
            Out.WriteByte(Count);

            for (ushort i = 0; i < MAX_EQUIPMENT_SLOT; ++i)
                if (Items[i] != null)
                {
                    Item.BuildItem(ref Out, Items[i], null, null, 0, 0);
                    if (Items[i] != null && Items[i].Info != null && Items[i].Info.ItemSet != 0 && plr.ItmInterface != null)
                        plr.ItmInterface.SendItemSetInfoToPlayer(plr, Items[i].Info.ItemSet);

                }
            Out.WriteByte(0);
            plr.SendPacket(Out);
        }

        #endregion

        #region Creation

        ///<summary>
        /// Creates a list of all stacks containing the given item.
        /// stacks are identified by inventory slot index.
        ///</summary>
        private List<ushort> GetStackItem(Item_Info info)
        {
            List<ushort> infos = new List<ushort>();

            // Add stacks from preferred bags first so that those stacks fill
            // up before stacks in the main inventory
            SlotRange range;
            if (GetItemPreferredRange(out range, info))
                AddStacksInRange(infos, info, range.Start, range.End);

            // Now add stacks from main inventory
            AddStacksInRange(infos, info, MAX_EQUIPMENT_SLOT, GetMaxInventorySlot());

            return infos;
        }

        public ItemResult CreateItem(Item_Info info, ushort count, ushort bagSlot = 0, bool overflow = false)
        {
            return CreateItem(info, count, new List<Talisman>(), 0, 0, false, bagSlot, overflow);
        }

        public ItemResult CreateItem(Item_Info info, ushort count, List<Talisman> talismans, ushort PrimaryDye, ushort SecondaryDye, bool boundToPlayer, ushort bagSlot = 0, bool overflow = false)
        {
            return CreateItem(info, count, talismans, PrimaryDye, SecondaryDye, boundToPlayer, bagSlot, overflow, null);
        }

        internal ItemResult CreateItem(Item_Info info, ushort count, List<Talisman> talismans, ushort PrimaryDye, ushort SecondaryDye, bool boundToPlayer, ushort bagSlot, bool overflow, Action onCreated)
        {
            if (info == null)
                return ItemResult.RESULT_ITEMID_INVALID;

            if (bagSlot > 0 && !CanCreateInSlot(bagSlot))
                return ItemResult.RESULT_ITEMID_INVALID;

            lock (_toSend)
            {
                _stacked.Clear();
                _toSend.Clear();
                ushort toCreate = 0;

                if (count != 1 || info.MaxStack > 1)
                {
                    if (info.MaxStack > 1) // Seek existing stacks within the inventory, for addition.
                    {
                        _stacked = GetStackItem(info);

                        // Check capacity before merging, so a refused creation leaves every stack untouched.
                        ushort unstacked = count;
                        foreach (ushort stackableSlot in _stacked)
                        {
                            Item Itm = Items[stackableSlot];
                            if (Itm == null || Itm.Count >= Itm.Info.MaxStack)
                                continue;
                            unstacked -= (ushort)Math.Min(unstacked, Itm.Info.MaxStack - Itm.Count);
                        }
                        if (GetTotalFreeInventorySlot(info, overflow) < NumStacksRequiredToHold(unstacked, info.MaxStack))
                            return ItemResult.RESULT_MAX_BAG;

                        foreach (ushort stackableSlot in _stacked)
                        {
                            Item Itm = Items[stackableSlot];

                            if (Itm == null || Itm.Count >= Itm.Info.MaxStack)
                                continue;

                            if (count > Itm.Info.MaxStack - Itm.Count)
                            {
                                count -= (ushort)(Itm.Info.MaxStack - Itm.Count);
                                Itm.Count = Itm.Info.MaxStack;
                                _toSend.Add(stackableSlot);
                            }
                            else
                            {
                                Itm.Count += count;
                                count = 0;
                                _toSend.Add(stackableSlot);
                            }

                        }

                        toCreate = NumStacksRequiredToHold(count, info.MaxStack); // Nombre d'objet qui doit être créé count/MaxStack
                    }
                    else
                    {
                        // Non-stackable (MaxStack 0 or 1): one item per unit. This previously
                        // left toCreate at 0, reporting success for N > 1 while creating nothing.
                        toCreate = count;
                    }
                }
                else
                {
                    toCreate = 1;
                }

                ushort totalFreeSlot = GetTotalFreeInventorySlot(info, overflow); // Nombre de slots total dont je dispose

                //Log.info("ItemsInterface", "count=" + count + ",FreeSlot=" + TotalFreeSlot + ",ToCreate=" + ToCreate+",CanStack="+CanStack);


                if (totalFreeSlot < toCreate) // Je n'ai pas assez de slots disponible pour créer ces objets
                    return ItemResult.RESULT_MAX_BAG;

                for (int i = 0; i < toCreate && count > 0; ++i)
                {
                    ushort freeSlot;

                    // A requested bag slot holds the first stack only; reusing it would overwrite that stack.
                    if (bagSlot > 0 && i == 0)
                        freeSlot = bagSlot;
                    else
                        freeSlot = GetFreeInventorySlot(info, overflow);

                    if (freeSlot == 0)
                        return ItemResult.RESULT_MAX_BAG;

                    // 1,004 items carry MaxStack 0; they hold one each, like MaxStack 1.
                    ushort ToAdd = Math.Min(count, Math.Max((ushort)1, info.MaxStack));
                    count -= ToAdd;

                    Item itm = new Item(_Owner);
                    if (!itm.Load(info, freeSlot, ToAdd, talismans, PrimaryDye, SecondaryDye, boundToPlayer))
                        return ItemResult.RESULT_ITEMID_INVALID;

                    //Log.info("ItemsInterface", "New Item ToAdd : " + ToAdd + ",count=" + count);
                    Items[freeSlot] = itm;
                    _toSend.Add(freeSlot);
                }

                onCreated?.Invoke();
                _playerOwner?.QtsInterface.HandleEvent(Objective_Type.QUEST_GET_ITEM, info.Entry, count);

                SendItemsInSlots(_playerOwner, _toSend);
            }

            return ItemResult.RESULT_OK;
        }
        public ItemResult CreateItem(uint itemId, ushort count, bool overflow = false, ushort bagSlot = 0)
        {
            Item_Info info = ItemService.GetItem_Info(itemId);

            return CreateItem(info, count, bagSlot, overflow);
        }

        //public ItemResult CreateExistingItem(Item_Info info, ushort count, CharacterItem itm, ushort bagSlot = 0, bool overflow = false)
        //{
        //    return CreateExistingItem(info, count, itm, new List<Talisman>(), 0, 0, bagSlot, overflow);
        //}

        //public ItemResult CreateExistingItem(Item_Info info, ushort count, CharacterItem itm, List<Talisman> talismans, ushort PrimaryDye, ushort SecondaryDye, ushort bagSlot = 0, bool overflow = false)
        //{
        //    if (info == null)
        //        return ItemResult.RESULT_ITEMID_INVALID;

        //    if (bagSlot > 0 && GetItemInSlot(bagSlot) != null)
        //        return ItemResult.RESULT_ITEMID_INVALID;

        //    lock (_toSend)
        //    {
        //        _stacked.Clear();
        //        _toSend.Clear();
        //        ushort toCreate = 0;

        //        if (count != 1 || info.MaxStack > 1)
        //        {
        //            if (info.MaxStack > 1) // Seek existing stacks within the inventory, for addition.
        //            {
        //                _stacked = GetStackItem(info);

        //                foreach (ushort stackableSlot in _stacked)
        //                {
        //                    Item Itm = Items[stackableSlot];

        //                    if (Itm == null || Itm.Count >= Itm.Info.MaxStack)
        //                        continue;

        //                    if (count > Itm.Info.MaxStack - Itm.Count)
        //                    {
        //                        count -= (ushort)(Itm.Info.MaxStack - Itm.Count);
        //                        Itm.Count = Itm.Info.MaxStack;
        //                        _toSend.Add(stackableSlot);
        //                    }
        //                    else
        //                    {
        //                        Itm.Count += count;
        //                        count = 0;
        //                        _toSend.Add(stackableSlot);
        //                    }

        //                }

        //                toCreate = NumStacksRequiredToHold(count, info.MaxStack); // Number of objects to be created count/MaxStack
        //            }
        //        }
        //        else
        //        {
        //            toCreate = 1;
        //        }
        //        ushort totalFreeSlot = GetTotalFreeInventorySlot(info, overflow); // Number of total slots available

        //        if (totalFreeSlot < toCreate) // not enough slots available to create the items
        //            return ItemResult.RESULT_MAX_BAG;

        //        for (int i = 0; i < toCreate && count > 0; ++i)
        //        {
        //            ushort freeSlot;

        //            if (bagSlot > 0)
        //                freeSlot = bagSlot;
        //            else
        //                freeSlot = GetFreeInventorySlot(info, overflow);

        //            if (freeSlot == 0)
        //                return ItemResult.RESULT_MAX_BAG;

        //            ushort ToAdd = Math.Min(count, info.MaxStack);
        //            count -= ToAdd;

        //            Item New = new Item(_Owner);
        //            //New.LoadExisting(item.Info, 0, count, itm);
        //            if (!New.Load(info, freeSlot, ToAdd))
        //                return ItemResult.RESULT_ITEMID_INVALID;

        //            New.CharSaveInfo.BoundtoPlayer = itm.BoundtoPlayer;
        //            New.CharSaveInfo._Talismans = talismans;
        //            New.CharSaveInfo.PrimaryDye = PrimaryDye;
        //            New.CharSaveInfo.SecondaryDye = SecondaryDye;

        //            //Log.info("ItemsInterface", "New Item ToAdd : " + ToAdd + ",count=" + count);
        //            Items[freeSlot] = New;
        //            _toSend.Add(freeSlot);
        //        }
        //        _playerOwner?.QtsInterface.HandleEvent(Objective_Type.QUEST_GET_ITEM, info.Entry, count);

        //        SendItemsInSlots(_playerOwner, _toSend);
        //    }
        //    return ItemResult.RESULT_OK;
        //}

        #endregion

        #region Moving

        private static bool IsEquipmentSlot(ushort slot) => slot < MAX_EQUIPMENT_SLOT;

        public static bool CanUse(Item_Info info, Player plr, bool ignoreTempRestrictions, bool sendMessage)
        {
            uint skills = info.Skills << 1;
            long playerSkill = plr._Value.Skills;

            if (skills != 0 && (playerSkill & skills) != skills)
                return false;

            if (info.Career != 0)
            {
                int playerCareer = 1 << (plr.Info.CareerLine - 1);

                if ((info.Career & playerCareer) == 0)
                {
                    if (sendMessage)
                        plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEST_ITEM_PLAYER_INVALID_CAREER);
                    return false;
                }
            }

            if (info.Race != 0)
            {
                int playerRace = 1 << (plr.Info.Race - 1);

                if ((info.Race & playerRace) == 0)
                {
                    if (sendMessage)
                        plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEST_ITEM_PLAYER_INVALID_RACE);
                    return false;
                }
            }


            if (ignoreTempRestrictions)
                return true;

            if (plr.AdjustedLevel < info.MinRank)
            {
                if (sendMessage)
                    plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEST_ITEM_PLAYER_LEVEL_TOO_LOW);
                return false;
            }

            if (plr.RenownRank < info.MinRenown)
            {
                if (sendMessage)
                    plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEST_ITEM_PLAYER_RENOWN_TOO_LOW);
                return false;
            }

            return true;
        }

        public bool CanMoveToSlot(Item itm, ushort slot)
        {
            if (itm == null || _playerOwner == null)
                return true;

            if (slot == TALISMAN_SLOT_WINDOW && GetItemInSlot(TALISMAN_SLOT_WINDOW) == null)
                return true;

            // Destination slot is an equippable slot.
            if (IsEquipmentSlot(slot))
            {
                if (!(slot == 15 || slot == 16 || slot == 17 || slot == 18 || slot == 19))
                    if (!CanUse(itm.Info, _playerOwner, false, true))
                        return false;

                EquipSlot equipSlot = (EquipSlot)slot;
                EquipSlot itemSlot = (EquipSlot)itm.Info.SlotId;

                if (equipSlot == EquipSlot.TROPHY_2 && _playerOwner.Level < 10) // Level 10 pour le trophee_2
                    return false;
                if (equipSlot == EquipSlot.TROPHY_3 && _playerOwner.Level < 20) // Level 20 pour le trophee_3
                    return false;
                if (equipSlot == EquipSlot.TROPHY_4 && _playerOwner.Level < 30) // Level 30 pour le trophee_4
                    return false;
                if (equipSlot == EquipSlot.TROPHY_5 && _playerOwner.Level < 40) // Level 40 pour le trophee_5
                    return false;

                // Not allowed to equip a 2 handed when you have an off hand
                if (itm.Info.TwoHanded && equipSlot == EquipSlot.MAIN_HAND && Items[(ushort)EquipSlot.OFF_HAND] != null)
                {
                    _playerOwner.SendLocalizeString(itm.Info.Name, ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_ITEM_ERR_CANT_EQUIP_X);
                    return false;
                }

                // Not allowed to equip a off hand when you have a 2 handed
                if (equipSlot == EquipSlot.OFF_HAND && Items[(ushort)EquipSlot.MAIN_HAND] != null && Items[(ushort)EquipSlot.MAIN_HAND].Info.TwoHanded)
                {
                    _playerOwner.SendLocalizeString(itm.Info.Name, ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_ITEM_ERR_CANT_EQUIP_X);
                    return false;
                }

                if (slot == itm.Info.SlotId)
                    return true;
                if (itemSlot == EquipSlot.EITHER_HAND && (equipSlot == EquipSlot.MAIN_HAND || equipSlot == EquipSlot.OFF_HAND))
                    return true;
                if ((itemSlot == EquipSlot.POCKET_1 || itemSlot == EquipSlot.POCKET_2) && (equipSlot == EquipSlot.POCKET_1 || equipSlot == EquipSlot.POCKET_2))
                    return true;
                if (itm.Info.Type == 24 && equipSlot >= EquipSlot.TROPHY_1 && equipSlot <= EquipSlot.TROPHY_5)
                    return true;
                if (itemSlot >= EquipSlot.JEWELLERY_1 && itemSlot <= EquipSlot.JEWELLERY_4 && equipSlot >= EquipSlot.JEWELLERY_1 && equipSlot <= EquipSlot.JEWELLERY_4)
                    return true;

                _playerOwner.SendLocalizeString(itm.Info.Name, ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_ITEM_CANT_GO_THERE);
                return false;
            }

            // Destination slot is in inventory.
            Item.ItemType itemType = (Item.ItemType)itm.Info.Type;

            if (itemType == Item.ItemType.Quest)
            {
                // Quest items must never be moved outside of the quest item inventory range
                return IsQuestItemInventorySlot(slot);
            }

            if (IsBankInventorySlot(slot))
            {
                // Anything that is not a quest item can be moved into the bank
                return true;
            }
            if (IsCurrencyInventorySlot(slot))
            {
                // Only currency items can go in currency inventory
                return itemType == Item.ItemType.Currency;
            }
            if (IsCraftingInventorySlot(slot))
            {
                // Only crafting items can go in the crafting inventory
                return itemType == Item.ItemType.Crafting;
            }
            if (IsQuestItemInventorySlot(slot))
            {
                // Only quest items can go in the quest inventory.  This check is redundant because quest items
                // should have already been special-cased above, but go ahead and check again anyway.
                return itemType == Item.ItemType.Quest;
            }
            if (slot >= GetMaxInventorySlot())
            {
                _playerOwner.SendLocalizeString(itm.Info.Name, ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_ITEM_ERR_CANT_MOVE_X);
                return false;
            }

            return true;
        }

        public ushort GenerateAutoSlot(ushort sourceSlot)
        {
            ushort slotId = 0;

            Item sourceItem = GetItemInSlot(sourceSlot);

            if (sourceItem == null)
                return slotId;

            if (IsEquipmentSlot(sourceSlot)) // The item was already equipped, so a free inventory slot is found.
                slotId = GetFreeInventorySlot(sourceItem.Info);
            else
            {
                EquipSlot itemEquipSlot = (EquipSlot)sourceItem.Info.SlotId;

                if (itemEquipSlot >= EquipSlot.JEWELLERY_1 && itemEquipSlot <= EquipSlot.JEWELLERY_4) // Place jewellery in any free slot.
                {
                    if (Items[(int)EquipSlot.JEWELLERY_1] == null)
                        slotId = (ushort)EquipSlot.JEWELLERY_1;
                    else if (Items[(int)EquipSlot.JEWELLERY_2] == null)
                        slotId = (ushort)EquipSlot.JEWELLERY_2;
                    else if (Items[(int)EquipSlot.JEWELLERY_3] == null)
                        slotId = (ushort)EquipSlot.JEWELLERY_3;
                    else if (Items[(int)EquipSlot.JEWELLERY_4] == null)
                        slotId = (ushort)EquipSlot.JEWELLERY_4;
                    else
                        slotId = (ushort)itemEquipSlot;
                }
                else if (itemEquipSlot == EquipSlot.EITHER_HAND)
                {
                    if (Items[(int)EquipSlot.MAIN_HAND] == null)
                        slotId = (ushort)EquipSlot.MAIN_HAND;
                    else if (Items[(int)EquipSlot.OFF_HAND] == null)
                        slotId = (ushort)EquipSlot.OFF_HAND;
                    else
                        slotId = (ushort)EquipSlot.MAIN_HAND;
                }
                else if (itemEquipSlot >= EquipSlot.POCKET_1 && itemEquipSlot <= EquipSlot.POCKET_2)
                {
                    if (Items[(int)EquipSlot.POCKET_1] == null)
                        slotId = (ushort)EquipSlot.POCKET_1;
                    else if (Items[(int)EquipSlot.POCKET_2] == null)
                        slotId = (ushort)EquipSlot.POCKET_2;
                    else
                        slotId = (ushort)itemEquipSlot;
                }
                else if (itemEquipSlot >= EquipSlot.TROPHY_1 && itemEquipSlot <= EquipSlot.TROPHY_5)
                {
                    if (Items[(int)EquipSlot.TROPHY_1] == null)
                        slotId = (ushort)EquipSlot.TROPHY_1;
                    else if (Items[(int)EquipSlot.TROPHY_2] == null)
                        slotId = (ushort)EquipSlot.TROPHY_2;
                    else if (Items[(int)EquipSlot.TROPHY_3] == null)
                        slotId = (ushort)EquipSlot.TROPHY_3;
                    else if (Items[(int)EquipSlot.TROPHY_4] == null)
                        slotId = (ushort)EquipSlot.TROPHY_4;
                    else if (Items[(int)EquipSlot.TROPHY_5] == null)
                        slotId = (ushort)EquipSlot.TROPHY_5;
                    else
                        slotId = (ushort)itemEquipSlot;
                }
                else
                    slotId = sourceItem.Info.SlotId;
            }

            //Log.Success("Generate", "ItemSlot=" + IFrom.info.SlotId + ",generated=" + SlotId);
            return slotId;
        }

        public void AssignTrophy(byte trophySlot, ushort value)
        {
            if (GetItemInSlot(trophySlot) != null)
            {
                GetItemInSlot(trophySlot).AltAppearanceEntry = value;
                SendItemInSlot(_playerOwner, trophySlot);
            }
        }

        public void HandleAltAppearance(byte slot, ushort appearanceItemEntry)
        {
            Item existingItem = GetItemInSlot(slot);

            if (existingItem == null)
                return;

            if (appearanceItemEntry != 0)
            {
                Item appearanceItem = GetItemInSlot(appearanceItemEntry);

                if (appearanceItem == null)
                    return;

                if (CanMoveToSlot(appearanceItem, slot) && CanUseItemType(appearanceItem.Info, slot, _playerOwner.Info.CareerLine) && appearanceItem.Info.Type == existingItem.Info.Type && appearanceItem.Info.TwoHanded == existingItem.Info.TwoHanded)
                    existingItem.AltAppearanceEntry = appearanceItem.Info.Entry;
            }
            else
                existingItem.AltAppearanceEntry = 0;

            SendItemInSlot(_playerOwner, slot);
            SendEquipped(null, slot);
        }

        public bool MoveSlot(ushort sourceSlot, ushort destinationSlot, ushort count)
        {
            Item sourceItem = GetItemInSlot(sourceSlot);
            bool moveSuccess = false;

            if (TCPManager.GetTimeStampMS() > _movedItems)
            {
                if (sourceItem == null)
                    return false;

                // A move of nothing, or onto its own slot, is never sent by the client: all 1,847
                // client F_TRANSFER_ITEM (0x75) frames in the 1,027 official captures carry a
                // count of at least 1 and a source different from the destination. Both forged
                // forms duplicated items. Count 0 into an empty slot took the split branch, whose
                // Item.Load turns 0 into 1, so a copy appeared while the source kept its count --
                // for gear as well as stacks. A partial stack moved onto itself took the partial
                // merge branch with source and destination the same object, so it rose to MaxStack.
                if (count == 0 || sourceSlot == destinationSlot)
                    return false;

                // Clients can provide false information here.
                if (count > sourceItem.Count)
                {
                    _playerOwner?.SendClientMessage("Item move failed: attempted to move " + count + " of the item " + sourceItem.Info.Name + " while only having " + sourceItem.Count + ".", ChatLogFilters.CHATLOGFILTERS_USER_ERROR);
                    return false;
                }

                if (destinationSlot == DELETE_SLOT)
                {
                    _playerOwner?.SendLocalizeString(new[] { sourceItem.Info.Name, count.ToString() }, ChatLogFilters.CHATLOGFILTERS_SAY, Localized_text.TEXT_PLAYER_DESTROYED_ITEM);
                    DeleteItem(sourceSlot, count);
                    return true;
                }

                if (destinationSlot == AUTO_EQUIP_SLOT)
                {
                    // This block runs when the user right clicks an item to transfer it between bags.
                    if (IsCraftingInventorySlot(sourceSlot) || IsCurrencyInventorySlot(sourceSlot))
                    {
                        // Moving a crafting or currency item to main inventory
                        destinationSlot = GetFreeMainBagInventorySlot();
                    }
                    else if (IsMainInventorySlot(sourceSlot))
                    {
                        switch (sourceItem.Info.Type)
                        {
                            case (byte)Item.ItemType.Currency:
                                // Moving a currency item into currency bag
                                destinationSlot = GetFreeItemSlotInRange(CURRENCY_START_SLOT, (ushort)(CURRENCY_START_SLOT + GetMaxCurrencyItemSlots()));
                                break;
                            case (byte)Item.ItemType.Crafting:
                                // Moving a crafting item from main inventory to crafting bag
                                destinationSlot = GetFreeItemSlotInRange(CRAFTING_START_SLOT, (ushort)(CRAFTING_START_SLOT + GetMaxCraftingItemSlots()));
                                break;
                        }
                    }
                }
                if (destinationSlot == AUTO_EQUIP_SLOT)
                    destinationSlot = GenerateAutoSlot(sourceSlot);

                if (destinationSlot == AUTO_BANK_SLOT)
                    destinationSlot = GetFreeItemSlotInRange(BANK_START_SLOT, GetMaxBankSlot());

                if (_playerOwner.CbtInterface.IsInCombat && (IsEquipmentSlot(destinationSlot) || IsEquipmentSlot(sourceSlot)))
                {
                    _playerOwner.SendLocalizeString(sourceItem.Info.Name, ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_ITEM_ERR_CANT_MOVE_X);
                    return false;
                }

                if (destinationSlot == 0)
                {
                    _playerOwner.SendLocalizeString(sourceItem.Info.Name, ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_ITEM_ERR_CANT_MOVE_X);
                    return false;
                }

                if (!CanMoveToSlot(sourceItem, destinationSlot))
                    return false;

                Item destinationItem = GetItemInSlot(destinationSlot);

                if (!CanMoveToSlot(sourceItem, destinationSlot))
                    return false;

                if (IsEquipmentSlot(destinationSlot) && !CanUseItemType(sourceItem.Info, destinationSlot))
                    return false;

                if (destinationItem != null)
                {
                    if (!CanMoveToSlot(destinationItem, sourceSlot))
                        return false;

                    if (IsEquipmentSlot(sourceSlot) && !CanUseItemType(destinationItem.Info, sourceSlot))
                        return false;

                    // Attempt to stack the item.
                    if (sourceItem.Info.Entry == destinationItem.Info.Entry && destinationItem.Info.MaxStack > 1 && destinationItem.Count < destinationItem.Info.MaxStack)
                    {
                        if (sourceItem.Count <= destinationItem.Info.MaxStack - destinationItem.Count)
                        {   // Complete addition to an existing stack.
                            destinationItem.Count += sourceItem.Count;
                            DeleteItem(sourceSlot);
                            moveSuccess = true;
                        }

                        else
                        {   // Partial addition.
                            sourceItem.Count -= (ushort)(destinationItem.Info.MaxStack - destinationItem.Count);
                            destinationItem.Count = destinationItem.Info.MaxStack;
                            moveSuccess = true;
                        }
                    }
                    else // Perform a swap.
                    {
                        if (CanMoveToSlot(destinationItem, sourceSlot))
                        {
                            Items[sourceSlot] = destinationItem;
                            destinationItem.SlotId = sourceSlot;

                            Items[destinationSlot] = sourceItem;
                            sourceItem.SlotId = destinationSlot;

                            if (IsEquipmentSlot(sourceSlot) && !IsEquipmentSlot(destinationSlot))
                            {
                                UnEquipItem(sourceItem, true);
                                EquipItem(destinationItem);
                            }

                            if (IsEquipmentSlot(destinationSlot) && !IsEquipmentSlot(sourceSlot))
                            {
                                UnEquipItem(destinationItem, true);
                                EquipItem(sourceItem);
                            }
                            moveSuccess = true;
                            SendEquipped(null, destinationSlot, sourceSlot);
                        }

                        else
                            _playerOwner?.SendLocalizeString(sourceItem.Info.Name, ChatLogFilters.CHATLOGFILTERS_USER_ERROR, IsEquipmentSlot(destinationSlot) ?
                                Localized_text.TEXT_ITEM_ERR_CANT_EQUIP_X
                                : Localized_text.TEXT_ITEM_ERR_CANT_MOVE_X);
                    }
                }
                else // Direct move.
                {
                    bool split = count != sourceItem.Count;

                    if (!split)
                    {   // Move all.
                        sourceItem.SlotId = destinationSlot;
                        Items[sourceSlot] = null;
                        Items[destinationSlot] = sourceItem;
                    }
                    else
                    {   // Split the stack.
                        sourceItem.Count -= count;
                        Item newDestItem = new Item(_Owner);
                        if (newDestItem.Load(sourceItem.Info, destinationSlot, count))
                            Items[destinationSlot] = newDestItem;
                    }

                    // A split leaves the source stack where it was, so it stays worn or unworn; only
                    // the new stack can start being worn. Pocket items stack to 20 and some jewellery
                    // to 2,500, so this happens. The left-behind stack used to be equipped instead
                    // (a bag item's stats) or unequipped (stats off an item still in its slot).
                    if (split)
                    {
                        if (IsEquipmentSlot(destinationSlot) && Items[destinationSlot] != null)
                            EquipItem(Items[destinationSlot]);
                    }
                    else if (IsEquipmentSlot(sourceSlot) && !IsEquipmentSlot(destinationSlot))
                        UnEquipItem(sourceItem);
                    else if (IsEquipmentSlot(destinationSlot) && !IsEquipmentSlot(sourceSlot))
                        EquipItem(sourceItem);

                    SendEquipped(null, destinationSlot, sourceSlot);

                    moveSuccess = true;
                }

                if (!moveSuccess)
                    return false;

                if (_playerOwner != null)
                    SendItemSwap(_playerOwner, destinationSlot, sourceSlot);
                _movedItems = TCPManager.GetTimeStampMS() + 5;
                return true;
            }
            else
                return false;

        }

        private List<ushort> _stacked = new List<ushort>(); // List des Objets stackable
        private readonly List<ushort> _toSend = new List<ushort>(); // List des Objets mis a jours

        private static ushort NumStacksRequiredToHold(ushort itemCount, ushort maxStack)
        {
            if (maxStack <= 1)
                return itemCount;
            return (ushort)((itemCount + maxStack - 1) / maxStack);
        }

        #endregion

        #region Removal / Deletion

        /// <summary>
        /// Deletes a certain number of items of the given item ID from the player's inventory. Used to handle item currencies.
        /// </summary>
        /// <param name="itemId">The item ID to delete.</param>
        /// <param name="count">The number to delete.</param>
        /// <returns>Whether all <paramref name="count"/> items were removed; nothing is removed otherwise.</returns>
        public bool RemoveItems(uint itemId, ushort count)
        {
            if (count == 0)
                return false;

            List<ushort> removed = new List<ushort>();
            int result = RemoveItemsImpl(itemId, count, ref removed);
            SendItemsInSlots(_playerOwner, removed);
            return result == count;
        }

        /// <summary>
        /// Removes all items of the specified item ID from the player's quest inventory.
        /// </summary>
        /// <param name="itemId">The item ID of the quest item(s) to delete.</param>
        public void RemoveQuestItems(uint itemId)
        {
            ushort count = GetItemCount(itemId);

            List<ushort> removed = new List<ushort>();

            for (ushort slot = QUEST_START_SLOT; slot < QUEST_START_SLOT + GetMaxQuestItemSlots() && count > 0; ++slot)
            {
                if (Items[slot] != null && Items[slot].Info.Entry == itemId)
                {
                    if (Items[slot].Count >= count)
                    {
                        removed.Add(slot);
                        DeleteItem(slot, count);
                        count = 0;
                    }
                    else
                    {
                        removed.Add(slot);
                        count -= Items[slot].Count;
                        DeleteItem(slot, Items[slot].Count);
                    }
                }
            }

            SendItemsInSlots(_playerOwner, removed);
        }

        /// <summary>
        /// Removes items from the player's inventory.
        /// </summary>
        /// <param name="entry">The item ID to remove.</param>
        /// <param name="count">The number of items to remove.</param>
        /// <param name="removed">Reference list containing the inventory slots that have been modified by a call to this function.</param>
        /// <param name="checkCount">If true, the function will return immediately if the total number of matching items present is less than Count.</param>
        /// <returns>The number of items removed.</returns>
        private int RemoveItemsImpl(uint entry, ushort count, ref List<ushort> removed, bool checkCount = true)
        {
            // Checked over the same bags the removal walks; GetItemCount also counted equipped,
            // banked and quest items, which this never removes.
            if (checkCount && !HasItemCountInInventory(entry, count))
                return 0;

            ushort originalCount = count;

            for (int range = 0; range < CONSUMABLE_RANGE_COUNT && count > 0; ++range)
            {
                ushort start, end;
                GetConsumableRange(range, out start, out end);

                for (ushort slot = start; slot < end && slot < Items.Length && count > 0; ++slot)
                {
                    if (Items[slot] == null || Items[slot].Info.Entry != entry)
                        continue;

                    removed.Add(slot);

                    if (Items[slot].Count >= count)
                    {
                        DeleteItem(slot, count);
                        count = 0;
                    }
                    else
                    {
                        count -= Items[slot].Count;
                        DeleteItem(slot, Items[slot].Count);
                    }
                }
            }

            return originalCount - count;
        }

        /// <summary>
        /// Handles the deletion of the item in a given slot from the inventory and the database.
        /// </summary>
        /// <param name="slotId">The slot to delete from.</param>
        /// <param name="count">If nonzero, the specific number of items to remove from the slot.</param>
        public void DeleteItem(ushort slotId, ushort count = 0)
        {
            //Log.Success("DeleteItem", "SlotId=" + SlotId);
            Item sourceItem = GetItemInSlot(slotId);

            if (sourceItem == null)
                return;

            if (count == 0)
            {
                Items[slotId] = null;
                sourceItem.Delete();
            }
            else if (count <= sourceItem.Count)
            {
                sourceItem.Count -= count;
                if (sourceItem.Count <= 0)
                {
                    Items[slotId] = null;
                    sourceItem.Delete();
                }
            }

            if (_playerOwner != null)
            {
                SendItemInSlot(_playerOwner, slotId);
                _playerOwner.QtsInterface.HandleEvent(Objective_Type.QUEST_GET_ITEM, sourceItem.Info.Entry, count);
            }

            if (IsEquipmentSlot(slotId))
            {
                UnEquipItem(sourceItem);
                SendEquipped(null, slotId);
            }
        }

        #endregion

        #region Trading

        public Player Trading;
        public uint TradingMoney;
        public byte TradingAccepted;
        public bool TradingUpdated;
        public byte TradingUpdate;
        public KeyValuePair<ushort, Item>[] TradeItems = new KeyValuePair<ushort, Item>[MAX_TRADE_SLOT];

        /// <summary>
        /// Seconds the client keeps its Accept button disabled after the other side's offer changes:
        /// EA_Window_Trade.UpdateOtherTradeOffer (interface/default/ea_tradewindow/source/tradewindow.lua)
        /// starts its secure-trade timer from GameData.Player.TradeTarget.Timeout. All 305 server
        /// F_TRADE_STATUS (0x4B) frames in the official captures carry 3 in the byte after the money,
        /// where the client's own frames carry 0. An accept sooner than that is refused with
        /// TEXT_TRADE_ERR_PARTNER_CHANGED_OFFER_TOO_RECENTLY, a string the client has because retail
        /// sent it. A legitimate client cannot trip this; it stops a forged accept from completing a
        /// trade against an offer the partner swapped a moment earlier.
        /// </summary>
        private const byte SECURE_TRADE_TIMEOUT_SECONDS = 3;

        /// <summary>
        /// Each offered stack's count when it was offered. The partner accepts what the window showed;
        /// splitting the stack afterwards used to shrink what they received.
        /// </summary>
        private ushort[] _tradeCounts = new ushort[MAX_TRADE_SLOT];

        /// <summary>When this side's offer last changed, in milliseconds, for the secure-trade window.</summary>
        private long _tradeOfferChangedAt;

        /// <summary>Clears this side's offer: no items, no money, nothing recently changed.</summary>
        private void ResetTradeOffer()
        {
            TradeItems = new KeyValuePair<ushort, Item>[MAX_TRADE_SLOT];
            _tradeCounts = new ushort[MAX_TRADE_SLOT];
            TradingMoney = 0;
            _tradeOfferChangedAt = 0;
        }

        public void HandleTrade(PacketIn packet)
        {
            try
            {


                TradingUpdated = false;

                byte Status = packet.GetUint8();
                byte Unk = packet.GetUint8();
                ushort Oid = packet.GetUint16();

                if (!_Owner.IsInWorld())
                    return;

                if (_playerOwner == null)
                    return;

                Player Plr = _playerOwner;

                if (Oid <= 0)
                {
                    Plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_NO_TARGET);
                    SendTradeClose(Oid);
                    return;
                }

                if (Oid == _Owner.Oid)
                {
                    Plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_CANT_TRADE_WITH_YOURSELF);
                    SendTradeClose(Oid);
                    return;
                }



                //Log.Success("HandleTrade", "Status=" + Status + ",oid=" + oid);

                // The packet names a player; only the opening packet may make that player our partner.
                // Later packets must name the partner already bound, or any player's trade could be driven.
                Player target = Plr.Region.GetPlayer(Oid);

                if (target == null)
                {
                    SendTradeClose(Oid);
                    return;
                }

                if (Status == 0 && TradingAccepted == 0) // New Trade
                {
                    Localized_text refusal;
                    if (!CanOpenTrade(target, out refusal))
                    {
                        Plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, refusal);
                        CloseTrade();
                        return;
                    }

                    Trading = target;
                    ResetTradeOffer();
                    SendTradeInfo(this);
                    Trading.ItmInterface.SendTradeInfo(this);
                    TradingAccepted = 1;
                }
                else if (Status == 3) // Close trade
                {
                    // An invited partner who has not answered yet (Trading still null) is closed too,
                    // so their window and state are reset; someone trading with a third player is not.
                    ItemsInterface partner = target.ItmInterface;
                    if (Trading == target && (partner.Trading == Plr || partner.Trading == null))
                        partner.SendTradeClose(_Owner.Oid);
                    SendTradeClose(Oid);
                }
                else if ((Status == 1 || Status == 2) && !BindTradePartner(target))
                {
                    SendTradeClose(Oid);
                }
                else if (Status == 1) // Update trade
                {
                    uint Money = packet.GetUint32();
                    byte Update = packet.GetUint8();
                    byte ItemCounts = packet.GetUint8();

                    //Log.info("Trade", "Money=" + Money + ",Update=" + Update + ",Items=" + ItemCounts);
                    // Build the offer aside and commit it whole, so a refused update keeps the previous one.
                    KeyValuePair<ushort, Item>[] offer = new KeyValuePair<ushort, Item>[MAX_TRADE_SLOT];

                    for (int i = 0; i < MAX_TRADE_SLOT; i++)
                    {
                        ushort itemslot = packet.GetUint16();
                        Item item = IsBagSlot(itemslot) ? GetItemInSlot(itemslot) : null;

                        if (item == null)
                        {
                            offer[i] = new KeyValuePair<ushort, Item>(0, null);
                            continue;
                        }

                        if (item.BoundtoPlayer || item.Info.Bind == 1)
                        {
                            Plr.SendLocalizeString(item.Info.Name, ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_OBJECT_CANT_BE_TRADED);
                            return;
                        }

                        // One stack offered twice would be created twice on the other side (BUG-178).
                        for (int j = 0; j < i; j++)
                        {
                            if (offer[j].Value == item)
                            {
                                Plr.SendLocalizeString(item.Info.Name, ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_OBJECT_CANT_BE_TRADED);
                                return;
                            }
                        }

                        offer[i] = new KeyValuePair<ushort, Item>(itemslot, item);
                    }

                    TradeItems = offer;
                    for (int i = 0; i < MAX_TRADE_SLOT; i++)
                        _tradeCounts[i] = offer[i].Value?.Count ?? 0;
                    _tradeOfferChangedAt = TCPManager.GetTimeStampMS();

                    for (int i = 0; i < MAX_TRADE_SLOT; i++)
                    {
                        Item item = TradeItems[i].Value;
                        if (item == null)
                            continue;
                        SendItemToTradeWindow(Plr, (ushort)(MY_TRADE_SLOT + i), item, item.Count);
                        SendItemToTradeWindow(Trading, (ushort)(OTHER_TRADE_SLOT + i), item, item.Count);
                    }

                    // A changed offer withdraws both acceptances; an invitee not yet bound has none to withdraw.
                    if (Trading.ItmInterface.Trading == Plr)
                        Trading.ItmInterface.TradingAccepted = 1;
                    TradingAccepted = 1;

                    TradingMoney = Money;
                    if (TradingMoney > Plr.GetMoney())
                    {
                        TradingMoney = Plr.GetMoney();
                        Plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_INSUFFICIENT_MONEY);
                    }

                    SendTradeInfo(this);
                    Trading.ItmInterface.SendTradeInfo(this);

                }
                else if (Status == 2) // Accept trade
                {
                    if (TCPManager.GetTimeStampMS() < Trading.ItmInterface._tradeOfferChangedAt + SECURE_TRADE_TIMEOUT_SECONDS * 1000L)
                    {
                        Plr.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_PARTNER_CHANGED_OFFER_TOO_RECENTLY);
                        // Resend our own unaccepted state so the client clears the accept it showed.
                        SendTradeInfo(this);
                        return;
                    }

                    TradingAccepted = 2;

                    Trading.ItmInterface.SendTradeInfo(this);

                    if (Trading.ItmInterface.Trading == Plr && Trading.ItmInterface.TradingAccepted == 2)
                        Trade(Trading.ItmInterface);
                }
            }
            catch (Exception e)
            {
                _logger.Error($"Handletrade error {e.Message} {e.StackTrace}");
            }
        }

        /// <summary>
        /// Confirms that <paramref name="target"/> is this player's trade partner. A player with no
        /// partner adopts one who has opened a trade with them; anyone else is refused.
        /// </summary>
        private bool BindTradePartner(Player target)
        {
            ItemsInterface other = target.ItmInterface;

            if (Trading == null && other.Trading == _playerOwner && CanOpenTrade(target))
            {
                Trading = target;
                ResetTradeOffer();
                TradingAccepted = 1;
            }

            return Trading == target && (other.Trading == null || other.Trading == _playerOwner);
        }

        /// <summary>
        /// Whether a new item may be placed directly into <paramref name="slot"/>: an empty bag,
        /// bank or overflow slot. Equipment slots would bypass every equip restriction, and slots
        /// past the array threw after the item's database row had been created.
        /// </summary>
        public bool CanCreateInSlot(ushort slot)
        {
            bool placeable = IsBagSlot(slot)
                || (slot >= BANK_START_SLOT && slot < GetMaxBankSlot())
                || (slot >= OVERFLOW_START_SLOT && slot < OVERFLOW_END_SLOT);
            return placeable && GetItemInSlot(slot) == null;
        }

        /// <summary>Bag slots a trade or sale may take from: never equipped, banked or quest items.</summary>
        public bool IsBagSlot(ushort slot)
        {
            return (slot >= INVENTORY_START_SLOT && slot < GetMaxInventorySlot())
                || IsCraftingInventorySlot(slot)
                || (slot >= CURRENCY_START_SLOT && slot < CURRENCY_START_SLOT + GetMaxCurrencyItemSlots());
        }

        /// <summary>
        /// Slots an item may be given away from by mail or guild vault deposit: the bags and the bought
        /// bank slots. Both used to accept any slot, so an equipped item, a quest item or the item in
        /// the talisman-fusing window (slot 255, still carrying its unfused talismans) could be sent.
        /// </summary>
        public bool IsStorageSlot(ushort slot)
        {
            return IsBagSlot(slot) || IsBankInventorySlot(slot);
        }

        /// <summary>
        /// Checks that every offered stack is still where it was offered, owned, unchanged and
        /// listed once, and counts the new main-bag slots it needs and the ones giving it frees.
        /// </summary>
        private bool ValidateTradeOffer(out ushort slotsNeeded, out ushort slotsFreed)
        {
            slotsNeeded = 0;
            slotsFreed = 0;

            for (int i = 0; i < MAX_TRADE_SLOT; i++)
            {
                Item offered = TradeItems[i].Value;
                if (offered == null)
                    continue;

                ushort slot = TradeItems[i].Key;
                Item itm = GetItemInSlot(slot);

                // The count must still be what the partner was shown when they accepted.
                if (itm == null || itm != offered || offered.Owner != _Owner || !IsBagSlot(slot) || offered.Count == 0 || offered.Count != _tradeCounts[i])
                    return false;

                for (int j = 0; j < i; j++)
                    if (TradeItems[j].Value == offered)
                        return false;

                // The receiver may get the stack whole, so at worst it needs fresh slots for all of it.
                slotsNeeded += NumStacksRequiredToHold(offered.Count, Math.Max((ushort)1, offered.Info.MaxStack));
                if (slot >= INVENTORY_START_SLOT && slot < GetMaxInventorySlot())
                    slotsFreed++;
            }

            return true;
        }

        public void Trade(ItemsInterface distInter)
        {
            //Log.Success("Trade", "TRADE !");

            Player Me = GetPlayer();
            Player Other = distInter.GetPlayer();

            bool AllOk = true;

            if (distInter.TradingMoney > 0)
                if (!Other.HasMoney(distInter.TradingMoney))
                    AllOk = false;

            if (TradingMoney > 0)
                if (!Me.HasMoney(TradingMoney))
                    AllOk = false;

            ushort myNeeded, myFreed, otherNeeded, otherFreed;
            if (!ValidateTradeOffer(out otherNeeded, out myFreed) || !distInter.ValidateTradeOffer(out myNeeded, out otherFreed))
                AllOk = false;
            // Free main-bag slots only: preferred bags may also take items, so this can refuse a
            // trade that would have fitted, but never accepts one that would destroy an item (BUG-179).
            else if (GetTotalFreeInventorySlot() + myFreed < myNeeded)
            {
                AllOk = false;
                Me.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_BACKPACK_SPACE_TOO_LOW_YOU);
                Other.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_BACKPACK_SPACE_TOO_LOW_PARTNER);
            }
            else if (distInter.GetTotalFreeInventorySlot() + otherFreed < otherNeeded)
            {
                AllOk = false;
                Me.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_BACKPACK_SPACE_TOO_LOW_PARTNER);
                Other.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_TRADE, Localized_text.TEXT_TRADE_ERR_BACKPACK_SPACE_TOO_LOW_YOU);
            }
            // Gold is taken from each side before it is given, and AddMoney saturates at the uint
            // ceiling, so a receiver near it would have had the excess destroyed.
            else if (!Me.CanAddMoney(distInter.TradingMoney) || !Other.CanAddMoney(TradingMoney))
            {
                AllOk = false;
                Me.SendClientMessage("That trade would exceed the most money a character can hold.", ChatLogFilters.CHATLOGFILTERS_TRADE);
                Other.SendClientMessage("That trade would exceed the most money a character can hold.", ChatLogFilters.CHATLOGFILTERS_TRADE);
            }

            if (AllOk)
            {
                if (Other.RemoveMoney(distInter.TradingMoney))
                {
                    Me.AddMoney(distInter.TradingMoney);
                    ItemAudit.Money("Trade", "Give", Other, Me, distInter.TradingMoney);
                }

                if (Me.RemoveMoney(TradingMoney))
                {
                    Other.AddMoney(TradingMoney);
                    ItemAudit.Money("Trade", "Give", Me, Other, TradingMoney);
                }

                // Take every offered stack out of both inventories first, so the slots they free are
                // available to what comes back; capture each before DeleteItem zeroes its count.
                TradedStack[] mine = TakeTradeOffer();
                TradedStack[] theirs = distInter.TakeTradeOffer();

                for (int i = 0; i < MAX_TRADE_SLOT; i++)
                {
                    mine[i].GiveTo(distInter, Me, Other);
                    theirs[i].GiveTo(this, Other, Me);
                }
            }

            SendTradeClose(Other.Oid);
            distInter.SendTradeClose(Me.Oid);

            CloseTrade();
        }

        private struct TradedStack
        {
            public Item_Info Info;
            public ushort Count;
            public List<Talisman> Talismans;
            public ushort PrimaryDye;
            public ushort SecondaryDye;
            public bool Bound;

            public void GiveTo(ItemsInterface receiver, Player giverPlayer, Player receiverPlayer)
            {
                if (Info == null)
                    return;
                ItemResult result = receiver.CreateItem(Info, Count, Talismans, PrimaryDye, SecondaryDye, Bound);
                // Capacity was checked before anything moved, so this indicates a defect; record what was lost.
                if (result != ItemResult.RESULT_OK)
                    _logger.Error($"Trade could not deliver {Count} x {Info.Entry} to {receiverPlayer?.Name}: {result}");
                else
                    ItemAudit.Item("Trade", "Give", giverPlayer, receiverPlayer, Info.Entry, Count);
            }
        }

        private TradedStack[] TakeTradeOffer()
        {
            TradedStack[] taken = new TradedStack[MAX_TRADE_SLOT];

            for (int i = 0; i < MAX_TRADE_SLOT; i++)
            {
                Item item = TradeItems[i].Value;
                if (item == null)
                    continue;

                taken[i] = new TradedStack
                {
                    Info = item.Info,
                    Count = item.Count,
                    Talismans = item.CharSaveInfo._Talismans,
                    PrimaryDye = item.GetPrimaryDye(),
                    SecondaryDye = item.GetSecondaryDye(),
                    Bound = item.BoundtoPlayer
                };
                DeleteItem(TradeItems[i].Key, item.Count);
            }

            return taken;
        }
        public void SendTradeInfo(ItemsInterface distInterface)
        {
            try
            {


                PacketOut Out = new PacketOut((byte)Opcodes.F_TRADE_STATUS);
                Out.WriteByte(distInterface.TradingAccepted);
                Out.WriteByte(0);
                Out.WriteUInt16(distInterface != this ? distInterface._Owner.Oid : (ushort)0);

                // The retail layout, decoded from the 305 server F_TRADE_STATUS frames in the official
                // captures (e.g. BILEROT BURROW DOK LVL 40 RR 100 MOBS 1): money (uint32), the secure-trade
                // timeout, the number of offered stacks, then each trade position's backpack slot --
                // "02 00 71 00 72" for two stacks from slots 113 and 114, echoed in the partner's view
                // too (0x01A2, a crafting-bag slot). All 79 accepted (status 2) frames keep the money and
                // offer; this used to zero all 24 bytes on accept, and wrote 1 instead of each slot.
                byte offered = 0;
                for (int i = 0; i < MAX_TRADE_SLOT; i++)
                    if (distInterface.TradeItems[i].Value != null)
                        ++offered;

                Out.WriteUInt32(distInterface.TradingMoney);
                Out.WriteByte(SECURE_TRADE_TIMEOUT_SECONDS);
                Out.WriteByte(offered);
                for (int i = 0; i < MAX_TRADE_SLOT; i++)
                    Out.WriteUInt16(distInterface.TradeItems[i].Value == null ? (ushort)0 : distInterface.TradeItems[i].Key);

                _playerOwner.SendPacket(Out);
            }
            catch (Exception e)
            {
                _logger.Error($"Exception : {e.Message} {e.StackTrace} {e.Source}");
            }
        }
        public bool IsTrading()
        {
            return Trading != null;
        }
        public bool CanOpenTrade(Player plr)
        {
            Localized_text refusal;
            return CanOpenTrade(plr, out refusal);
        }

        /// <summary>
        /// Whether a trade with <paramref name="plr"/> may open, and if not the client's own message
        /// for why. The client's string table has one for each refusal below, which is how we know
        /// retail made them: TEXT_TRADE_ERR_CANT_TRADE_WITH_ENEMIES, _CANT_TRADE_WHILE_DEAD,
        /// _CANT_TRADE_WITH_DEAD_PLAYERS and _TARGET_ALREADY_TRADING. Every refusal used to be
        /// reported as "already in another trade".
        /// </summary>
        public bool CanOpenTrade(Player plr, out Localized_text refusal)
        {
            refusal = Localized_text.TEXT_TRADE_ERR_TARGET_ALREADY_TRADING;

            if (plr == null || plr == _playerOwner)
            {
                refusal = Localized_text.TEXT_TRADE_ERR_CANT_TRADE_WITH_YOURSELF;
                return false;
            }
            if (plr.Realm != _playerOwner.Realm)
            {
                refusal = Localized_text.TEXT_TRADE_ERR_CANT_TRADE_WITH_ENEMIES;
                return false;
            }
            if (_playerOwner.IsDead)
            {
                refusal = Localized_text.TEXT_TRADE_ERR_CANT_TRADE_WHILE_DEAD;
                return false;
            }
            if (plr.IsDead)
            {
                refusal = Localized_text.TEXT_TRADE_ERR_CANT_TRADE_WITH_DEAD_PLAYERS;
                return false;
            }
            return plr.ItmInterface.Trading == null || plr.ItmInterface.Trading == _playerOwner;
        }
        public void CloseTrade()
        {
            Trading = null;
            ResetTradeOffer();
            TradingAccepted = 0;
            TradingUpdate = 0;
        }
        public void SendTradeClose(ushort oid)
        {
            PacketOut Out = new PacketOut((byte)Opcodes.F_TRADE_STATUS);
            Out.WriteByte(3);
            Out.WriteByte(0);
            Out.WriteUInt16(oid);
            // Same 24-byte body as SendTradeInfo; retail's close frames carry the timeout byte too.
            Out.WriteUInt32(0);
            Out.WriteByte(SECURE_TRADE_TIMEOUT_SECONDS);
            Out.Fill(0, 19);
            _playerOwner.SendPacket(Out);

            CloseTrade();
        }

        #endregion

        #region BuyBack

        public List<Item> BuyBack = new List<Item>();
        public void SendBuyBack()
        {
            if (_playerOwner == null)
                return;

            PacketOut Out = new PacketOut((byte)Opcodes.F_STORE_BUY_BACK);
            Out.WriteByte((byte)BuyBack.Count); // count
            for (int i = BuyBack.Count - 1; i >= 0; --i)
            {
                Out.WriteUInt32(BuyBack[i].Info.SellPrice);
                Item.BuildItem(ref Out, BuyBack[i], null, null, 0, 0, _Owner.GetPlayer());
            }
            Out.WriteByte(0);
            _playerOwner.SendPacket(Out);
        }
        public void SellItem(InteractMenu menu)
        {
            ushort slotId = (ushort)(menu.Num + (menu.Page * 256));
            ushort count = menu.Count;

            List<ushort> toSend = new List<ushort>();
            // Equipped items would be cleared without UnEquipItem, leaving their stats applied.
            Item itm = IsBagSlot(slotId) ? GetItemInSlot(slotId) : null;

            if (itm == null || itm.Info.SellPrice <= 0)
                return;

            if (count == 0 || count > itm.Count)
                count = itm.Count;

            // Wide, like BuyBackItem: SellPrice * count wrapped in uint for large stacks, and the
            // proceeds must fit, since AddMoney saturates and the item is gone either way.
            ulong proceeds = (ulong)itm.Info.SellPrice * count;
            if (proceeds > uint.MaxValue || !_playerOwner.CanAddMoney((uint)proceeds))
            {
                _playerOwner.SendClientMessage("You cannot carry any more money.", ChatLogFilters.CHATLOGFILTERS_USER_ERROR);
                return;
            }

            toSend.Add(slotId);

            if (count == itm.Count)
            {
                Items[slotId] = null;
                AddBuyBack(itm);
            }
            else if (count < itm.Count)
            {
                itm.Count -= count;

                Item New = new Item(_Owner);
                if (!New.Load(itm.Info, 0, count))
                    return;
                AddBuyBack(New);
            }

            _playerOwner.AddMoney((uint)proceeds);

            SendItemsInSlots(_playerOwner, toSend);
            SendBuyBack();
        }

        public void RepairItem(InteractMenu menu)
        {
            ushort slotId = (ushort)(menu.Num + (menu.Page * 256));
            Item itm = IsBagSlot(slotId) ? GetItemInSlot(slotId) : null;

            // Only broken items (the range BuildItem marks repairable) can be repaired. Any of the
            // 1,278 other items with a Craftresult used to convert into its result, a whole stack
            // for one item, and an unparseable or unknown result id threw.
            if (itm == null || !IsRepairable(itm.Info))
                return;

            uint cost;
            Item_Info RepItemInfo = ResolveRepairResult(itm.Info, _playerOwner, out cost);
            if (RepItemInfo == null)
                return;

            if (!_playerOwner.RemoveMoney(cost))
            {
                _playerOwner.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_MERCHANT_INSUFFICIENT_MONEY_TO_BUY);
                return;
            }

            if (CreateItem(RepItemInfo, 1) == ItemResult.RESULT_OK)
            {
                DeleteItem(slotId, 1);
            }
            else
                _playerOwner.AddMoney(cost);
        }

        /// <summary>Broken items, which a merchant repairs into a usable one; see Item.BuildItem.</summary>
        public static bool IsRepairable(Item_Info info)
        {
            return info != null && info.Entry >= 2500000 && info.Entry < 2600000;
        }

        /// <summary>
        /// The first item in <paramref name="broken"/>'s Craftresult that <paramref name="plr"/> can use,
        /// and its repair cost. Ids that do not parse or name no item are skipped rather than thrown on.
        /// </summary>
        public static Item_Info ResolveRepairResult(Item_Info broken, Player plr, out uint cost)
        {
            uint itemlvl = 0;
            byte rarety = 0;
            Item_Info result = null;

            foreach (string ritem in (broken.Craftresult ?? string.Empty).Split(';'))
            {
                uint entry;
                if (!uint.TryParse(ritem, out entry))
                    continue;
                Item_Info RitemInfo = ItemService.GetItem_Info(entry);
                if (RitemInfo == null)
                    continue;
                rarety = RitemInfo.Rarity;
                itemlvl = RitemInfo.MinRank;
                if (CanUse(RitemInfo, plr, false, false))
                {
                    result = RitemInfo;
                    break;
                }
            }

            if (rarety < 1)
                rarety = 1;
            if (itemlvl < 1)
                itemlvl = 1;
            cost = 20 * itemlvl * 6 * rarety * 2;
            return result;
        }

        public void BuyBackItem(InteractMenu menu)
        {
            int index = BuyBack.Count - 1 - (menu.Num + (menu.Page * 256));
            if (index < 0 || index >= BuyBack.Count || BuyBack[index] == null)
                return;

            Item itm = BuyBack[index];
            ushort count = menu.Packet.GetUint16();

            // 0 means the whole stack, as in SellItem. It used to split off a 1-count copy
            // (Item.Load turns 0 into 1) while the full stack stayed listed: unlimited duplicates.
            if (count == 0 || count > itm.Count)
                count = itm.Count;

            ulong price = (ulong)itm.Info.SellPrice * count;
            if (price > uint.MaxValue || !_playerOwner.HasMoney((uint)price))
            {
                _playerOwner.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_MERCHANT_INSUFFICIENT_MONEY_TO_BUY);
                return;
            }

            // Deliver, then charge, then take the item off the list: a full bag or failed charge
            // used to lose an item that had already been taken off the list.
            if (CreateItem(itm.Info, count, itm.GetTalismans(), itm.GetPrimaryDye(), itm.GetSecondaryDye(), itm.BoundtoPlayer) != ItemResult.RESULT_OK)
            {
                _playerOwner.SendLocalizeString("", ChatLogFilters.CHATLOGFILTERS_USER_ERROR, Localized_text.TEXT_MERCHANT_INSUFFICIENT_SPACE_TO_BUY);
                return;
            }

            _playerOwner.RemoveMoney((uint)price);

            if (count == itm.Count)
                BuyBack.RemoveAt(index);
            else
                itm.Count -= count;

            SendBuyBack();
        }
        public void AddBuyBack(Item itm)
        {
            itm.SlotId = 0;
            CharMgr.Database.DeleteObject(itm.CharSaveInfo);
            if (BuyBack.Count >= BUY_BACK_SLOT)
            {
                Item toDel = BuyBack[0];
                BuyBack.Remove(toDel);
                //toDel?.Delete();
            }
            BuyBack.Add(itm);
        }
        #endregion

        #region Dye

        public void RemoveDye(Item itm, bool primary, bool secondary)
        {
            if (_playerOwner == null)
                return;

            if (primary)
                itm.CharSaveInfo.PrimaryDye = 0;
            if (secondary)
                itm.CharSaveInfo.SecondaryDye = 0;

            SendItemInSlot(_playerOwner, itm.SlotId);

            if (IsEquipmentSlot(itm.SlotId))
                SendEquipped(null, itm.SlotId);
        }


        public void DyeItem(Item itm, ushort primary, ushort secondary)
        {
            if (_playerOwner == null)
                return;

            if (primary != 0)
                itm.CharSaveInfo.PrimaryDye = primary;

            if (secondary != 0)
                itm.CharSaveInfo.SecondaryDye = secondary;

            SendItemInSlot(_playerOwner, itm.SlotId);

            if (IsEquipmentSlot(itm.SlotId))
                SendEquipped(null, itm.SlotId);
        }

        #endregion

        #region ItemSets
        private Dictionary<uint, byte> _itemSets;

        private bool _strikethroughActive, _dualParryActive;

        public void CheckItemSets()
        {
            RemoveItemSetBonus();

            _itemSets = new Dictionary<uint, byte>();
            for (ushort i = 0; i < MAX_EQUIPMENT_SLOT; ++i)
                if (Items[i] != null && Items[i].Info != null && Items[i].Info.ItemSet != 0)
                {
                    if (_itemSets.ContainsKey(Items[i].Info.ItemSet))
                        _itemSets[Items[i].Info.ItemSet] += 1;
                    else
                        _itemSets.Add(Items[i].Info.ItemSet, 1);
                }

            //10 = mainhand // 11 offhand 

            AddItemSetBonus();
        }

        public void RemoveItemSetBonus()
        {
            if (_itemSets != null)
                foreach (KeyValuePair<uint, byte> itemSet in _itemSets)
                {
                    Item_Set itemSetInfo = ItemService.GetItem_Set(itemSet.Key);

                    if (itemSetInfo == null)
                    {
                        Log.Error("Item sets", "Missing Item_Set entry for key " + itemSet.Key);
                        continue;
                    }

                    List<ItemSetBonusInfo> bonusList = itemSetInfo.GetBonusList(itemSet.Value);

                    if (bonusList.Count <= 0)
                        continue;

                    foreach (ItemSetBonusInfo info in bonusList)
                    {
                        if (info.ActionType == 3)  // remove stats
                            _playerOwner.StsInterface.RemoveItemBonusStat((Stats)info.StatOrSpell, info.Value, info.Percentage);
                        else
                        {
                            BuffInfo buffInfo = AbilityMgr.GetBuffInfo(info.StatOrSpell);
                            if (buffInfo != null && buffInfo.BuffClass != BuffClass.Tactic) // To allow signalling of Intimidating Repent without casting it
                                _playerOwner.BuffInterface.RemoveBuffByEntry(info.StatOrSpell);
                        }
                    }
                }

            if (_dualParryActive)
            {
                _dualParryActive = false;
                _playerOwner.StsInterface.RemoveItemBonusStat(Stats.Parry, 10);
            }
            else if (_strikethroughActive)
            {
                _strikethroughActive = false;
                _playerOwner.StsInterface.RemoveItemBonusStat(Stats.BlockStrikethrough, 10);
            }
        }

        public void AddItemSetBonus()
        {
            if (_itemSets != null)
                foreach (KeyValuePair<uint, byte> itemSet in _itemSets)
                {
                    Item_Set itemSetInfo = ItemService.GetItem_Set(itemSet.Key);

                    if (itemSetInfo == null)
                    {
                        Log.Error("Item sets", "Missing Item_Set entry for key " + itemSet.Key);
                        continue;
                    }

                    List<ItemSetBonusInfo> bonusList = itemSetInfo.GetBonusList(itemSet.Value);

                    if (bonusList.Count <= 0)
                        continue;

                    foreach (ItemSetBonusInfo info in bonusList)
                    {
                        //switches all armor set damage bonuses to % based
                        if (info.StatOrSpell == 24)
                        {
                            info.StatOrSpell = 25;
                        }
                        if (info.ActionType == 3)
                            _playerOwner.StsInterface.AddItemBonusStat((Stats)info.StatOrSpell, info.Value, info.Percentage);
                        else
                        {
                            _logger.Debug($"{_playerOwner.Name} finding buff {info.StatOrSpell} ");
                            BuffInfo buffInfo = AbilityMgr.GetBuffInfo(info.StatOrSpell);
                            if (buffInfo != null && buffInfo.BuffClass != BuffClass.Tactic
                            ) // To allow signalling of Intimidating Repent without casting it
                            {
                                // Unk is desired level.
                                _logger.Debug($"{_playerOwner.Name} queueing buff {itemSetInfo.Unk}, {buffInfo.Entry} {buffInfo.Name} ");
                                _playerOwner.BuffInterface.QueueBuff(new BuffQueueInfo(_playerOwner, itemSetInfo.Unk,
                                    buffInfo));
                            }
                        }
                    }
                }

            if (Items[10] != null && Items[11] != null && !(Items[11].Info.Type == (byte)ItemTypes.ITEMTYPES_CHARM || Items[11].Info.Type == (byte)ItemTypes.ITEMTYPES_SHIELD))
            {
                _dualParryActive = true;
                _playerOwner.StsInterface.AddItemBonusStat(Stats.Parry, 10);
            }

            if (Items[10] != null && Items[10].Info.TwoHanded && (Items[10].Info.Type == (byte)ItemTypes.ITEMTYPES_HAMMER || Items[10].Info.Type == (byte)ItemTypes.ITEMTYPES_AXE || Items[10].Info.Type == (byte)ItemTypes.ITEMTYPES_SWORD || Items[10].Info.Type == (byte)ItemTypes.ITEMTYPES_SPEAR))
            {
                _strikethroughActive = true;
                _playerOwner.StsInterface.AddItemBonusStat(Stats.BlockStrikethrough, 10);
            }
        }

        #endregion

        public void TalismanCheck()
        {
            Item modifiedItem = GetItemInSlot(255);
            if (modifiedItem == null)
                return;
            List<uint> unfused = modifiedItem.AbortFuseTalisman();

            // The talismans are already off the item, so a full bag must not destroy them; the
            // window's own cancel (F_INTERFACE_COMMAND 10, command 1) mails them the same way.
            foreach (uint entry in unfused)
            {
                if (CreateItem(entry, 1) != ItemResult.RESULT_OK && _playerOwner != null)
                    MailService.MailItem(_playerOwner.CharacterId, entry, 1);
            }

            MoveSlot(255, GetFreeInventorySlot(GetItemInSlot(255).Info, true), 1);
        }

        #region Ability

        public AbilityResult WeaponCheck(WeaponRequirements weaponNeeded)
        {
            AbilityResult result = AbilityResult.ABILITYRESULT_OK;
            switch (weaponNeeded)
            {
                case WeaponRequirements.MainHand:
                    if (GetItemInSlot((ushort)EquipSlot.MAIN_HAND) == null)
                        result = AbilityResult.ABILITYRESULT_NEED_MELEE_WEAPON;
                    break;
                case WeaponRequirements.OffHand:
                    if (GetItemInSlot((ushort)EquipSlot.OFF_HAND) == null)
                        result = AbilityResult.ABILITYRESULT_NEED_MELEE_WEAPON;
                    break;
                case WeaponRequirements.Ranged:
                    if (GetItemInSlot((ushort)EquipSlot.RANGED_WEAPON) == null)
                        result = AbilityResult.ABILITYRESULT_NEEDRANGED;
                    break;
                case WeaponRequirements.TwoHander:
                    if (GetItemInSlot((ushort)EquipSlot.MAIN_HAND) == null || GetItemInSlot((ushort)EquipSlot.MAIN_HAND).Info.TwoHanded == false)
                        result = AbilityResult.ABILITYRESULT_WRONG_WEAPON_TYPE;
                    break;
                case WeaponRequirements.DualWield:
                    if (GetItemInSlot((ushort)EquipSlot.MAIN_HAND) == null || GetItemInSlot((ushort)EquipSlot.OFF_HAND) == null)
                        result = AbilityResult.ABILITYRESULT_WRONG_WEAPON_TYPE;
                    break;
                case WeaponRequirements.Shield:
                    if (GetItemInSlot((ushort)EquipSlot.OFF_HAND) == null || GetItemInSlot((ushort)EquipSlot.OFF_HAND).Info.Type != (byte)ItemTypes.ITEMTYPES_SHIELD)
                        result = AbilityResult.ABILITYRESULT_WRONG_WEAPON_TYPE;
                    break;
            }
            return result;
        }

        private readonly HashSet<uint> _foundItemEntries = new HashSet<uint>();
        private readonly List<Item> _foundItems = new List<Item>();

        public void SendItemGroupCooldown(ushort groupEntry, int cooldownMilliseconds)
        {
            UpdateItemCooldowns(groupEntry, cooldownMilliseconds, true);
        }

        private void UpdateItemCooldowns(ushort entry, int cooldownMilliseconds, bool byGroup)
        {
            if (Items == null)
                return;

            ushort cooldown = AbilityInfo.GetItemCooldownSeconds(cooldownMilliseconds);
            long nextUseTime = cooldownMilliseconds <= 0 ? 0
                : (TCPManager.GetTimeStampMS() + cooldownMilliseconds + 999) / 1000;
            try
            {
                // The inventory array bounds the scan. Every copy gets the deadline;
                // only the notification is deduplicated by item entry.
                foreach (Item item in Items)
                {
                    if (item?.Info == null)
                        continue;
                    bool matches = byGroup
                        ? item.Info.Unk27 != null && item.Info.Unk27.Length > 19 && item.Info.Unk27[19] == entry
                        : item.Info.SpellId == entry;
                    if (!matches)
                        continue;
                    if (item.CharSaveInfo != null)
                        item.CharSaveInfo.NextAllowedUseTime = nextUseTime;
                    if (_foundItemEntries.Add(item.Info.Entry))
                        _foundItems.Add(item);
                }

                if (_Owner is Player player)
                    SendItemCooldownPackets(player, cooldown);
            }
            finally
            {
                _foundItemEntries.Clear();
                _foundItems.Clear();
            }
        }

        private void SendItemCooldownPackets(Player player, ushort cooldown)
        {
            // Existing packet layout: byte count followed by 12 bytes per entry.
            // Split large inventories instead of narrowing their count to a byte.
            int offset = 0;
            do
            {
                int count = Math.Min(byte.MaxValue, _foundItems.Count - offset);
                PacketOut packet = new PacketOut((byte)Opcodes.F_UPDATE_ITEM_COOLDOWN, count * 12 + 1);
                packet.WriteByte((byte)count);
                for (int i = 0; i < count; ++i)
                {
                    packet.WriteUInt32(_foundItems[offset + i].Info.Entry);
                    packet.WriteUInt32(0);
                    packet.WriteUInt16(0);
                    packet.WriteUInt16(cooldown);
                }
                player.SendPacket(packet);
                offset += count;
            } while (offset < _foundItems.Count);
        }

        public void SendMysteryBag(ushort slot)
        {
            Item itm = _Owner.GetPlayer().ItmInterface.GetItemInSlot(slot);

            if (itm == null)
                return;

            List<KeyValuePair<uint, byte>> items = GetBagCraftingItems(itm.GetPrimaryDye());
            foreach (Talisman item in itm.GetTalismans())
            {
                if (item.Entry > 0)
                    items.Add(new KeyValuePair<uint, byte>(item.Entry, item.Slot));
            }

            PacketOut Out = new PacketOut((byte)Opcodes.F_MYSTERY_BAG);
            Out.Fill(0, 2);
            Out.WriteUInt16(slot);
            Out.WriteUInt32(itm.GetSecondaryDye());
            Out.WriteByte((byte)items.Count);

            foreach (KeyValuePair<uint, byte> itemid in items)
            {
                Out.WriteByte(1);
                Item.BuildItem(ref Out, null, ItemService.GetItem_Info(itemid.Key), null, 0, itemid.Value);
            }

            ((Player)_Owner).SendPacket(Out);
        }

        public void GetItemfromMysterybag(ushort slot, byte mode)
        {
            Item itm = _Owner.GetPlayer().ItmInterface.GetItemInSlot(slot);

            if (itm == null)
                return;

            List<KeyValuePair<uint, byte>> items = GetBagCraftingItems(itm.GetPrimaryDye());
            foreach (Talisman item in itm.GetTalismans())
            {
                if (item.Entry > 0)
                    items.Add(new KeyValuePair<uint, byte>(item.Entry, item.Slot));
            }

            if (mode == 255)
            {
                if (!((Player)_Owner).CanAddMoney(itm.GetSecondaryDye()))
                    return;
                ((Player)_Owner).AddMoney(itm.GetSecondaryDye());
                ((Player)_Owner).ItmInterface.DeleteItem(slot, 0);
            }
            // The choice comes from the client (1-based); anything past the bag's contents threw.
            else if (mode >= 1 && mode <= items.Count)
            {
                if (((Player)_Owner).ItmInterface.CreateItem(items[mode - 1].Key, items[mode - 1].Value) == ItemResult.RESULT_OK)
                    ((Player)_Owner).ItmInterface.DeleteItem(slot, 0);
            }
        }

        public List<KeyValuePair<uint, byte>> GetBagCraftingItems(ushort Craftingtype)
        {
            List<KeyValuePair<uint, byte>> items = new List<KeyValuePair<uint, byte>>();
            var results = PQuestService._PQLoot_Crafting.Where(row => row.PQCraftingBag_ID == Craftingtype)
                .OrderBy(row => row.ChoiceIndex);

            foreach (PQuest_Loot_Crafting crafts in results)
                items.Add(new KeyValuePair<uint, byte>(crafts.ItemID, crafts.Count));

            return items;
        }


        public void SendItemCooldown(ushort spellEntry, int cooldownMilliseconds)
        {
            UpdateItemCooldowns(spellEntry, cooldownMilliseconds, false);
        }
        #endregion
    }
}
