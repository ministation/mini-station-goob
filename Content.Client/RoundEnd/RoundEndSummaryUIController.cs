// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Mini.RoundEnd;
using Content.Client.Popups;
using Content.Client.GameTicking.Managers;
using Content.Shared.GameTicking;
using Content.Shared.Input;
using JetBrains.Annotations;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;

namespace Content.Client.RoundEnd;

[UsedImplicitly]
public sealed class RoundEndSummaryUIController : UIController,
    IOnSystemLoaded<ClientGameTicker>
{
    [Dependency] private readonly IInputManager _input = default!;
    [Dependency] private readonly IFileDialogManager _fileDialogManager = default!; // CorvaxGoob-PhotoCamera

    private RoundEndSummaryWindow? _window;

    private void ToggleScoreboardWindow(ICommonSession? session = null)
    {
        var cinematic = UIManager.GetUIController<RoundEndCinematicUIController>();
        if (cinematic.WillPlay())
        {
            // Mini: F9 replays the cinematic instead of toggling the summary window.
            cinematic.ReplayLast();
            return;
        }

        if (_window == null)
            return;

        if (_window.IsOpen)
        {
            _window.Close();
        }
        else
        {
            _window.OpenCenteredRight();
            _window.MoveToFront();
        }
    }

    public void OpenRoundEndSummaryWindow(RoundEndMessageEvent message)
    {
        // Mini: the round end cinematic replaces the summary window, so nothing is opened over it.
        if (UIManager.GetUIController<RoundEndCinematicUIController>().WillPlay())
            return;

        // Don't open duplicate windows (mainly for replays).
        if (_window?.RoundId == message.RoundId)
            return;

        _window = new RoundEndSummaryWindow(message.GamemodeTitle, message.RoundEndText,
            message.RoundDuration, message.RoundId, message.AllPlayersEndInfo, EntityManager, _fileDialogManager); // CorvaxGoob-PhotoCamera
        UIManager.GetUIController<PopupUIController>().BringToFront();
    }

    public void OnSystemLoaded(ClientGameTicker system)
    {
        _input.SetInputCommand(ContentKeyFunctions.ToggleRoundEndSummaryWindow,
            // F9 is a Toggle binding, so the engine alternates enabled and disabled on each press.
            InputCmdHandler.FromDelegate(ToggleScoreboardWindow, ToggleScoreboardWindow));
    }
}
