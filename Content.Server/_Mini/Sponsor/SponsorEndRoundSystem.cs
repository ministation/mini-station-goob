// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._Mini.AntagUnlock;
using Content.Shared.GameTicking;
using Content.SponsorImplementations.Server;
using Npgsql;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Timing;

namespace Content.Server.Sponsors;

public sealed class SponsorSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;

    private float _updateTimer;
    private const float UpdateInterval = 30f;
    private static readonly TimeSpan RetryStep = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan RetryMax = TimeSpan.FromMinutes(10);
    private TimeSpan _retryDelay = TimeSpan.Zero;
    private TimeSpan _nextRetryAt = TimeSpan.Zero;
    private int _loadInProgress;
    private bool _dbUnavailable;
    private bool _sponsorsChanged;

    public Task InitialLoadTask { get; private set; } = Task.CompletedTask;

    public record struct SponsorInfo(string Uid, int Level);
    public ImmutableList<SponsorInfo> Sponsors { get; private set; } = ImmutableList<SponsorInfo>.Empty;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        TryScheduleLoad("первичной загрузки", logSuccess: false, initial: true);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent _)
    {
        TryScheduleLoad("перезагрузки списка после раунда", logSuccess: true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Пропускаем обновление, если игра приостановлена
        if (!_timing.IsFirstTimePredicted)
            return;

        PushSponsorBypassIfChanged();

        _updateTimer += frameTime;

        if (_updateTimer < UpdateInterval)
            return;

        _updateTimer -= UpdateInterval;

        // Запускаем асинхронную загрузку, не блокируя игровой цикл
        TryScheduleLoad("периодического обновления", logSuccess: true);
    }

    private NpgsqlConnectionStringBuilder GetPostgresConnectionStringBuilder() => new()
    {
        Host = _cfg.GetCVar<string>("database.pg_host"),
        Port = _cfg.GetCVar<int>("database.pg_port"),
        Database = _cfg.GetCVar<string>("database.pg_database"),
        Username = _cfg.GetCVar<string>("database.pg_username"),
        Password = _cfg.GetCVar<string>("database.pg_password")
    };

    private void TryScheduleLoad(string source, bool logSuccess, bool initial = false)
    {
        if (_timing.CurTime < _nextRetryAt)
            return;

        // Check before Task.Run: with no database there is nothing to load, and a background task
        // can outlive the caller and log while pooled tests have no active log context.
        if (IsPostgresUnconfigured(GetPostgresConnectionStringBuilder()))
        {
            Log.Warning("[Sponsors] PostgreSQL is not configured, skipping sponsor sync.");
            return;
        }

        if (Interlocked.CompareExchange(ref _loadInProgress, 1, 0) != 0)
            return;

        var loadTask = Task.Run(async () =>
        {
            try
            {
                var loaded = await LoadSponsors();
                if (loaded && logSuccess)
                    Log.Debug($"[Sponsors] Данные обновлены после {source}.");
            }
            catch (Exception ex)
            {
                Log.Error($"[Sponsors] Не удалось загрузить список после {source}: {ex}");
            }
            finally
            {
                Interlocked.Exchange(ref _loadInProgress, 0);
            }
        });
        if (initial)
            InitialLoadTask = loadTask;
    }

    public async Task<bool> LoadSponsors()
    {
        var builder = GetPostgresConnectionStringBuilder();

        if (IsPostgresUnconfigured(builder))
        {
            Log.Warning("[Sponsors] PostgreSQL is not configured, skipping sponsor sync.");
            return false;
        }

        try
        {
            await using var dataSource = NpgsqlDataSource.Create(builder.ConnectionString);

            await using var cmd = dataSource.CreateCommand(@"
                SELECT DISTINCT da.user_id, ds.sponsor_level
                FROM discord_sponsor ds
                JOIN discord_auth da ON ds.discord_id = da.discord_id");

            await using var reader = await cmd.ExecuteReaderAsync();
            var tempList = new List<SponsorInfo>();

            while (await reader.ReadAsync())
            {
                tempList.Add(new SponsorInfo(
                    reader.GetGuid(0).ToString(),
                    reader.GetInt32(1)
                ));
            }

            _sponsorsChanged = !Sponsors.SequenceEqual(tempList);
            Sponsors = tempList.ToImmutableList();
            var legacy = new List<SponsorInfoComponent.SponsorInfo>(tempList.Count);
            foreach (var s in tempList)
                legacy.Add(new SponsorInfoComponent.SponsorInfo(s.Uid, s.Level));
            SponsorInfoComponent.listOfSponsors = legacy;
            if (_dbUnavailable)
                Log.Info("[Sponsors] Подключение к БД восстановлено.");

            _dbUnavailable = false;
            _retryDelay = TimeSpan.Zero;
            _nextRetryAt = TimeSpan.Zero;
            Log.Info($"[Sponsors] Загружено {Sponsors.Count} спонсоров из БД.");
            return true;
        }
        catch (Exception ex)
        {
            _dbUnavailable = true;
            _retryDelay = _retryDelay == TimeSpan.Zero ? RetryStep : TimeSpan.FromSeconds(Math.Min(RetryMax.TotalSeconds, _retryDelay.TotalSeconds + RetryStep.TotalSeconds));
            _nextRetryAt = _timing.CurTime + _retryDelay;

            if (_retryDelay == RetryStep)
                Log.Warning($"[Sponsors] БД недоступна ({ex.GetType().Name}: {ex.Message}). Повтор через {_retryDelay.TotalSeconds:0} сек.");
            else
                Log.Warning($"[Sponsors] БД недоступна, следующая попытка через {_retryDelay.TotalSeconds:0} сек.");

            return false;
        }
    }

    /// <summary>
    /// Sends the refreshed donor level and role unlocks to players who are already online,
    /// so a donor who connected before the sponsor list loaded does not stay locked out.
    /// </summary>
    private void PushSponsorBypassIfChanged()
    {
        if (!_sponsorsChanged)
            return;

        _sponsorsChanged = false;
        var unlock = EntityManager.System<AntagUnlockSystem>();
        IoCManager.Instance!.TryResolveType<ISponsorRecordProvider>(out var sponsorRecords);
        foreach (var session in _playerManager.Sessions)
        {
            unlock.SendDonateSponsorLevel(session);
            sponsorRecords?.SendSponsorDataToClient(session.UserId);
        }
    }

    private static bool IsPostgresUnconfigured(NpgsqlConnectionStringBuilder builder)
    {
        if (!string.IsNullOrWhiteSpace(builder.Password))
            return false;

        return builder.Host is "localhost" or "127.0.0.1";
    }
}
