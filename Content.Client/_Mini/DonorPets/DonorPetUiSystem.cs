// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.DonorPets;
using Robust.Client.UserInterface;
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

    public void OpenWindow()
    {
        if (_window == null)
        {
            _window = new DonorPetWindow(this, _prototypes);
            _window.OnClose += () => _window = null;
        }

        _window.OpenCentered();
        RaiseNetworkEvent(new DonorPetOpenRequestEvent());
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
