// SPDX-FileCopyrightText: 2026 Mini Station
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Configuration;

namespace Content.Shared.CCVar;

public sealed partial class CCVars
{
    /// <summary>
    ///     Shows the animated role introduction after a normal or late-join spawn.
    /// </summary>
    public static readonly CVarDef<bool> RoundIntro =
        CVarDef.Create("game.round_intro", true, CVar.SERVER | CVar.REPLICATED);
}
