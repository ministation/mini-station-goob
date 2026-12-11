// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0


using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.Ranching;

/// <summary>
/// Do-after used by a rooster to sit on and fertilize an egg.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class RanchingFertilizeDoAfterEvent : SimpleDoAfterEvent;
