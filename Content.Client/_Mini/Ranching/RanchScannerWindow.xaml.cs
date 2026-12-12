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
    private const string FoodColor = "#FFD75E";
    private const string GoodColor = "#5CFF5C";
    private const string WarnColor = "#FFD84D";
    private const string BadColor = "#FF9A4D";
    private const string DeadColor = "#FF5C5C";
    private const string MutedColor = "#9AA0A6";

    private const string Big = "[font size=14]";
    private const string Small = "[font size=12]";
    private const string Name = "[font size=16]";

    private readonly SpriteView _spriteView;
    private readonly RichTextLabel _nameLabel;
    private readonly RichTextLabel _breedLabel;
    private readonly RichTextLabel _statusLabel;
    private readonly RichTextLabel _liveHeader;
    private readonly GridContainer _statsGrid;
    private readonly RichTextLabel _foodLabel;
    private readonly RichTextLabel _eggLabel;
    private readonly RichTextLabel _evolutionHeader;
    private readonly RichTextLabel _evolutionLabel;

    public RanchScannerWindow()
    {
        RobustXamlLoader.Load(this);

        _spriteView = FindControl<SpriteView>("SpriteView");
        _nameLabel = FindControl<RichTextLabel>("NameLabel");
        _breedLabel = FindControl<RichTextLabel>("BreedLabel");
        _statusLabel = FindControl<RichTextLabel>("StatusLabel");
        _liveHeader = FindControl<RichTextLabel>("LiveHeader");
        _statsGrid = FindControl<GridContainer>("StatsGrid");
        _foodLabel = FindControl<RichTextLabel>("FoodLabel");
        _eggLabel = FindControl<RichTextLabel>("EggLabel");
        _evolutionHeader = FindControl<RichTextLabel>("EvolutionHeader");
        _evolutionLabel = FindControl<RichTextLabel>("EvolutionLabel");

        Title = Loc.GetString("ranching-scanner-title");
    }

    public void Populate(RanchScannerState state, IEntityManager entMan)
    {
        _nameLabel.Text = $"{Name}[color={TargetColor}]{state.Name}[/color][/font]";
        _breedLabel.Text = $"{Small}[color={MutedColor}]{state.Breed}[/color][/font]";

        var status = Loc.GetString(state.Alive ? "ranching-scan-status-alive" : "ranching-scan-status-dead");
        _statusLabel.Text = $"{Small}[color={(state.Alive ? GoodColor : DeadColor)}]{status}[/color][/font]";

        _liveHeader.Text = $"{Big}[color={GoodColor}]{Loc.GetString("ranching-scan-live")}[/color][/font]";
        _evolutionHeader.Text = $"{Big}[color={GoodColor}]{Loc.GetString("ranching-scan-evolutions-header")}[/color][/font]";

        _spriteView.Visible = false;
        if (entMan.TryGetEntity(state.Target, out var uid))
        {
            _spriteView.SetEntity(uid.Value);
            _spriteView.Visible = true;
        }

        _statsGrid.RemoveAllChildren();

        AddRow(Loc.GetString("ranching-scan-happiness-row"),
            $"[color={HappinessColor(state.Happiness)}]{state.Happiness:0.0}[/color] [color={MutedColor}]/ {state.HappinessMax:0.0}[/color]");

        AddRow(Loc.GetString("ranching-scan-age-row"), $"[color={TargetColor}]{state.Years}[/color]");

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

            _foodLabel.Text = $"{Big}" + Loc.GetString("ranching-scan-food", ("food", string.Join(", ", foods))) + "[/font]";
        }
        else
        {
            _foodLabel.Text = $"{Big}" + Loc.GetString("ranching-scan-no-food") + "[/font]";
        }

        _eggLabel.Text = state.Egg.Length > 0
            ? $"{Big}" + Loc.GetString("ranching-scan-egg", ("egg", $"[color={TargetColor}]{state.Egg}[/color]")) + "[/font]"
            : $"{Big}" + Loc.GetString("ranching-scan-no-egg") + "[/font]";

        if (state.EvolutionTargets.Count == 0)
        {
            _evolutionLabel.Text = $"{Big}" + Loc.GetString("ranching-scan-no-evolutions") + "[/font]";
            return;
        }

        var lines = new List<string>();
        for (var i = 0; i < state.EvolutionTargets.Count; i++)
        {
            var need = i < state.EvolutionNeeds.Count ? state.EvolutionNeeds[i] : string.Empty;
            lines.Add($"{Big}\u2022 [color={TargetColor}]{state.EvolutionTargets[i]}[/color] \u2014 {need}[/font]");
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
        _statsGrid.AddChild(new RichTextLabel
        {
            Text = $"{Big}{label}[/font]",
            Margin = new Thickness(0f, 0f, 8f, 0f),
        });

        _statsGrid.AddChild(new RichTextLabel
        {
            Text = $"{Big}{valueMarkup}[/font]",
            HorizontalAlignment = HAlignment.Right,
            HorizontalExpand = true,
        });
    }
}
