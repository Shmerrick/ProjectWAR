using System;
using System.Collections.Generic;
using System.Linq;
using SystemData;
using Common;
using FrameWork;
using GameData;
using WorldServer.Services.World;
using WorldServer.World.Abilities.CareerInterfaces;
using WorldServer.World.Scenarios;
using Opcodes = WorldServer.NetWork.Opcodes;

namespace WorldServer.World.Objects.PublicQuests
{

    public class PublicQuest : Object
    {
        public PQuest_Info Info;
        public PQuestStage Stage;
        public List<uint> ActivePlayers;
        public Dictionary<uint, ContributionInfo> Players;
        public List<PQuestStage> Stages;

        const ushort TIME_PQ_RESET = 180;
        const ushort TIME_DUNGEON_RESET = 28800;
        const ushort TIME_EACH_STAGE = 540;

        private bool _started;
        private bool _ended;
        private TrailOfCarnageFire _trailFire;
        private List<PQuestStage> _arenaStages;
        private PQuest_Info _arenaInfo;
        private PQuestStage _arenaWave;
        private int _stageTimeEnd;
        public PublicQuest()
        {

        }

        /// <summary>
        /// Initializes the public quest's objectives and stages.
        /// </summary>
        /// <param name="info"></param>
        public PublicQuest(PQuest_Info info)
            : this()
        {
            Info = info;
            Name = info.Name;
            ActivePlayers = new List<uint>();
            Players = new Dictionary<uint, ContributionInfo>();
            Stages = BuildStages(info);
        }

        private List<PQuestStage> BuildStages(PQuest_Info info)
        {
            var stages = new List<PQuestStage>();

            IEnumerable<PQuest_Objective> objectives = info.Objectives;
            if (info.Objectives.Any(x => x.StageId != 0))
            {
                objectives = info.Objectives
                    .OrderBy(x => x.StageId == 0 ? ushort.MaxValue : x.StageId)
                    .ThenBy(x => x.TrackerIndex)
                    .ThenBy(x => x.Guid);
            }

            foreach (PQuest_Objective obj in objectives)
            {
                // Most legacy data groups objectives by display name. StageId allows consecutive
                // phases to intentionally share that display name, as the 1.4.8 client does.
                PQuestStage stage = obj.StageId == 0
                    ? stages.FirstOrDefault(x => x.StageId == 0 && x.StageName == obj.StageName)
                    : stages.FirstOrDefault(x => x.StageId == obj.StageId);

                if (stage == null)
                {
                    stage = new PQuestStage
                    {
                        StageId = obj.StageId,
                        StageName = obj.StageName,
                        StageTitle = string.IsNullOrEmpty(obj.StageTitle) ? obj.StageName : obj.StageTitle,
                        Number = stages.Count,
                        Description = obj.Description,
                        Time = obj.Time,
                        NoTimer = obj.NoStageTimer != 0
                    };
                    stages.Add(stage);
                }

                PQuestObjective objective = new PQuestObjective
                {
                    Quest = this,
                    Objective = obj,
                    ObjectiveID = obj.Guid,
                    Count = 0
                };
                stage.AddObjective(objective);
            }
            return stages;
        }

        #region Packet Sending

        /*public override void SendMeTo(Player plr)
        {
            //if ((byte)plr.Realm != Info.Type)
            return;

            //SendCurrentStage(plr);
            //SendStageInfo(plr);
            /*
             if(!started && ended)
                 SendReinitTime(plr, TIME_PQ_RESET);
*/
            // TODO
            // Send Quest Info && Current Stage && Current Players
        /*}*/
    
        public void SendReinitTime(Player player, ushort time)
        {
            PacketOut Out = new PacketOut((byte)Opcodes.F_OBJECTIVE_INFO);
            Out.WriteUInt32(Info.Entry);
            Out.WriteByte(1);
            Out.WriteByte(2);
            Out.WriteByte(1);
            Out.WriteUInt16(0);
            Out.WritePascalString(Info.Name);
            Out.WriteUInt16(0);
            Out.WriteUInt16(time); // LastUpdatedTime in seconds
            Out.WriteUInt16(0);
            Out.WriteUInt16(0);
            player.SendPacket(Out);
        }

        public void SendStageInfo(Player player)
        {
            /*
            PacketOut Out = new PacketOut((byte)Opcodes.F_OBJECTIVE_UPDATE);
            Out.WriteUInt32(Info.Entry);
            Out.WriteByte(0);
            Out.Fill(0, 3);
            Plr.SendPacket(Out);
            */
        }

        /// <summary>
        /// The id the client correlates F_OBJECTIVE_INFO and F_OBJECTIVE_UPDATE on. The live
        /// server allocated it per objective row, independently of the creature or gameobject
        /// entry: Gunbad public quest 181 sends 870/871 while its ObjectId column holds
        /// creature 15106. Rows without a captured id keep sending ObjectId, which is
        /// self-consistent across both packets and so still correlates correctly.
        /// </summary>
        private static uint GetClientObjectiveId(PQuest_Objective objective)
        {
            if (objective.ClientObjectiveId != 0)
                return objective.ClientObjectiveId;

            return uint.TryParse(objective.ObjectId, out uint objectId) ? objectId : 0u;
        }

        public void SendCurrentStage(Player player)
        {
            player.QtsInterface.UpdateObjects();
            SendStage(player, Info, Stage);
            if (_arenaWave != null)
                SendStage(player, _arenaInfo, _arenaWave);
        }

        private static bool UsesGunbadTracker(PQuest_Info info)
        {
            return info.ZoneId == 60 && (info.Entry == 181 || (info.Entry >= 507 && info.Entry <= 515 && info.Entry != 509));
        }

