// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Afk;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration.Logs;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared._Mini.Payroll;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Mini.Payroll;

public sealed partial class PayrollSystem : EntitySystem
{
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IAfkManager _afk = default!;
    [Dependency] private readonly SharedMindSystem _minds = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly IPrototypeManager _protos = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly ActionBlockerSystem _blocker = default!;
    [Dependency] private readonly PayrollCartridgeSystem _cartridges = default!;
    [Dependency] private readonly PayrollDismissalSystem _dismissal = default!;
    [Dependency] private readonly ISharedAdminLogManager _logs = default!;
    [Dependency] private readonly IChatManager _chat = default!;

    private sealed class Employee(int id, EntityUid mob, EntityUid? pda, EntityUid? card, JobPrototype job, string name, bool corporate)
    {
        public readonly int Id = id;
        public readonly EntityUid Mob = mob;
        public readonly EntityUid? Pda = pda;
        public readonly EntityUid? Card = card;
        public readonly JobPrototype Job = job;
        public readonly string Name = name;
        public readonly bool Taipan = PayrollExchange.IsTypanJob(job.ID);
        public readonly bool Corporate = corporate;
        public readonly int HourlyRate = PayrollJobGrades.GetHourlyRate(job.ID);
        public bool Managed => !Taipan && !Corporate;
        public TimeSpan Worked;
        public int Rate = 100;
        public bool Dismissed;
    }

