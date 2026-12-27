# SPDX-License-Identifier: AGPL-3.0-or-later

ent-AirlockExternalGlassShuttleTransit = { ent-AirlockGlassShuttle }
    .desc = { ent-AirlockGlassShuttle.desc }
    .suffix = External, Bus (R1), Glass, Docking

ent-AirlockExternalGlassStationTransitTradeExpress = { ent-AirlockGlassShuttle }
    .desc = { ent-AirlockGlassShuttle.desc }
    .suffix = External, Bus (R2), Exclusive, Glass, Docking

ent-AirlockExternalGlassShuttleStationTransitLocked = { ent-AirlockExternalGlassShuttleLocked }
    .desc = { ent-AirlockExternalGlassShuttleLocked.desc }
    .suffix = External, Bus (R1/R2), Glass, Docking
