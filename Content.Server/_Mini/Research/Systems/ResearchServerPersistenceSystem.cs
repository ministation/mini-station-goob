// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Text.Json;
using Content.Server.Research.Systems;
using Content.Shared._Mini.Research;
using Content.Shared.GameTicking;
using Content.Shared.Research.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.Server._Mini.Research.Systems;

/// <summary>
/// Saves research state of station and Typan R&amp;D servers when the shipyard stores shuttles,
/// and restores it on the fresh servers spawned in the next round.
/// </summary>
public sealed class ResearchServerPersistenceSystem : EntitySystem
{
    private static readonly ResPath StoragePath = new("/research_servers.json");

    private static readonly HashSet<string> PersistedNetworks = new()
    {
        "StationResearchNet",
        "TypanResearchNet",
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly ResearchSystem _research = default!;

    private readonly HashSet<string> _handledNetworksThisRound = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ResearchServerComponent, ResearchServerMapInitEvent>(OnServerMapInit);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    internal void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _handledNetworksThisRound.Clear();
    }

    /// <summary>
    /// Captures the current station/Typan R&amp;D research state to user data.
    /// </summary>
    public void SaveResearchState()
    {
        try
        {
            var snapshots = ReadSnapshots();
            var best = new Dictionary<string, (int Id, ResearchServerSnapshot Snapshot)>();

            var query = EntityQueryEnumerator<ResearchServerComponent, TechnologyDatabaseComponent>();
            while (query.MoveNext(out _, out var server, out var database))
            {
                if (!PersistedNetworks.Contains(server.NetworkId))
                    continue;

                if (best.TryGetValue(server.NetworkId, out var existing) && existing.Id <= server.Id)
                    continue;

                best[server.NetworkId] = (server.Id, new ResearchServerSnapshot
                {
                    ServerName = server.ServerName,
                    Points = server.Points,
                    PointBalances = server.PointBalances
                        .Select(balance => new ResearchPointBalanceSnapshot
                        {
                            Type = balance.Type,
                            Amount = balance.Amount,
                        })
                        .ToList(),
                    Database = _research.CaptureTechnologyDatabase(database),
                });
            }

            if (best.Count == 0)
                return;

            foreach (var (networkId, entry) in best)
            {
                snapshots[networkId] = entry.Snapshot;
                _handledNetworksThisRound.Add(networkId);
            }

            using var writer = _resources.UserData.OpenWriteText(StoragePath);
            writer.Write(JsonSerializer.Serialize(snapshots, JsonOptions));
        }
        catch (Exception e)
        {
            Log.Warning($"Could not save research server state: {e}");
        }
    }

    private void OnServerMapInit(Entity<ResearchServerComponent> ent, ref ResearchServerMapInitEvent args)
    {
        if (!PersistedNetworks.Contains(ent.Comp.NetworkId))
            return;

        if (!_handledNetworksThisRound.Add(ent.Comp.NetworkId))
            return;

        if (!TryComp<TechnologyDatabaseComponent>(ent, out var database))
            return;

        var snapshots = ReadSnapshots();
        if (!snapshots.TryGetValue(ent.Comp.NetworkId, out var snapshot))
            return;

        RestoreSnapshot(ent, database, snapshot);
    }

    private void RestoreSnapshot(
        Entity<ResearchServerComponent> ent,
        TechnologyDatabaseComponent database,
        ResearchServerSnapshot snapshot)
    {
        var server = ent.Comp;

        if (!string.IsNullOrWhiteSpace(snapshot.ServerName))
            server.ServerName = snapshot.ServerName;

        server.PointBalances = snapshot.PointBalances
            .Select(balance => new ResearchPointAmount
            {
                Type = string.IsNullOrWhiteSpace(balance.Type) ? "General" : balance.Type,
                Amount = balance.Amount,
            })
            .ToList();

        if (!server.PointBalances.Any(balance => balance.Type == "General"))
        {
            server.PointBalances.Add(new ResearchPointAmount
            {
                Type = "General",
                Amount = snapshot.Points,
            });
        }

        server.Points = server.PointBalances.First(balance => balance.Type == "General").Amount;

        Dirty(ent.Owner, server);
        _research.RestoreTechnologyDatabase(ent.Owner, database, snapshot.Database);
    }

    private Dictionary<string, ResearchServerSnapshot> ReadSnapshots()
    {
        try
        {
            if (!_resources.UserData.TryReadAllText(StoragePath, out var text))
                return new Dictionary<string, ResearchServerSnapshot>();

            return JsonSerializer.Deserialize<Dictionary<string, ResearchServerSnapshot>>(text) ??
                   new Dictionary<string, ResearchServerSnapshot>();
        }
        catch (Exception e)
        {
            Log.Warning($"Could not read research server state: {e}");
            return new Dictionary<string, ResearchServerSnapshot>();
        }
    }

    private sealed class ResearchServerSnapshot
    {
        public string ServerName { get; set; } = string.Empty;
        public int Points { get; set; }
        public List<ResearchPointBalanceSnapshot> PointBalances { get; set; } = new();
        public TechnologyDatabaseSnapshot Database { get; set; } = new();
    }

    private sealed class ResearchPointBalanceSnapshot
    {
        public string Type { get; set; } = string.Empty;
        public int Amount { get; set; }
    }
}
