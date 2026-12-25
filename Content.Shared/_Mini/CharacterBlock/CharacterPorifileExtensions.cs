// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Content.Shared.Preferences;

namespace Content.Shared._Mini.CharacterBlock;

public static class CharacterPorifileExtensions
{
    public static string BuildId(this HumanoidCharacterProfile profile)
    {
        return profile.Name + profile.Sex + profile.Species;
    }
}
