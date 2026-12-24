// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.Locations;

/// <summary>
///     Sent to a player when they enter the deflector shield of a station or outpost.
/// </summary>
[Serializable, NetSerializable]
public sealed class LocationCaptionEvent : EntityEventArgs
{
    public readonly string Text;

    public LocationCaptionEvent(string text)
    {
        Text = text;
    }
}