        private void SendStage(Player player, PQuest_Info info, PQuestStage stage)
        {
            bool trailTracker = info.ZoneId == 160 && (info.Entry == 329 || info.Entry == 501);
            bool compactTracker = trailTracker || UsesGunbadTracker(info);
            if (stage == null)
            {
                //Log.Error("Public Quest Object", "No Stage!");
                return;
            }
            if (_ended)
            {
                PacketOut Out = new PacketOut((byte)Opcodes.F_OBJECTIVE_INFO);
                Out.WriteUInt32(info.Entry);
                Out.WriteByte(1);
                Out.WriteByte(0);
                Out.WriteByte(1);  // 1 1 condition 2 or condition
                Out.WriteUInt16(0);
                Out.WritePascalString(info.Name);
                Out.WriteUInt32((uint)Math.Max(0, _stageTimeEnd - TCPManager.GetTimeStamp()));
                Out.Fill(0, 4);
                player.SendPacket(Out);
            }
            else
            {
                PacketOut Out = new PacketOut((byte)Opcodes.F_OBJECTIVE_INFO);
                Out.WriteUInt32(info.Entry);
                Out.WriteByte(0); // Type
                Out.WriteByte(info.Type);
                Out.WriteByte(1);  // 1 1 condition 2 or condition
                Out.WriteUInt16(0);
                Out.WritePascalString(info.Name);
                // INSTANCE_GUNBAD_PART1 F_OBJECTIVE_INFO (A Taint from Below): this
                // field is 2 even though the realm field above is 0. It is not a realm.
                // INSTANCE_GUNBAD_PART1 sends 2 here for every stage of every Gunbad public
                // quest; the Thanquol's Incursion captures send 0 for all six of theirs. The
                // two sets differ in pquest_info.PQType (1 for Gunbad, 0 for the instance), so
                // drive it from that rather than from a literal.
                Out.WriteByte((byte)(info.PQType > 0 ? 2 : 0));
                Out.WriteUInt32(GetClientObjectiveId(stage.Objectives.First().Objective));

                // A stage that publishes no objective rows to the client - the 300s "Setup"
                // stage that opens Thanquol's Incursion is the only captured example - sends 2
                // here and an objective count of zero. Every stage with objectives sends 0.
                bool publishObjectives = stage.Objectives.First().Objective.Type != (byte)Objective_Type.QUEST_SCRIPTED_EVENT;
                Out.WriteByte((byte)(publishObjectives ? 0 : 2));
                Out.WriteByte(publishObjectives ? (byte)stage.Objectives.Count : (byte)0);
                byte i = 0;
                foreach (PQuestObjective obj in publishObjectives ? stage.Objectives : Enumerable.Empty<PQuestObjective>())
                {
                    Out.WriteByte(compactTracker ? (byte)0 : i);
                    Out.WriteUInt16((ushort)obj.Objective.Count);  // kill count
                    Out.WriteUInt16((ushort)obj.Count);
                    Out.WriteByte(0);
                    Out.WritePascalString(obj.Objective.Objective);
                    i++;
                }

                Out.WriteByte(info.ZoneId == 60 || trailTracker ? (byte)0xFF :
                    (byte)(info.PQDifficult > 0 ? (info.PQDifficult - 1) : 0 - 1));
                Out.WriteByte(0);
                Out.WritePascalString(string.IsNullOrEmpty(stage.StageTitle) ? stage.StageName : stage.StageTitle);
                Out.WriteByte(0);
                Out.WritePascalString(stage.Objectives.First().Objective.Description);
                // Captures carry total and remaining seconds as uint32s. An untimed first
                // stage has zero for both, not a negative timestamp cast to ~2 billion seconds.
                // An untimed stage sends zero for both. Stage 0 was previously forced to zero
                // because it is normally untimed, but Thanquol's Incursion opens on a 300s
                // Setup stage that counts down (captured 300 total / 193 remaining), so honour
                // an explicit stage.Time even on the first stage - and honour NoTimer, which
                // is how its five numbered stages send zero without touching the 540s default
                // that every other public quest relies on.
                bool timed = !stage.NoTimer && (stage.Time > 0 || stage.Number != 0);
                Out.WriteUInt32(!timed ? 0u : (uint)(stage.Time > 0 ? stage.Time : TIME_EACH_STAGE));
                Out.WriteUInt32(!timed ? 0u : (uint)Math.Max(0, _stageTimeEnd - TCPManager.GetTimeStamp()));

                // INSTANCE_GUNBAD_PART1 31747/152460: nine bytes after the timers.
                if (compactTracker)
                {
                    // Redeye Nightmare's second tracker carries the literal "null" before
                    // the influence track in both observed runs (245478 and 316069).
                    Out.WriteUInt16(0);
                    Out.WritePascalString(info.ZoneId == 60 && info.Entry == 181 && stage.StageId == 2 ? "null" : string.Empty);
                    Out.WriteUInt16((ushort)GetInfluenceId(player));
                    Out.WriteUInt32(0);
                }
                else
                {
                    Out.WriteUInt16(0);
                    Out.WritePascalString(stage.StageName);
                    Out.WriteUInt32(GetInfluenceId(player));
                    Out.WriteByte(0);
                    Out.WriteByte(0);
                }
                player.SendPacket(Out);


                if (player.DebugMode)
                    player.SendLocalizeString("PQ STAGE ID: " + stage.Objectives.First().ObjectiveID, ChatLogFilters.CHATLOGFILTERS_ALLIANCE, GameData.Localized_text.CHAT_TAG_MONSTER_EMOTE);
            }

            SendObjectiveTrackerState(player, info.Entry);
        }

        private void SendObjectiveTrackerState(Player player, uint entry)
        {
            // The 1.4.8 client expects these packets after F_OBJECTIVE_INFO before it
            // creates or refreshes the public-quest tracker. RvR objective traffic used
            // to initialize this state accidentally when a player entered a lake.
            PacketOut objectiveState = new PacketOut((byte)Opcodes.F_OBJECTIVE_STATE, 16);
            objectiveState.WriteUInt32(entry);
            objectiveState.Fill(0xFF, 6);
            objectiveState.WriteUInt16(0);
            objectiveState.WriteByte((byte)player.Realm);
            objectiveState.Fill(0, 2);
            objectiveState.WriteByte(0);
            player.SendPacket(objectiveState);

            PacketOut realmBonus = new PacketOut((byte)Opcodes.F_REALM_BONUS, 3);
            realmBonus.WriteByte((byte)player.Realm);
            realmBonus.WriteUInt16(0);
            player.SendPacket(realmBonus);

            PacketOut bonusState = new PacketOut((byte)Opcodes.F_UPDATE_STATE, 10);
            bonusState.WriteUInt16(player.Oid);
            bonusState.WriteByte(0x12);
            bonusState.Fill(0, 7);
            player.SendPacket(bonusState);

            PacketOut statusUpdate = new PacketOut((byte)Opcodes.F_OBJECTIVE_UPDATE, 8);
            statusUpdate.WriteUInt32(entry);
            statusUpdate.WriteByte(9);
            statusUpdate.Fill(0, 3);
            player.SendPacket(statusUpdate);
        }

        #endregion

        public override void OnLoad()
        {
            #if DEBUG
            Log.Success("PQ", "Loading :" + Info.Name);
            #endif

            X = (int)Info.PinX;
            Y = (int)Info.PinY;
            if (Info.GoldChestWorldZ > 0)
                Z = Info.GoldChestWorldZ;
            else
                Z = 16384;
            SetOffset(Info.OffX, Info.OffY);

            UpdateWorldPosition();

            base.OnLoad();
            IsActive = true;
            // Area detection can attach players while this object is still queued for load.
            if (ActivePlayers.Count > 0)
                Start();
        }

