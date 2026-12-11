// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.Ranching;

[Serializable, NetSerializable]
public enum RanchScannerUiKey : byte
{
    Key,
}

/// <summary>
/// Text that the ranch scanner window shows.
/// </summary>
[Serializable, NetSerializable]
public sealed class RanchScannerState(string text) : BoundUserInterfaceState
{
    public readonly string Text = text;
}
