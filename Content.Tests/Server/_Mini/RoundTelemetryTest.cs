// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;
using Content.Server._Mini.Diagnostics;
using Content.Shared.CCVar;
using NUnit.Framework;

namespace Content.Tests.Server._Mini;

[TestFixture]
public sealed class RoundTelemetryTest
{
    [Test]
    public void StartLineHasRoundMapPresetPlayersAndActualCvars()
    {
        var line = RoundTelemetrySystem.BuildStartLine(42, "Box", "Box Station", "Secret", 37, 100, 15, 150, 120f);

        Assert.That(line["event"]?.GetValue<string>(), Is.EqualTo("round_start"));
        Assert.That(line["round_id"]?.GetValue<int>(), Is.EqualTo(42));
        Assert.That(line["map_id"]?.GetValue<string>(), Is.EqualTo("Box"));
        Assert.That(line["map_name"]?.GetValue<string>(), Is.EqualTo("Box Station"));
        Assert.That(line["preset_id"]?.GetValue<string>(), Is.EqualTo("Secret"));
        Assert.That(line["players"]?.GetValue<int>(), Is.EqualTo(37));
        Assert.That(line[CCVars.EmergencyShuttleAutoCallTime.Name]?.GetValue<int>(), Is.EqualTo(100));
        Assert.That(line[CCVars.EmergencyShuttleAutoCallExtensionTime.Name]?.GetValue<int>(), Is.EqualTo(15));
        Assert.That(line[CCVars.GameLobbyDuration.Name]?.GetValue<int>(), Is.EqualTo(150));
        Assert.That(line[CCVars.RoundRestartTime.Name]?.GetValue<float>(), Is.EqualTo(120f));
    }

    [Test]
    public void StartLineKeepsMissingMapAndPresetAsNull()
    {
        var line = RoundTelemetrySystem.BuildStartLine(1, null, null, null, 0, 0, 0, 0, 0f);

        Assert.That(line["map_id"], Is.Null);
        Assert.That(line["map_name"], Is.Null);
        Assert.That(line["preset_id"], Is.Null);
    }

    [Test]
    public void EndLineHasRoundDurationPlayersAndPeak()
    {
        var line = RoundTelemetrySystem.BuildEndLine(42, TimeSpan.FromSeconds(5432.34), 20, 35);

        Assert.That(line["event"]?.GetValue<string>(), Is.EqualTo("round_end"));
        Assert.That(line["round_id"]?.GetValue<int>(), Is.EqualTo(42));
        Assert.That(line["duration_seconds"]?.GetValue<double>(), Is.EqualTo(5432.3).Within(0.001));
        Assert.That(line["players"]?.GetValue<int>(), Is.EqualTo(20));
        Assert.That(line["peak_players"]?.GetValue<int>(), Is.EqualTo(35));
    }
}