        public void AddPlayer(Player plr)
        {
  
            if (Info.Type !=0  && (byte)plr.Realm != Info.Type)
                return;

            if (plr.QtsInterface.PublicQuest != null)
                plr.QtsInterface.PublicQuest.RemovePlayer(plr, false);

            // RB   5/22/2016   Prevent underleveled players from leeching rewards.
            switch (Info.PQTier)
            {
                case 1:
                    if (!ActivePlayers.Contains(plr.CharacterId))
                    {
                        ActivePlayers.Add(plr.CharacterId);
                    }
                    if (!Players.ContainsKey(plr.CharacterId))
                    {
                        Players.Add(plr.CharacterId, new ContributionInfo(plr));
                    }
                    #if DEBUG
                    Log.Success("PQuest", "Adding " + plr.Name);
                    #endif
                    break;
                case 2:
                    if (plr.Level > 8) // Players level 9 or higher can get T2 PQ rewards now.
                    {
                        if (!ActivePlayers.Contains(plr.CharacterId))
                        {
                            ActivePlayers.Add(plr.CharacterId);
                        }

                        if (!Players.ContainsKey(plr.CharacterId))
                        {
                            Players.Add(plr.CharacterId, new ContributionInfo(plr));
                        }
                        #if DEBUG
                        Log.Success("PQuest", "Adding " + plr.Name);
                        #endif
                    }
                    break;
                case 3:
                    if (plr.Level > 17)
                    {
                        if (!ActivePlayers.Contains(plr.CharacterId))
                        {
                            ActivePlayers.Add(plr.CharacterId);
                        }
                        if (!Players.ContainsKey(plr.CharacterId))
                        {
                            Players.Add(plr.CharacterId, new ContributionInfo(plr));
                        }
                        #if DEBUG
                        Log.Success("PQuest", "Adding " + plr.Name);
                        #endif
                    }
                    break;
                case 4:
                    if (plr.Level > 27)
                    {
                        if (!ActivePlayers.Contains(plr.CharacterId))
                        {
                            ActivePlayers.Add(plr.CharacterId);
                        }
                        if (!Players.ContainsKey(plr.CharacterId))
                        {
                            Players.Add(plr.CharacterId, new ContributionInfo(plr));
                        }
                        #if DEBUG
                        Log.Success("PQuest", "Adding " + plr.Name);
                        #endif
                    }
                    break;
            }

            plr.QtsInterface.PublicQuest = (this);

            if (Info.TokDiscovered > 0)
                plr.TokInterface.AddTok((ushort)Info.TokDiscovered);
            if (Info.TokUnlocked > 0)
                plr.TokInterface.AddTok((ushort)Info.TokUnlocked);

            plr.TokInterface.FireHelpTips(HelpTipTrigger.PublicQuestEntered);

            if (!_started && !_ended)
                Start();

            SendCurrentStage(plr);
        }

        public void RemovePlayer(Player plr, bool ForceRemove = false)
        {
            if(ActivePlayers.Contains(plr.CharacterId))
                ActivePlayers.Remove(plr.CharacterId);
            if (ForceRemove)
            {
                if (Players.ContainsKey(plr.CharacterId))
                    Players.Remove(plr.CharacterId);
            }
            #if DEBUG
            Log.Success("PQuest", "Removing " + plr.Name);
            #endif

            plr.QtsInterface.PublicQuest = null;
            if (_arenaWave != null)
                ClearTracker(plr, _arenaInfo.Entry);
            ClearTracker(plr, Info.Entry);
        }

        private static void ClearTracker(Player plr, uint entry)
        {
            PacketOut Out = new PacketOut((byte)Opcodes.F_OBJECTIVE_UPDATE, 8);
            Out.WriteUInt32(entry);
            Out.WriteUInt32(0);
            plr.SendPacket(Out);
        }

        #region Progression

        public void Start()
        {
            if (!Loaded || _started || _ended)
                return;

            foreach (PQuestStage sStage in Stages)
            {
                try
                {

                    if (sStage.Number == 0)
                    {
                        Stage = sStage;
                        Stage.Reset();
                        _started = true;
                        _stageTimeEnd = TCPManager.GetTimeStamp() + (Stage.Time > 0 ? Stage.Time : TIME_EACH_STAGE);
                        ScheduleScriptedStageAdvance();
                        foreach (uint Plr in ActivePlayers)
                        {
                            Player targPlayer = Player.GetPlayer(Plr);
                            if (targPlayer != null)
                            {
                                SendCurrentStage(targPlayer);
                            }
                        }
                        break;
                    }

                }
                catch (Exception error)
                {
                    Log.Error("PublicQuest.Start", $"PQ {Info.Entry} ({Name}), stage {sStage.Number} failed: {error}");
                    // Do not permanently mark a failed spawn pass as started.
                    sStage.Cleanup();
                    Stage = null;
                    _started = false;
                    return;
                }
            }

            #if DEBUG
            Log.Success("PQuest", "Starting Quest " + Info.Name);
            #endif

        }

        private long _nextContributionTick;
        // This is run by an event handler in HandleEvent method, sets Interactable flag to true
        public void MakeGOInteractable(object target)
        {
            GameObject go = target as GameObject;

            if (go != null && go.IsGameObject())
            {
                if (go.Spawn.AllowVfxUpdate == 1) go.VfxState = 0;
                go.Interactable = true;
            }

        }

        public void HandleGameObjectUse(Player player, GameObject source)
        {
            if (Info.Entry == 334 && source.Entry == 100536)
            {
                if (!source.IsBrassLegionAltar || Stage == null || Stage.Objectives.Count != 1)
                    return;
                var seal = Stage.Objectives[0];
                bool upper = source.Spawn.Guid == 260341;
                if (seal.Objective.Guid != (upper ? 1556 : 1552) || !BreakSigilStone(seal, upper))
                    return;
            }
            HandleEvent(player, Objective_Type.QUEST_USE_GO, source.Entry, 1, 50, null, null, source);
        }

        // STEP OF HATRED: both seals show a goal of one. Eight completed altar channels
        // remove the stones individually; only the last awards the displayed credit.
        private static readonly int[] LowerSigilOrder = { 7, 0, 2, 6, 1, 3, 4, 5 };
        private static bool BreakSigilStone(PQuestObjective seal, bool upper)
        {
            var stones = seal.ActiveGameObjects;
            if (stones.Count == 0 || stones.Count > 8)
                return false;
            int index = 8 - stones.Count;
            int slot = upper ? index : LowerSigilOrder[index];
            int stoneIndex = stones.FindIndex(go => go.Entry == 100534 && (go.Spawn.GetUnk(3) >> 8) == slot);
            if (stoneIndex < 0)
                return false;
            var stone = stones[stoneIndex];
            stones.RemoveAt(stoneIndex);
            var death = new PacketOut((byte)Opcodes.F_OBJECT_DEATH, 12);
            death.WriteUInt16(stone.Oid);
            death.Fill(0, 10);
            stone.DispatchPacket(death, true);
            stone.Destroy();
            return stones.Count == 0;
        }

        public void HandleEvent(Player player, Objective_Type type, uint entry, int count, ushort contributionGain,
            string pqGoClicked = null)
        {
            HandleEvent(player, type, entry, count, contributionGain, pqGoClicked, null);
        }

        public void HandleEvent(Player player, Objective_Type type, uint entry, int count, ushort contributionGain,
            string pqGoClicked, Creature_spawn killedSpawn)
        {
            HandleEvent(player, type, entry, count, contributionGain, pqGoClicked, killedSpawn, null);
        }

        internal void HandleCreatureDeath(Player firstContributor, PQuestCreature creature)
        {
            if (firstContributor != null)
                HandleEvent(firstContributor, Objective_Type.QUEST_KILL_MOB, creature.Spawn.Entry, 1, 0,
                    null, creature.Spawn, null, creature);
        }

