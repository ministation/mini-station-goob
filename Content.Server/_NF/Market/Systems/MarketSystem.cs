// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.Payroll;
using Content.Server._NF.CrateMachine;
using Content.Server.Cargo.Systems;
using Content.Server.Stack;
using Content.Shared._NF.Market;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Market.Systems;

public sealed partial class MarketSystem : SharedMarketSystem
{
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
    [Dependency] private readonly EntityWhitelistSystem _whitelistSystem = default!;
    [Dependency] private readonly PricingSystem _pricingSystem = default!;
    [Dependency] private readonly StackSystem _stackSystem = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly PayrollSystem _payroll = default!;
    [Dependency] private readonly SharedMaterialStorageSystem _sharedMaterialStorageSystem = default!;
    [Dependency] private readonly IComponentFactory _componentFactory = default!;
    [Dependency] private readonly CrateMachineSystem _crateMachine = default!;

    public override void Initialize()
    {
        base.Initialize();

        InitializeConsole();
        InitializeCrateMachine();
    }
}