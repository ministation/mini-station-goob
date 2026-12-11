// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Prototypes;

namespace Content.Shared._Mini.CoinShop;

[Prototype("coinOocColor")]
public sealed partial class CoinOocColorPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Отображаемое название цвета в магазине призраков.</summary>
    [DataField]
    public string Name = string.Empty;

    /// <summary>6-digit hex markup color (no alpha - breaks OOC/AHelp markup).</summary>
    [DataField(required: true)]
    public string Color = default!;

    [DataField]
    public int Price = 30;

    [DataField]
    public int Order;
}
