// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._TT.StationHandleJob;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Systems;

namespace Content.Server._Mini.Station;

public sealed class NtRescueSystem : EntitySystem
{
    [Dependency] private readonly CargoSystem _cargo = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly StationSystem _stations = default!;
    [Dependency] private readonly TTStationHandleJobSystem _jobs = default!;

    private const int Reward = 1500;
    private float _elapsed;

    public override void Update(float frameTime)
    {
        _elapsed += frameTime;
        if (_elapsed < 1f)
            return;

        _elapsed = 0f;
        var sites = EntityQueryEnumerator<NtRescueComponent>();
        while (sites.MoveNext(out var site))
        {
            // Treatment may happen before or after disembarking. Only count the original patients.
            for (var i = site.Patients.Count - 1; i >= 0; i--)
            {
                var patient = site.Patients[i];
                if (TerminatingOrDeleted(patient) || !_mobs.IsAlive(patient) ||
                    !TryComp<DamageableComponent>(patient, out var damage) || damage.TotalDamage > 5 ||
                    Transform(patient).GridUid is not { } grid ||
                    _stations.GetOwningStation(grid) is not { } station ||
                    !_jobs.IsWarNanotrasenStation(station) || _stations.GetLargestGrid(station) != grid ||
                    !TryComp<StationBankAccountComponent>(station, out var bank) ||
                    !_cargo.TryGetAccount((station, bank), "Medical", out _) ||
                    !_cargo.TryGetAccount((station, bank), "Cargo", out _))
                    continue;

                site.Patients.RemoveAt(i);
                _cargo.UpdateBankAccount((station, bank), Reward, "Medical");
                _cargo.UpdateBankAccount((station, bank), Reward, "Cargo");
                _chat.DispatchStationAnnouncement(station,
                    Loc.GetString("station-event-pole-seven-rescued", ("amount", Reward)), playDefaultSound: false);
            }
        }
    }
}
