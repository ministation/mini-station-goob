// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.SecurityBounty;
using Robust.Client.UserInterface;

namespace Content.Client._Mini.SecurityBounty;

public sealed class SecurityBountyBoardBoundUserInterface : BoundUserInterface
{
    private SecurityBountyBoardWindow? _window;

    public SecurityBountyBoardBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<SecurityBountyBoardWindow>();
        _window.OnSelect += id => SendMessage(new SecurityBountySelectMessage(id));
        _window.OnRedeem += id => SendMessage(new SecurityBountyRedeemMessage(id));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SecurityBountyBoardState cast)
            _window?.UpdateState(cast);
    }
}
