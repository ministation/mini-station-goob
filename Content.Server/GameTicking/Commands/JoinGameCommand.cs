// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration.Managers;
using Content.Server._Mini.Latejoin;
using Content.Server.Spawners.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking.Commands
{
    [AnyCommand]
    sealed class JoinGameCommand : IConsoleCommand
    {
        [Dependency] private readonly IEntityManager _entManager = default!;
        [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
        [Dependency] private readonly IAdminManager _adminManager = default!;
        [Dependency] private readonly IConfigurationManager _cfg = default!;
        [Dependency] private readonly ILogManager _logManager = default!;

        private readonly ISawmill _sawmill;

        public string Command => "joingame";
        public string Description => "";
        public string Help => "";

        public JoinGameCommand()
        {
            IoCManager.InjectDependencies(this);

            _sawmill = _logManager.GetSawmill("security");
        }

        public void Execute(IConsoleShell shell, string argStr, string[] args)
        {
            if (args.Length != 2)
            {
                shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
                return;
            }

            var player = shell.Player;

            if (player == null)
            {
                return;
            }

            var ticker = _entManager.System<GameTicker>();
            var stationJobs = _entManager.System<StationJobsSystem>();

            if (ticker.PlayerGameStatuses.TryGetValue(player.UserId, out var status) && status == PlayerGameStatus.JoinedGame)
            {
                _sawmill.Info($"{player.Name} ({player.UserId}) attempted to latejoin while in-game.");
                shell.WriteError($"{player.Name} is not in the lobby. This incident will be reported.");
                return;
            }

            if (ticker.RunLevel == GameRunLevel.PreRoundLobby)
            {
                shell.WriteLine("Round has not started.");
                return;
            }
            else if (ticker.RunLevel == GameRunLevel.InRound)
            {
                string id = args[0];

                if (!int.TryParse(args[1], out var sid))
                {
                    shell.WriteError(Loc.GetString("shell-argument-must-be-number"));
                }

                var station = _entManager.GetEntity(new NetEntity(sid));
                var jobPrototype = _prototypeManager.Index<JobPrototype>(id);
                var spawns = _entManager.System<LateJoinSpawnSystem>();
                spawns.Clear(player.UserId);

                var spawnStation = station;
                if (_entManager.TryGetComponent<LateJoinOutpostComponent>(station, out var outpost))
                {
                    if (!outpost.Jobs.Contains(jobPrototype))
                    {
                        shell.WriteLine($"{jobPrototype.LocalizedName} is not available at this outpost.");
                        return;
                    }

                    if (!_entManager.TryGetComponent<StationMemberComponent>(station, out var member) ||
                        !_entManager.TryGetComponent<StationJobsComponent>(member.Station, out var owningJobs))
                    {
                        shell.WriteLine($"{jobPrototype.LocalizedName} has no available slots.");
                        return;
                    }

                    if (!stationJobs.TryGetJobSlot(member.Station, jobPrototype, out var slots, owningJobs))
                    {
                        // Outpost-only jobs (for example pirates) are not on the station's job list;
                        // their slots live on the outpost and are consumed right here.
                        if (!stationJobs.TryConsumeOutpostJobSlot(station, jobPrototype.ID, outpost))
                        {
                            shell.WriteLine($"{jobPrototype.LocalizedName} has no available slots.");
                            return;
                        }
                    }
                    else if (slots == 0)
                    {
                        shell.WriteLine($"{jobPrototype.LocalizedName} has no available slots.");
                        return;
                    }

                    spawns.Set(player.UserId, station);
                    spawnStation = member.Station;
                }
                else
                {
                    if (stationJobs.IsOutpostOnlyJob(jobPrototype.ID))
                    {
                        shell.WriteLine($"{jobPrototype.LocalizedName} is not available at this station.");
                        return;
                    }

                    if (!_entManager.TryGetComponent<StationJobsComponent>(station, out var stationJobsComp) ||
                        !stationJobs.TryGetJobSlot(station, jobPrototype, out var slots, stationJobsComp) ||
                        slots == 0)
                    {
                        shell.WriteLine($"{jobPrototype.LocalizedName} has no available slots.");
                        return;
                    }

                    // The player picked the station itself, so the spawn must not be redirected to an outpost.
                    spawns.Set(player.UserId, EntityUid.Invalid);
                }

                if (_adminManager.IsAdmin(player) && _cfg.GetCVar(CCVars.AdminDeadminOnJoin))
                {
                    _adminManager.DeAdmin(player);
                }

                ticker.MakeJoinGame(player, spawnStation, id);
                return;
            }

            ticker.MakeJoinGame(player, EntityUid.Invalid);
        }
    }
}