        internal void CreditContribution(Player player, ushort amount)
        {
            if (!Players.TryGetValue(player.CharacterId, out ContributionInfo info))
            {
                info = new ContributionInfo(player);
                Players.Add(player.CharacterId, info);
            }
            info.BaseContribution += amount;
            info.ActiveTimeEnd = TCPManager.GetTimeStamp() + 5;
        }

        private void HandleEvent(Player player, Objective_Type type, uint entry, int count, ushort contributionGain,
            string pqGoClicked, Creature_spawn killedSpawn, GameObject usedObject, PQuestCreature defeated = null)
        {
            if (!_started || _ended || Stage == null)
                return;

            byte objid = 0;
            var activeStage = _arenaWave ?? Stage;
            uint questEntry = _arenaWave == null ? Info.Entry : _arenaInfo.Entry;
            foreach (PQuestObjective obj in activeStage.Objectives)
            {
                if (obj.IsDone())
                {
                    objid++;
                    continue;
                }
                if (obj.Objective.Type != (int)type)
                {
                    objid++;
                    continue;
                }
                int oldCount = obj.Count;

                switch (type)
                {
                    case Objective_Type.QUEST_SPEAK_TO:
                    case Objective_Type.QUEST_KILL_MOB:

                        var objective = obj.Objective;
                        if (objective.Creature != null &&
                            (MatchesEntry(objective.ObjectId, entry) || MatchesEntry(objective.ObjectId2, entry) ||
                             MatchesEntry(objective.ObjectId3, entry) || MatchesEntry(objective.ObjectId4, entry) ||
                             MatchesEntry(objective.ObjectId5, entry) || MatchesEntry(objective.ObjectId6, entry)))
                            obj.Count += count;

                        break;

                    case Objective_Type.QUEST_PROTECT_UNIT:
                        if (obj.Objective.Creature != null && entry == obj.Objective.Creature.Entry)
                            obj.Count += count;
                        break;

                    case Objective_Type.QUEST_USE_GO:
                        if (obj.Objective.GameObject != null && entry == obj.Objective.GameObject.Entry)
                        {
                            // This will turn off Interactable flag on clicked GO, some more work can be  
                            // done with GO despawning and UNKs[3] unk modification
                            // Default respawn time: 60 seconds
                            Object target = usedObject ?? player?.CbtInterface.GetCurrentTarget();
                            if (target != null)
                            {
                                GameObject go = target.GetGameObject();
                                if (go != null && go.IsGameObject())
                                {
                                    if (go.Spawn.AllowVfxUpdate == 1) go.VfxState = 1;
                                    go.Interactable = false;
                                    go.EvtInterface.AddEvent(MakeGOInteractable, 60000, 1, target);
                                }
                            }

                            obj.Count += count;
                        }
                        break;

                    case Objective_Type.QUEST_KILL_GO:
                        if (obj.Objective.GameObject != null && entry == obj.Objective.GameObject.Entry)
                        {
                            obj.Count += count;
                        }
                        break;

                    case Objective_Type.QUEST_UNKNOWN:
                    case Objective_Type.QUEST_SCRIPTED_EVENT:
                        if (obj.Objective.Guid == entry)
                            obj.Count += count;
                        break;

                }

                if (obj.Count != oldCount)
                {
                    if (oldCount < obj.Objective.Count && obj.IsDone() && !string.IsNullOrEmpty(obj.Objective.CompletionMessage))
                    {
                        foreach (uint characterId in ActivePlayers)
                        {
                            var participant = Player.GetPlayer(characterId);
                            if (participant != null)
                                SendNarration(participant, obj.Objective.CompletionMessage);
                        }
                    }
                    if (player != null)
                    {
                        uint influenceid = GetInfluenceId(player);



                        if (player.WorldGroup == null)
                            player.AddInfluence((ushort)influenceid, (ushort)(100));
                        else
                            player.WorldGroup.AddInfluenceCount(player, (ushort)influenceid, (ushort)(100 * player.WorldGroup.GetPlayersCloseTo(player, 300).Count));

                        // The last objective can roll the chest on this call. Record all
                        // damage shares while the objective is active and count one death.
                        if (defeated != null)
                        {
                            defeated.CreditDamageContributors();
                            defeated = null; // A creature can match more than one tracker row.
                        }
                        else
                            CreditContribution(player, contributionGain);
                    }
                    else
                    {
                        foreach (uint plr in ActivePlayers)
                        {
                            if (Players.ContainsKey(plr))
                                Players[plr].BaseContribution += contributionGain;
                        }
                    }

                    // Retail type-1 notices for Trail and Arena have zero after the row index
                    // on every kill. F_OBJECTIVE_INFO carries the current total on attachment.
                    bool sendsIncrement = (Info.ZoneId == 160 && Info.Entry == 329) || UsesGunbadTracker(Info);
                    int packetCount = sendsIncrement ? 0 : obj.Count;
                    SendProgress(questEntry, activeStage, objid, packetCount);
                    if (Info.ZoneId == 160 && Info.Entry == 329 && obj.Objective.Guid == 2281 &&
                        type == Objective_Type.QUEST_KILL_MOB && obj.Count > oldCount && Region != null)
                    {
                        if (_trailFire == null)
                            _trailFire = new TrailOfCarnageFire();
                        _trailFire.OnKeeperCredit(Region, killedSpawn, obj.IsDone());
                    }
                }
                objid++;
            }

            if (_arenaWave != null)
            {
                if (_arenaWave.IsDone())
                    CompleteArenaWave();
            }
            else if (Stage.IsDone())
                NextStage();
            else if (Info.ZoneId == 160 && Info.Entry == 329 && activeStage.Objectives.Count == 2 &&
                activeStage.Objectives[0].Objective.Guid == 2280 && activeStage.Objectives[0].IsDone() &&
                activeStage.Objectives[1].Objective.ObjectId == "501")
                StartArena();
        }

        private static bool MatchesEntry(string value, uint entry)
        {
            return entry != 0 && uint.TryParse(value, out uint parsed) && parsed == entry;
        }

        private void SendProgress(uint questEntry, PQuestStage stage, byte index, int count)
        {
            foreach (uint characterId in ActivePlayers)
            {
                var player = Player.GetPlayer(characterId);
                if (player == null)
                    continue;
                var packet = new PacketOut((byte)Opcodes.F_OBJECTIVE_UPDATE);
                packet.WriteUInt32(questEntry);
                packet.WriteByte(1);
                packet.WriteByte(2);
                packet.WriteUInt32(GetClientObjectiveId(stage.Objectives[0].Objective));
                packet.WriteByte(index);
                packet.WriteUInt16((ushort)count);
                player.SendPacket(packet);
            }
        }

        private void StartArena()
        {
            if (!PQuestService._PQuests.TryGetValue(501, out _arenaInfo) || _arenaInfo.ZoneId != 160)
                return;
            _arenaStages = BuildStages(_arenaInfo);
            if (_arenaStages.Count == 3)
                StartArenaWave(0);
        }

