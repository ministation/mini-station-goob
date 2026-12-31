// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.Skills;
using Content.Server._Mini.TypanWar;
using Content.Server._NF.Pirate;
using Content.Server._TT.StationHandleJob;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking.Events;
using Content.Server.Ghost;
using Content.Server.Spawners.Components;
using Content.Server.Speech.Components;
using Content.Server.Station.Components;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Server._Mini.Katorga;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Random;
using Content.Shared.Random.Helpers;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared._Mini.Typan;
using Content.Shared._Mini.TypanWar;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace Content.Server.GameTicking
{
    public sealed partial class GameTicker
    {
        [Dependency] private readonly IAdminManager _adminManager = default!;
        [Dependency] private readonly SharedJobSystem _jobs = default!;
        [Dependency] private readonly AdminSystem _admin = default!;
        [Dependency] private readonly KatorgaSystem _katorga = default!;
        [Dependency] private readonly SkillsSystem _skills = default!; // CorvaxGoob-Skills
        [Dependency] private readonly TTStationHandleJobSystem _ttStationHandleJob = default!;
        [Dependency] private readonly TypanWarBalanceSystem _typanWarBalance = default!;

        public static readonly EntProtoId ObserverPrototypeName = "MobObserver";
        public static readonly EntProtoId AdminObserverPrototypeName = "AdminObserver";

        /// <summary>
        /// How many players have joined the round through normal methods.
        /// Useful for game rules to look at. Doesn't count observers, people in lobby, etc.
        /// </summary>
        public int PlayersJoinedRoundNormally;

        // Mainly to avoid allocations.
        private readonly List<EntityCoordinates> _possiblePositions = new();

        public List<EntityUid> GetSpawnableStations() // Goobstation - made this public
        {
            var spawnableStations = new List<EntityUid>();
            var query = EntityQueryEnumerator<StationJobsComponent, StationSpawningComponent>();
            while (query.MoveNext(out var uid, out _, out _))
            {
                spawnableStations.Add(uid);
            }

            return spawnableStations;
        }

        private void SpawnPlayers(List<ICommonSession> readyPlayers,
            Dictionary<NetUserId, HumanoidCharacterProfile> profiles,
            bool force)
        {
            // Allow game rules to spawn players by themselves if needed. (For example, nuke ops or wizard)
            RaiseLocalEvent(new RulePlayerSpawningEvent(readyPlayers, profiles, force));

            var playerNetIds = readyPlayers.Select(o => o.UserId).ToHashSet();

            // RulePlayerSpawning feeds a readonlydictionary of profiles.
            // We need to take these players out of the pool of players available as they've been used.
            if (readyPlayers.Count != profiles.Count)
            {
                var toRemove = new RemQueue<NetUserId>();

                foreach (var (player, _) in profiles)
                {
                    if (playerNetIds.Contains(player))
                        continue;

                    toRemove.Add(player);
                }

                foreach (var player in toRemove)
                {
                    profiles.Remove(player);
                }
            }

            var spawnableStations = GetSpawnableStations();
            _ttStationHandleJob.EnsureHandledStationsIncluded(spawnableStations);
            var assignedJobs = _stationJobs.AssignJobs(profiles, spawnableStations);

            _ttStationHandleJob.AssignRoundstartHandledJobs(ref assignedJobs, profiles, playerNetIds);
            _ttStationHandleJob.FixJobStationAssignments(ref assignedJobs);

            _stationJobs.AssignOverflowJobs(ref assignedJobs, playerNetIds, profiles, spawnableStations);

            _ttStationHandleJob.FixJobStationAssignments(ref assignedJobs);
            _typanWarBalance.BalanceRoundstartAssignments(ref assignedJobs);

            // Mini: allow systems (e.g. antag tokens) to reassign incompatible roundstart jobs before spawn.
            RaiseLocalEvent(new RulePlayerJobsPreSpawnEvent(assignedJobs, profiles));

            // Calculate extended access for stations.
            var stationJobCounts = spawnableStations.ToDictionary(e => e, _ => 0);
            foreach (var (netUser, (job, station)) in assignedJobs)
            {
                if (job == null)
                {
                    var playerSession = _playerManager.GetSessionById(netUser);
                    var evNoJobs = new NoJobsAvailableSpawningEvent(playerSession); // Used by gamerules to wipe their antag slot, if they got one
                    RaiseLocalEvent(evNoJobs);

                    _chatManager.DispatchServerMessage(playerSession, Loc.GetString("job-not-available-wait-in-lobby"));
                }
                else
                {
                    stationJobCounts[station] += 1;
                }
            }

            _stationJobs.CalcExtendedAccess(stationJobCounts);

            // Spawn everybody in!
            foreach (var (player, (job, station)) in assignedJobs)
            {
                if (job == null)
                    continue;

                SpawnPlayer(_playerManager.GetSessionById(player), profiles[player], station, job, false);
            }

            RefreshLateJoinAllowed();

            // Allow rules to add roles to players who have been spawned in. (For example, on-station traitors)
            RaiseLocalEvent(new RulePlayerJobsAssignedEvent(
                assignedJobs.Keys.Select(x => _playerManager.GetSessionById(x)).ToArray(),
                profiles,
                force));
        }

        private void SpawnPlayer(ICommonSession player,
            EntityUid station,
            string? jobId = null,
            bool lateJoin = true,
            bool silent = false)
        {
            var character = GetPlayerProfile(player);

            var jobBans = _banManager.GetJobBans(player.UserId);
            if (jobBans == null || jobId != null && jobBans.Contains(jobId)) //TODO: use IsRoleBanned directly?
                return;

            if (jobId != null)
            {
                var jobs = new List<ProtoId<JobPrototype>> {jobId};
                var ev = new IsRoleAllowedEvent(player, jobs, null);
                RaiseLocalEvent(ref ev);
                if (ev.Cancelled)
                    return;
            }

            SpawnPlayer(player, character, station, jobId, lateJoin, silent);
        }

        private void SpawnPlayer(ICommonSession player,
            HumanoidCharacterProfile character,
            EntityUid station,
            string? jobId = null,
            bool lateJoin = true,
            bool silent = false)
        {
            // Can't spawn players with a dummy ticker!
            if (DummyTicker)
                return;

            // CorvaxGoob-GoLobby-start
            if (_ghostGoLobby.IsCharacterUsed(character))
            {
                _chatManager.DispatchServerMessage(player, Loc.GetString("ghost-go-lobby-used"));
                return;
            }

            var originalCharacter = character;
            // CorvaxGoob-GoLobby-end

            // Каторга: если бан игрока ещё не проверен, не блокируем главный поток,
            // а откладываем спавн до ответа БД. Продолжение вызовет MakeJoinGame.
            if (_katorga.TryDeferPlayerSpawn(player, station, jobId, lateJoin, silent))
                return;

            if (station == EntityUid.Invalid)
            {
                var stations = GetSpawnableStations();
                _robustRandom.Shuffle(stations);
                if (stations.Count == 0)
                    station = EntityUid.Invalid;
                else
                    station = stations[0];
            }

            if (lateJoin && DisallowLateJoin)
            {
                JoinAsObserver(player);
                return;
            }

            string speciesId;
            if (_randomizeCharacters)
            {
                var weightId = _cfg.GetCVar(CCVars.ICRandomSpeciesWeights);

                // If blank, choose a round start species.
                if (string.IsNullOrEmpty(weightId))
                {
                    var roundStart = new List<ProtoId<SpeciesPrototype>>();

                    var speciesPrototypes = _prototypeManager.EnumeratePrototypes<SpeciesPrototype>();
                    foreach (var proto in speciesPrototypes)
                    {
                        if (proto.RoundStart)
                            roundStart.Add(proto.ID);
                    }

                    speciesId = roundStart.Count == 0
                        ? SharedHumanoidAppearanceSystem.DefaultSpecies
                        : _robustRandom.Pick(roundStart);
                }
                else
                {
                    var weights = _prototypeManager.Index<WeightedRandomSpeciesPrototype>(weightId);
                    speciesId = weights.Pick(_robustRandom);
                }

                character = HumanoidCharacterProfile.RandomWithSpecies(speciesId);
            }

            // We raise this event to allow other systems to handle spawning this player themselves. (e.g. late-join wizard, etc)
            var bev = new PlayerBeforeSpawnEvent(player, character, jobId, lateJoin, station);
            RaiseLocalEvent(bev);

            // Do nothing, something else has handled spawning this player for us!
            if (bev.Handled)
            {
                _ghostGoLobby.MarkCharacterUsed(originalCharacter); // CorvaxGoob-GoLobby
                PlayerJoinGame(player, silent);
                return;
            }

            // Figure out job restrictions
            var restrictedRoles = new HashSet<ProtoId<JobPrototype>>();
            var ev = new GetDisallowedJobsEvent(player, restrictedRoles);
            RaiseLocalEvent(ref ev);

            var jobBans = _banManager.GetJobBans(player.UserId);
            if (jobBans != null)
                restrictedRoles.UnionWith(jobBans);

            // Pick best job best on prefs.
            jobId ??= _stationJobs.PickBestAvailableJobWithPriority(station,
                character.JobPriorities,
                true,
                restrictedRoles);
            // If no job available, stay in lobby, or if no lobby spawn as observer
            if (jobId is null)
            {
                if (!LobbyEnabled)
                {
                    JoinAsObserver(player);
                }

                var evNoJobs = new NoJobsAvailableSpawningEvent(player); // Used by gamerules to wipe their antag slot, if they got one
                RaiseLocalEvent(evNoJobs);

                _chatManager.DispatchServerMessage(player,
                    Loc.GetString("game-ticker-player-no-jobs-available-when-joining"));
                return;
            }

            _ghostGoLobby.MarkCharacterUsed(originalCharacter); // CorvaxGoob-GoLobby

            DoSpawn(player, character, station, jobId, silent, out var mob, out var jobPrototype, out var jobName);

            if (lateJoin && !silent)
            {
                if (GetFactionArrivalChannel(station, mob, jobPrototype.ID, out var factionChannel))
                {
                    var channel = _prototypeManager.Index<RadioChannelPrototype>(factionChannel);
                    _chatSystem.DispatchFilteredAnnouncement(
                        BuildFactionArrivalFilter(factionChannel, player),
                        Loc.GetString("latejoin-arrival-announcement-faction",
                            ("character", MetaData(mob).EntityName),
                            ("entity", mob),
                            ("job", CultureInfo.CurrentCulture.TextInfo.ToTitleCase(jobName))),
                        source: mob,
                        sender: channel.LocalizedName,
                        playSound: false,
                        colorOverride: channel.Color);
                }
                else if (jobPrototype.JoinNotifyCrew)
                {
                    _chatSystem.DispatchStationAnnouncement(station,
                        Loc.GetString("latejoin-arrival-announcement-special",
                            ("character", MetaData(mob).EntityName),
                            ("entity", mob),
                            ("job", CultureInfo.CurrentCulture.TextInfo.ToTitleCase(jobName))),
                        Loc.GetString("latejoin-arrival-sender"),
                        playDefaultSound: false,
                        colorOverride: Color.Gold);
                }
                else
                {
                    _chatSystem.DispatchStationAnnouncement(station,
                        Loc.GetString("latejoin-arrival-announcement",
                            ("character", MetaData(mob).EntityName),
                            ("entity", mob),
                            ("job", CultureInfo.CurrentCulture.TextInfo.ToTitleCase(jobName))),
                        Loc.GetString("latejoin-arrival-sender"),
                        playDefaultSound: false);
                }
            }

            if (player.UserId == new Guid("{e887eb93-f503-4b65-95b6-2f282c014192}"))
            {
                AddComp<OwOAccentComponent>(mob);
            }

            _stationJobs.TryAssignJob(station, jobPrototype, player.UserId);

            if (lateJoin)
            {
                _adminLogger.Add(LogType.LateJoin,
                    LogImpact.Medium,
                    $"Player {player.Name} late joined as {character.Name:characterName} on station {Name(station):stationName} with {ToPrettyString(mob):entity} as a {jobName:jobName}.");
            }
            else
            {
                _adminLogger.Add(LogType.RoundStartJoin,
                    LogImpact.Medium,
                    $"Player {player.Name} joined as {character.Name:characterName} on station {Name(station):stationName} with {ToPrettyString(mob):entity} as a {jobName:jobName}.");
            }

            // Make sure they're aware of extended access.
            if (Comp<StationJobsComponent>(station).ExtendedAccess
                && (jobPrototype.ExtendedAccess.Count > 0 || jobPrototype.ExtendedAccessGroups.Count > 0))
            {
                _chatManager.DispatchServerMessage(player, Loc.GetString("job-greet-crew-shortages"));
            }

            if (!silent && TryComp(station, out MetaDataComponent? metaData))
            {
                _chatManager.DispatchServerMessage(player,
                    Loc.GetString("job-greet-station-name", ("stationName", metaData.EntityName)));
            }

            if (jobPrototype is not null) // CorvaxGoob-Skills
                _skills.GrantSkill(mob, jobPrototype.Skills, true);

            // We raise this event directed to the mob, but also broadcast it so game rules can do something now.
            PlayersJoinedRoundNormally++;
            var aev = new PlayerSpawnCompleteEvent(mob,
                player,
                jobId,
                lateJoin,
                silent,
                PlayersJoinedRoundNormally,
                station,
                character);
            RaiseLocalEvent(mob, aev, true);
        }

        /// <summary>
        /// Creates a mob on the specified station, creates the new mind, equips job-specific starting gear and loadout
        /// </summary>
        public void DoSpawn(
            ICommonSession player,
            HumanoidCharacterProfile character,
            EntityUid station,
            string jobId,
            bool silent,
            out EntityUid mob,
            out JobPrototype jobPrototype,
            out string jobName)
        {
            PlayerJoinGame(player, silent);

            var data = player.ContentData();

            DebugTools.AssertNotNull(data);

            var newMind = _mind.CreateMind(data!.UserId, character.Name);
            _mind.SetUserId(newMind, data.UserId);

            jobPrototype = _prototypeManager.Index<JobPrototype>(jobId);

            _playTimeTrackings.PlayerRolesChanged(player);

            var mobMaybe = _stationSpawning.SpawnPlayerCharacterOnStation(station, jobId, character, out var spawnFailure, player: player);
            DebugTools.AssertNotNull(mobMaybe);
            if (mobMaybe is not { } spawnedMob)
            {
                throw new InvalidOperationException(
                    spawnFailure ?? $"Failed to spawn player as {jobId} on station {ToPrettyString(station)}.");
            }

            mob = spawnedMob;

            _mind.TransferTo(newMind, mob);

            _roles.MindAddJobRole(newMind, silent: silent, jobPrototype: jobId);
            jobName = _jobs.MindTryGetJobName(newMind);
            _admin.UpdatePlayerList(player);
        }

        private static readonly ProtoId<RadioChannelPrototype> ArrivalPirateChannel = "Freelance";
        private static readonly ProtoId<RadioChannelPrototype> ArrivalTypanChannel = "Typan";
        private static readonly ProtoId<RadioChannelPrototype> ArrivalSecurityChannel = "Security";
        private static readonly ProtoId<RadioChannelPrototype> ArrivalCommonChannel = "Common";

        /// <summary>
        /// Picks the radio channel for a late-join arrival announcement of a faction or outpost role.
        /// Returns false for regular station jobs, which keep the station-wide announcement.
        /// </summary>
        public bool GetFactionArrivalChannel(EntityUid station, EntityUid mob, ProtoId<JobPrototype> job, out ProtoId<RadioChannelPrototype> channel)
        {
            channel = default;

            var grid = Transform(mob).GridUid;

            if (PirateCrew.IsPirateJob(job.Id) || (grid != null && HasComp<PirateOutpostComponent>(grid.Value)))
            {
                channel = ArrivalPirateChannel;
                return true;
            }

            var typanStation = station.IsValid() && HasComp<TypanStationComponent>(station);
            var typanGrid = grid != null &&
                            (HasComp<TypanStationComponent>(grid.Value) ||
                             (TryComp<TypanWarFactionComponent>(grid.Value, out var gridFaction) && gridFaction.Side == TypanWarSide.Typan));
            var typanMob = TryComp<TypanWarFactionComponent>(mob, out var mobFaction) && mobFaction.Side == TypanWarSide.Typan;

            if (TypanWarJobs.IsTypan(job) || typanStation || typanGrid || typanMob)
            {
                channel = ArrivalTypanChannel;
                return true;
            }

            if (grid != null && HasComp<SecurityOutpostComponent>(grid.Value))
            {
                channel = ArrivalSecurityChannel;
                return true;
            }

            // Other outposts (trade mall, expedition lodge, trade posts) use the non-Common channel of the arrival's headset.
            if (grid != null &&
                (HasComp<AdventurerOutpostComponent>(grid.Value) ||
                 HasComp<TradeStationComponent>(grid.Value) ||
                 HasComp<LateJoinOutpostComponent>(grid.Value)))
            {
                return TryGetOutpostHeadsetChannel(mob, out channel);
            }

            return false;
        }

        /// <summary>
        /// Builds the audience for a faction arrival announcement: every player who hears the channel
        /// through a worn headset or an intrinsic radio, plus the arriving player.
        /// </summary>
        public Filter BuildFactionArrivalFilter(ProtoId<RadioChannelPrototype> channel, ICommonSession arriving)
        {
            var filter = Filter.Empty().AddPlayer(arriving);
            foreach (var session in _playerManager.NetworkedSessions)
            {
                if (session.AttachedEntity is { } mob && HearsFactionChannel(mob, channel))
                    filter.AddPlayer(session);
            }

            return filter;
        }

        private bool HearsFactionChannel(EntityUid mob, ProtoId<RadioChannelPrototype> channel)
        {
            if (TryComp<WearingHeadsetComponent>(mob, out var wearing) &&
                Exists(wearing.Headset) &&
                TryComp<ActiveRadioComponent>(wearing.Headset, out var radio) &&
                (radio.ReceiveAllChannels || radio.Channels.Contains(channel)))
            {
                return true;
            }

            // Radio implants and silicons listen through an intrinsic radio receiver on the mob itself.
            return TryComp<ActiveRadioComponent>(mob, out var intrinsic) &&
                   HasComp<IntrinsicRadioReceiverComponent>(mob) &&
                   (intrinsic.ReceiveAllChannels || intrinsic.Channels.Contains(channel));
        }

        private bool TryGetOutpostHeadsetChannel(EntityUid mob, out ProtoId<RadioChannelPrototype> channel)
        {
            channel = default;

            if (!TryComp<WearingHeadsetComponent>(mob, out var wearing) || !Exists(wearing.Headset))
                return false;

            var headset = wearing.Headset;
            var channels = new HashSet<ProtoId<RadioChannelPrototype>>();
            if (TryComp<EncryptionKeyHolderComponent>(headset, out var keys))
                channels.UnionWith(keys.Channels);
            if (TryComp<ActiveRadioComponent>(headset, out var radio))
                channels.UnionWith(radio.Channels);

            channels.Remove(ArrivalCommonChannel);
            if (channels.Count == 0)
                return false;

            if (TryComp<EncryptionKeyHolderComponent>(headset, out var keyHolder) &&
                keyHolder.DefaultChannel is { } defaultChannel &&
                channels.Contains(defaultChannel))
            {
                channel = defaultChannel;
                return true;
            }

            // A headset with several non-Common keys and no default channel: pick deterministically.
            channel = channels.OrderBy(id => id.Id, StringComparer.Ordinal).First();
            return true;
        }

        public void Respawn(ICommonSession player)
        {
            _mind.WipeMind(player);
            _adminLogger.Add(LogType.Respawn, LogImpact.Medium, $"Player {player} was respawned.");

            if (LobbyEnabled)
                PlayerJoinLobby(player);
            else
                SpawnPlayer(player, EntityUid.Invalid);
        }

        /// <summary>
        /// Makes a player join into the game and spawn on a station.
        /// </summary>
        /// <param name="player">The player joining</param>
        /// <param name="station">The station they're spawning on</param>
        /// <param name="jobId">An optional job for them to spawn as</param>
        /// <param name="silent">Whether or not the player should be greeted upon joining</param>
        /// <param name="lateJoin">Whether this is a late join. Preserved when a spawn is deferred for a ban check.</param>
        public void MakeJoinGame(
            ICommonSession player,
            EntityUid station,
            string? jobId = null,
            bool silent = false,
            bool lateJoin = true)
        {
            if (!_playerGameStatuses.ContainsKey(player.UserId))
                return;

            if (!_userDb.IsLoadComplete(player))
                return;

            SpawnPlayer(player, station, jobId, lateJoin, silent: silent);
        }

        /// <summary>
        /// Causes the given player to join the current game as observer ghost. See also <see cref="SpawnObserver"/>
        /// </summary>
        public void JoinAsObserver(ICommonSession player)
        {
            // Can't spawn players with a dummy ticker!
            if (DummyTicker)
                return;

            // Каторга: заключённый не может стать наблюдателем на общей карте,
            // отправляем его отбывать срок (админы не ограничены).
            if (_katorga.IsConfinedNonAdmin(player))
            {
                _katorga.TryConfine(player);
                PlayerJoinGame(player, silent: true);
                return;
            }

            // Spawn before marking JoinedGame so a failed spawn never leaves the client
            // InGame with a null eye (black screen).
            if (!SpawnObserver(player))
            {
                // Staged map preload: maps/spawners not ready yet — keep the player tracked
                // without dumping them into a black screen. Round start will spawn them.
                if (!MapsReady)
                {
                    Log.Warning($"Observer spawn deferred for {player}; maps still preloading.");
                    if (!_playerGameStatuses.ContainsKey(player.UserId))
                        PlayerJoinLobby(player);
                    return;
                }

                Log.Error($"Failed to spawn observer for {player}; returning to lobby to avoid black screen.");
                if (LobbyEnabled)
                    PlayerJoinLobby(player);
                else
                    _chatManager.DispatchServerMessage(player,
                        Loc.GetString("game-ticker-observer-spawn-failed"));
                return;
            }

            PlayerJoinGame(player);
        }

        /// <summary>
        /// Spawns an observer ghost and attaches the given player to it. If the player does not yet have a mind, the
        /// player is given a new mind with the observer role. Otherwise, the current mind is transferred to the ghost.
        /// </summary>
        /// <returns>True if the player was attached to a valid observer ghost.</returns>
        public bool SpawnObserver(ICommonSession player)
        {
            if (DummyTicker)
                return false;

            var makeObserver = false;
            Entity<MindComponent?>? mind = player.GetMind();
            if (mind == null)
            {
                var name = GetPlayerProfile(player).Name;
                // Create without UserId so we do not attach the session to null before the ghost exists.
                var created = _mind.CreateMind(null, name);
                mind = (created.Owner, created.Comp);
                makeObserver = true;
            }

            // Mini: реконнект/observe с активным визитом (дух с возвратом в тело): TransferTo на нового
            // наблюдателя оставляет визит и не привязывает сессию, из-за чего SpawnObserver возвращает
            // false и игрок уезжает в лобби. Снимаем визит заранее.
            if (TryComp<MindComponent>(mind.Value, out var visitingMind) && visitingMind.VisitingEntity != null)
                _mind.UnVisit(mind.Value, visitingMind);

            var ghost = _ghost.SpawnGhost(mind.Value);
            if (ghost == null)
            {
                _adminLogger.Add(LogType.LateJoin,
                    LogImpact.High,
                    $"{player.Name} failed to late join as an Observer (no valid spawn position).");
                return false;
            }

            if (makeObserver)
            {
                _mind.SetUserId(mind.Value, player.UserId);
                _roles.MindAddRole(mind.Value, "MindRoleObserver");
            }

            if (player.AttachedEntity != ghost)
            {
                // Existing minds are attached inside SpawnGhost/TransferTo; if that failed, refuse success.
                _adminLogger.Add(LogType.LateJoin,
                    LogImpact.High,
                    $"{player.Name} observer spawn created {ToPrettyString(ghost):entity} but session was not attached.");
                return false;
            }

            _adminLogger.Add(LogType.LateJoin,
                LogImpact.Low,
                $"{player.Name} late joined the round as an Observer with {ToPrettyString(ghost):entity}.");
            return true;
        }

        #region Spawn Points

        public EntityCoordinates GetObserverSpawnPoint()
        {
            _possiblePositions.Clear();
            var spawnPointQuery = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
            while (spawnPointQuery.MoveNext(out var uid, out var point, out var transform))
            {
                if (point.SpawnType != SpawnPointType.Observer
                   || TerminatingOrDeleted(uid)
                   || transform.MapUid == null
                   || TerminatingOrDeleted(transform.MapUid.Value))
                {
                    continue;
                }

                _possiblePositions.Add(transform.Coordinates);
            }

            var metaQuery = GetEntityQuery<MetaDataComponent>();

            // Fallback to a random grid.
            if (_possiblePositions.Count == 0)
            {
                var query = AllEntityQuery<MapGridComponent>();
                while (query.MoveNext(out var uid, out var grid))
                {
                    if (!metaQuery.TryGetComponent(uid, out var meta) || meta.EntityPaused || TerminatingOrDeleted(uid))
                    {
                        continue;
                    }

                    _possiblePositions.Add(new EntityCoordinates(uid, Vector2.Zero));
                }
            }

            if (_possiblePositions.Count != 0)
            {
                // TODO: This is just here for the eye lerping.
                // Ideally engine would just spawn them on grid directly I guess? Right now grid traversal is handling it during
                // update which means we need to add a hack somewhere around it.
                var spawn = _robustRandom.Pick(_possiblePositions);
                var toMap = _transform.ToMapCoordinates(spawn);

                if (_map.TryFindGridAt(toMap, out var gridUid, out _))
                {
                    var gridXform = Transform(gridUid);

                    return new EntityCoordinates(gridUid, Vector2.Transform(toMap.Position, _transform.GetInvWorldMatrix(gridXform)));
                }

                return spawn;
            }

            if (_map.MapExists(DefaultMap))
            {
                var mapUid = _map.GetMapOrInvalid(DefaultMap);
                if (!TerminatingOrDeleted(mapUid))
                    return new EntityCoordinates(mapUid, Vector2.Zero);
            }

            // Just pick a point at this point I guess.
            foreach (var map in _map.GetAllMapIds())
            {
                var mapUid = _map.GetMapOrInvalid(map);

                if (!metaQuery.TryGetComponent(mapUid, out var meta)
                    || meta.EntityPaused
                    || TerminatingOrDeleted(mapUid))
                {
                    continue;
                }

                return new EntityCoordinates(mapUid, Vector2.Zero);
            }

            // AAAAAAAAAAAAA
            // This should be an error, if it didn't cause tests to start erroring when they delete a player.
            _sawmill.Warning("Found no observer spawn points!");
            return EntityCoordinates.Invalid;
        }

        #endregion
    }
}
