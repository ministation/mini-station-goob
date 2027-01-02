// SPDX-FileCopyrightText: 2026 tgstation
// SPDX-License-Identifier: LicenseRef-tgstation-1.0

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
