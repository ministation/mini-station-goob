// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Collections.Generic;
using System.Linq;
using Content.Client._Mini.RoundEnd;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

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
            Assert.That(content.Detail, Does.Contain("1234"));
            Assert.That(content.Crawl, Does.Contain("Синдикат выполнил цель"));
            Assert.That(content.Crawl, Does.Contain("Станция потеряна"), "the crawl must keep the authored case");
            Assert.That(content.Crawl.Any(line => line.Contains('[') || line.Contains(']')), Is.False);
            Assert.That(content.Crawl.Any(line => line.Contains("x2")), Is.False, "icon listings must be dropped");
            Assert.That(content.Crawl, Does.Contain("(Used 25 TC)"));

            var crimson = content.StyledCrawl.SelectMany(paragraph => paragraph)
                .First(run => run.Text.Contains("Синдикат"));
            Assert.That(crimson.Color, Is.EqualTo(Color.Red), "authored colors must be kept");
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

    private RoundEndCinematicUIController GetController()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        return ui.GetUIController<RoundEndCinematicUIController>();
    }

    private static RoundEndMessageEvent MakeEvent()
    {
        return new RoundEndMessageEvent(
            "Секрет",
            "\n[color=red]Синдикат выполнил цель[/color]\n[bold]Станция потеряна[/bold]" +
            "\n(Used 25 TC)\n\n[font size=30]\\[[tex path=\"/Textures/Objects/Gun.rsi\" state=\"icon\" " +
            "tooltip=\"Пистолет - 25 TC\"]x2\\][/font]",
            TimeSpan.FromMinutes(42),
            1234,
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
