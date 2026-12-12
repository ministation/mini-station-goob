// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Configuration;

namespace Content.Shared.CCVar;

public sealed partial class CCVars
{
    /// <summary>
    ///     Plays the round end cinematic (result screen and the Star Wars style crawl) instead of the
    ///     round end summary window. The summary window is not opened while the cinematic plays.
    /// </summary>
    public static readonly CVarDef<bool> RoundEndCinematic =
        CVarDef.Create("game.round_end_cinematic", true, CVar.SERVER | CVar.REPLICATED);
}
