// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Prototypes;

namespace Content.Server._Mini.TypanWar;

[RegisterComponent]
public sealed partial class SectorDeflectorComponent : Component
{
    public const float ActivationSpeed = 10f;

    [DataField]
    public EntProtoId Effect = "SectorDeflectorNT";
}
