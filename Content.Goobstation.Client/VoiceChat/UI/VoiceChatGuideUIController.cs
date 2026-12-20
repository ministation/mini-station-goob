// SPDX-FileCopyrightText: 2026 Goob Station Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.UserInterface.Controllers;

namespace Content.Goobstation.Client.VoiceChat.UI;

public sealed partial class VoiceChatGuideUIController : UIController
{
    [Dependency] private VoiceChatManager _voice = default!;

    private VoiceChatGuideWindow? _window;

    public bool Open()
    {
        if (!_voice.RequestLink())
            return false;

        if (_window != null)
        {
            _window.MoveToFront();
            return true;
        }

        var window = new VoiceChatGuideWindow();
        window.OnClose += () =>
        {
            if (_window == window)
                _window = null;
        };

        _window = window;
        window.OpenCentered();
        return true;
    }
}
