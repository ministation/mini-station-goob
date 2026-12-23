// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-tgstation-1.0

using Content.Client._Mini.CustomGhost;
using Content.Client._Mini.DonorPets;
using Content.Client._Mini.Payroll.UI;
using Content.Client._Mini.ShipyardShop;

namespace Content.Client._Mini.Shop;

public sealed class ShopUiSystem : EntitySystem
{
    [Dependency] private readonly GhostShopSystem _ghost = default!;
    [Dependency] private readonly DonorPetUiSystem _pets = default!;
    [Dependency] private readonly PayrollUiSystem _payroll = default!;
    [Dependency] private readonly ShipyardShopUiSystem _shipyard = default!;

    private ShopWindow? _window;

    public void OpenWindow()
    {
        if (_window == null || _window.Disposed)
        {
            _window = new ShopWindow(_ghost, _pets, _shipyard, _payroll);
            _window.OnClose += () => _window = null;
        }

        _window.OpenCentered();
    }
}
