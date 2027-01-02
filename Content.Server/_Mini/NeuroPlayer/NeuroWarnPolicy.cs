// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Network;

namespace Content.Server._Mini.NeuroPlayer;

/// <summary>
/// Мини: механические ограничения варнов ИИ-администратора. Варн выдается только по обращению
/// на другого игрока и только после успешного read_logs по цели, а срок действия задается
/// neuroahelp.warn_expiry_days (0 = без срока).
/// </summary>
public static class NeuroWarnPolicy
{
    /// <summary>Срок действия варна: null, если срок не задан (0 или отрицательное значение).</summary>
    public static DateTime? GetExpiry(DateTime nowUtc, int expiryDays)
    {
        return expiryDays > 0 ? nowUtc.AddDays(expiryDays) : null;
    }

    /// <summary>Причина отказа или null, если варн в этом тикете допустим.</summary>
    public static string? CheckTarget(NetUserId ticketAuthor, NetUserId target, bool hasEvidence)
    {
        if (target == ticketAuthor)
            return "Варн на автора тикета запрещен: варн выдается только по жалобе на другого игрока.";

        if (!hasEvidence)
            return "Нет логов с участием цели. Сначала сделай read_logs по этой цели и убедись в нарушении.";

        return null;
    }
}
