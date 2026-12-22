// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameObjects;

namespace Content.Server.Spawners.Components;

/// <summary>
/// Marks a cryo pod created at runtime for an extra spawn. Deleted as soon as the pod is empty again.
/// </summary>
[RegisterComponent]
public sealed partial class TemporaryCryoPodComponent : Component
{
}
