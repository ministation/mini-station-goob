// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.TypanWar;
using Robust.Client.UserInterface;

namespace Content.Client._Mini.TypanWar;

public sealed class SectorDeflectorConsoleBoundUserInterface : BoundUserInterface
{
    private SectorDeflectorConsoleWindow? _window;

    public SectorDeflectorConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SectorDeflectorConsoleWindow>();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SectorDeflectorConsoleState cast)
            _window?.UpdateState(cast);
    }
}
