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
/// Window of the ranch scanner, laid out like the botanist plant analyzer.
/// </summary>
public sealed class RanchScannerWindow : FancyWindow
{
    private readonly SpriteView _spriteView;
    private readonly RichTextLabel _nameLabel;
    private readonly Label _breedLabel;
    private readonly Label _statusLabel;
    private readonly Label _liveHeader;
    private readonly GridContainer _statsGrid;
    private readonly Label _foodLabel;
    private readonly Label _eggLabel;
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
        _foodLabel = FindControl<Label>("FoodLabel");
        _eggLabel = FindControl<Label>("EggLabel");
        _evolutionHeader = FindControl<Label>("EvolutionHeader");
        _evolutionLabel = FindControl<RichTextLabel>("EvolutionLabel");

        Title = Loc.GetString("ranching-scanner-title");
    }

    public void Populate(RanchScannerState state, IEntityManager entMan)
    {
        _nameLabel.Text = state.Name;
        _breedLabel.Text = state.Breed;

        _statusLabel.Text = Loc.GetString(state.Alive ? "ranching-scan-status-alive" : "ranching-scan-status-dead");
        _statusLabel.FontColorOverride = state.Alive ? Color.LimeGreen : Color.IndianRed;

        _liveHeader.Text = Loc.GetString("ranching-scan-live");

        _spriteView.Visible = false;
        if (entMan.TryGetEntity(state.Target, out var uid))
        {
            _spriteView.SetEntity(uid.Value);
            _spriteView.Visible = true;
        }

        _statsGrid.RemoveAllChildren();
        AddRow(Loc.GetString("ranching-scan-happiness-row"), $"{state.Happiness:0.0} / {state.HappinessMax:0.0}");
        AddRow(Loc.GetString("ranching-scan-age-row"), state.Years.ToString());
        AddRow(Loc.GetString("ranching-scan-stage-row"),
            Loc.GetString("ranching-scan-stage-" + state.Stage));

        if (state.NextLay >= 0)
            AddRow(Loc.GetString("ranching-scan-next-lay-row"), Loc.GetString("ranching-scan-seconds", ("seconds", state.NextLay)));

        _foodLabel.Text = state.Food.Length > 0
            ? Loc.GetString("ranching-scan-food", ("food", state.Food))
            : Loc.GetString("ranching-scan-no-food");

        _eggLabel.Text = state.Egg.Length > 0
            ? Loc.GetString("ranching-scan-egg", ("egg", state.Egg))
            : Loc.GetString("ranching-scan-no-egg");

        _evolutionHeader.Text = Loc.GetString("ranching-scan-evolutions-header");

        if (state.Evolutions.Count == 0)
        {
            _evolutionLabel.Text = Loc.GetString("ranching-scan-no-evolutions");
            return;
        }

        var lines = new List<string>();
        foreach (var evolution in state.Evolutions)
        {
            lines.Add("вЂў " + evolution);
        }

        _evolutionLabel.Text = string.Join("\n", lines);
    }

    private void AddRow(string label, string value)
    {
        _statsGrid.AddChild(new Label
        {
            Text = label,
            Margin = new Thickness(0f, 0f, 8f, 0f),
        });

        _statsGrid.AddChild(new Label
        {
            Text = value,
            HorizontalAlignment = HAlignment.Right,
            HorizontalExpand = true,
        });
    }
}
