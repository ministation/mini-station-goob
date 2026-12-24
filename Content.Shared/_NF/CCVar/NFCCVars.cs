// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Shared._NF.CCVar;

[CVarDefs]
public sealed class NFCCVars
{
    /*
     * Salvage
     */
    /// <summary>
    /// The maximum number of shuttles able to go on expedition at once.
    /// </summary>
    public static readonly CVarDef<int> SalvageExpeditionMaxActive =
        CVarDef.Create("nf14.salvage.expedition_max_active", 15, CVar.REPLICATED);

    /// <summary>
    /// Cooldown for failed missions.
    /// </summary>
    public static readonly CVarDef<float> SalvageExpeditionFailedCooldown =
        CVarDef.Create("nf14.salvage.expedition_failed_cooldown", 1200f, CVar.REPLICATED);

    /// <summary>
    /// Transit time in hyperspace in seconds.
    /// </summary>
    public static readonly CVarDef<float> SalvageExpeditionTravelTime =
        CVarDef.Create("nf14.salvage.expedition_travel_time", 50f, CVar.REPLICATED);

    /// <summary>
    /// Whether or not to skip the expedition proximity check.
    /// </summary>
    public static readonly CVarDef<bool> SalvageExpeditionProximityCheck =
        CVarDef.Create("nf14.salvage.expedition_proximity_check", true, CVar.REPLICATED);

    /*
     * Atmos
     */
    /// <summary>
    ///     If true, allows map extraction (scrubbing a planet's atmosphere).
    /// </summary>
    public static readonly CVarDef<bool> AllowMapGasExtraction =
        CVarDef.Create("nf14.atmos.allow_map_gas_extraction", false, CVar.SERVER | CVar.REPLICATED);

    /*
     * Public Transit
     */
    /// <summary>
    /// Enables the automatic public transit buses between the station and outposts.
    /// </summary>
    public static readonly CVarDef<bool> PublicTransit =
        CVarDef.Create("nf14.publictransit.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /*
     * Audio
     */
    /// <summary>
    /// The volume of expedition ending music.
    /// </summary>
    public static readonly CVarDef<float> SalvageExpeditionMusicVolume =
        CVarDef.Create("nf14.audio.expedition_music_volume", 0.50f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
