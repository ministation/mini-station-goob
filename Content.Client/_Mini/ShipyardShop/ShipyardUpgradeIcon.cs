// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Numerics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Control;

namespace Content.Client._Mini.ShipyardShop;

/// <summary>Small upgrade icons shared by the shipyard Dock tab and the lobby shop upgrades tab.</summary>
public static class ShipyardUpgradeIcon
{
    private static readonly Vector2 IconSize = new(32, 32);
    private static readonly ResPath ThrusterRsi = new("/Textures/Structures/Shuttles/thruster.rsi");
    private static readonly ResPath TurretRsi = new("/Textures/_Mini/Structures/Shuttles/turrets.rsi");
    private const string ShieldTexture = "/Textures/_Mini/Interface/Shipyard/DeflectorField.png";

    /// <summary>Deflector field ring shown next to the shield upgrade.</summary>
    public static Control CreateShield()
    {
        var slot = CreateSlot();
        var cache = IoCManager.Resolve<IResourceCache>();
        if (cache.TryGetResource<TextureResource>(ShieldTexture, out var texture))
        {
            slot.AddChild(new TextureRect
            {
                Texture = texture.Texture,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                HorizontalAlignment = HAlignment.Stretch,
                VerticalAlignment = VAlignment.Stretch,
            });
        }

        return slot;
    }

    /// <summary>Thruster body, tier glow and animated exhaust of the given engine tier (1 to 3).</summary>
    public static Control CreateEngine(int tier)
    {
        tier = Math.Clamp(tier, 1, 3);
        var slot = CreateSlot();
        AddLayer(slot, ThrusterRsi, $"mini-body-{tier}");
        AddLayer(slot, ThrusterRsi, $"mini-tier-{tier}");
        AddLayer(slot, ThrusterRsi, $"mini-jet-{tier}");
        return slot;
    }

    /// <summary>Turret head sprite for the given armament tier (1 to 3).</summary>
    public static Control CreateArmament(int tier)
    {
        tier = Math.Clamp(tier, 1, 3);
        var slot = CreateSlot();
        AddLayer(slot, TurretRsi, tier > 1 ? $"machinegun-{tier}" : "machinegun");
        return slot;
    }

    private static Control CreateSlot() => new Control
    {
        MinSize = IconSize,
        MaxSize = IconSize,
        VerticalAlignment = VAlignment.Center,
    };

    private static void AddLayer(Control slot, ResPath rsi, string state)
    {
        var layer = new AnimatedTextureRect
        {
            HorizontalAlignment = HAlignment.Stretch,
            VerticalAlignment = VAlignment.Stretch,
        };
        layer.DisplayRect.Stretch = TextureRect.StretchMode.KeepAspectCentered;
        layer.SetFromSpriteSpecifier(new SpriteSpecifier.Rsi(rsi, state));
        slot.AddChild(layer);
    }
}
