// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.Tools;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Tools;

/// <summary>
/// Heats the solution inside a chemistry beaker when the player uses an active welding tool on it.
/// All validation and state changes happen on the server, so the client cannot fake the heat or fuel use.
/// </summary>
public sealed class WelderHeaterSystem : EntitySystem
{
    private const string BeakerTag = "GlassBeaker";

    [Dependency] private readonly ItemToggleSystem _itemToggle = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private readonly SharedToolSystem _tools = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WelderHeaterComponent, AfterInteractEvent>(OnAfterInteract);
    }

    private void OnAfterInteract(Entity<WelderHeaterComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { Valid: true } target)
            return;

        // Only chemistry beakers are valid targets, not every container that fits in a dispenser.
        if (!_tags.HasTag(target, BeakerTag) ||
            !TryComp<FitsInDispenserComponent>(target, out var fits) ||
            !TryComp<WelderComponent>(ent.Owner, out var welder))
        {
            return;
        }

        // The target is a beaker, so this interaction belongs to the welder heater.
        args.Handled = true;

        if (!_itemToggle.IsActivated(ent.Owner))
        {
            _popup.PopupClient(Loc.GetString("welder-heater-not-lit"), ent.Owner, args.User);
            return;
        }

        if (_timing.CurTime < ent.Comp.NextUse)
            return;

        if (!_solutions.TryGetSolution(target, fits.Solution, out var solutionEntity, out var solution))
            return;

        if (solution.Volume <= FixedPoint2.Zero)
        {
            _popup.PopupClient(Loc.GetString("welder-heater-empty"), target, args.User);
            return;
        }

        // Empty solutions have zero heat capacity, but guard against reagents with no specific heat too.
        if (solution.GetHeatCapacity(ProtoMan) <= 0f)
            return;

        if (solution.Temperature >= ent.Comp.MaxTemperature)
        {
            _popup.PopupClient(Loc.GetString("welder-heater-max-temperature"), target, args.User);
            return;
        }

        var (fuel, _) = _tools.GetWelderFuelAndCapacity(ent.Owner, welder);
        if (fuel < ent.Comp.FuelPerUse ||
            !_solutions.TryGetSolution(ent.Owner, welder.FuelSolutionName, out var fuelSolution, out _))
        {
            _popup.PopupClient(Loc.GetString("welder-heater-no-fuel"), ent.Owner, args.User);
            return;
        }

        var removed = _solutions.RemoveReagent(fuelSolution.Value, welder.FuelReagent, ent.Comp.FuelPerUse);
        if (removed <= FixedPoint2.Zero)
        {
            _popup.PopupClient(Loc.GetString("welder-heater-no-fuel"), ent.Owner, args.User);
            return;
        }

        // Use the same API as the chemistry hotplate: temperature changes respect the solution heat capacity.
        _solutions.AddThermalEnergyClamped(
            solutionEntity.Value,
            ent.Comp.HeatPerUse,
            solution.Temperature,
            ent.Comp.MaxTemperature);

        ent.Comp.NextUse = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.CooldownSeconds);

        _popup.PopupClient(
            Loc.GetString("welder-heater-success", ("temperature", MathF.Round(solution.Temperature))),
            target,
            args.User);
    }
}
