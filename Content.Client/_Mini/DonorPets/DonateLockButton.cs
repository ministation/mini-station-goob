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
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._Mini.DonorPets;

/// <summary>
/// Locked pet action: a regular button with the padlock centered in it; hovering swaps the padlock for the donate label.
/// </summary>
public sealed class DonateLockButton : Button
{
    private readonly RoleLockIcon _lockIcon;
    private readonly Label _donateLabel;
    private readonly IUserInterfaceManager _ui;
    private readonly IUriOpener _uriOpener;
    private readonly IConfigurationManager _cfg;
    private bool _hovered;

    public DonateLockButton(Vector2 size)
    {
        _ui = IoCManager.Resolve<IUserInterfaceManager>();
        _uriOpener = IoCManager.Resolve<IUriOpener>();
        _cfg = IoCManager.Resolve<IConfigurationManager>();

        MinSize = size;
        MaxSize = size;
        Label.Visible = false;

        // Button растягивает ребёнка на весь content box, поэтому CenterContainer тоже надо
        // явно центрировать: со Stretch он сначала сдвигает замочек сам, а потом Button сдвигает его ещё раз.
        var content = new CenterContainer
        {
            MouseFilter = MouseFilterMode.Ignore,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };

        _lockIcon = new RoleLockIcon(MathF.Min(size.X, size.Y) - 8f)
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
        content.AddChild(_lockIcon);

        _donateLabel = new Label
        {
            Text = Loc.GetString("donor-pet-support-project"),
            Modulate = Color.White,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            Visible = false,
            MouseFilter = MouseFilterMode.Ignore,
        };
        content.AddChild(_donateLabel);
        AddChild(content);

        OnMouseEntered += _ => SetHovered(true);
        OnPressed += _ =>
        {
            var url = _cfg.GetCVar(MiniCCVars.InfoLinksDonate);
            if (!string.IsNullOrWhiteSpace(url))
                _uriOpener.OpenUri(url);
        };
    }

    private void SetHovered(bool hovered)
    {
        if (_hovered == hovered)
            return;

        _hovered = hovered;
        _lockIcon.Visible = !hovered;
        _donateLabel.Visible = hovered;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_hovered && !GlobalRect.Contains(_ui.MousePositionScaled.Position))
            SetHovered(false);
    }
}