        private void StartArenaWave(int index)
        {
            _arenaWave = _arenaStages[index];
            _arenaWave.Reset();
            foreach (uint characterId in ActivePlayers)
            {
                var player = Player.GetPlayer(characterId);
                if (player != null)
                    SendStage(player, _arenaInfo, _arenaWave);
            }
        }

        private void CompleteArenaWave()
        {
            var rounds = Stage.Objectives[1];
            rounds.Count++;
            SendProgress(Info.Entry, Stage, 1, 0);
            if (rounds.IsDone())
                SendStageComplete(Info.Entry, Stage);
            SendStageComplete(_arenaInfo.Entry, _arenaWave);
            int next = _arenaWave.Number + 1;
            if (next < _arenaStages.Count)
            {
                _arenaWave.Cleanup();
                StartArenaWave(next);
            }
            else
                NextStage();
        }

        private void ClearArena()
        {
            if (_arenaWave == null)
                return;
            _arenaWave.Cleanup();
            foreach (uint characterId in ActivePlayers)
            {
                var player = Player.GetPlayer(characterId);
                if (player != null)
                    ClearTracker(player, _arenaInfo.Entry);
            }
            _arenaWave = null;
            _arenaStages = null;
            _arenaInfo = null;
        }

        private void SendStageComplete(uint entry, PQuestStage stage)
        {
            // bastion_stairs.txt.gz 11417, 11805, 12223 and 12226.
            foreach (uint characterId in ActivePlayers)
            {
                var player = Player.GetPlayer(characterId);
                if (player == null)
                    continue;
                var packet = new PacketOut((byte)Opcodes.F_OBJECTIVE_UPDATE);
                packet.WriteUInt32(entry);
                packet.WriteByte(3);
                packet.WriteByte(2);
                packet.WriteUInt32(GetClientObjectiveId(stage.Objectives[0].Objective));
                packet.WriteByte(1);
                packet.WriteUInt32(0);
                player.SendPacket(packet);
            }
        }

        /// <summary>Bastion Stair's base map, whose public quests feed ward counter 716.</summary>
        private const ushort BASTION_STAIR_ZONE = 160;

        /// <summary>Action counter behind "Complete Any Bastion Stair PQ 5 Times".</summary>
        private const ushort BASTION_STAIR_PQ_COUNTER = 716;

        /// <summary>
        /// The influence track this public quest credits for one player.
        ///
        /// Dungeon public quests store the *Destruction* influence id in ChapterId: Bastion
        /// Stair's ten PQs all carry 128 and Mount Gunbad's nine carry 65, which are exactly the
        /// DestroInfluenceId on their zone_areas rows (Order is 129 and 64). Awarding ChapterId
        /// to everyone therefore gives Order players Destruction influence, so an Order player's
        /// own bar never fills and the influence gate on the wing bosses can never open for them.
        ///
        /// The area row carries both realms' ids, so prefer it. The Info.Type == 0 guard is kept
        /// from the original objective-tick logic: it covers both dungeons (all 19 of their PQs
        /// are Type 0) and leaves the 557 world PQs of other types on the existing path.
        /// </summary>
        private uint GetInfluenceId(Player player)
        {
            if (Info.Type == 0 && player.CurrentArea != null)
            {
                uint areaInfluenceId = player.Realm == GameData.Realms.REALMS_REALM_ORDER
                    ? player.CurrentArea.OrderInfluenceId
                    : player.CurrentArea.DestroInfluenceId;

                if (areaInfluenceId != 0)
                    return areaInfluenceId;
            }

            // The shared PQ row contains the Destruction track. When the spatial
            // overlay has no area, use the Order track from the client maps
            // zone060/influenceids.csv:2 and zone160/influenceids.csv:2.
            if (Info.Type == 0 && player.Realm == GameData.Realms.REALMS_REALM_ORDER)
            {
                if (Info.ZoneId == 60) return 64;
                if (Info.ZoneId == 160) return 129;
            }
            return Info.ChapterId;
        }

        public override void Update(long msTick)
        {
            base.Update(msTick);

            long curTimeSeconds = TCPManager.GetTimeStamp();

            TickContribution(curTimeSeconds);

            if (curTimeSeconds > _nextContributionTick)
            {
                _nextContributionTick = TCPManager.GetTimeStamp() + 3;
            }

                if (curTimeSeconds > _nextContributionTick)
            {
                _nextContributionTick = TCPManager.GetTimeStamp() + 3;

                List<uint> PendingRemovals = new List<uint>();
                List<uint> PendingActiveRemovals = new List<uint>();


                foreach(uint plrInfo in ActivePlayers)
                {
                    Player targPlayer = Player.GetPlayer(plrInfo);
                    if (targPlayer != null)
                    {
                        if (targPlayer.ZoneId != Info.ZoneId)
                            PendingRemovals.Add(plrInfo);
                        if (targPlayer.CurrentPQArea != Info.PQAreaId)
                            PendingActiveRemovals.Add(plrInfo);
                    }
                    else
                    {
                            PendingActiveRemovals.Add(plrInfo);
                    }
                }

                foreach (ContributionInfo plrInfo in Players.Values)
                {
                    Player targPlayer = Player.GetPlayer(plrInfo.PlayerCharId);
                    if (targPlayer != null)
                    {

                        if (plrInfo.PendingContribution > 0)
                        {
                            if (targPlayer != null)
                            {
                                SplitContribution(targPlayer, (ushort)plrInfo.PendingContribution);
                            }
                            plrInfo.PendingContribution = 0;
                        }

                        if (plrInfo.ActiveTimeEnd > curTimeSeconds)
                        {
                            plrInfo.BaseContribution += 50;
                            //plrInfo.Player.SendClientMessage("Received 50 contribution points from the activity ticker.", ChatLogFilters.CHATLOGFILTERS_QUEST, true);
                        }
                    }
                }

                foreach (uint plrId in PendingRemovals)
                {
                    Player targPlayer = Player.GetPlayer(plrId);
                    if (targPlayer != null)
                    {
                        RemovePlayer(targPlayer, true);
                    }
                }

                foreach (uint plrId in PendingActiveRemovals)
                {
                    Player targPlayer = Player.GetPlayer(plrId);
                    if (targPlayer != null)
                    {
                        RemovePlayer(targPlayer, false);
                    }
                    else
                    {
                        if (ActivePlayers.Contains(plrId))
                            ActivePlayers.Remove(plrId);
                    }
                }
            }
        }

        private static void SendNarration(Player player, string text)
        {
            // INSTANCE_GUNBAD_PART1 163023 and 164492 include the terminator in the argument length.
            player.SendClientMessage(text + "\0", (ChatLogFilters)0x0317);
        }

