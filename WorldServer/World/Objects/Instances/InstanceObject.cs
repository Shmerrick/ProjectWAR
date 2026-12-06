using Common;
using WorldServer.Services.World;

namespace WorldServer.World.Objects.Instances
{
    public class InstanceObject : GameObject
    {
        public readonly Instance_Object Info;
        protected readonly Instance Instance;

        public InstanceObject(Instance instance, Instance_Object info)
            : this(instance, info, GameObjectService.GetGameObjectProto(info.Entry)) { }

        internal InstanceObject(Instance instance, Instance_Object info, GameObject_proto proto)
            : base(BuildSpawn(instance.Info.ZoneID, info, proto))
        {
            Instance = instance;
            Info = info;
            // Region placement uses the world position before OnLoad runs.
            Zone_Info zone = ZoneService.GetZone_Info(Spawn.ZoneId);
            X = (ushort)(Spawn.WorldX - (zone.OffX << 12));
            Y = (ushort)(Spawn.WorldY - (zone.OffY << 12));
            Z = (ushort)Spawn.WorldZ;
            WorldPosition.X = Spawn.WorldX;
            WorldPosition.Y = Spawn.WorldY;
            WorldPosition.Z = Spawn.WorldZ;
            XOffset = (ushort)(Spawn.WorldX >> 12);
            YOffset = (ushort)(Spawn.WorldY >> 12);
            IsActive = true;
        }

        private static GameObject_spawn BuildSpawn(ushort zoneId, Instance_Object info, GameObject_proto proto)
        {
            if (proto == null)
                throw new System.InvalidOperationException("Missing instance game object prototype " + info.Entry);
            GameObject_spawn spawn;
            if (GameObjectService.GameObjectSpawns != null &&
                GameObjectService.GameObjectSpawns.TryGetValue(info.GameObjectSpawnID, out var source) && source.Entry == info.Entry)
                spawn = (GameObject_spawn)source.Clone();
            else
            {
                spawn = new GameObject_spawn();
                spawn.BuildFromProto(proto);
            }

            spawn.Proto = proto;
            spawn.ZoneId = zoneId;
            spawn.WorldX = (int)info.WorldX;
            spawn.WorldY = (int)info.WorldY;
            spawn.WorldZ = (int)info.WorldZ;
            spawn.WorldO = (int)info.WorldO;
            spawn.DisplayID = info.DisplayID;
            spawn.VfxState = info.VfxState;
            spawn.DoorId = info.DoorID;
            if (!string.IsNullOrEmpty(info.Name))
                spawn.AlternativeName = info.Name;
            return spawn;
        }

        public new void UpdateVfxState(byte state) => VfxState = state;
    }
}
