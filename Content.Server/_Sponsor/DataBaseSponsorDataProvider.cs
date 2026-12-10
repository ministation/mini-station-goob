// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Server._Mini.AntagTokens;
using Content.Server.Database;
using Content.Server.Sponsors;
using Content.SponsorImplementations.Server;
using Content.SponsorImplementations.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._Sponsor;

public sealed class DataBaseSponsorDataProvider : ISponsorDataProvider
{
    [Dependency] private readonly IServerDbManager _dbManager = default!;
    [Dependency] private readonly IEntityManager _entityManager = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;

    private readonly ISawmill _logger;

    private readonly Dictionary<NetUserId, ISponsorData> _sponsorCache = new();
    private Task? _currentLoadTask;

    public DataBaseSponsorDataProvider()
    {
        IoCManager.InjectDependencies(this);
        _logger = Logger.GetSawmill("DataBaseSponsorDataProvider");
        _currentLoadTask = LoadSponsorCache();
    }

    public ISponsorData? GetSponsorInfo(NetUserId userId)
    {
        _currentLoadTask?.Wait();
        try
        {
            _entityManager.System<SponsorSystem>().InitialLoadTask.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _logger.Warning($"Sponsor list was not loaded, donor cosmetics are unavailable this time: {ex.Message}");
        }

        _sponsorCache.TryGetValue(userId, out var sponsorData);
        var level = _entityManager.System<AntagTokenSystem>().GetEffectiveSponsorLevel(userId);
        if (level <= 0)
            return sponsorData;

        // Groups are named by tier, so new donor levels need no C# changes.
        var prototypes = sponsorData?.Prototypes.ToList() ?? [];
        var added = false;
        for (var tier = 1; tier <= level && tier <= 5; tier++)
        {
            if (!_prototypeManager.TryIndex<SponsorGroupPrototype>($"MiniDonorTier{tier}", out var group))
                continue;

            prototypes.AddRange(group.Prototypes);
            added = true;
        }

        if (!added)
            return sponsorData;

        return new SponsorData
        {
            Guid = userId,
            Color = sponsorData?.Color,
            ExtraCharSlots = sponsorData?.ExtraCharSlots ?? 0,
            ServerPriorityJoin = sponsorData?.ServerPriorityJoin ?? false,
            Prototypes = prototypes.Distinct().ToList(),
        };
    }

    public ISponsorData? GetStoredSponsorInfo(NetUserId userId)
    {
        _currentLoadTask?.Wait();
        return _sponsorCache.TryGetValue(userId, out var sponsorData) ? sponsorData : null;
    }

    public Task SetSponsorInfo(NetUserId id, ISponsorData? data)
    {
        _currentLoadTask?.Wait();

        if (data != null)
            _sponsorCache[id] = data;
        else
            _sponsorCache.Remove(id);

        return _dbManager.SetSponsordata(id, data);
    }

    private async Task LoadSponsorCache()
    {
        _logger.Info("Caching sponsor data");
        _sponsorCache.Clear();
        var data = await _dbManager.GetSponsorData();
        foreach (var sponsorData in data)
        {
            _sponsorCache.Add(new NetUserId(sponsorData.Guid), sponsorData);
        }

        _currentLoadTask = null;
        _logger.Info($"Caching sponsor data completed. Precached: {_sponsorCache.Count}");
    }
}
