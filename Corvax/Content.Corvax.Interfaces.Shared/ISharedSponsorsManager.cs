// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Network;

namespace Content.Corvax.Interfaces.Shared;

public interface ISharedSponsorsManager
{
    public void Initialize();

    // Client
    public List<string> GetClientPrototypes();

    // Server
    public bool TryGetServerPrototypes(NetUserId userId, [NotNullWhen(true)] out List<string>? prototypes);
    public int GetServerExtraCharSlots(NetUserId userId);
    public bool HaveServerPriorityJoin(NetUserId userId);

    // Shared
    public bool TryGetTierNameForPrototype(string prototypeId, [NotNullWhen(true)] out string? tierName);
}
