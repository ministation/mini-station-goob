// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Collections.Generic;
using System.Linq;
using Content.Client._Mini.RoundEnd;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Client.RoundEnd;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Input;
using Robust.Client.UserInterface;
using Robust.Client.State;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Input.Binding;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class RoundEndCinematicTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    protected override PoolSettings Settings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [Test]
    public async Task BuildContentStripsMarkupAndIconListings()
    {
        RoundEndCinematicUIController.CinematicContent content = default;
        await Client.WaitPost(() =>
        {
            content = RoundEndCinematicUIController.BuildContent(MakeEvent());
        });

        Assert.Multiple(() =>
        {
            Assert.That(content.Title, Is.EqualTo("СИНДИКАТ ВЫПОЛНИЛ ЦЕЛЬ"));
            Assert.That(content.Subtitle, Is.EqualTo("СЕКРЕТ"));
            Assert.That(content.Detail, Is.EqualTo("РАУНД №1234 ДЛИЛСЯ 42 МИНУТЫ, В НЁМ УЧАСТВОВАЛИ 2 ИГРОКА."));
            Assert.That(content.Crawl, Does.Contain("В этом раунде действовал режим «Секрет»."));
            Assert.That(content.Crawl, Does.Contain("Раунд №1234 длился 42 минуты, в нём участвовали 2 игрока."));
            Assert.That(content.Crawl, Does.Contain("Синдикат выполнил цель"));
            Assert.That(content.Crawl, Does.Contain("Станция потеряна"), "the crawl must keep the authored case");
            Assert.That(content.Crawl, Does.Contain("Как специалист из Cybersun Industries действует Жорона Кушнеев (xmenlolgmem). Вот какие цели были поставлены:"));
            Assert.That(content.Crawl, Does.Contain("Заказчик: Синдикат."));
            Assert.That(content.Crawl, Does.Contain("Цель «Украсть золотой слиток» провалена (0%)."));
            Assert.That(content.Crawl, Does.Contain("На снаряжение потрачено 25 ТК."));
            Assert.That(content.Crawl, Does.Contain("В раунде участвовал 1 антагонист. За игрой наблюдал 1 наблюдатель."));
            Assert.That(content.Crawl.Any(line => line.Contains('[') || line.Contains(']')), Is.False);
            Assert.That(content.Crawl.Any(line => line.Contains("x2")), Is.False, "icon listings must be dropped");
            Assert.That(content.Crawl.Any(line => line.Contains("Mini Station")), Is.False, "the footer must be gone");

            var crimson = content.StyledCrawl.SelectMany(paragraph => paragraph)
                .First(run => run.Text.Contains("Синдикат"));
            Assert.That(crimson.Color, Is.EqualTo(Color.Red), "authored colors must be kept");
        });
    }

    [Test]
    public async Task RoundEndTextReadsAsSentences()
    {
        var loc = Server.ResolveDependency<ILocalizationManager>();
        await Task.CompletedTask;

        Assert.Multiple(() =>
        {
            Assert.That(loc.GetString("objectives-round-end-result", ("count", 1), ("agent", "предатель")),
                Is.EqualTo("В раунде играл 1 игрок с ролью «предатель»."));
            Assert.That(loc.GetString("objectives-round-end-result", ("count", 2), ("agent", "предатель")),
                Is.EqualTo("В раунде играли 2 игрока с ролью «предатель»."));
            Assert.That(loc.GetString("objectives-round-end-result", ("count", 5), ("agent", "предатель")),
                Is.EqualTo("В раунде играли 5 игроков с ролью «предатель»."));
            Assert.That(loc.GetString("objectives-round-end-result-in-custody", ("count", 1), ("custody", 1), ("agent", "предатель")),
                Is.EqualTo("Предатель арестован."));
            Assert.That(loc.GetString("objectives-round-end-result-in-custody", ("count", 3), ("custody", 1), ("agent", "предатель")),
                Is.EqualTo("Арестовано 1 из 3 предателей."));
            Assert.That(loc.GetString("objectives-with-objectives", ("title", "Жорона Кушнеев (xmenlolgmem)"), ("agent", "специалист из Cybersun Industries")),
                Is.EqualTo("Как специалист из Cybersun Industries действует Жорона Кушнеев (xmenlolgmem). Вот какие цели были поставлены:"));
            Assert.That(loc.GetString("objectives-no-objectives", ("title", "Иван (ivan)"), ("agent", "предатель")),
                Is.EqualTo("Как предатель действует Иван (ivan), но целей у игрока не было."));
            Assert.That(loc.GetString("objectives-objective-fail", ("objective", "Украсть слиток"), ("progress", 0f)),
                Does.StartWith("Цель «Украсть слиток» [color=red]провалена[/color] (").And.EndWith(")."));
            Assert.That(loc.GetString("manifest-listing-entry-start", ("spent", "25 ТК")),
                Is.EqualTo("На снаряжение потрачено 25 ТК."));
        });
    }

    [Test]
    public async Task CinematicRunsAndCleansUp()
    {
        var paragraphs = Array.Empty<string>();
        var crawlLines = new List<string>();
        var started = false;
        var finished = false;
        await Client.WaitPost(() =>
        {
            var controller = GetController();
            controller.Play(MakeEvent());
            controller.FrameUpdate(new FrameEventArgs(0f));
            started = controller.IsActive;
            paragraphs = controller.CrawlParagraphs.ToArray();

            for (var i = 0; i < 40 && controller.CrawlLines.Count == 0; i++)
                controller.FrameUpdate(new FrameEventArgs(0.25f));

            crawlLines.AddRange(controller.CrawlLines);

            for (var i = 0; i < 600 && controller.IsActive; i++)
                controller.FrameUpdate(new FrameEventArgs(0.25f));

            finished = !controller.IsActive;
        });

        Assert.Multiple(() =>
        {
            Assert.That(started, Is.True, "the cinematic did not start");
            Assert.That(paragraphs, Does.Contain("Синдикат выполнил цель"));
            Assert.That(crawlLines, Has.Some.Contains("Синдикат"));
            Assert.That(finished, Is.True, "the cinematic did not clean up");
        });
    }

    [Test]
    public async Task F9ReplaysLastCinematic()
    {
        var handler = default(InputCmdHandler);
        var controller = default(RoundEndCinematicUIController);
        var ignoredDuringPlayback = false;

        await Client.WaitPost(() =>
        {
            handler = InputManager.GetInputCommand(ContentKeyFunctions.ToggleRoundEndSummaryWindow);
            controller = GetController();
            controller.Play(MakeEvent());
            controller.FrameUpdate(new FrameEventArgs(0f));

            for (var i = 0; i < 40 && controller.CrawlLines.Count == 0; i++)
                controller.FrameUpdate(new FrameEventArgs(0.25f));

            var linesBefore = controller.CrawlLines.Count;
            handler?.Enabled(null);
            controller.FrameUpdate(new FrameEventArgs(0f));
            ignoredDuringPlayback = controller.IsActive && linesBefore > 0 && controller.CrawlLines.Count == linesBefore;

            AdvanceUntilIdle(controller);
        });

        Assert.That(handler, Is.Not.Null, "F9 must have a command bound to ToggleRoundEndSummaryWindow");
        Assert.That(controller!.IsActive, Is.False, "the first playback did not finish");

        var replayStarted = false;
        var replayFromTitle = false;
        await Client.WaitPost(() =>
        {
            // F9 is a Toggle binding: the next press arrives through the disabled delegate.
            handler!.Disabled(null);
            controller!.FrameUpdate(new FrameEventArgs(0f));
            replayStarted = controller.IsActive;
            replayFromTitle = controller.IsActive && controller.CrawlLines.Count == 0;
        });

        Assert.That(replayStarted, Is.True, "F9 must replay the last cinematic");
        Assert.That(replayFromTitle, Is.True, "the replay must start from the title card");

        var secondReplayStarted = false;
        await Client.WaitPost(() =>
        {
            AdvanceUntilIdle(controller!);
            handler!.Enabled(null);
            controller!.FrameUpdate(new FrameEventArgs(0f));
            secondReplayStarted = controller.IsActive;
            AdvanceUntilIdle(controller);
        });

        Assert.Multiple(() =>
        {
            Assert.That(ignoredDuringPlayback, Is.True, "F9 during playback must not restart the cinematic");
            Assert.That(secondReplayStarted, Is.True, "the next F9 press must replay again");
        });
    }

    [Test]
    public async Task F9DoesNothingWithoutManifestOrAfterLeavingGameplayState()
    {
        var handler = default(InputCmdHandler);
        var controller = default(RoundEndCinematicUIController);
        var activeBeforeCinematic = false;

        await Client.WaitPost(() =>
        {
            handler = InputManager.GetInputCommand(ContentKeyFunctions.ToggleRoundEndSummaryWindow);
            controller = GetController();
            handler?.Enabled(null);
            controller.FrameUpdate(new FrameEventArgs(0f));
            activeBeforeCinematic = controller.IsActive;
        });

        Assert.That(handler, Is.Not.Null, "F9 must have a command bound to ToggleRoundEndSummaryWindow");
        Assert.That(activeBeforeCinematic, Is.False, "F9 before round end must do nothing");

        await Client.WaitPost(() =>
        {
            controller!.Play(MakeEvent());
            controller.FrameUpdate(new FrameEventArgs(0f));
            AdvanceUntilIdle(controller);
        });
        Assert.That(controller!.IsActive, Is.False);

        var state = Client.ResolveDependency<IStateManager>();
        var activeAfterStateChange = false;
        try
        {
            await Client.WaitPost(() =>
            {
                state.RequestStateChange<LobbyState>();
                handler!.Disabled(null);
                controller.FrameUpdate(new FrameEventArgs(0f));
                activeAfterStateChange = controller.IsActive;
            });
        }
        finally
        {
            await Client.WaitPost(() => state.RequestStateChange<GameplayState>());
        }

        Assert.That(activeAfterStateChange, Is.False, "F9 must not replay a cinematic after leaving GameplayState");
    }

    [Test]
    public async Task F9TogglesSummaryWindowWhenCinematicSuppressed()
    {
        var handler = default(InputCmdHandler);
        var window = default(RoundEndSummaryWindow);
        var openedWithReducedMotion = false;
        var closedByF9 = false;
        var reopenedByF9 = false;
        var openedWithCinematicOff = false;
        var closedByF9Again = false;

        var wasReducedMotion = Client.CfgMan.GetCVar(CCVars.ReducedMotion);
        var wasRoundEndCinematic = Server.CfgMan.GetCVar(CCVars.RoundEndCinematic);

        try
        {
            await Client.WaitPost(() =>
            {
                Client.CfgMan.SetCVar(CCVars.ReducedMotion, true);
                handler = InputManager.GetInputCommand(ContentKeyFunctions.ToggleRoundEndSummaryWindow);
                UiMan.GetUIController<RoundEndSummaryUIController>().OpenRoundEndSummaryWindow(MakeSummaryEvent(roundId: 4321));
                openedWithReducedMotion = TryFindWindow<RoundEndSummaryWindow>(out window);
            });

            Assert.That(handler, Is.Not.Null, "F9 must have a command bound to ToggleRoundEndSummaryWindow");
            Assert.That(openedWithReducedMotion, Is.True, "ReducedMotion must keep the regular summary window");

            await Client.WaitPost(() =>
            {
                handler!.Enabled(null);
                closedByF9 = !window!.IsOpen;
                handler!.Disabled(null);
                reopenedByF9 = window!.IsOpen;

                if (window.IsOpen)
                    window.Close();

                Client.CfgMan.SetCVar(CCVars.ReducedMotion, false);
            });

            // RoundEndCinematic is a replicated server CVar, so the client has to wait for the sync.
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.RoundEndCinematic, false));
            await Pair.RunTicksSync(5);

            await Client.WaitPost(() =>
            {
                UiMan.GetUIController<RoundEndSummaryUIController>().OpenRoundEndSummaryWindow(MakeSummaryEvent(roundId: 4322));
                openedWithCinematicOff = TryFindWindow<RoundEndSummaryWindow>(out var newWindow);
                if (openedWithCinematicOff)
                    window = newWindow;

                handler!.Enabled(null);
                closedByF9Again = openedWithCinematicOff && !window!.IsOpen;
            });

            Assert.That(openedWithCinematicOff, Is.True, "RoundEndCinematic=false must keep the regular summary window");
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (window is { IsOpen: true })
                    window.Close();
                Client.CfgMan.SetCVar(CCVars.ReducedMotion, wasReducedMotion);
            });

            await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.RoundEndCinematic, wasRoundEndCinematic));
            await Pair.RunTicksSync(5);
        }

        Assert.Multiple(() =>
        {
            Assert.That(closedByF9, Is.True, "F9 must close the summary window");
            Assert.That(reopenedByF9, Is.True, "F9 must open the summary window again");
            Assert.That(closedByF9Again, Is.True, "F9 must toggle the summary window when the cinematic is off");
        });
    }

    private RoundEndCinematicUIController GetController()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        return ui.GetUIController<RoundEndCinematicUIController>();
    }

    private static void AdvanceUntilIdle(RoundEndCinematicUIController controller)
    {
        for (var i = 0; i < 600 && controller.IsActive; i++)
            controller.FrameUpdate(new FrameEventArgs(0.25f));
    }

    private static RoundEndMessageEvent MakeSummaryEvent(int roundId)
    {
        return new RoundEndMessageEvent(
            "Секрет",
            "Раунд окончен.",
            TimeSpan.FromMinutes(42),
            roundId,
            2,
            Array.Empty<RoundEndMessageEvent.RoundEndPlayerInfo>(),
            null);
    }

    private static RoundEndMessageEvent MakeEvent(int roundId = 1234)
    {
        return new RoundEndMessageEvent(
            "Секрет",
            "\n[color=red]Синдикат выполнил цель[/color]\n[bold]Станция потеряна[/bold]" +
            "\nВ раунде играл 1 игрок с ролью «предатель»." +
            "\nКак специалист из Cybersun Industries действует [color=yellow]Жорона Кушнеев[/color] (xmenlolgmem). Вот какие цели были поставлены:" +
            "\nЗаказчик: [color=crimson]Синдикат[/color]." +
            "\nЦель «Украсть [color=red]золотой слиток[/color]» провалена (0%)." +
            "\nНа снаряжение потрачено 25 ТК." +
            "\n\n[font size=30]\\[[tex path=\"/Textures/Objects/Gun.rsi\" state=\"icon\" " +
            "tooltip=\"Пистолет - 25 TC\"]x2\\][/font]",
            TimeSpan.FromMinutes(42),
            roundId,
            2,
            new[]
            {
                new RoundEndMessageEvent.RoundEndPlayerInfo
                {
                    PlayerOOCName = "antag",
                    PlayerICName = "Антагонист",
                    Role = "CargoTechnician",
                    Antag = true,
                },
                new RoundEndMessageEvent.RoundEndPlayerInfo
                {
                    PlayerOOCName = "observer",
                    PlayerICName = "Наблюдатель",
                    Role = "Observer",
                    Observer = true,
                },
            },
            null);
    }
}
