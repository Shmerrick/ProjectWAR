using Common;
using WorldServer.World.AI;

namespace WorldServer.World.Objects.Instances.Bastion_Stairs
{
    public class SimpleLordSlaurith : InstanceBossSpawn
    {
        public SimpleLordSlaurith(Creature_spawn spawn, uint bossId, ushort instanceId, Instance instance)
            : base(spawn, bossId, instanceId, instance)
        {
        }

        public override void OnLoad()
        {
            base.OnLoad();
            AiInterface.SetBrain(new InstanceBossBrain(this));
        }
    }
}
