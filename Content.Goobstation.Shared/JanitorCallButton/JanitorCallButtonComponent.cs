// SPDX-FileCopyrightText: 2026 Goob Station Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Shared.JanitorCallButton;

[RegisterComponent]
public sealed partial class JanitorCallButtonComponent : Component
{
    [DataField]
    public bool Enabled;
}

public readonly record struct JanitorCallButtonPressedEvent;
