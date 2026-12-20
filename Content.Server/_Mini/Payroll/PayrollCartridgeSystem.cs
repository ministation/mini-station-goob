// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.CartridgeLoader;
using Content.Shared._Mini.Payroll.Cartridges;
using Content.Shared.CartridgeLoader;

namespace Content.Server._Mini.Payroll;

/// <summary>
/// Installs the payroll programs into PDAs that are actually issued to players.
/// Only the program markers live on the PDA: account data is delivered per session.
/// </summary>
public sealed class PayrollCartridgeSystem : EntitySystem
{
    [Dependency] private readonly CartridgeLoaderSystem _loader = default!;

    public const string BankProgram = "PayrollBankCartridge";
    public const string ManagementProgram = "PayrollManagementCartridge";

    public void Install(EntityUid pda, bool manager)
    {
        if (!TryComp<CartridgeLoaderComponent>(pda, out var loader))
            return;

        TryInstall<PayrollBankCartridgeComponent>(pda, loader, BankProgram);
        if (manager)
            TryInstall<PayrollManagementCartridgeComponent>(pda, loader, ManagementProgram);
    }

    public bool HasBank(EntityUid pda) => _loader.HasProgram<PayrollBankCartridgeComponent>(pda);

    private void TryInstall<T>(EntityUid pda, CartridgeLoaderComponent loader, string prototype) where T : IComponent
    {
        if (_loader.HasProgram<T>(pda, loader: loader))
            return;

        // Some issued PDAs (e.g. ChiefCentcomPDA) come with a full program list; built-in programs take extra slots.
        var installed = _loader.GetInstalled(pda).Count;
        if (installed >= loader.DiskSpace)
            loader.DiskSpace = installed + 1;

        _loader.InstallProgram(pda, prototype, deinstallable: false, loader: loader);
    }
}
