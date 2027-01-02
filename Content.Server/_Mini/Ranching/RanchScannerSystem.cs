// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using Content.Shared._Mini.Ranching;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Marker for the handheld ranch scanner.
/// </summary>
[RegisterComponent]
public sealed partial class RanchScannerComponent : Component;

/// <summary>
/// Shows everything the ranch scanner knows about a chicken in a window, like the botanist plant analyzer does.
/// While the window is open the data is refreshed every second, so food and egg status update live.
/// </summary>
public sealed partial class RanchScannerSystem : EntitySystem
{
    private const string TargetColor = "#8FD3FF";

    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedHappinessSystem _happiness = default!;

    /// <summary>
    /// Scanner entity -> the chicken it is watching right now.
    /// </summary>
    private readonly Dictionary<EntityUid, EntityUid> _watching = new();

    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HappinessComponent, InteractUsingEvent>(OnScan);
    }

    private void OnScan(Entity<HappinessComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<RanchScannerComponent>(args.Used))
            return;

        var state = BuildState(ent.Owner, ent.Comp);

        if (!_ui.TryOpenUi(args.Used, RanchScannerUiKey.Key, args.User))
        {
            _popup.PopupEntity(Loc.GetString("ranching-scan-window-failed"), ent.Owner, args.User);
            args.Handled = true;
            return;
        }

        _ui.SetUiState(args.Used, RanchScannerUiKey.Key, state);
        _watching[args.Used] = ent.Owner;
        _nextRefresh = _timing.CurTime + TimeSpan.FromSeconds(1);
        args.Handled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_watching.Count == 0)
            return;

        var now = _timing.CurTime;
        if (now < _nextRefresh)
            return;

        _nextRefresh = now + TimeSpan.FromSeconds(1);

        var stale = new List<EntityUid>();
        var refresh = new List<(EntityUid Scanner, EntityUid Target, HappinessComponent Happiness)>();

        foreach (var (scanner, target) in _watching)
        {
            if (!_ui.IsUiOpen(scanner, RanchScannerUiKey.Key) ||
                TerminatingOrDeleted(target) ||
                !TryComp<HappinessComponent>(target, out var happiness))
            {
                stale.Add(scanner);
                continue;
            }

            refresh.Add((scanner, target, happiness));
        }

        foreach (var scanner in stale)
        {
            _watching.Remove(scanner);
        }

        foreach (var (scanner, target, happiness) in refresh)
        {
            _ui.SetUiState(scanner, RanchScannerUiKey.Key, BuildState(target, happiness));
        }
    }

    private RanchScannerState BuildState(EntityUid chicken, HappinessComponent happinessComp)
    {
        var alive = !_mobState.IsDead(chicken);
        var happiness = _happiness.GetHappiness((chicken, happinessComp)) ?? 0f;
        var happinessMax = GetHappinessMax(happinessComp);

        var years = 0;
        var stage = "adult";
        if (TryComp<AnimalAgeingComponent>(chicken, out var ageing))
        {
            years = ageing.YearsOld;
            stage = ageing.CurrentAgeState.ToString().ToLowerInvariant();
        }

        var nextLay = -1;
        var egg = "";
        if (TryComp<RanchingEggLayerComponent>(chicken, out var layer))
        {
            nextLay = Math.Max(0, (int) Math.Ceiling((layer.NextGrowth - _timing.CurTime).TotalSeconds));

            if (layer.EggSpawn is { } eggProto && _proto.TryIndex(eggProto, out var eggEnt))
                egg = eggEnt.Name;
        }

        var foodNames = new List<string>();
        if (TryComp<MostRecentlyEatenFoodTagsComponent>(chicken, out var eaten))
        {
            foreach (var tag in eaten.Tag)
            {
                foodNames.Add(tag.Id);
            }
        }

        var proto = Prototype(chicken);
        var evolution = BuildEvolution(proto?.ID);

        return new RanchScannerState(
            GetNetEntity(chicken),
            Name(chicken),
            proto?.Name ?? "",
            alive,
            happiness,
            happinessMax,
            foodNames,
            new List<string>(),
            egg,
            years,
            stage,
            nextLay,
            evolution);
    }

    private float GetHappinessMax(HappinessComponent comp)
    {
        return _proto.TryIndex(comp.HappinessResource, out var proto) ? proto.BaseMaxAmount : 1000f;
    }

    /// <summary>
    /// All egg recipes a chicken can lay, with the food they need for it.
    /// </summary>
    private List<string> BuildEvolution(string? protoId)
    {
        var lines = new List<string>();

        if (protoId is null)
            return lines;

        foreach (var recipe in _proto.EnumeratePrototypes<EggRecipePrototype>().OrderBy(p => p.HappinessRequired))
        {
            var accepted = false;
            foreach (var chicken in recipe.RequiredChicken)
            {
                if (chicken.Id != protoId)
                    continue;

                accepted = true;
                break;
            }

            if (!accepted)
                continue;

            var eggName = _proto.TryIndex(recipe.Egg, out var eggEnt) ? eggEnt.Name : recipe.Egg.Id;

            var need = Loc.GetString("ranching-scan-any-egg");
            if (recipe.FoodTagsRequired is { Count: > 0 } tags)
                need = string.Join(", ", tags.Select(t => t.Id));

            lines.Add($"\u2022 [color={TargetColor}]{eggName}[/color] - {need}");
        }

        return lines;
    }
}
