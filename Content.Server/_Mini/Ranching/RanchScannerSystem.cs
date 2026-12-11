// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Text;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Marker for the handheld ranch scanner.
/// </summary>
[RegisterComponent]
public sealed partial class RanchScannerComponent : Component;

/// <summary>
/// Shows everything the ranch scanner knows about a chicken: happiness, last meal, next egg, age and lay timer.
/// </summary>
public sealed partial class RanchScannerSystem : EntitySystem
{
    [Dependency] private RanchingEggLayerSystem _layers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HappinessComponent, InteractUsingEvent>(OnScan);
    }

    private void OnScan(Entity<HappinessComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<RanchScannerComponent>(args.Used))
            return;

        var sb = new StringBuilder();

        sb.Append(Loc.GetString("ranching-scan-header", ("target", ent.Owner)));

        if (MetaData(ent.Owner).EntityPrototype is { } proto)
            sb.Append('\n').Append(Loc.GetString("ranching-scan-breed", ("breed", ProtoName(proto))));

        sb.Append('\n').Append(Loc.GetString("ranching-scan-happiness", ("value", (int) ent.Comp.Value)));

        if (TryComp<MostRecentlyEatenFoodTagsComponent>(ent.Owner, out var eaten) && eaten.Food.Count > 0)
        {
            var foods = new List<string>();
            foreach (var food in eaten.Food)
            {
                if (_proto.TryIndex(food, out EntityPrototype? foodProto))
                    foods.Add(ProtoName(foodProto));
            }

            sb.Append('\n').Append(Loc.GetString("ranching-scan-food", ("food", string.Join(", ", foods))));
        }
        else
        {
            sb.Append('\n').Append(Loc.GetString("ranching-scan-no-food"));
        }

        if (_layers.TryPreviewEgg(ent.Owner, out var egg) && _proto.TryIndex(egg, out EntityPrototype? eggProto))
            sb.Append('\n').Append(Loc.GetString("ranching-scan-egg", ("egg", ProtoName(eggProto))));
        else
            sb.Append('\n').Append(Loc.GetString("ranching-scan-no-egg"));

        if (TryComp<AnimalAgeingComponent>(ent.Owner, out var ageing))
        {
            sb.Append('\n').Append(Loc.GetString("ranching-scan-age",
                ("years", ageing.YearsOld),
                ("stage", Loc.GetString("ranching-scan-stage-" + ageing.State.ToString().ToLowerInvariant()))));
        }

        if (TryComp<RanchingEggLayerComponent>(ent.Owner, out var layer))
        {
            var left = (int) Math.Max(0, (layer.NextLay - _timing.CurTime).TotalSeconds);
            sb.Append('\n').Append(Loc.GetString("ranching-scan-next-lay", ("seconds", left)));
        }

        _popup.PopupEntity(sb.ToString(), ent.Owner, args.User);
        args.Handled = true;
    }

    private string ProtoName(EntityPrototype proto)
    {
        return Loc.TryGetString(proto.Name, out var name) ? name : proto.Name;
    }
}
