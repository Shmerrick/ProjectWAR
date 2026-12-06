using System;
using FrameWork;

namespace Common
{
    [DataTable(PreCache = false, TableName = "pquest_loot", DatabaseName = "World", BindMethod = EBindingMethod.StaticBound)]
    [Serializable]
    public class PQuest_Loot : DataObject
    {
        [PrimaryKey]
        public uint ItemID { get; set; }

        [DataElement(AllowDbNull = false)]
        public uint Career { get; set; }

        [DataElement(AllowDbNull = false)]
        public byte Chapter { get; set; }

        [DataElement(AllowDbNull = false)]
        public byte Bag { get; set; }

        [PrimaryKey]
        public byte PQTier { get; set; }

        [DataElement(AllowDbNull = false)]
        public byte PQType { get; set; }

        [PrimaryKey]
        public uint PQEntry { get; set; }

        // A nonzero amount is the cash choice for this specific reward roll.
        [DataElement(AllowDbNull = false)]
        public ushort BagMoney { get; set; }

        [DataElement(AllowDbNull = false)]
        public byte CraftingProfile { get; set; }

        // A second selectable item on the same roll (sniff_h22m41 frame 35039).
        [DataElement(AllowDbNull = false)]
        public uint AdditionalItemID { get; set; }

        public bool MatchesQuest(PQuest_Info quest)
        {
            if (PQEntry != 0 && Chapter == 0 && PQTier == 0)
                return quest.Entry == PQEntry;

            if (quest.Chapter == 0 && (quest.ZoneId == 60 || quest.ZoneId == 160))
            {
                if (PQEntry != 0) return PQEntry == quest.Entry;
                if (PQTier != 0) return PQTier == quest.PQTier;
                return Chapter == 0;
            }
            return Chapter == quest.Chapter || PQTier == quest.PQTier || PQEntry == quest.Entry;
        }
    }
}
