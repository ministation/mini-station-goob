// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Server.Station.Systems;
using Content.Server.StationRecords.Systems;
using Content.Shared._CorvaxGoob.AppearanceConverter;
using Content.Shared.CriminalRecords;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Security;
using Content.Shared.Station.Components;
using Content.Shared.StationRecords;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.StationRecords;

/// <summary>
/// A map that includes a station also includes its <see cref="StationRecordsComponent"/>.
/// Serializing the records used to throw with
/// "entity_serializer: Caught exception while serializing component StationRecords of entity ...":
/// the record tables were keyed by <see cref="System.Type"/>, which cannot be a YAML mapping key,
/// and the appearance profile in <see cref="GeneralStationRecord.Visual"/> and the
/// <see cref="CrimeHistory"/> entries in <see cref="CriminalRecord.History"/> had no YAML
/// serialization support.
/// </summary>
[TestFixture]
[TestOf(typeof(StationRecordsSystem))]
public sealed class StationRecordsSerializationTest
{
    private const string CrewName = "Test Crewmember";
    private const string CrimeText = "Test crime";

    [Test]
    public async Task StationWithVisualProfileCanBeSaved()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var logMan = server.ResolveDependency<ILogManager>();
        var stationSystem = entMan.System<StationSystem>();
        var records = entMan.System<StationRecordsSystem>();
        var mapLoader = entMan.System<MapLoaderSystem>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);
        try
        {
            await server.WaitAssertion(() =>
            {
                var station = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
                entMan.EnsureComponent<StationDataComponent>(station);
                entMan.EnsureComponent<StationRecordsComponent>(station);
                stationSystem.AddGridToStation(station, map.Grid.Owner);

                var visual = new AppearanceConverterVisualTransformProfile
                {
                    Name = CrewName,
                    Fingerprint = "test-prints",
                    DNA = "test-dna",
                    Age = 30,
                    SpeciesPrototype = "Human",
                    SkinColor = Color.White,
                    EyesColor = Color.Black,
                    Sex = Sex.Male,
                    Markings = new MarkingSet(),
                };
                visual.Markings!.AddBack(
                    MarkingCategories.Hair,
                    new Marking("HumanHair", new List<Color> { Color.Black }));

                var record = new GeneralStationRecord
                {
                    Name = CrewName,
                    Age = 30,
                    JobTitle = "Assistant",
                    JobPrototype = "Assistant",
                    Species = "Human",
                    Sex = Sex.Male,
                    Fingerprint = "test-prints",
                    DNA = "test-dna",
                    Visual = visual,
                };
                records.AddRecordEntry(station, record);

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveMap(map.MapUid, writer), Is.True,
                    "saving a map with a station whose records have a visual profile must not fail");
                Assert.That(writer.ToString(), Does.Contain(CrewName),
                    "the crew record should be written to the saved map");
            });

            var saveErrors = GetSaveErrors(errors);
            Assert.That(saveErrors, Is.Empty, string.Join('\n', saveErrors));
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StationWithCriminalHistoryCanBeSaved()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var logMan = server.ResolveDependency<ILogManager>();
        var stationSystem = entMan.System<StationSystem>();
        var records = entMan.System<StationRecordsSystem>();
        var mapLoader = entMan.System<MapLoaderSystem>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);
        try
        {
            await server.WaitAssertion(() =>
            {
                var station = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
                entMan.EnsureComponent<StationDataComponent>(station);
                entMan.EnsureComponent<StationRecordsComponent>(station);
                stationSystem.AddGridToStation(station, map.Grid.Owner);

                var key = records.AddRecordEntry(station, new GeneralStationRecord
                {
                    Name = CrewName,
                    JobTitle = "Assistant",
                    JobPrototype = "Assistant",
                    Species = "Human",
                    Sex = Sex.Male,
                });

                records.AddRecordEntry(key, new CriminalRecord
                {
                    Status = SecurityStatus.Wanted,
                    Reason = "Test reason",
                    InitiatorName = "Test officer",
                    History = new List<CrimeHistory>
                    {
                        new(TimeSpan.FromMinutes(5), CrimeText, "Test officer"),
                    },
                });

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveMap(map.MapUid, writer), Is.True,
                    "saving a map with a station whose criminal records have history must not fail");
                Assert.That(writer.ToString(), Does.Contain(CrimeText),
                    "the criminal history entry should be written to the saved map");
            });

            var saveErrors = GetSaveErrors(errors);
            Assert.That(saveErrors, Is.Empty, string.Join('\n', saveErrors));
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }

    private static string[] GetSaveErrors(ErrorLogCapture errors)
    {
        return errors.Snapshot()
            .Where(message =>
                message.Contains("Caught exception while serializing component StationRecords", StringComparison.Ordinal)
                || message.Contains("Encountered a reference to a missing entity", StringComparison.Ordinal))
            .ToArray();
    }

    private sealed class ErrorLogCapture : ILogHandler
    {
        private readonly List<string> _messages = new();

        public void Log(string sawmillName, LogEvent message)
        {
            if (message.Level < LogEventLevel.Error)
                return;

            lock (_messages)
                _messages.Add(message.RenderMessage());
        }

        public string[] Snapshot()
        {
            lock (_messages)
                return _messages.ToArray();
        }
    }
}
