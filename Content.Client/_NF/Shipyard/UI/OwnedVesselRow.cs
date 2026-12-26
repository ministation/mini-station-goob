// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Administration.UI.CustomControls;
using Content.Client._Mini.Payroll;
using Content.Client._Mini.ShipyardShop;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._NF.Shipyard.UI;

/// <summary>Row in the shipyard console's Dock tab: one owned shuttle with sell, repair and upgrade actions.</summary>
public sealed class OwnedVesselRow : PanelContainer
{
    private static readonly Color SubtitleColor = Color.FromHex("#c7c2d3");
    private static readonly Color SuccessColor = Color.FromHex("#55d699");
    private static readonly Color ErrorColor = Color.FromHex("#ff9886");

    public event Action? OnRecall;
    public event Action? OnSell;
    public event Action? OnRepair;
    public event Action<ShipyardUpgrade, int, int>? OnUpgrade;

    public OwnedVesselRow(VesselPrototype vessel, ShipyardOwnedVessel owned, bool accessGranted, int balance,
        bool telecrystals, bool recallBlocked = false)
    {
        HorizontalExpand = true;
        MouseFilter = MouseFilterMode.Pass;

        var accent = Color.FromHex("#55d699");
        StyleBoxFlat Card(bool hover) => new()
        {
            BackgroundColor = Color.FromHex(hover ? "#262133" : "#1e1a26"),
            BorderColor = accent.WithAlpha(hover ? 0.95f : 0.55f),
            BorderThickness = new Thickness(3, 1, 1, 1),
        };

        PanelOverride = Card(false);
        OnMouseEntered += _ => PanelOverride = Card(true);
        OnMouseExited += _ => PanelOverride = Card(false);

        var root = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 8,
            Margin = new Thickness(12, 10),
        };
        AddChild(root);

