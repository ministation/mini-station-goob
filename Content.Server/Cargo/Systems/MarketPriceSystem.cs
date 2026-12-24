// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Cargo.Systems;

/// <summary>
/// Periodically swings cargo sale prices by up to +/-100% per commodity category.
/// Only raw goods (ore, produce, xenobiology) and gases are affected;
/// cargo-purchased goods are excluded so buying crates and reselling cannot be arbitraged.
/// </summary>
public sealed class MarketPriceSystem : EntitySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly PricingSystem _pricing = default!;
    [Dependency] private readonly AtmosphereSystem _atmosphere = default!;

    public static readonly TimeSpan UpdateInterval = TimeSpan.FromMinutes(8);
    public const float MinMultiplier = 0.5f;
    public const float MaxMultiplier = 2f;
    private const float ExtremeChance = 0.4f;
    private const float ExtremePeakChance = 0.4f;

    private readonly Dictionary<MarketCategory, float> _modifiers = new();
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();
        ResetModifiers();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ResetModifiers());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_ticker.RunLevel != GameRunLevel.InRound)
        {
            _nextUpdate = TimeSpan.Zero;
            return;
        }

        if (_nextUpdate == TimeSpan.Zero)
        {
            _nextUpdate = _timing.CurTime + UpdateInterval;
            return;
        }

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + UpdateInterval;
        Reroll();
    }

    /// <summary>
    /// Rolls fresh multipliers for one or two categories.
    /// </summary>
    public void Reroll()
    {
        var categories = Enum.GetValues<MarketCategory>();
        _random.Shuffle(categories);
        var count = Math.Min(categories.Length, _random.Next(1, 3));
        for (var i = 0; i < count; i++)
            _modifiers[categories[i]] = RollMultiplier();
    }

    public void ResetModifiers()
    {
        foreach (var category in Enum.GetValues<MarketCategory>())
            _modifiers[category] = 1f;
        _nextUpdate = TimeSpan.Zero;
    }

    public void SetModifier(MarketCategory category, float multiplier)
    {
        _modifiers[category] = Math.Clamp(multiplier, MinMultiplier, MaxMultiplier);
    }

    private float RollMultiplier()
    {
        if (_random.Prob(ExtremeChance))
            return _random.Prob(ExtremePeakChance) ? MaxMultiplier : MinMultiplier;
        return MathF.Round(_random.NextFloat(0.6f, 1.4f) * 20f) / 20f;
    }

    public float GetModifier(MarketCategory category) => _modifiers[category];

    public float GetSellModifier(EntityUid uid)
    {
        if (HasComp<CargoPurchasedComponent>(uid))
            return 1f;
        if (TryComp<GasCanisterComponent>(uid, out _) || TryComp<GasTankComponent>(uid, out _))
            return _modifiers[MarketCategory.Gases];
        return TryComp<MarketCategoryComponent>(uid, out var category) ? _modifiers[category.Category] : 1f;
    }

    /// <summary>
    /// Returns the price cargo pays for the entity with the current market modifiers applied.
    /// Container contents are scaled per item so boxing goods cannot dodge a low market.
    /// Gas containers scale only their gas content, not the canister itself.
    /// </summary>
    public double GetSellPrice(EntityUid uid) => _pricing.GetPrice(uid) + GetMarketDelta(uid);

    // shortcut: market deltas are additive on top of PricingSystem.GetPrice; if a container's
    // own PriceCalculationEvent already includes expected contents, the delta may be approximate.
    private double GetMarketDelta(EntityUid uid)
    {
        var delta = 0.0;

        if (!HasComp<CargoPurchasedComponent>(uid))
        {
            if (TryComp<GasCanisterComponent>(uid, out var canister))
            {
                var modifier = _modifiers[MarketCategory.Gases];
                if (MathF.Abs(modifier - 1f) > 0.0001f)
                    delta += _atmosphere.GetPrice(canister.Air) * (modifier - 1f);
            }
            else if (TryComp<GasTankComponent>(uid, out var tank))
            {
                var modifier = _modifiers[MarketCategory.Gases];
                if (MathF.Abs(modifier - 1f) > 0.0001f)
                    delta += _atmosphere.GetPrice(tank.Air) * (modifier - 1f);
            }
            else if (TryComp<MarketCategoryComponent>(uid, out var category))
            {
                var modifier = _modifiers[category.Category];
                if (MathF.Abs(modifier - 1f) > 0.0001f)
                    delta += _pricing.GetPrice(uid, includeContents: false) * (modifier - 1f);
            }
        }

        if (!TryComp<ContainerManagerComponent>(uid, out var containers))
            return delta;

        foreach (var container in containers.Containers.Values)
        {
            foreach (var child in container.ContainedEntities)
                delta += GetMarketDelta(child);
        }

        return delta;
    }

    public Dictionary<string, float> GetRates()
    {
        var rates = new Dictionary<string, float>();
        foreach (var category in Enum.GetValues<MarketCategory>())
            rates[category.ToString()] = _modifiers[category];
        return rates;
    }
}
