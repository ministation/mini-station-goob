// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Mini.Locations;

/// <summary>
///     Sent to a player when they enter the deflector shield of a station or outpost,
///     or when their sector zone changes. A zone caption carries a colored title and
///     a smaller second-line description; location captions only carry a title.
/// </summary>
[Serializable, NetSerializable]
public sealed class LocationCaptionEvent : EntityEventArgs
{
    public static readonly Color DefaultColor = Color.FromHex("#F3E9D2");

    public readonly string Text;
    public readonly string? Description;
    public readonly Color Color;

    public LocationCaptionEvent(string text)
        : this(text, null, DefaultColor)
    {
    }

    public LocationCaptionEvent(string text, string? description, Color color)
    {
        Text = text;
        Description = description;
        Color = color;
    }
}
