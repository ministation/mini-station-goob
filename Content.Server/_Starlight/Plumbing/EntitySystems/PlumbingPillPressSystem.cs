// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server._Starlight.Plumbing.Components;
using Content.Server._Starlight.Plumbing.Nodes;
using Content.Shared._Starlight.Medical.Items.Components;
using Content.Shared._Starlight.Plumbing;
using Content.Shared._Starlight.Plumbing.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Labels.EntitySystems;
using Content.Shared.NodeContainer;
using Content.Shared.Tag;
using JetBrains.Annotations;
using Content.Server.Power.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using SharedAppearanceSystem = Robust.Shared.GameObjects.SharedAppearanceSystem;

namespace Content.Server._Starlight.Plumbing.EntitySystems;

/// <summary>
///     Handles the plumbing pill press: pulls reagents from the inlet network into a buffer,
///     and automatically creates pills or patches when the buffer has enough for the set dosage.
///     Supports optional mixing mode with two ratio-controlled inlets (E/W).
/// </summary>
[UsedImplicitly]
public sealed partial class PlumbingPillPressSystem : EntitySystem
{
    [Dependency] private SharedSolutionContainerSystem _solutionSystem = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private PlumbingPullSystem _pullSystem = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private LabelSystem _labelSystem = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private TagSystem _tagSystem = default!;
    [Dependency] private PowerReceiverSystem _power = default!;

    private static readonly EntProtoId _pillPrototypeId = "Pill";
    private const string DefaultPatchPrototypeId = "MedicalPatchBasic";
    private const string MedicalPatchComponentName = "MedicalPatch";
    private const string GoobPatchSolutionName = "drink";
    private const int MaxOutputEntitiesOnTile = 30;
    private static readonly ProtoId<TagPrototype> MedicalPatchTag = "MedicalPatch";

