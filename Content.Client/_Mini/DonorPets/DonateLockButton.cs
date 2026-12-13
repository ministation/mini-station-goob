// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Client.Lobby.UI.Roles;
using Content.Shared._Mini.MiniCCVars;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Timing;

namespace Content.Client._Mini.DonorPets;

/// <summary>
/// Locked pet slot: a padlock instead of the select button, and a donate button on hover.
/// </summary>
public sealed class DonateLockButton : Control
{
    private readonly RoleLockIcon _lockIcon;
    private readonly Button _donateButton;
    private readonly IUserInterfaceManager _ui;
    private readonly IUriOpener _uriOpener;
    private readonly IConfigurationManager _cfg;

    public DonateLockButton(Vector2 size)
    {
        _ui = IoCManager.Resolve<IUserInterfaceManager>();
        _uriOpener = IoCManager.Resolve<IUriOpener>();
        _cfg = IoCManager.Resolve<IConfigurationManager>();

        MinSize = size;
        MaxSize = size;
        MouseFilter = MouseFilterMode.Pass;

        // The whole button slot is the hover target, not just the padlock pixels.
        OnMouseEntered += _ => ShowDonateButton();

        _lockIcon = new RoleLockIcon(MathF.Min(size.X, size.Y) - 8f)
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };

        var lockLayer = new CenterContainer();
        lockLayer.AddChild(_lockIcon);
        AddChild(lockLayer);

        _donateButton = new Button
        {
            Text = Loc.GetString("donor-pet-support-project"),
            Visible = false,
            MinSize = size,
            MaxSize = size,
        };
        _donateButton.OnPressed += _ =>
        {
            var url = _cfg.GetCVar(MiniCCVars.InfoLinksDonate);
            if (!string.IsNullOrWhiteSpace(url))
                _uriOpener.OpenUri(url);
        };
        AddChild(_donateButton);
    }

    private void ShowDonateButton()
    {
        _lockIcon.Visible = false;
        _donateButton.Visible = true;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!_donateButton.Visible)
            return;

        // The cursor crosses from the padlock to the button, so check the whole slot.
        if (GlobalRect.Contains(_ui.MousePositionScaled.Position))
            return;

        _donateButton.Visible = false;
        _lockIcon.Visible = true;
    }
}
