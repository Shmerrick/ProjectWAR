using Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SystemData;
using FrameWork;
using WorldServer.Managers;
using WorldServer.World.Interfaces;

namespace WorldServer.World.Objects.PublicQuests
{
    public class PQuestCreature : Creature
    {
        private readonly PQuestObjective _objective;
        private readonly PublicQuest _publicQuest;
        private readonly byte _spawnImmunityMask;

        public PQuestCreature(Creature_spawn spawn, PQuestObjective objective, PublicQuest publicQuest,
            byte spawnImmunityMask = 0) : base(spawn)
        {
            _objective = objective;
            _publicQuest = publicQuest;
            _spawnImmunityMask = spawnImmunityMask;
            if (spawnImmunityMask != 0)
                AddCrowdControlImmunity(spawnImmunityMask);

            if (objective.Objective.Type == (byte)Objective_Type.QUEST_PROTECT_UNIT)
                EvtInterface.AddEvent(Protected, objective.Objective.Time * 1000, 1);

            EvtInterface.AddEventNotify(EventName.OnLeaveCombat, _publicQuest.MobLeavingCombat);
        }

        public override void OnLoad()
        {
            base.OnLoad();
            if (_publicQuest.Info.Entry != 515 || _objective.ObjectiveID != 2307 || Spawn.Entry != 37966)
                return;

            // INSTANCE_GUNBAD_PART1 163026, 163146–163739. The first point is an
            // observed position on the approach; subsequent points are wire destinations.
            AiInterface.Waypoints = new List<Waypoint>
            {
                VerboomWaypoint(26447, 43658, 26372), VerboomWaypoint(26234, 43477, 26386),
                VerboomWaypoint(25825, 43098, 26336), VerboomWaypoint(25828, 42819, 26334),
                VerboomWaypoint(25980, 42468, 26344), VerboomWaypoint(25902, 42163, 26342)
            };
            AiInterface.CurrentWaypointType = Waypoint.StartToEnd;
        }

        private Waypoint VerboomWaypoint(uint pinX, uint pinY, uint z)
        {
            return new Waypoint { X = ((uint)Zone.Info.OffX << 12) + pinX,
                Y = ((uint)Zone.Info.OffY << 12) + pinY, Z = z, Speed = 235,
                TextOnStart = string.Empty, TextOnEnd = string.Empty };
        }

        public override void RezUnit()
        {
            if (_objective.Objective.NoRespawn != 1 && this.Spawn.NoRespawn != 1)
            {
                lock (_objective.ActiveCreatures) {
                    _objective.ActiveCreatures.Remove(this);
                    PQuestCreature newCreature = new PQuestCreature(Spawn, _objective, _publicQuest, _spawnImmunityMask);
                    newCreature.PQSpawnId = this.PQSpawnId;
                    _objective.ActiveCreatures.Add(newCreature);
                    Region.AddObject(newCreature, Spawn.ZoneId);
                }
                Destroy();
            }

        }

        protected override void SetRespawnTimer()
        {
            int baseRespawn = 0;

            // A per-objective override, in seconds. The dungeon default below is a flat ten
            // minutes, which an objective cannot meet when its kill target exceeds its spawn
            // count -- The Squig Nursery asks for 50 Monstrous Squigs from 30 spawn points, so at
            // the default a full clear yields 30 kills and then stalls for ten minutes.
            uint overrideSeconds = _objective?.Objective?.RespawnSeconds ?? 0;
            if (overrideSeconds > 0)
            {
                EvtInterface.AddEvent(RezUnit, (int)overrideSeconds * 1000, 1);
                return;
            }

            if (_publicQuest.IsDungeon())
            {
                baseRespawn = 60 * 10 * 1000; // 10 minutes
                // + StaticRandom.Instance.Next(0, 180001);
                EvtInterface.AddEvent(RezUnit, baseRespawn, 1);
            }
            else
            {
                baseRespawn = 50000 + Level * 1000;

                switch (Rank)
                {
                    case 1:
                        baseRespawn *= 2; break;
                    case 2:
                        baseRespawn *= 15 + StaticRandom.Instance.Next(15); break;
                }

                EvtInterface.AddEvent(RezUnit, baseRespawn, 1); // 30 seconde Rez
            }
        }

        /// <summary>
        /// Distributes the loot and contribution rewards for this particular NPC.
        /// </summary>
        /// <param name="killer"></param>
        protected override void HandleDeathRewards(Player killer)
        {
            Dictionary<Group, XpRenown> groupXPRenown = new Dictionary<Group, XpRenown>();

            uint totalXP = WorldMgr.GenerateXPCount(killer, this);

            RemoveDistantDamageSources();

            if (DamageSources.Count == 0 || TotalDamageTaken == 0)
                return;

            Player looter = null;
            Player firstContributor = null;
            uint bestDamage = 0;

            foreach (KeyValuePair<Player, uint> kvpair in DamageSources)
            {
                Player curPlayer = kvpair.Key;

                if (curPlayer == null || kvpair.Value == 0)
                    continue;
                if (firstContributor == null)
                    firstContributor = curPlayer;

                float damageFactor = (float)kvpair.Value / TotalDamageTaken;

                uint xpShare = (uint)(totalXP * damageFactor);

                // Solo player, add their rewards directly.
                if (curPlayer.PriorityGroup == null)
                {
                    curPlayer.AddXp(xpShare, true, true);
                    if (kvpair.Value > bestDamage)
                    {
                        looter = curPlayer;
                        bestDamage = kvpair.Value;
                    }
                }

                else
                {
                    if (groupXPRenown.ContainsKey(curPlayer.PriorityGroup))
                        groupXPRenown[curPlayer.PriorityGroup].XP += xpShare;
                    else
                        groupXPRenown.Add(curPlayer.PriorityGroup, new XpRenown(xpShare, 0, 0, 0, TCPManager.GetTimeStampMS()));

                    groupXPRenown[curPlayer.PriorityGroup].Damage += kvpair.Value;

                    if (groupXPRenown[curPlayer.PriorityGroup].Damage > bestDamage)
                    {
                        looter = curPlayer;
                        bestDamage = kvpair.Value;
                    }
                }
            }

            if (groupXPRenown.Count > 0)
            {
                foreach (KeyValuePair<Group, XpRenown> kvpair in groupXPRenown)
                    kvpair.Key.AddXpCount(killer, kvpair.Value.XP);
            }

            _publicQuest.NotifyKilled(this);
            _publicQuest.HandleCreatureDeath(firstContributor, this);
            if (looter != null)
            {
                GenerateLoot(looter, 1f);
                CreditQuestKill(looter);
            }
        }

        internal void CreditDamageContributors()
        {
            int rankMultiplier = Rank == 1 ? 4 : Rank == 2 ? 20 : 1;
            foreach (var source in DamageSources)
            {
                if (source.Value == 0)
                    continue;
                ushort share = (ushort)(100 * ((float)source.Value / TotalDamageTaken) * rankMultiplier);
                _publicQuest.CreditContribution(source.Key, share);
                source.Key.SendClientMessage("Received " + share + " contribution for dealing damage.", ChatLogFilters.CHATLOGFILTERS_QUEST, true);
            }
        }

        public void Protected()
        {
            _objective.Quest.HandleEvent(null, Objective_Type.QUEST_PROTECT_UNIT, Spawn.Entry, _objective.Objective.Count, (ushort)(_objective.Objective.Time * 40));
        }
        
        /// <summary>
        /// Objective property necessary for scripts.
        /// </summary>
        public PQuestObjective Objective { get { return _objective; } }
    }
}
