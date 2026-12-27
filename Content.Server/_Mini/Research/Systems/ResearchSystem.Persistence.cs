// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server.Research.Systems;

public sealed partial class ResearchSystem
{
    /// <summary>
    /// Captures the persistent research state of a technology database.
    /// </summary>
    public TechnologyDatabaseSnapshot CaptureTechnologyDatabase(TechnologyDatabaseComponent database)
    {
        return new TechnologyDatabaseSnapshot
        {
            MainDiscipline = database.MainDiscipline?.Id,
            ResearchedTechnologies = database.ResearchedTechnologies.Select(id => id.Id).ToList(),
            UnlockedExperiments = new List<string>(database.UnlockedExperiments),
            CompletedExperiments = new List<string>(database.CompletedExperiments),
            SkippedExperiments = new List<string>(database.SkippedExperiments),
            ExperimentProgress = database.ExperimentProgress
                .Select(progress => new ResearchExperimentProgressSnapshot
                {
                    ExperimentId = progress.ExperimentId,
                    Progress = progress.Progress,
                    Target = progress.Target,
                    UniqueProgressKeys = progress.UniqueProgressKeys
                        .Where(key => key.StartsWith("proto:", StringComparison.Ordinal))
                        .ToList(),
                    CompletedAtTicks = progress.CompletedAt?.Ticks,
                })
                .ToList(),
            RevealedTechnologies = database.RevealedTechnologies.Select(id => id.Id).ToList(),
            DiscoveryProgress = database.DiscoveryProgress
                .Select(progress => new TechnologyDiscoveryProgressSnapshot
                {
                    TechnologyId = progress.TechnologyId,
                    RequirementId = progress.RequirementId,
                    Progress = progress.Progress,
                    Target = progress.Target,
                    CompletedAtTicks = progress.CompletedAt?.Ticks,
                })
                .ToList(),
            UnlockedInfrastructure = new List<string>(database.UnlockedInfrastructure),
        };
    }

    /// <summary>
    /// Applies a persisted research state to a technology database and refreshes derived state.
    /// </summary>
    public void RestoreTechnologyDatabase(
        EntityUid uid,
        TechnologyDatabaseComponent database,
        TechnologyDatabaseSnapshot snapshot)
    {
        if (!string.IsNullOrWhiteSpace(snapshot.MainDiscipline) &&
            PrototypeManager.HasIndex<TechDisciplinePrototype>(new ProtoId<TechDisciplinePrototype>(snapshot.MainDiscipline)))
        {
            database.MainDiscipline = new ProtoId<TechDisciplinePrototype>(snapshot.MainDiscipline);
        }
        else
        {
            database.MainDiscipline = null;
        }

        database.ResearchedTechnologies = snapshot.ResearchedTechnologies
            .Where(id => PrototypeManager.HasIndex<TechnologyPrototype>(new ProtoId<TechnologyPrototype>(id)))
            .Select(id => new ProtoId<TechnologyPrototype>(id))
            .Distinct()
            .ToList();
        database.UnlockedExperiments = new List<string>(snapshot.UnlockedExperiments);
        database.CompletedExperiments = new List<string>(snapshot.CompletedExperiments);
        database.SkippedExperiments = new List<string>(snapshot.SkippedExperiments);
        database.ExperimentProgress = snapshot.ExperimentProgress
            .Select(progress => new ResearchExperimentProgress
            {
                ExperimentId = progress.ExperimentId,
                Progress = progress.Progress,
                Target = progress.Target,
                UniqueProgressKeys = progress.UniqueProgressKeys
                    .Where(key => key.StartsWith("proto:", StringComparison.Ordinal))
                    .ToHashSet(),
                ScannedEntities = new HashSet<NetEntity>(),
                CompletedAt = progress.CompletedAtTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null,
            })
            .ToList();
        database.RevealedTechnologies = snapshot.RevealedTechnologies
            .Where(id => PrototypeManager.HasIndex<TechnologyPrototype>(new ProtoId<TechnologyPrototype>(id)))
            .Select(id => new ProtoId<TechnologyPrototype>(id))
            .Distinct()
            .ToList();
        database.DiscoveryProgress = snapshot.DiscoveryProgress
            .Select(progress => new TechnologyDiscoveryProgress
            {
                TechnologyId = new ProtoId<TechnologyPrototype>(progress.TechnologyId),
                RequirementId = progress.RequirementId,
                Progress = progress.Progress,
                Target = progress.Target,
                CompletedAt = progress.CompletedAtTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null,
            })
            .ToList();
        database.UnlockedInfrastructure = new List<string>(snapshot.UnlockedInfrastructure);

        RecalculateTechnologyState(uid, database);
        UpdateTechnologyCards(uid, database);
        Dirty(uid, database);

        var ev = new TechnologyDatabaseModifiedEvent(database.UnlockedRecipes);
        RaiseLocalEvent(uid, ref ev);
    }
}

public sealed class TechnologyDatabaseSnapshot
{
    public string? MainDiscipline { get; set; }
    public List<string> ResearchedTechnologies { get; set; } = new();
    public List<string> UnlockedExperiments { get; set; } = new();
    public List<string> CompletedExperiments { get; set; } = new();
    public List<string> SkippedExperiments { get; set; } = new();
    public List<ResearchExperimentProgressSnapshot> ExperimentProgress { get; set; } = new();
    public List<string> RevealedTechnologies { get; set; } = new();
    public List<TechnologyDiscoveryProgressSnapshot> DiscoveryProgress { get; set; } = new();
    public List<string> UnlockedInfrastructure { get; set; } = new();
}

public sealed class ResearchExperimentProgressSnapshot
{
    public string ExperimentId { get; set; } = string.Empty;
    public int Progress { get; set; }
    public int Target { get; set; }
    public List<string> UniqueProgressKeys { get; set; } = new();
    public long? CompletedAtTicks { get; set; }
}

public sealed class TechnologyDiscoveryProgressSnapshot
{
    public string TechnologyId { get; set; } = string.Empty;
    public string RequirementId { get; set; } = string.Empty;
    public int Progress { get; set; }
    public int Target { get; set; }
    public long? CompletedAtTicks { get; set; }
}

/// <summary>
/// Raised directed on a research server after its map initialization is complete.
/// Used by fork code to restore persisted state after the base server init runs.
/// </summary>
public sealed class ResearchServerMapInitEvent : EntityEventArgs
{
}