    /// <summary>Max dosage matches the ChemMaster limit.</summary>
    private const uint MaxDosage = 20;
    private const uint MinDosage = 1;
    private const uint MaxPillTypes = SharedChemMaster.PillTypes;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingDeviceUpdateEvent>(OnDeviceUpdate);
        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingPillPressToggleMessage>(OnToggle);
        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingPillPressSetDosageMessage>(OnSetDosage);
        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingPillPressSetLabelMessage>(OnSetLabel);
        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingPillPressSetOutputModeMessage>(OnSetOutputMode);
        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingPillPressSetPillTypeMessage>(OnSetPillType);
        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingPillPressSetPatchPrototypeMessage>(OnSetPatchPrototype);
        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingPillPressSetMixingMessage>(OnSetMixing);
        SubscribeLocalEvent<PlumbingPillPressComponent, PlumbingPillPressSetInletRatioMessage>(OnSetInletRatio);
        SubscribeLocalEvent<PlumbingPillPressComponent, BoundUIOpenedEvent>(OnUIOpened);
    }

    private void OnDeviceUpdate(Entity<PlumbingPillPressComponent> ent, ref PlumbingDeviceUpdateEvent args)
    {
        if (!ent.Comp.Enabled || !_power.IsPowered(ent.Owner))
        {
            _appearance.SetData(ent.Owner, PlumbingVisuals.Running, false);
            return;
        }

        if (ent.Comp.MixingEnabled)
            HandleMixingPull(ent);

        // Pulling from the normal N inlet is handled by PlumbingInletSystem via PlumbingInletComponent.
        if (!_solutionSystem.TryGetSolution(ent.Owner, ent.Comp.BufferSolutionName, out var solutionEnt, out var solution))
            return;

        var dosage = GetEffectiveDosage(ent.Comp, out var patchSolutionName, out _);
        var produced = false;

        if (ent.Comp.OutputMode == PillPressOutputMode.Patch && patchSolutionName == null)
        {
            _appearance.SetData(ent.Owner, PlumbingVisuals.Running, false);
            UpdateUiState(ent);
            return;
        }

        if (solution.Volume >= dosage)
        {
            // Spawn on the same tile, offset slightly south
            var spawnCoords = Transform(ent.Owner).Coordinates.Offset(new Vector2(0, -0.3f));

            if (GetOutputEntityCount(spawnCoords) >= MaxOutputEntitiesOnTile)
            {
                _appearance.SetData(ent.Owner, PlumbingVisuals.Running, false);
                UpdateUiState(ent);
                return;
            }

            var withdrawal = _solutionSystem.SplitSolution(solutionEnt.Value, dosage);

            if (withdrawal.Volume <= FixedPoint2.Zero)
            {
                _appearance.SetData(ent.Owner, PlumbingVisuals.Running, false);
                UpdateUiState(ent);
                return;
            }

            produced = true;

            if (ent.Comp.OutputMode == PillPressOutputMode.Pill)
            {
                var item = Spawn(_pillPrototypeId, spawnCoords);
                _labelSystem.Label(item, ent.Comp.Label);
                _solutionSystem.EnsureSolutionEntity(item,
                    SharedChemMaster.PillSolutionName,
                    out var itemSolution);
                _solutionSystem.SetCapacity(itemSolution!.Value, dosage);
                _solutionSystem.TryAddSolution(itemSolution.Value, withdrawal);

                var pill = Comp<PillComponent>(item);
                pill.PillType = ent.Comp.PillType;
                Dirty(item, pill);
            }
            else if (patchSolutionName != null && TryResolvePatch(ent.Comp, ent.Comp.PatchPrototype, out var patchInfo))
            {
                var item = Spawn(patchInfo.Id, spawnCoords);

                // Clear any prefilled contents/label from the prototype (e.g. prefilled Goob patches).
                _labelSystem.Label(item, string.IsNullOrEmpty(ent.Comp.Label) ? null : ent.Comp.Label);
                _solutionSystem.EnsureSolutionEntity(item, patchInfo.SolutionName, out var itemSolution, patchInfo.Capacity);
                _solutionSystem.RemoveAllSolution(itemSolution!.Value);
                _solutionSystem.TryAddSolution(itemSolution.Value, withdrawal);
            }
        }

        _appearance.SetData(ent.Owner, PlumbingVisuals.Running, produced || solution.Volume >= dosage);

        UpdateUiState(ent);
    }

    /// <summary>
    ///     Handles the mixing mode: pulls from E/W inlets into staging solutions at set ratios,
    ///     then combines into the main buffer when both targets are met.
    /// </summary>
    private void HandleMixingPull(Entity<PlumbingPillPressComponent> ent)
    {
        var totalRatio = ent.Comp.InletRatioEast + ent.Comp.InletRatioWest;
        if (totalRatio <= 0)
        {
            // 0/0 is an unconfigured split: treat it as an even 50/50 mix instead of stalling.
            ent.Comp.InletRatioEast = 50f;
            ent.Comp.InletRatioWest = 50f;
            DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.InletRatioEast));
            DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.InletRatioWest));
            totalRatio = 100f;
        }

        if (!_solutionSystem.TryGetSolution(ent.Owner, ent.Comp.BufferSolutionName, out var bufferEnt, out var buffer))
            return;

        // Don't pull more if buffer already has enough for a pill
        var dosage = GetEffectiveDosage(ent.Comp, out _, out _);
        if (buffer.Volume >= dosage)
            return;

        var eastFraction = ent.Comp.InletRatioEast / totalRatio;
        var eastTarget = FixedPoint2.New((int) MathF.Round(eastFraction * (float) dosage));
        var westTarget = dosage - eastTarget; // Remainder goes to west to avoid rounding loss

        if (!_solutionSystem.TryGetSolution(ent.Owner, ent.Comp.StagingEastSolutionName, out var stagingEastEnt, out var stagingEast))
            return;

        if (!_solutionSystem.TryGetSolution(ent.Owner, ent.Comp.StagingWestSolutionName, out var stagingWestEnt, out var stagingWest))
            return;

        if (!TryComp<NodeContainerComponent>(ent.Owner, out var nodeContainer))
            return;

        if (ent.Comp.InletRatioEast > 0 && stagingEast.Volume < eastTarget)
        {
            if (nodeContainer.Nodes.TryGetValue(ent.Comp.InletEastNodeName, out var eastNode)
                && eastNode is PlumbingNode eastPlumbingNode
                && eastPlumbingNode.PlumbingNet != null)
            {
                var eastNeeded = eastTarget - stagingEast.Volume;
                _pullSystem.PullFromNetwork(ent.Owner, eastPlumbingNode.PlumbingNet, stagingEastEnt.Value, eastNeeded, 0);
            }
        }

        if (ent.Comp.InletRatioWest > 0 && stagingWest.Volume < westTarget)
        {
            if (nodeContainer.Nodes.TryGetValue(ent.Comp.InletWestNodeName, out var westNode)
                && westNode is PlumbingNode westPlumbingNode
                && westPlumbingNode.PlumbingNet != null)
            {
                var westNeeded = westTarget - stagingWest.Volume;
                _pullSystem.PullFromNetwork(ent.Owner, westPlumbingNode.PlumbingNet, stagingWestEnt.Value, westNeeded, 0);
            }
        }

        var eastMet = ent.Comp.InletRatioEast <= 0 || stagingEast.Volume >= eastTarget;
        var westMet = ent.Comp.InletRatioWest <= 0 || stagingWest.Volume >= westTarget;

        if (!eastMet || !westMet)
            return;

        if (stagingEast.Volume > 0)
        {
            var eastWithdrawal = _solutionSystem.SplitSolution(stagingEastEnt.Value, stagingEast.Volume);
            _solutionSystem.TryAddSolution(bufferEnt.Value, eastWithdrawal);
        }

        if (stagingWest.Volume > 0)
        {
            var westWithdrawal = _solutionSystem.SplitSolution(stagingWestEnt.Value, stagingWest.Volume);
            _solutionSystem.TryAddSolution(bufferEnt.Value, westWithdrawal);
        }
    }

    private void OnToggle(Entity<PlumbingPillPressComponent> ent, ref PlumbingPillPressToggleMessage args)
    {
        ent.Comp.Enabled = args.Enabled;
        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.Enabled));
        ClickSound(ent);
        UpdateUiState(ent);
    }

    private void OnSetDosage(Entity<PlumbingPillPressComponent> ent, ref PlumbingPillPressSetDosageMessage args)
    {
        var dosage = Math.Clamp(args.Dosage, MinDosage, MaxDosage);
        ent.Comp.Dosage = dosage;
        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.Dosage));
        ClickSound(ent);
        UpdateUiState(ent);
    }

    private void OnSetLabel(Entity<PlumbingPillPressComponent> ent, ref PlumbingPillPressSetLabelMessage args)
    {
        if (args.Label.Length > SharedChemMaster.LabelMaxLength)
            return;

        ent.Comp.Label = args.Label;
        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.Label));
        ClickSound(ent);
        UpdateUiState(ent);
    }

    private void OnSetOutputMode(Entity<PlumbingPillPressComponent> ent, ref PlumbingPillPressSetOutputModeMessage args)
    {
        ent.Comp.OutputMode = args.OutputMode;
        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.OutputMode));
        ClickSound(ent);
        UpdateUiState(ent);
    }

    private void OnSetPillType(Entity<PlumbingPillPressComponent> ent, ref PlumbingPillPressSetPillTypeMessage args)
    {
        if (args.PillType >= MaxPillTypes)
            return;

        ent.Comp.PillType = args.PillType;
        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.PillType));
        ClickSound(ent);
        UpdateUiState(ent);
    }

    private void OnSetPatchPrototype(Entity<PlumbingPillPressComponent> ent, ref PlumbingPillPressSetPatchPrototypeMessage args)
    {
        if (!IsSupportedPatch(ent.Comp, args.PatchPrototype))
            return;

        ent.Comp.PatchPrototype = args.PatchPrototype;
        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.PatchPrototype));
        ClickSound(ent);
        UpdateUiState(ent);
    }

    private void OnSetMixing(Entity<PlumbingPillPressComponent> ent, ref PlumbingPillPressSetMixingMessage args)
    {
        ent.Comp.MixingEnabled = args.MixingEnabled;
        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.MixingEnabled));
        ClickSound(ent);
        UpdateUiState(ent);
    }

    private void OnSetInletRatio(Entity<PlumbingPillPressComponent> ent, ref PlumbingPillPressSetInletRatioMessage args)
    {
        if (!float.IsFinite(args.Ratio))
            return;

        var ratio = Math.Clamp(args.Ratio, 0f, 100f);
        var complement = 100f - ratio;

        switch (args.Inlet)
        {
            case PillPressInlet.East:
                ent.Comp.InletRatioEast = ratio;
                ent.Comp.InletRatioWest = complement;
                break;
            case PillPressInlet.West:
                ent.Comp.InletRatioWest = ratio;
                ent.Comp.InletRatioEast = complement;
                break;
            default:
                return;
        }

        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.InletRatioEast));
        DirtyField(ent, ent.Comp, nameof(PlumbingPillPressComponent.InletRatioWest));

        ClickSound(ent);
        UpdateUiState(ent);
    }

    private void OnUIOpened(Entity<PlumbingPillPressComponent> ent, ref BoundUIOpenedEvent args)
        => UpdateUiState(ent);

    private void UpdateUiState(Entity<PlumbingPillPressComponent> ent)
    {
        var bufferVolume = FixedPoint2.Zero;

        if (_solutionSystem.TryGetSolution(ent.Owner, ent.Comp.BufferSolutionName, out _, out var solution))
        {
            bufferVolume = solution.Volume;
        }

        var stagingEastVolume = FixedPoint2.Zero;
        var stagingWestVolume = FixedPoint2.Zero;

        if (_solutionSystem.TryGetSolution(ent.Owner, ent.Comp.StagingEastSolutionName, out _, out var stagingEast))
            stagingEastVolume = stagingEast.Volume;

        if (_solutionSystem.TryGetSolution(ent.Owner, ent.Comp.StagingWestSolutionName, out _, out var stagingWest))
            stagingWestVolume = stagingWest.Volume;

        var availablePatches = new List<string>();
        var patchCapacities = new Dictionary<string, FixedPoint2>();

        foreach (var patch in GetSupportedPatches(ent.Comp))
        {
            availablePatches.Add(patch.Id);
            patchCapacities[patch.Id] = patch.Capacity;
        }

        var selectedPatchId = TryResolvePatch(ent.Comp, ent.Comp.PatchPrototype, out var selectedPatch)
            ? selectedPatch.Id
            : DefaultPatchPrototypeId;

        var state = new PlumbingPillPressBoundUserInterfaceState(
            bufferVolume,
            ent.Comp.Dosage,
            ent.Comp.OutputMode,
            ent.Comp.PillType,
            ent.Comp.Label,
            ent.Comp.Enabled,
            ent.Comp.MixingEnabled,
            ent.Comp.InletRatioEast,
            ent.Comp.InletRatioWest,
            stagingEastVolume,
            stagingWestVolume,
            selectedPatchId,
            availablePatches,
            patchCapacities);

        _ui.SetUiState(ent.Owner, PlumbingPillPressUiKey.Key, state);
    }

    /// <summary>
    ///     Effective dosage for the current output. Patch mode clamps the configured dosage
    ///     to the selected patch prototype's solution capacity.
    /// </summary>
    private FixedPoint2 GetEffectiveDosage(
        PlumbingPillPressComponent component,
        out string? patchSolutionName,
        out FixedPoint2 patchCapacity)
    {
        patchSolutionName = null;
        patchCapacity = FixedPoint2.Zero;

        var dosage = FixedPoint2.New(component.Dosage);
        if (component.OutputMode != PillPressOutputMode.Patch)
            return dosage;

        if (!TryResolvePatch(component, component.PatchPrototype, out var patchInfo))
            return dosage;

        patchSolutionName = patchInfo.SolutionName;
        patchCapacity = patchInfo.Capacity;
        return FixedPoint2.Min(dosage, patchInfo.Capacity);
    }

    private bool IsSupportedPatch(PlumbingPillPressComponent component, string prototypeId)
    {
        foreach (var patch in GetSupportedPatches(component))
        {
            if (patch.Id == prototypeId)
                return true;
        }

        return false;
    }

    private bool TryResolvePatch(
        PlumbingPillPressComponent component,
        EntProtoId prototypeId,
        out (string Id, string SolutionName, FixedPoint2 Capacity) patchInfo)
    {
        var supported = GetSupportedPatches(component);

        foreach (var patch in supported)
        {
            if (patch.Id == prototypeId.Id)
            {
                patchInfo = patch;
                return true;
            }
        }

        foreach (var patch in supported)
        {
            if (patch.Id == DefaultPatchPrototypeId)
            {
                patchInfo = patch;
                return true;
            }
        }

        if (supported.Count > 0)
        {
            patchInfo = supported[0];
            return true;
        }

        patchInfo = default;
        return false;
    }

    /// <summary>
    ///     Resolves the configured explicit whitelist of patch prototypes.
    ///     Starlight <see cref="PatchComponent"/> patches are intentionally excluded.
    /// </summary>
    private List<(string Id, string SolutionName, FixedPoint2 Capacity)> GetSupportedPatches(
        PlumbingPillPressComponent component)
    {
        var supported = new List<(string Id, string SolutionName, FixedPoint2 Capacity)>();
        var seen = new HashSet<string>();

        foreach (var allowedId in component.AllowedPatchPrototypes)
        {
            var id = allowedId.Id;
            if (!seen.Add(id))
                continue;

            if (!_prototypeManager.TryIndex<EntityPrototype>(id, out var prototype))
                continue;

            if (TryGetPatchInfo(prototype, out var solutionName, out var capacity))
                supported.Add((prototype.ID, solutionName, capacity));
        }

        return supported;
    }

    private bool TryGetPatchInfo(EntityPrototype prototype, out string solutionName, out FixedPoint2 capacity)
    {
        solutionName = string.Empty;
        capacity = FixedPoint2.Zero;

        if (prototype.Abstract)
            return false;

        if (!prototype.Components.ContainsKey(MedicalPatchComponentName))
            return false;

        // Goobstation MedicalPatchComponent defaults to SolutionName = "drink".
        solutionName = GoobPatchSolutionName;

        if (!prototype.Components.TryGetValue(
                "SolutionContainerManager",
                out var solutionManagerEntry) ||
            solutionManagerEntry.Component is not SolutionContainerManagerComponent solutionManager)
        {
            return false;
        }

        foreach (var (name, solution) in _solutionSystem.EnumerateSolutions(solutionManager))
        {
            if (name != solutionName)
                continue;

            capacity = solution.MaxVolume > FixedPoint2.Zero
                ? solution.MaxVolume
                : FixedPoint2.New(20);
            return true;
        }

        return false;
    }

    private void ClickSound(EntityUid uid)
    {
        if (TryComp<PlumbingDeviceComponent>(uid, out var device))
            _audio.PlayPvs(device.ClickSound, uid, AudioParams.Default.WithVolume(-2f));
    }

    private int GetOutputEntityCount(EntityCoordinates coords)
    {
        var count = 0;

        foreach (var entity in _lookup.GetEntitiesIntersecting(coords))
        {
            if (HasComp<PillComponent>(entity) ||
                HasComp<PatchComponent>(entity) ||
                _tagSystem.HasTag(entity, MedicalPatchTag))
                count++;
        }

        return count;
    }
}