    private readonly Dictionary<NetUserId, Employee> _crew = new();
    private readonly Dictionary<NetUserId, int> _tcWithdrawn = new();
    private int _nextId;
    private int _revision;
    private int _shiftRate = 100;
    private TimeSpan _lastSample;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
        // Ghost roles do not raise PlayerSpawnCompleteEvent; their job is already assigned when the session attaches.
        SubscribeLocalEvent<PlayerAttachedEvent>(OnGhostHire);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
        SubscribeLocalEvent<RoundEndedEvent>(OnRoundEnd);
        SubscribeNetworkEvent<PayrollRequestEvent>(OnRequest);
    }

    private void OnRestart(RoundRestartCleanupEvent ev)
    {
        _crew.Clear();
        _tcWithdrawn.Clear();
        _nextRequest.Clear();
        _shiftRate = 100;
        _lastSample = TimeSpan.Zero;
        _revision++;
    }

    private void OnSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (ev.JobId != null && _protos.TryIndex<JobPrototype>(ev.JobId, out var job))
            Hire(ev.Player.UserId, ev.Mob, job);
    }

    internal void OnGhostHire(PlayerAttachedEvent ev)
    {
        if (ev.Entity is not { Valid: true } mob || ev.Player.AttachedEntity != mob ||
            !_minds.TryGetMind(mob, out var mindId, out _) ||
            !_jobs.MindTryGetJobId(mindId, out var jobId) || jobId is not { } id ||
            !_protos.TryIndex<JobPrototype>(id, out var job))
            return;

        var pda = _inventory.TryGetSlotEntity(mob, "id", out var idSlot) && HasComp<PdaComponent>(idSlot)
            ? idSlot
            : null;

        if (!_protos.Index<DepartmentPrototype>("CentComm").Roles.Contains(job.ID))
        {
            // Non-CentComm ghost roles are not on payroll, but the player-bound bank still needs its program.
            if (pda is { } bankPda)
                _cartridges.Install(bankPda, manager: false);
            return;
        }

        // Normal round-start spawns go through PlayerSpawnCompleteEvent, which fires after gear is equipped.
        if (_crew.TryGetValue(ev.Player.UserId, out var existing) && existing.Mob == mob && existing.Job.ID == job.ID)
            return;

        if (pda is not null)
            Hire(ev.Player.UserId, mob, job);
    }

    public void OnWarRespawn(NetUserId user, EntityUid mob)
    {
        if (_crew.TryGetValue(user, out var previous))
            Hire(user, mob, previous.Job);
    }

    private void Hire(NetUserId user, EntityUid mob, JobPrototype job)
    {
        _inventory.TryGetSlotEntity(mob, "id", out var pda);
        var pdaComponent = pda is { } pdaUid ? CompOrNull<PdaComponent>(pdaUid) : null;
        if (pdaComponent == null)
            pda = null;

        var corporate = _protos.Index<DepartmentPrototype>("CentComm").Roles.Contains(job.ID);
        var employee = new Employee(++_nextId, mob, pda, pdaComponent?.ContainedId, job, MetaData(mob).EntityName, corporate);
        if (_crew.TryGetValue(user, out var previous))
        {
            if (previous.Mob == mob)
                return;

            // Respawning must not convert station time into TC or reset a pay cut.
            if (previous.Taipan == employee.Taipan && previous.Corporate == corporate)
            {
                employee.Worked = previous.Worked;
                employee.Rate = previous.Rate;
                employee.Dismissed = previous.Dismissed;
            }
        }

        _crew[user] = employee;
        if (pda != null)
            _cartridges.Install(pda.Value, IsManager(job.ID));
    }

    private static bool IsManager(string job) => job is "ChiefCentcom" or "OperatorCentcom";

    private bool Controls(ICommonSession session, EntityUid mob) =>
        _ticker.RunLevel == GameRunLevel.InRound && session.AttachedEntity == mob &&
        _minds.TryGetMind(mob, out _, out var mind) && mind.UserId == session.UserId &&
        mind.OwnedEntity == mob && _mobs.IsAlive(mob);

    private bool HasAccess(ICommonSession session, Employee employee, NetEntity pda) =>
        employee.Pda is { } issued && Exists(issued) && GetNetEntity(issued) == pda &&
        Controls(session, employee.Mob) &&
        (_inventory.TryGetSlotEntity(employee.Mob, "id", out var equipped) && equipped == issued ||
         _hands.IsHolding(employee.Mob, issued)) && _blocker.CanInteract(employee.Mob, issued);

    private ProtoId<JobPrototype>? CurrentJobId(EntityUid mob) =>
        _minds.TryGetMind(mob, out var mindId, out _) && _jobs.MindTryGetJobId(mindId, out var jobId)
            ? jobId
            : null;

    private bool BankIsTaipan(EntityUid mob, NetUserId user)
    {
        if (CurrentJobId(mob) is { } jobId)
            return PayrollExchange.IsTypanJob(jobId.Id);

        return _crew.TryGetValue(user, out var employee) && employee.Taipan;
    }

    private bool HasBankPda(ICommonSession session, EntityUid mob, NetEntity pda)
    {
        if (!Controls(session, mob) ||
            !TryGetEntity(pda, out var pdaUid) || pdaUid is not { } uid ||
            !HasComp<PdaComponent>(uid))
            return false;

        if (!(_inventory.TryGetSlotEntity(mob, "id", out var equipped) && equipped == uid ||
              _hands.IsHolding(mob, uid)))
            return false;

        return _blocker.CanInteract(mob, uid) && _cartridges.HasBank(uid);
    }

    private bool HasBankATM(ICommonSession session, EntityUid mob, NetEntity atm)
    {
        if (!Controls(session, mob) ||
            !TryGetEntity(atm, out var atmUid) || atmUid is not { } uid ||
            !HasComp<BankATMComponent>(uid))
            return false;

        return _blocker.CanInteract(mob, uid) && _interaction.InRangeUnobstructed(mob, uid);
    }

    // Bank access comes from an issued PDA or from an ATM the player is standing at.
    internal bool HasBankAccess(ICommonSession session, EntityUid mob, NetEntity source) =>
        HasBankPda(session, mob, source) || HasBankATM(session, mob, source);

    internal bool CanUseBank(ICommonSession session, EntityUid mob, NetEntity source, PayrollAction action) =>
        HasBankAccess(session, mob, source) &&
        PayrollExchange.IsBankActionAllowed(BankIsTaipan(mob, session.UserId), action);

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (_ticker.RunLevel != GameRunLevel.InRound || _lastSample == TimeSpan.Zero)
            _lastSample = now;

        var elapsed = now - _lastSample;
        if (elapsed < TimeSpan.FromSeconds(5))
            return;

        _lastSample = now;
        foreach (var (user, employee) in _crew)
        {
            if ((employee.Taipan || employee.HourlyRate > 0) && !employee.Dismissed &&
                _players.TryGetSessionById(user, out var session) &&
                Controls(session, employee.Mob) && !_afk.IsAfk(session))
                employee.Worked += elapsed;
        }
    }

    internal static int CalculateSalary(TimeSpan worked, bool taipan, int hourlyRate, int rate, int shiftRate)
    {
        var minutes = Math.Clamp((int) worked.TotalMinutes, 0, 120);
        if (taipan)
            return Math.Min(PayrollJobGrades.TaipanTcMaxPerShift, minutes * PayrollJobGrades.TaipanTcPerHour / 60);

        return minutes < 10 ? 0 : CalculateCredits(minutes, hourlyRate, rate, shiftRate);
    }

    private static int CalculateCredits(int minutes, int hourlyRate, int rate, int shiftRate)
    {
        // 60 minutes, 100% personal and 100% shift: minutes * hourlyRate / 60.
        var value = (long) minutes * hourlyRate * rate * shiftRate / 600000;
        return (int) Math.Clamp(value, 0, int.MaxValue);
    }

    private int Salary(Employee employee) => employee.Dismissed ? 0 :
        CalculateSalary(employee.Worked, employee.Taipan, employee.HourlyRate, employee.Rate,
            employee.Managed ? _shiftRate : 100);

    private void OnRoundEnd(RoundEndedEvent ev)
    {
        if (ev.RoundId <= 0)
            return;

        foreach (var (user, employee) in _crew)
        {
            var amount = Salary(employee);
            if (amount > 0)
                Pay(user, employee.Taipan, amount, ev.RoundId);
        }
    }

    /// <summary>
    /// Rewards every online security crew member in credits for an intact NT vault.
    /// </summary>
    public void RewardProtectedVault(int amount, string assetName)
    {
        if (amount <= 0 || !_protos.TryIndex<DepartmentPrototype>("Security", out var security))
            return;

        foreach (var (user, employee) in _crew)
        {
            if (employee.Taipan || employee.Dismissed ||
                !security.Roles.Contains(employee.Job.ID) ||
                !_players.TryGetSessionById(user, out _))
                continue;

            PayVaultReward(user, amount, assetName);
        }
    }

    private async void PayVaultReward(NetUserId user, int amount, string assetName)
    {
        try
        {
            if (await _db.ChangePayrollBalance(user.UserId, false, amount) != null)
                NotifyVaultReward(user, amount, assetName);
        }
        catch (Exception ex)
        {
            Log.Error($"Vault reward failed for {user}, amount {amount}, asset {assetName}: {ex}");
        }
    }

    private void NotifyVaultReward(NetUserId user, int amount, string assetName)
    {
        if (!_players.TryGetSessionById(user, out var session))
            return;

        // The chat message contains the inline [credit/] icon, so send trusted markup instead of escaped text.
        var message = Loc.GetString("payroll-vault-protected", ("asset", assetName), ("amount", amount));
        var escaped = Loc.GetString("payroll-vault-protected",
            ("asset", FormattedMessage.EscapeText(assetName)), ("amount", amount));
        var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", escaped));
        _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped, EntityUid.Invalid, false, session.Channel);
        _popup.PopupCursor(Loc.GetString("payroll-vault-protected-popup",
            ("asset", assetName), ("amount", amount)), session, PopupType.Large);
        _audio.PlayGlobal(PayrollPaidSound, session, AudioParams.Default.WithVolume(-4f));
    }

    private async void Pay(NetUserId user, bool taipan, int amount, int round)
    {
        try
        {
            if (await _db.ChangePayrollBalance(user.UserId, taipan, amount, round) != null)
                NotifyPaid(user, taipan, amount);
        }
        catch (Exception ex)
        {
            Log.Error($"Salary failed for {user}, round {round}, amount {amount}, TC={taipan}: {ex}");
        }
    }

    private void Notify(NetUserId user, string text)
    {
        if (_players.TryGetSessionById(user, out var session))
            _chat.DispatchServerMessage(session, text, suppressLog: true);
    }

    private void Manage(ICommonSession manager, PayrollRequestEvent msg, Employee author)
    {
        var message = string.Empty;
        if (msg.Action != PayrollAction.Management)
        {
            if (msg.Revision != _revision || !ApplyDecision(manager.UserId, msg, author))
                message = Loc.GetString("payroll-invalid");
            else
            {
                _revision++;
                message = Loc.GetString("payroll-applied");
            }
        }

        var employees = _crew.Values.Where(e => e.Managed && e.Job.JobEntity == null)
            .OrderBy(e => e.Name)
            .Select(e => new PayrollEmployee(e.Id, e.Name, e.Job.LocalizedName, e.Rate, e.Dismissed,
                e.Job.Icon.Id, e.HourlyRate))
            .ToList();
        RaiseNetworkEvent(new PayrollStateEvent(msg.Pda, PayrollAction.Management, 0, 0, 0, false,
            _shiftRate, _revision, employees, message), manager);
    }

    private bool ApplyDecision(NetUserId manager, PayrollRequestEvent msg, Employee author)
    {
        if (msg.Action == PayrollAction.SetShiftRate)
        {
            if (msg.Value is not (50 or 75 or 100) || msg.Value == _shiftRate)
                return false;

            _shiftRate = msg.Value;
            _logs.Add(LogType.Action, LogImpact.High,
                $"{ToPrettyString(author.Mob):player} set station payroll to {_shiftRate}%");
            var notice = Loc.GetString("payroll-shift-notice", ("rate", _shiftRate));
            foreach (var (id, employee) in _crew)
            {
                if (employee.Managed && !employee.Dismissed)
                    Notify(id, notice);
            }
            return true;
        }

        var (user, target) = _crew.FirstOrDefault(pair => pair.Value.Id == msg.Target);
        if (target == null || !target.Managed || target.Job.JobEntity != null || target.Dismissed || user == manager)
            return false;

        if (msg.Action == PayrollAction.SetRate && msg.Value is 50 or 75 or 100 or 125 or 150)
        {
            if (target.Rate == msg.Value)
                return false;
            target.Rate = msg.Value;
            _logs.Add(LogType.Action, LogImpact.High,
                $"{ToPrettyString(author.Mob):player} set pay of {ToPrettyString(target.Mob):target} to {target.Rate}%");
            Notify(user, Loc.GetString("payroll-rate-notice", ("rate", target.Rate)));
            return true;
        }

        if (msg.Action != PayrollAction.Dismiss || !_minds.TryGetMind(target.Mob, out _, out var mind) ||
            mind.UserId != user || !_dismissal.TryDismiss(target.Mob, target.Card))
            return false;

        target.Dismissed = true;
        _logs.Add(LogType.Action, LogImpact.High,
            $"{ToPrettyString(author.Mob):player} dismissed {ToPrettyString(target.Mob):target} from {target.Job.ID}");
        Notify(user, Loc.GetString("payroll-dismissed-notice"));
        return true;
    }
}
