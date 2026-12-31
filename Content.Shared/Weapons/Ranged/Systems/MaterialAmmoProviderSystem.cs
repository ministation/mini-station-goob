// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Examine;
using Content.Shared.Materials;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Systems;

public sealed class MaterialAmmoProviderSystem : EntitySystem
{
    [Dependency] private readonly SharedGunSystem _gun = default!;
    [Dependency] private readonly SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MaterialAmmoProviderComponent, TakeAmmoEvent>(OnTakeAmmo);
        SubscribeLocalEvent<MaterialAmmoProviderComponent, GetAmmoCountEvent>(OnGetAmmoCount);
        SubscribeLocalEvent<MaterialAmmoProviderComponent, ExaminedEvent>(OnExamined);
    }

    private void OnTakeAmmo(Entity<MaterialAmmoProviderComponent> ent, ref TakeAmmoEvent args)
    {
        if (!TryComp<MaterialStorageComponent>(ent.Owner, out var storage))
            return;

        var shots = Math.Min(args.Shots, GetShots(ent, storage));
        for (var i = 0; i < shots; i++)
        {
            if (!_materialStorage.TryChangeMaterialAmount(ent.Owner, ent.Comp.Material, -ent.Comp.FireCost, storage))
                break;

            var shot = PredictedSpawnAtPosition(ent.Comp.Proto, args.Coordinates);
            args.Ammo.Add((shot, _gun.EnsureShootable(shot)));
        }
    }

    private void OnGetAmmoCount(Entity<MaterialAmmoProviderComponent> ent, ref GetAmmoCountEvent args)
    {
        if (!TryComp<MaterialStorageComponent>(ent.Owner, out var storage))
            return;

        var amount = _materialStorage.GetMaterialAmount(ent.Owner, ent.Comp.Material, storage);
        args.Count = amount / ent.Comp.FireCost;
        args.Capacity = (storage.StorageLimit ?? amount) / ent.Comp.FireCost;
    }

    private int GetShots(Entity<MaterialAmmoProviderComponent> ent, MaterialStorageComponent storage)
    {
        var amount = _materialStorage.GetMaterialAmount(ent.Owner, ent.Comp.Material, storage);
        return amount / ent.Comp.FireCost;
    }

    private void OnExamined(Entity<MaterialAmmoProviderComponent> ent, ref ExaminedEvent args)
    {
        var ammo = new GetAmmoCountEvent();
        RaiseLocalEvent(ent.Owner, ref ammo);
        var material = _prototypes.Index(ent.Comp.Material).Name;
        var amount = 0;
        var limit = 0;
        if (TryComp<MaterialStorageComponent>(ent.Owner, out var storage))
        {
            amount = _materialStorage.GetMaterialAmount(ent.Owner, ent.Comp.Material, storage);
            limit = storage.StorageLimit ?? amount;
        }

        args.PushMarkup(Loc.GetString("material-ammo-provider-examine",
            ("material", Loc.GetString(material)),
            ("amount", amount),
            ("limit", limit),
            ("count", ammo.Count),
            ("capacity", ammo.Capacity)));
    }
}
