// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Shared._Mini.TypanWar;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Mini.TypanWar;

public sealed class SectorDeflectorConsoleWindow : DefaultWindow
{
    private readonly Label _side = new();
    private readonly Label _status = new();
    private readonly Label _charge = new();
    private readonly Label _health = new();
    private readonly Label _recovery = new();
    private readonly Label _smes = new();
    private readonly Label _radius = new();
    private readonly Label _hits = new();
    private readonly Label _lastHit = new();
    private readonly Label _draw = new();

    public SectorDeflectorConsoleWindow()
    {
        Title = Loc.GetString("sector-deflector-console-title");
        MinSize = new Vector2(360, 270);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(12),
            SeparationOverride = 6,
        };
        box.AddChild(_side);
        box.AddChild(_status);
        box.AddChild(_health);
        box.AddChild(_recovery);
        box.AddChild(_charge);
        box.AddChild(_smes);
        box.AddChild(_radius);
        box.AddChild(_hits);
        box.AddChild(_lastHit);
        box.AddChild(_draw);
        Contents.AddChild(box);
    }

    public void UpdateState(SectorDeflectorConsoleState state)
    {
        var sideKey = state.Pirate ? "sector-deflector-console-side-pirate"
            : state.Typan ? "sector-deflector-console-side-typan"
            : "sector-deflector-console-side-nt";
        var side = Loc.GetString(sideKey);
        _side.Text = Loc.GetString("sector-deflector-console-side", ("side", side));
        _status.Text = Loc.GetString("sector-deflector-console-status",
            ("status", Loc.GetString(state.Active ? "sector-deflector-console-status-active"
                : state.Powered ? "sector-deflector-console-status-overloaded" : "sector-deflector-console-status-offline")));
        _health.Text = Loc.GetString("sector-deflector-console-health",
            ("health", $"{state.Health:0}"), ("max", $"{state.MaxHealth:0}"));
        _recovery.Text = Loc.GetString(state.RecoveryRemaining > 0f
                ? "sector-deflector-console-recovery" : "sector-deflector-console-recovery-time",
            ("seconds", $"{(state.RecoveryRemaining > 0f ? state.RecoveryRemaining : state.RecoveryTime):0}"));
        _charge.Text = Loc.GetString("sector-deflector-console-charge",
            ("charge", FormatEnergy(state.Charge)), ("capacity", FormatEnergy(state.Capacity)));
        _smes.Text = Loc.GetString("sector-deflector-console-smes", ("count", state.SmesCount));
        _radius.Text = Loc.GetString("sector-deflector-console-radius", ("radius", $"{state.Radius:0}"));
        _hits.Text = Loc.GetString("sector-deflector-console-hits", ("count", state.Hits));
        _lastHit.Visible = state.Hits > 0 && state.LastHitAge >= 0f;
        if (_lastHit.Visible)
            _lastHit.Text = Loc.GetString("sector-deflector-console-last-hit", ("seconds", $"{state.LastHitAge:0}"));
        _draw.Text = Loc.GetString("sector-deflector-console-draw", ("power", $"{state.PowerDraw / 1000f:0.#}"));
    }

    private static string FormatEnergy(float joules)
    {
        if (joules >= 1_000_000f)
            return Loc.GetString("sector-deflector-console-mj", ("value", $"{joules / 1_000_000f:0.00}"));

        return Loc.GetString("sector-deflector-console-kj", ("value", $"{joules / 1000f:0}"));
    }
}
