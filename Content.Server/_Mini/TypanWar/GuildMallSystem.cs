// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Chat.Managers;
using Content.Server.Spawners.Components;
using Content.Shared.Verbs;
using Robust.Server.Player;
using Robust.Shared.Timing;

namespace Content.Server._Mini.TypanWar;

[RegisterComponent]
public sealed partial class GuildMallManagerComponent : Component
{
}

[RegisterComponent]
public sealed partial class DeflectorGeneratorComponent : Component
{
    public bool Enabled = true;
    public TimeSpan NextAnnouncement;
}

public sealed class GuildMallSystem : EntitySystem
{
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SectorDeflectorPowerSystem _power = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DeflectorGeneratorComponent, GetVerbsEvent<Verb>>(OnVerbs);
    }

    private void OnVerbs(Entity<DeflectorGeneratorComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract ||
            !HasComp<GuildMallManagerComponent>(user) || !Transform(ent).Anchored ||
            Transform(ent).GridUid is not { } grid || !HasComp<AdventurerOutpostComponent>(grid) ||
            Transform(user).GridUid != grid || !TryComp<SectorDeflectorComponent>(grid, out var shield))
            return;

        var enabled = ent.Comp.Enabled;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(enabled ? "mall-shield-off" : "mall-shield-on"),
            Act = () =>
            {
                ent.Comp.Enabled = !enabled;
                Announce(grid, _power.TryPower(grid, shield) ? "mall-shield-active" : "mall-shield-inactive");
            },
        });

        foreach (var key in new[] { "mall-meeting", "mall-evacuation", "mall-clear" })
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString(key),
                Disabled = _timing.CurTime < ent.Comp.NextAnnouncement,
                Act = () =>
                {
                    if (_timing.CurTime < ent.Comp.NextAnnouncement)
                        return;

                    ent.Comp.NextAnnouncement = _timing.CurTime + TimeSpan.FromSeconds(15);
                    Announce(grid, key);
                },
            });
        }
    }

    private void Announce(EntityUid grid, string key)
    {
        var message = Loc.GetString("mall-announcement", ("message", Loc.GetString(key)));
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } mob && Transform(mob).GridUid == grid)
                _chat.DispatchServerMessage(session, message);
        }
    }
}
