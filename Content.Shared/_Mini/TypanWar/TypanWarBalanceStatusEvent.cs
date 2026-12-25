// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

[Serializable, NetSerializable]
public sealed class TypanWarBalanceStatusEvent : EntityEventArgs
{
    public bool Active;
    public bool AllowNanotrasen;
    public bool AllowTypan;
    public int NtJoined;
    public int TypanJoined;

    public TypanWarBalanceStatusEvent()
    {
    }

    public TypanWarBalanceStatusEvent(
        bool active,
        bool allowNanotrasen,
        bool allowTypan,
        int ntJoined,
        int typanJoined)
    {
        Active = active;
        AllowNanotrasen = allowNanotrasen;
        AllowTypan = allowTypan;
        NtJoined = ntJoined;
        TypanJoined = typanJoined;
    }
}
