// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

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
    private bool _windowIncludesShipyard;

    public void OpenWindow(bool includeShipyard = true)
    {
        if (_window != null && !_window.Disposed && _windowIncludesShipyard != includeShipyard)
        {
            var old = _window;
            _window = null;
            old.Close();
            old.Dispose();
        }

        if (_window == null || _window.Disposed)
        {
            _window = new ShopWindow(_ghost, _pets, _shipyard, _payroll, includeShipyard);
            _windowIncludesShipyard = includeShipyard;
            _window.OnClose += () => _window = null;
        }

        _window.OpenCentered();
    }
}