        var top = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 14,
        };
        root.AddChild(top);

        var cache = IoCManager.Resolve<IResourceCache>();
        if (cache.TryGetResource<TextureResource>($"/Textures/_Mini/Interface/Shipyard/Previews/{vessel.ID}.png",
                out var preview))
        {
            var frame = new PanelContainer
            {
                PanelOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#100e17") },
                VerticalAlignment = VAlignment.Center,
            };
            frame.AddChild(new TextureRect
            {
                Texture = preview.Texture,
                MinSize = new Vector2(110, 110),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(5),
            });
            top.AddChild(frame);
        }

        var info = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 5,
            VerticalAlignment = VAlignment.Center,
        };
        top.AddChild(info);

        var name = Loc.TryGetString(vessel.Name, out var localized) ? localized : vessel.Name;
        info.AddChild(new Label
        {
            Text = name,
            ClipText = true,
            ToolTip = name,
            StyleClasses = { "FontBold" },
        });
        info.AddChild(new Label
        {
            Text = Loc.GetString(owned.Deployed ? "shipyard-console-deployed" : "shipyard-console-stored"),
            Modulate = SubtitleColor,
        });
        info.AddChild(new Label
        {
            Text = owned.Damage > 0
                ? Loc.GetString("shipyard-shop-vessel-damage", ("amount", owned.Damage))
                : Loc.GetString("shipyard-shop-vessel-healthy"),
            Modulate = owned.Damage > 0 ? ErrorColor : SuccessColor,
        });

        var actions = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            MinWidth = 200,
            SeparationOverride = 4,
            VerticalAlignment = VAlignment.Center,
        };
        top.AddChild(actions);

        if (recallBlocked)
        {
            var noDock = new Label
            {
                Text = Loc.GetString("shipyard-console-no-dock"),
                Modulate = ErrorColor,
                HorizontalAlignment = HAlignment.Right,
                VerticalAlignment = VAlignment.Center,
            };
            noDock.ToolTip = Loc.GetString("shipyard-console-no-dock-hint");
            actions.AddChild(noDock);
        }
        else
        {
            actions.AddChild(CreateButton(
                Loc.GetString(owned.Deployed ? "shipyard-console-return-to-dock" : "shipyard-console-recall"),
                accessGranted, null, () => OnRecall?.Invoke()));
        }

        actions.AddChild(CreateButton(
            Loc.GetString("shipyard-console-sell", ("price", FormatPrice(owned.SellPrice, telecrystals))),
            accessGranted, null, () => OnSell?.Invoke()));

        if (owned.Damage > 0)
        {
            var affordable = balance >= owned.RepairCost;
            var repairPrice = telecrystals
                ? Loc.GetString("shipyard-console-amount-tc", ("amount", owned.RepairCost))
                : owned.RepairCost.ToString();
            actions.AddChild(CreateButton(
                Loc.GetString("shipyard-console-repair", ("price", repairPrice)),
                accessGranted && affordable,
                accessGranted ? "shipyard-console-poor" : "shipyard-console-no-access",
                () => OnRepair?.Invoke(),
                creditIcon: !telecrystals));
        }

        root.AddChild(new HSeparator());

        if (owned.ShieldTier <= 0 && owned.EngineTier <= 0 && owned.ArmamentTier <= 0)
        {
            root.AddChild(new Label
            {
                Text = Loc.GetString("shipyard-upgrade-unavailable"),
                Modulate = SubtitleColor,
            });
            return;
        }

        if (owned.ShieldTier > 0)
        {
            var shieldRow = CreateUpgradeRow(root);
            shieldRow.AddChild(ShipyardUpgradeIcon.CreateShield());
            var shieldName = Loc.GetString(owned.ShieldTier >= 2
                ? "shipyard-upgrade-advanced"
                : "shipyard-upgrade-basic");
            shieldRow.AddChild(new Label
            {
                Text = shieldName,
                HorizontalExpand = true,
                VerticalAlignment = VAlignment.Center,
            });
            if (owned.ShieldCost <= 0)
            {
                shieldRow.AddChild(new Label
                {
                    Text = Loc.GetString("shipyard-upgrade-installed"),
                    Modulate = SubtitleColor,
                    VerticalAlignment = VAlignment.Center,
                });
            }
            else
            {
                var affordable = balance >= owned.ShieldCost;
                shieldRow.AddChild(CreateButton(
                    Loc.GetString("shipyard-console-install", ("price", FormatPrice(owned.ShieldCost, telecrystals))),
                    accessGranted && affordable,
                    accessGranted ? "shipyard-console-poor" : "shipyard-console-no-access",
                    () => OnUpgrade?.Invoke(ShipyardUpgrade.Shield, owned.ShieldTier, owned.ShieldCost)));
            }
        }

        if (owned.EngineTier > 0)
        {
            var engineRow = CreateUpgradeRow(root);
            if (owned.EngineCount <= 0)
            {
                engineRow.AddChild(new Label
                {
                    Text = Loc.GetString("shipyard-upgrade-no-engines"),
                    Modulate = SubtitleColor,
                    HorizontalExpand = true,
                    VerticalAlignment = VAlignment.Center,
                });
            }
            else
            {
                var engineTier = owned.EngineCost > 0 ? owned.EngineTier + 1 : owned.EngineTier;
                engineRow.AddChild(ShipyardUpgradeIcon.CreateEngine(engineTier));
                engineRow.AddChild(new Label
                {
                    Text = Loc.GetString("shipyard-upgrade-engines"),
                    HorizontalExpand = true,
                    VerticalAlignment = VAlignment.Center,
                });
                if (owned.EngineCost > 0)
                {
                    var affordable = balance >= owned.EngineCost;
                    engineRow.AddChild(CreateButton(
                        Loc.GetString("shipyard-console-upgrade-buy",
                            ("price", FormatPrice(owned.EngineCost, telecrystals))),
                        accessGranted && affordable,
                        accessGranted ? "shipyard-console-poor" : "shipyard-console-no-access",
                        () => OnUpgrade?.Invoke(ShipyardUpgrade.Engines, owned.EngineTier + 1, owned.EngineCost)));
                }
                else
                {
                    engineRow.AddChild(new Label
                    {
                        Text = Loc.GetString("shipyard-upgrade-max"),
                        Modulate = SubtitleColor,
                        VerticalAlignment = VAlignment.Center,
                    });
                }
            }
        }

        if (owned.ArmamentTier > 0)
        {
            var armamentRow = CreateUpgradeRow(root);
            var armamentTier = owned.ArmamentCost > 0 ? owned.ArmamentTier + 1 : owned.ArmamentTier;
            armamentRow.AddChild(ShipyardUpgradeIcon.CreateArmament(armamentTier));
            var tierName = TierName(owned.ArmamentTier);
            armamentRow.AddChild(new Label
            {
                Text = owned.ArmamentCost > 0
                    ? Loc.GetString("shipyard-upgrade-armament-next", ("tier", tierName),
                        ("next", TierName(owned.ArmamentTier + 1)), ("count", owned.ArmamentCount))
                    : Loc.GetString("shipyard-upgrade-armament", ("tier", tierName), ("count", owned.ArmamentCount)),
                HorizontalExpand = true,
                VerticalAlignment = VAlignment.Center,
            });
            if (owned.ArmamentCost > 0)
            {
                var affordable = balance >= owned.ArmamentCost;
                armamentRow.AddChild(CreateButton(
                    Loc.GetString("shipyard-console-upgrade-buy",
                        ("price", FormatPrice(owned.ArmamentCost, telecrystals))),
                    accessGranted && affordable,
                    accessGranted ? "shipyard-console-poor" : "shipyard-console-no-access",
                    () => OnUpgrade?.Invoke(ShipyardUpgrade.Armament, owned.ArmamentTier + 1, owned.ArmamentCost)));
            }
            else
            {
                armamentRow.AddChild(new Label
                {
                    Text = Loc.GetString("shipyard-upgrade-max"),
                    Modulate = SubtitleColor,
                    VerticalAlignment = VAlignment.Center,
                });
            }
        }
    }

    private static string TierName(int tier) => Loc.GetString($"shipyard-upgrade-tier-{Math.Clamp(tier, 1, 3)}");

    private static BoxContainer CreateUpgradeRow(BoxContainer parent)
    {
        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };
        parent.AddChild(row);
        return row;
    }

    private static Button CreateButton(string text, bool enabled, string? disabledTooltip, Action onPressed,
        bool creditIcon = false)
    {
        var button = new Button
        {
            Text = creditIcon ? string.Empty : text,
            Disabled = !enabled,
            MinSize = new Vector2(150, 32),
            VerticalAlignment = VAlignment.Center,
        };
        if (creditIcon)
        {
            button.RemoveAllChildren();
            button.AddChild(CreditIcon.CreateButtonContent(text));
        }
        if (!enabled && disabledTooltip != null)
            button.ToolTip = Loc.GetString(disabledTooltip);

        button.OnPressed += _ =>
        {
            button.Disabled = true;
            onPressed();
        };
        return button;
    }

    private static string FormatPrice(int amount, bool telecrystals) =>
        Loc.GetString(telecrystals ? "shipyard-console-amount-tc" : "shipyard-console-amount-credits",
            ("amount", amount));
}
