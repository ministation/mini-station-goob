// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Client.UserInterface.Controls;
using Content.Shared._Mini.Ranching;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.XAML;
using Robust.Shared.Maths;

namespace Content.Client._Mini.Ranching;

/// <summary>
/// Window of the ranch scanner, laid out and coloured like the botanist plant analyzer.
/// </summary>
public sealed class RanchScannerWindow : FancyWindow
{
    private const string TargetColor = "#8FD3FF";
    private const string FoodColor = "#E8C060";
    private const string GoodColor = "#4DFF4D";
    private const string WarnColor = "#FFD24D";
    private const string BadColor = "#FF7A45";
    private const string DeadColor = "#FF5050";
    private const string MutedColor = "#9AA0A6";

    private readonly SpriteView _spriteView;
    private readonly RichTextLabel _nameLabel;
    private readonly Label _breedLabel;
    private readonly Label _statusLabel;
    private readonly Label _liveHeader;
    private readonly GridContainer _statsGrid;
    private readonly RichTextLabel _foodLabel;
    private readonly RichTextLabel _eggLabel;
    private readonly Label _evolutionHeader;
    private readonly RichTextLabel _evolutionLabel;

    public RanchScannerWindow()
    {
        RobustXamlLoader.Load(this);

        _spriteView = FindControl<SpriteView>("SpriteView");
        _nameLabel = FindControl<RichTextLabel>("NameLabel");
        _breedLabel = FindControl<Label>("BreedLabel");
        _statusLabel = FindControl<Label>("StatusLabel");
        _liveHeader = FindControl<Label>("LiveHeader");
        _statsGrid = FindControl<GridContainer>("StatsGrid");
        _foodLabel = FindControl<RichTextLabel>("FoodLabel");
        _eggLabel = FindControl<RichTextLabel>("EggLabel");
        _evolutionHeader = FindControl<Label>("EvolutionHeader");
        _evolutionLabel = FindControl<RichTextLabel>("EvolutionLabel");

        Title = Loc.GetString("ranching-scanner-title");

        _liveHeader.FontColorOverride = Color.FromHex(GoodColor);
        _evolutionHeader.FontColorOverride = Color.FromHex(GoodColor);
    }

    public void Populate(RanchScannerState state, IEntityManager entMan)
    {
        _nameLabel.Text = $"[color={TargetColor}]{state.Name}[/color]";
        _breedLabel.Text = state.Breed;

        _statusLabel.Text = Loc.GetString(state.Alive ? "ranching-scan-status-alive" : "ranching-scan-status-dead");
        _statusLabel.FontColorOverride = state.Alive ? Color.FromHex(GoodColor) : Color.FromHex(DeadColor);

        _liveHeader.Text = Loc.GetString("ranching-scan-live");

        _spriteView.Visible = false;
        if (entMan.TryGetEntity(state.Target, out var uid))
        {
            _spriteView.SetEntity(uid.Value);
            _spriteView.Visible = true;
        }

        _statsGrid.RemoveAllChildren();

        AddRow(Loc.GetString("ranching-scan-happiness-row"),
            $"[color={HappinessColor(state.Happiness)}]{state.Happiness:0.0}[/color] [color={MutedColor}]/ {state.HappinessMax:0.0}[/color]");

        AddRow(Loc.GetString("ranching-scan-age-row"),
            $"[color={TargetColor}]{state.Years}[/color]");

        AddRow(Loc.GetString("ranching-scan-stage-row"),
            $"[color={StageColor(state.Stage)}]{Loc.GetString("ranching-scan-stage-" + state.Stage)}[/color]");

        if (state.NextLay >= 0)
        {
            AddRow(Loc.GetString("ranching-scan-next-lay-row"),
                $"[color={TargetColor}]{Loc.GetString("ranching-scan-seconds", ("seconds", state.NextLay))}[/color]");
        }

        if (state.FoodNames.Count > 0)
        {
            var foods = new List<string>();
            for (var i = 0; i < state.FoodNames.Count; i++)
            {
                var color = i < state.FoodColors.Count ? state.FoodColors[i] : FoodColor;
                foods.Add($"[color={color}]{state.FoodNames[i]}[/color]");
            }

            _foodLabel.Text = Loc.GetString("ranching-scan-food", ("food", string.Join(", ", foods)));
        }
        else
        {
            _foodLabel.Text = Loc.GetString("ranching-scan-no-food");
        }

        _eggLabel.Text = state.Egg.Length > 0
            ? Loc.GetString("ranching-scan-egg", ("egg", $"[color={TargetColor}]{state.Egg}[/color]"))
            : Loc.GetString("ranching-scan-no-egg");

        _evolutionHeader.Text = Loc.GetString("ranching-scan-evolutions-header");

        if (state.EvolutionTargets.Count == 0)
        {
            _evolutionLabel.Text = Loc.GetString("ranching-scan-no-evolutions");
            return;
        }

        var lines = new List<string>();
        for (var i = 0; i < state.EvolutionTargets.Count; i++)
        {
            var need = i < state.EvolutionNeeds.Count ? state.EvolutionNeeds[i] : string.Empty;
            lines.Add($"\u2022 [color={TargetColor}]{state.EvolutionTargets[i]}[/color] \u2014 [color={FoodColor}]{need}[/color]");
        }

        _evolutionLabel.Text = string.Join("\n", lines);
    }

    private static string HappinessColor(float value)
    {
        return value switch
        {
            >= 7f => GoodColor,
            >= 4f => WarnColor,
            >= 2f => BadColor,
            _ => DeadColor,
        };
    }

    private static string StageColor(string stage)
    {
        return stage switch
        {
            "baby" => GoodColor,
            "senior" => BadColor,
            _ => TargetColor,
        };
    }

    private void AddRow(string label, string valueMarkup)
    {
        _statsGrid.AddChild(new Label
        {
            Text = label,
            Margin = new Thickness(0f, 0f, 8f, 0f),
        });

        _statsGrid.AddChild(new RichTextLabel
        {
            Text = valueMarkup,
            HorizontalAlignment = HAlignment.Right,
            HorizontalExpand = true,
        });
    }
}
