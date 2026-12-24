// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.TypanWar;
using Robust.Client.UserInterface;

namespace Content.Client._Mini.TypanWar;

public sealed class GuildMallConsoleBoundUserInterface : BoundUserInterface
{
    private GuildMallConsoleWindow? _window;

    public GuildMallConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<GuildMallConsoleWindow>();
        _window.ToggleShieldRequested += () => SendMessage(new GuildMallToggleShieldMessage());
        _window.SetLevelRequested += level => SendMessage(new GuildMallSetLevelMessage(level));
        _window.AnnounceRequested += (template, custom) => SendMessage(new GuildMallAnnounceMessage(template, custom));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is GuildMallConsoleState cast)
            _window?.UpdateState(cast);
    }
}