        public void NextStage()
        {
            ushort tokunlocked = (ushort)Stage.Objectives.First().Objective.TokCompleted;
            foreach (uint Plr in ActivePlayers)
            {
                Player targPlayer = Player.GetPlayer(Plr);
                if (targPlayer != null)
                {
                    if (tokunlocked > 0)
                       targPlayer.TokInterface.AddTok(tokunlocked);
                }
            }

            ClearArena();
            // The upper ring appears at Stage IV and survives until players break it in V.
            List<PQuestGameObject> upperStones = null;
            if (Info.Entry == 334 && Stage.StageId == 4)
            {
                upperStones = Stage.Objectives[0].ActiveGameObjects;
                Stage.Objectives[0].ActiveGameObjects = new List<PQuestGameObject>();
            }
            Stage.Cleanup();
            int nextStageId = Stage.Number + 1;
            EvtInterface.RemoveEvent(Failed);
            EvtInterface.RemoveEvent(AdvanceScriptedStage);

            foreach (PQuestStage sStage in Stages)
            {
                if (sStage.Number == nextStageId)
                {
                    Stage = sStage;
                    Stage.Reset();
                    if (upperStones != null)
                        Stage.Objectives[0].ActiveGameObjects.AddRange(upperStones);
                    _stageTimeEnd = TCPManager.GetTimeStamp() + ((Stage.Time > 0 ? Stage.Time : TIME_EACH_STAGE));
                    byte objectiveType = sStage.Objectives.First().Objective.Type;
                    if (!Stage.NoTimer &&
                        objectiveType != (byte)Objective_Type.QUEST_PROTECT_UNIT &&
                        objectiveType != (byte)Objective_Type.QUEST_SCRIPTED_EVENT)
                        EvtInterface.AddEvent(Failed, (Stage.Time > 0 ? Stage.Time : TIME_EACH_STAGE) * 1000, 1);
                    else
                        ScheduleScriptedStageAdvance();

                    foreach (uint Plr in ActivePlayers)
                    {
                        Player targPlayer = Player.GetPlayer(Plr);
                        if (targPlayer != null)
                        {
                            string announcement = sStage.Objectives[0].Objective.AdvanceMessage;
                            if (!string.IsNullOrEmpty(announcement))
                                SendNarration(targPlayer, announcement);
                            SendCurrentStage(targPlayer);
                            if (Stage.Number > 1)
                                targPlayer.AddInfluence((ushort)GetInfluenceId(targPlayer), 250);
                        }
                    }
                    return;
                }
            }

            End();
        }

        /// <summary>
        /// A scripted-event stage has no kill or click target, so nothing would ever complete
        /// it. Where the row carries a timer - the 300s "Setup" stage that opens Thanquol's
        /// Incursion is the captured example - the timer is what advances it. Without a timer
        /// the stage still waits on an external HandleEvent, as it did before.
        /// </summary>
        private void ScheduleScriptedStageAdvance()
        {
            if (Stage == null || Stage.Time == 0)
                return;

            if (Stage.Objectives.Count == 0 ||
                Stage.Objectives.First().Objective.Type != (byte)Objective_Type.QUEST_SCRIPTED_EVENT)
                return;

            EvtInterface.RemoveEvent(AdvanceScriptedStage);
            EvtInterface.AddEvent(AdvanceScriptedStage, Stage.Time * 1000, 1);
        }

        private void AdvanceScriptedStage()
        {
            if (!_started || _ended || Stage == null)
                return;

            if (Stage.Objectives.Count == 0 ||
                Stage.Objectives.First().Objective.Type != (byte)Objective_Type.QUEST_SCRIPTED_EVENT)
                return;

            foreach (PQuestObjective objective in Stage.Objectives)
                objective.Count = objective.Objective.Count;

            NextStage();
        }

        public bool IsDungeon()
        {
            switch (ZoneId)
            {
                case 60:  // Mount Gunbad
                case 410: // Thanquol's Incursion

                    return true;
            }

            return false;
        }

        public void End()
        {
            if (_ended)
                return;

            int resetSeconds = Info.CompletionResetSeconds;
            if (resetSeconds == 0)
                resetSeconds = IsDungeon() ? TIME_DUNGEON_RESET : TIME_PQ_RESET;
            _stageTimeEnd = TCPManager.GetTimeStamp() + resetSeconds;
            EvtInterface.AddEvent(Reset, resetSeconds * 1000, 1);

            _started = false;
            _ended = true;

            foreach (uint plr in ActivePlayers)
            {
                Player targPlayer = Player.GetPlayer(plr);
                if (targPlayer != null)
                {
                    targPlayer.SendLocalizeString(Info.Name + " Complete", ChatLogFilters.CHATLOGFILTERS_SAY, GameData.Localized_text.CHAT_TAG_MONSTER_EMOTE);
                    SendCurrentStage(targPlayer);
                    //SendReinitTime(Plr, TIME_PQ_RESET);
                    targPlayer.AddInfluence((ushort)GetInfluenceId(targPlayer), 500);

                    // "Complete Any Bastion Stair PQ 5 Times" -- Lesser sigil, second fragment,
                    // task 4. Counter 716 counts completions of any public quest in zone 160.
                    if (Info.ZoneId == BASTION_STAIR_ZONE)
                        targPlayer.TokInterface.IncrementWardTaskCounter(BASTION_STAIR_PQ_COUNTER);
                }
            }
            //sanity check - remove players in the PQ who won without doing anything
            foreach (KeyValuePair<uint, ContributionInfo> kV in Players)
            {
                if (kV.Value.ActiveTimeEnd == 0) // no contribution yet
                    _toRemove.Add(kV);
            }

            if (_toRemove.Count > 0)
            {
                foreach (var kVr in _toRemove)
                {
                    Players.Remove(kVr.Key);
                }
                _toRemove.Clear();
            }

            GoldChest.Create(Region, Info, ref Players, 1);

            // We are playing some sounds when we finish the whole PQ
            if (Info.SoundPQEnd != 0)
            { 
                GameObject_proto Proto = GameObjectService.GetGameObjectProto(2000489);

                GameObject_spawn S = new GameObject_spawn();
                S.Guid = (uint)GameObjectService.GenerateGameObjectSpawnGUID();
                S.BuildFromProto(Proto);
                S.WorldX = Info.GoldChestWorldX;
                S.WorldY = Info.GoldChestWorldY;
                S.WorldZ = Info.GoldChestWorldZ;
                S.WorldO = 0;
                S.ZoneId = Info.ZoneId;

                GameObject GOSoundPlayer = Region.CreateGameObject(S);

                // PQ Sound player - this will play sounds on PQ Stage, need to be setup in DB
                var prms = new List<object>() { GOSoundPlayer, (ushort)Info.SoundPQEnd };

                GOSoundPlayer.EvtInterface.AddEvent(PlayFinalPQSound, 1 * 1000, 1, prms);

                //GOSoundPlayer.EvtInterface.AddEvent(Destroy, 5 * 1000, 1);
            }
        }

        // This plays final sound in PQ
        public void PlayFinalPQSound(object go)
        {
            var Params = (List<object>)go;
            GameObject GO = Params[0] as GameObject;

            if (go != null && GO != null)
            {
                GO.PlaySound((ushort)Params[1]);
                GO.Destroy();
            }
        }

