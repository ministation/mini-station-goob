// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.Ranching;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Mini.Ranching;

[UsedImplicitly]
public sealed class RanchScannerBoundUserInterface : BoundUserInterface
{
    private RanchScannerWindow? _window;

    public RanchScannerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<RanchScannerWindow>();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (_window == null)
            return;

        if (state is RanchScannerState scanned)
            _window.Label.Text = scanned.Text;
    }
}
