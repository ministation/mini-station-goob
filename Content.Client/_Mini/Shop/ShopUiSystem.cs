// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Client._Mini.AntagTokens;
using Content.Client._Mini.CustomGhost;
using Content.Client._Mini.DonorPets;

namespace Content.Client._Mini.Shop;

public sealed class ShopUiSystem : EntitySystem
{
    [Dependency] private readonly GhostShopSystem _ghost = default!;
    [Dependency] private readonly AntagTokenUiSystem _antag = default!;
    [Dependency] private readonly DonorPetUiSystem _pets = default!;

    private ShopWindow? _window;

    public void OpenWindow()
    {
        if (_window == null || _window.Disposed)
        {
            _window = new ShopWindow(_ghost, _antag, _pets);
            _window.OnClose += () => _window = null;
        }

        _window.OpenCentered();
    }
}