        public void Reset()
        {
            ClearArena();
            _trailFire?.Clear();
            if (_started)
                Stage?.Cleanup();
            EvtInterface.RemoveEvent(AdvanceScriptedStage);
            EvtInterface.RemoveEvent(Reset);
            Players.Clear();
            Players = new Dictionary<uint, ContributionInfo>();
            _playerHealing = new Dictionary<ushort, Dictionary<uint, uint>>();
            

            _started = false;
            _ended = false;
            EvtInterface.RemoveEvent(Failed);

            Start();
        }

        public override void Dispose()
        {
            ClearArena();
            _trailFire?.Clear();
            if (_started)
                Stage?.Cleanup();
            base.Dispose();
        }

        public void Failed()
        {
            if (_ended || !_started)
                return;

            ClearArena();
            _trailFire?.Clear();
            _stageTimeEnd = TCPManager.GetTimeStamp() + TIME_PQ_RESET;
            EvtInterface.RemoveEvent(Failed);
            EvtInterface.AddEvent(Reset, TIME_PQ_RESET * 1000, 1);
            _started = false;
            _ended = true;
            Stage.Cleanup();

            foreach (uint Plr in ActivePlayers)
            {
                Player targPlayer = Player.GetPlayer(Plr);
                if (targPlayer != null)
                {
                    targPlayer.SendLocalizeString(Info.Name + " Failed", ChatLogFilters.CHATLOGFILTERS_SAY, GameData.Localized_text.CHAT_TAG_MONSTER_EMOTE);
                    SendCurrentStage(targPlayer);
                    // SendReinitTime(Plr, TIME_PQ_RESET);
                }
            }
        }

#endregion

        public static uint GetBag(int bagWon)
        {
            switch (bagWon)
            {
                case 1:
                    return 9940;
                case 2:
                    return 9941;
                case 3:
                    return 9942;
                case 4:
                    return 9943;
                case 5:
                    return 9980;
            }
            return 0;
        }

        public void ProcessOptOut(Player player, byte optOutType)
        {
            if (!Players.ContainsKey(player.CharacterId))
            {
                Players.Add(player.CharacterId, new ContributionInfo(player));
            }

            ContributionInfo contrib = Players[player.CharacterId];

            if (contrib.OptOutType == optOutType)
                return;

            contrib.OptOutType = optOutType;

            if (optOutType == 0)
                player.SendLocalizeString(Info.Name, ChatLogFilters.CHATLOGFILTERS_SAY, Localized_text.TEXT_PUBLIC_QUEST_OPT_OUT_DISABLE);
            else
                player.SendLocalizeString(Info.Name, ChatLogFilters.CHATLOGFILTERS_SAY, Localized_text.TEXT_PUBLIC_QUEST_OPT_OUT_ENABLE);

            PacketOut Out = new PacketOut((byte)Opcodes.F_OBJECTIVE_UPDATE);
            Out.WriteUInt32(Info.Entry);
            Out.WriteByte(8);
            Out.WriteByte(optOutType);
            Out.WriteUInt16(0);
            player.SendPacket(Out);
        }

#region ContributionManagerInstance

        /// <summary>
        /// Contains information about the players who healed damage dealt by mobs in this PQ. Indices: mob OID, CharacterID, player healing
        /// </summary>
        Dictionary<ushort, Dictionary<uint, uint>> _playerHealing = new Dictionary<ushort, Dictionary<uint, uint>>();

        /// <summary>
        /// When a player receives a hit from a Public Quest mob, tracks the damage dealt.
        /// </summary>
        public void AddTrackedDamage(Player target, PQuestCreature mob, uint damage)
        {
            if (!Players.ContainsKey(target.CharacterId))
            {
                Players.Add(target.CharacterId, new ContributionInfo(target));
            }

            if (!Players[target.CharacterId].DamageTakenFrom.ContainsKey(mob.Oid))
                Players[target.CharacterId].DamageTakenFrom.Add(mob.Oid, new ContributionInfo.HitInfo(damage));
            else
            {
                if (mob.Rank > 0 || Players[target.CharacterId].DamageTakenFrom[mob.Oid].NumHits < 10)
                    Players[target.CharacterId].DamageTakenFrom[mob.Oid].DamageTaken += damage;
                Players[target.CharacterId].DamageTakenFrom[mob.Oid].NumHits++;
            }

        }

        /// <summary>
        /// When a player is healed, grants delayed contribution to the healing player if there is damage from a PQ mob yet to be healed through.
        /// </summary>
        /// <param name="target">The healed player.</param>
        /// <param name="healer">The healing player.</param>
        /// <param name="healCount">The amount healed.</param>
        public void NotifyPlayerHealed(Player target, Player healer, uint healCount)
        {
            if (!Players.ContainsKey(target.CharacterId))
            {
                Players.Add(target.CharacterId, new ContributionInfo(target));
            }

            if (!Players.ContainsKey(healer.CharacterId))
            {
                Players.Add(healer.CharacterId, new ContributionInfo(healer));
            }

            ContributionInfo targetInfo = Players[target.CharacterId];

            if (targetInfo.HealingDamagePool > 0)
            {
                if (healCount > targetInfo.HealingDamagePool)
                {
                    healCount -= targetInfo.HealingDamagePool;
                    targetInfo.HealingDamagePool = 0;
                    SplitContribution(healer, (ushort)targetInfo.HealingContribPool);
                    //healer.SendClientMessage("Received " + targetInfo.HealingContribPool + " contribution from emptying the target's healing contribution pool.", ChatLogFilters.CHATLOGFILTERS_QUEST, true);
                    targetInfo.HealingContribPool = 0;
                }

                else
                {
                    float contribFactor = (float)healCount / targetInfo.HealingDamagePool;
                    SplitContribution(healer, (ushort)(targetInfo.HealingContribPool * contribFactor));
                    //healer.SendClientMessage("Received " + (uint)(targetInfo.HealingContribPool * contribFactor) + " contribution from the target's healing contribution pool.", ChatLogFilters.CHATLOGFILTERS_QUEST, true);
                    targetInfo.HealingContribPool = (uint)(targetInfo.HealingContribPool * (1f - contribFactor));
                    return;
                }
            }

            foreach (ushort objectId in targetInfo.DamageTakenFrom.Keys)
            {
                ContributionInfo.HitInfo hitInfo = targetInfo.DamageTakenFrom[objectId];

                if (hitInfo.DamageTaken == 0)
                    continue;

                uint deltaHeal;

                if (healCount > hitInfo.DamageTaken)
                {
                    deltaHeal = hitInfo.DamageTaken;
                    hitInfo.DamageTaken = 0;
                    healCount -= deltaHeal;
                }

                else
                {
                    deltaHeal = healCount;
                    hitInfo.DamageTaken -= healCount;
                }

                AddTrackedHeal(objectId, healer.CharacterId, deltaHeal);

                if (healCount == 0)
                    break;
            }
        }

