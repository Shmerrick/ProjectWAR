using Common;
using FrameWork;
using WorldServer.World.Abilities.Buffs;
using Opcodes = WorldServer.NetWork.Opcodes;

namespace WorldServer.World.Objects.PublicQuests
{
    public class PQuestGameObject : GameObject
    {
        private const uint PerishedSoulEntry = 1080;
        private const ushort SoulHarvestEffectId = 171;

        public PQuestObjective Objective;

        // INSTANCE_GUNBAD_PART1 164910/164911: both fires are scenery for the Herald objective.
        private bool IsHeraldBrazier => Objective?.ObjectiveID == 2309 && Spawn.DisplayID == 1611 && Name == "Brazier Fire";
        protected override bool InteractableOnLoad => !IsHeraldBrazier;

        public override void SendInteract(Player player, WorldServer.NetWork.Handler.InteractMenu menu)
        {
            if (!IsHeraldBrazier)
                base.SendInteract(player, menu);
        }

        internal void RemoveFromStage()
        {
            if (IsHeraldBrazier && Objective.IsDone())
                SendDeath();
            Destroy();
        }

        public PQuestGameObject(GameObject_spawn spawn, PQuestObjective objective)
        {
            this.Spawn = spawn;
            Name = spawn.Proto.Name;
            this.Objective = objective;
            this.Respawn = 0;
        }

        public override void RezUnit()
        {
            GameObject go = Region.CreateGameObject(Spawn);
            go.Respawn = 0;
            Destroy();
        }

        public override void NotifyInteractionComplete(NewBuff buff)
        {
            Player player = CapturingPlayer;
            int previousCount = Objective?.Count ?? 0;

            base.NotifyInteractionComplete(buff);

            if (player == null || Objective == null || Objective.Count <= previousCount)
                return;

            if (Entry == PerishedSoulEntry)
                SendSoulHarvestEffect();

            SendDeath();
            Destroy();
        }

        private void SendDeath()
        {
            PacketOut death = new PacketOut((byte)Opcodes.F_OBJECT_DEATH, 12);
            death.WriteUInt16(Oid);
            death.Fill(0, 10);
            DispatchPacket(death, true);
        }

        private void SendSoulHarvestEffect()
        {
            PacketOut effect = new PacketOut((byte)Opcodes.F_PLAY_EFFECT, 20);
            effect.WriteUInt16(SoulHarvestEffectId);
            effect.WriteUInt16(0);
            effect.WriteUInt32((uint)WorldPosition.X);
            effect.WriteUInt32((uint)WorldPosition.Y);
            effect.WriteUInt32((uint)WorldPosition.Z);
            effect.WriteUInt32(0);
            DispatchPacket(effect, true);
        }
    }
}
