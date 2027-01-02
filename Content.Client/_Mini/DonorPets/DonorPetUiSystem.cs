// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.DonorPets;
using Robust.Shared.Prototypes;

namespace Content.Client._Mini.DonorPets;

public sealed class DonorPetUiSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    private DonorPetWindow? _window;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<DonorPetStateEvent>(OnState);
    }

    /// <summary>
    /// Creates the pet window without opening it, so the lobby shop can host its contents in a tab.
    /// </summary>
    public DonorPetWindow CreateEmbeddedWindow()
    {
        RaiseNetworkEvent(new DonorPetOpenRequestEvent());

        if (_window is { Disposed: false })
            return _window;

        _window = new DonorPetWindow(this, _prototypes);
        return _window;
    }

    public void ReleaseEmbeddedWindow()
    {
        _window?.Dispose();
        _window = null;
    }

    public void SelectPet(string petId)
    {
        RaiseNetworkEvent(new DonorPetSelectRequestEvent(petId));
    }

    private void OnState(DonorPetStateEvent ev)
    {
        _window?.UpdateState(ev.State);
    }
}