        /// <summary>
        /// Dishes out contribution earned from this mob.
        /// </summary>
        /// <param name="mob"></param>
        public void NotifyKilled(PQuestCreature mob)
        {
            float totalDamageDealt = 1;
            float totalHits = 0;
            int damagedCount = 0;

            // Handle contribution to the PQ.
            int rankMod;

            switch (mob.Rank)
            {
                case 1:
                    rankMod = 4;
                    break;
                case 2:
                    rankMod = 20; break;
                default:
                    rankMod = 1; break;
            }

#region For having taken damage
            foreach (ContributionInfo plrInfo in Players.Values)
            {
                if (plrInfo.DamageTakenFrom.ContainsKey(mob.Oid))
                {
                    damagedCount++;
                    totalDamageDealt += plrInfo.DamageTakenFrom[mob.Oid].DamageTaken;
                    totalHits += plrInfo.DamageTakenFrom[mob.Oid].NumHits;
                }
            }

            foreach (ContributionInfo tankerInfo in Players.Values)
            {
                if (tankerInfo.DamageTakenFrom.ContainsKey(mob.Oid))
                {
                    Player targPlayer = Player.GetPlayer(tankerInfo.PlayerCharId);
                    float scaler = tankerInfo.DamageTakenFrom[mob.Oid].NumHits / totalHits;
                    if (targPlayer != null && targPlayer.CrrInterface.GetArchetype() != EArchetype.ARCHETYPE_Tank && totalHits < 6)
                        scaler *= totalHits / 6;

                    if (targPlayer != null)
                    {
                        SplitContribution(targPlayer, (ushort)(100 * rankMod * scaler));
                        //targPlayer.SendClientMessage("Received " + (ushort)(100 * rankMod * scaler) + " contribution from tanking damage.", ChatLogFilters.CHATLOGFILTERS_QUEST, true);
                    }

                    tankerInfo.ActiveTimeEnd = TCPManager.GetTimeStamp() + 5;
                }
            }
#endregion

#region For healers of damage

            float totalHealing = 0;

            if (_playerHealing.ContainsKey(mob.Oid))
            {
                Dictionary<uint, uint> mobHealing = _playerHealing[mob.Oid];

                foreach (uint healing in mobHealing.Values)
                    totalHealing += healing;

                foreach (uint Plr in ActivePlayers)
                {
                    Player targPlayer = Player.GetPlayer(Plr);
                    if (targPlayer != null)
                    {
                        if (mobHealing.ContainsKey(targPlayer.CharacterId))
                        {
                            if (!Players.ContainsKey(targPlayer.CharacterId))
                            {
                                Players.Add(targPlayer.CharacterId, new ContributionInfo(targPlayer));
                            }

                            if (Players.ContainsKey(targPlayer.CharacterId))
                            {
                                SplitContribution(targPlayer, (ushort)(mobHealing[targPlayer.CharacterId] / totalHealing * rankMod * 100));
                                //targPlayer.SendClientMessage("Received " + (ushort)(mobHealing[targPlayer.CharacterId] / totalHealing * rankMod * 100) + " contribution from healing other players.", ChatLogFilters.CHATLOGFILTERS_QUEST, true);
                                Players[targPlayer.CharacterId].ActiveTimeEnd = TCPManager.GetTimeStamp() + 5;
                            }
                        }
                    }
                }
            }

#endregion

            float leftoverFactor = 1f - totalHealing / totalDamageDealt;

            if (leftoverFactor > 0)
            {
                foreach (ContributionInfo plrInfo in Players.Values)
                {
                    if (plrInfo.DamageTakenFrom.ContainsKey(mob.Oid))
                    {
                        plrInfo.HealingDamagePool += (uint)(totalDamageDealt * (leftoverFactor / damagedCount));
                        plrInfo.HealingContribPool += (uint)(100 * rankMod * (leftoverFactor / damagedCount));
                        plrInfo.DamageTakenFrom.Remove(mob.Oid);
                    }
                }
            }

            _playerHealing.Remove(mob.Oid);
        }

        private void AddTrackedHeal(ushort objectId, uint healCharId, uint healCount)
        {
            if (!_playerHealing.ContainsKey(objectId))
                _playerHealing.Add(objectId, new Dictionary<uint, uint>());

            if (!_playerHealing[objectId].ContainsKey(healCharId))
                _playerHealing[objectId].Add(healCharId, healCount);
            else _playerHealing[objectId][healCharId] += healCount;
        }

        public bool MobLeavingCombat(Object mob, object args)
        {
            if (((Unit)mob).IsDead)
                return false;

            _playerHealing.Remove(mob.Oid);

            foreach (ContributionInfo playerInfo in Players.Values)
            {
                if (playerInfo.DamageTakenFrom.ContainsKey(mob.Oid))
                {
                    playerInfo.DamageTakenFrom.Remove(mob.Oid);
                }
            }

            return false;
        }

        private readonly List<Player> _inGroup = new List<Player>(5);
        private readonly Vector2 _balance = new Vector2();

        public void SplitContribution(Player earnedBy, uint contrib)
        {
            if (earnedBy.WorldGroup == null)
            {
                if (Players.ContainsKey(earnedBy.CharacterId))
                {
                    Players[earnedBy.CharacterId].BaseContribution += contrib;
                }
            }

            else
            {

                earnedBy.WorldGroup.GetPlayerList(_inGroup);

                for (int i = 0; i < _inGroup.Count; ++i)
                {
                    if (!Players.ContainsKey(_inGroup[i].CharacterId))
                    {
                        _inGroup.RemoveAt(i);
                        --i;
                    }

                    else
                        ScenarioMgr.AddToBalanceVector(_balance, _inGroup[i]);
                }

                _balance.Multiply(1f / _inGroup.Count);

                // Divide the contribution by the number of members, 
                // and add a scaling bonus depending on how
                // balanced the current group is, up to 4x.
                float balanceBonusMult = 1f - _balance.Magnitude;
                contrib = (uint)(contrib * (1f / _inGroup.Count) * (1 + balanceBonusMult));

                foreach (Player player in _inGroup)
                {
                    if (player != null && Players.ContainsKey(player.CharacterId))
                    {
                        Players[player.CharacterId].BaseContribution += Math.Max(contrib, 1);
                    }
                }

                _inGroup.Clear();
                _balance.X = 0;
                _balance.Y = 0;
            }
        }
#if DEBUG
        private const int CONTRIB_ELAPSE_INTERVAL = 60 * 1; // 1 mins of no contribution forfeits.
#else
        private const int CONTRIB_ELAPSE_INTERVAL = 60 * 15; // 15 mins of no contribution forfeits.
#endif
        private readonly List<KeyValuePair<uint, ContributionInfo>> _toRemove = new List<KeyValuePair<uint, ContributionInfo>>(8);
        private void TickContribution(long curTimeSeconds)
        {
            foreach (KeyValuePair<uint, ContributionInfo> kV in Players)
            {
                if (kV.Value.ActiveTimeEnd == 0) // no contribution yet
                    continue;
              if (curTimeSeconds - kV.Value.ActiveTimeEnd > CONTRIB_ELAPSE_INTERVAL && !ActivePlayers.Contains(kV.Key)) //make sure they aren't in the pq area before removing them
                    _toRemove.Add(kV);
            }

            if (_toRemove.Count > 0)
            {
            
                foreach (var kVr in _toRemove)
                {
                    Players.Remove(kVr.Key);
                }
                _toRemove.Clear();
            }
        }

        #endregion
    }
}
