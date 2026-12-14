// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Collections.Generic;
using System.Linq;
using Content.Client._Mini.RoundEnd;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface;
using Robust.Shared.Localization;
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
            "\nВ раунде играл 1 игрок с ролью «предатель»." +
            "\nКак специалист из Cybersun Industries действует [color=yellow]Жорона Кушнеев[/color] (xmenlolgmem). Вот какие цели были поставлены:" +
            "\nЗаказчик: [color=crimson]Синдикат[/color]." +
            "\nЦель «Украсть [color=red]золотой слиток[/color]» провалена (0%)." +
            "\nНа снаряжение потрачено 25 ТК." +
            "\n\n[font size=30]\\[[tex path=\"/Textures/Objects/Gun.rsi\" state=\"icon\" " +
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
