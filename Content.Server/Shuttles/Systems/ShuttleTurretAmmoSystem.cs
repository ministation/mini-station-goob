// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Popups;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Server.Shuttles.Systems;

/// <summary>
/// Refills a shuttle turret when a matching ship turret ammo item is used on it.
/// </summary>
public sealed class ShuttleTurretAmmoSystem : EntitySystem
{
    [Dependency] private readonly GunSystem _gun = default!;
    [Dependency] private readonly SharedBatterySystem _battery = default!;
    [Dependency] private readonly SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private readonly ItemSlotsSystem _slots = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleTurretComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<ShuttleTurretComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<ShuttleTurretAmmoComponent>(args.Used, out var ammo))
            return;

        // Match the base turret prototype, not tier or upgrade state.
        if (MetaData(ent).EntityPrototype?.ID != ammo.Turret.Id)
            return;

        args.Handled = true;
        if (!TryRefill(ent, ammo))
        {
            _popup.PopupEntity(Loc.GetString("shuttle-turret-ammo-full", ("turret", Name(ent))), ent, args.User);
            return;
        }

        QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("shuttle-turret-ammo-refilled", ("turret", Name(ent))), ent, args.User);
    }

    private bool TryRefill(EntityUid target, ShuttleTurretAmmoComponent ammo)
    {
        if (TryComp<MagazineAmmoProviderComponent>(target, out _))
        {
            if (_gun.GetMagazineEntity(target) is not { } magazine)
            {
                if (ammo.Magazine is not { } proto)
                    return false;

                var spawned = Spawn(proto, Transform(target).Coordinates);
                if (!_slots.TryInsert(target, SharedGunSystem.MagazineSlot, spawned, null))
                {
                    QueueDel(spawned);
                    return false;
                }

                if (TryComp<BallisticAmmoProviderComponent>(spawned, out var spawnedBallistic))
                    _gun.RefillBallisticAmmo((spawned, spawnedBallistic));

                return true;
            }

            if (TryComp<BallisticAmmoProviderComponent>(magazine, out var ballistic) &&
                ballistic.Proto is not null && ballistic.Count < ballistic.Capacity)
            {
                _gun.RefillBallisticAmmo((magazine, ballistic));
                return true;
            }

            return false;
        }

        if (TryComp<BasicEntityAmmoProviderComponent>(target, out var provider))
        {
            if (provider.Capacity is not { } capacity || (provider.Count ?? 0) >= capacity)
                return false;

            return _gun.UpdateBasicEntityAmmoCount((target, provider), capacity);
        }

        if (TryComp<BatteryComponent>(target, out var battery))
        {
            if (_battery.IsFull((target, battery)))
                return false;

            _battery.SetCharge((target, battery), battery.MaxCharge);
            return true;
        }

        if (TryComp<MaterialAmmoProviderComponent>(target, out var materialAmmo) &&
            TryComp<MaterialStorageComponent>(target, out var storage))
        {
            var limit = storage.StorageLimit ?? int.MaxValue;
            var current = _materialStorage.GetMaterialAmount(target, materialAmmo.Material, storage);
            var amount = Math.Min(ammo.MaterialAmount, limit - current);
            if (amount <= 0)
                return false;

            return _materialStorage.TryChangeMaterialAmount(target, materialAmmo.Material, amount, storage);
        }

        return false;
    }
}
