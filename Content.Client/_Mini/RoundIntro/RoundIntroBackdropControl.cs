// SPDX-FileCopyrightText: 2026 cryals (Arcane)
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Mini.RoundIntro;

/// <summary>
///     Draws the dark `#020305` backdrop (Layer 0), antagonist figure edge-fade mask (Layer 1),
///     or crisp horizontal role ribbon with soft vertical spill and floor contact shadow (Layer 2).
/// </summary>
public sealed partial class RoundIntroBackdropControl : Control
{
    private static readonly ProtoId<ShaderPrototype> ShaderId = "MiniRoundIntroBackdrop";

    [Dependency] private IPrototypeManager _prototypes = default!;

    private ShaderInstance? _shader;

    public float Layer { get; set; }
    public float BackdropAlpha { get; set; }
    public Color BeamColor { get; set; } = Color.White;
    public Color BeamCenterColor { get; set; } = Color.White;
    public float BeamExpand { get; set; }
    public float BeamIntensity { get; set; }
    public float BeamCenterY { get; set; } = 0.5725f;
    public float BeamHalfHeight { get; set; } = 0.1125f;
    public float ShadowAlpha { get; set; }
    public float ShadowCenterY { get; set; } = 0.702f;
    public float ShaderTime { get; set; }

    public RoundIntroBackdropControl()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Ignore;
    }

    public void DisposeShader()
    {
        _shader?.Dispose();
        _shader = null;
    }

    [Obsolete("Use DisposeResources")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            DisposeShader();

        base.Dispose(disposing);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (BackdropAlpha <= 0.001f)
            return;

        var isRibbonLayer = Layer >= 1.5f;
        if (isRibbonLayer && ShadowAlpha <= 0.001f && (BeamIntensity <= 0.001f || BeamExpand <= 0.001f))
            return;

        if (!_prototypes.HasIndex(ShaderId))
        {
            if (Layer < 0.5f)
                handle.DrawRect(PixelSizeBox, Color.FromHex("#020305").WithAlpha(Math.Clamp(BackdropAlpha, 0f, 1f)));
            return;
        }

        _shader ??= _prototypes.Index(ShaderId).InstanceUnique();
        _shader.SetParameter("uLayer", Layer);
        _shader.SetParameter("uBackdropAlpha", Math.Clamp(BackdropAlpha, 0f, 1f));
        _shader.SetParameter("uBeamColor", new Vector3(BeamColor.R, BeamColor.G, BeamColor.B));
        _shader.SetParameter("uBeamCenterColor", new Vector3(BeamCenterColor.R, BeamCenterColor.G, BeamCenterColor.B));
        _shader.SetParameter("uBeamExpand", Math.Clamp(BeamExpand, 0f, 1f));
        _shader.SetParameter("uBeamIntensity", Math.Max(0f, BeamIntensity));
        _shader.SetParameter("uBeamCenterY", Math.Clamp(BeamCenterY, 0.05f, 0.95f));
        _shader.SetParameter("uBeamHalfHeight", Math.Clamp(BeamHalfHeight, 0.04f, 0.45f));
        _shader.SetParameter("uShadowAlpha", Math.Clamp(ShadowAlpha, 0f, 1f));
        _shader.SetParameter("uShadowCenterY", Math.Clamp(ShadowCenterY, 0.05f, 0.95f));
        _shader.SetParameter("uTime", Math.Max(0f, ShaderTime));
        _shader.SetParameter("uResolutionY", Math.Max(1f, PixelSize.Y));

        handle.UseShader(_shader);
        handle.DrawTextureRect(Texture.White, PixelSizeBox);
        handle.UseShader(null);
    }
}
