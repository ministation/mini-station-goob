// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared._NF.Vehicle.Components;

/// <summary>Steer with thrusters rather than traction on the current tile.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class HoverbikeComponent : Component;
