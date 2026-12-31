// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Server.Administration.Managers;
using Content.Server._Mini.AntagTokens;
using Content.Server._Mini.TypanWar;
using Content.Shared.Cargo.Components;
using Content.Shared.Chat;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared._Mini.Payroll;
using Content.Shared._NF.Shipyard.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._Mini.Payroll;

public sealed partial class PayrollSystem
{
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedStackSystem _stacks = default!;
    [Dependency] private readonly AntagTokenSystem _antagTokens = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly IAdminManager _adminManager = default!;
    [Dependency] private readonly LowPopSectorSystem _lowPop = default!;

    private static readonly SoundPathSpecifier PayrollPaidSound = new("/Audio/Machines/beep.ogg");
    private const string TelecrystalStackType = "Telecrystal";

    private readonly HashSet<NetUserId> _spending = new();
    private readonly Dictionary<(NetUserId, PayrollAction), TimeSpan> _nextRequest = new();

    private async void OnRequest(PayrollRequestEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var user = session.UserId;
        var view = msg.Action switch
        {
            PayrollAction.WithdrawCredits or PayrollAction.WithdrawTelecrystals or PayrollAction.DepositCredits or PayrollAction.DepositTelecrystals => PayrollAction.Bank,
            PayrollAction.BankExchangeTelecrystals => PayrollAction.Bank,
            PayrollAction.ExchangeCredits or PayrollAction.ExchangeTelecrystals => PayrollAction.Shop,
            PayrollAction.SetRate or PayrollAction.SetShiftRate or PayrollAction.Dismiss => PayrollAction.Management,
            _ => msg.Action,
        };
        if (view is not (PayrollAction.Shop or PayrollAction.Bank or PayrollAction.Management))
            return;

        var key = (user, view);
        if (_nextRequest.GetValueOrDefault(key) > _timing.RealTime)
            return;
        _nextRequest[key] = _timing.RealTime + TimeSpan.FromMilliseconds(300);

        void Deny(string reason)
        {
            if (_players.TryGetSessionById(user, out var current) && current == session)
                RaiseNetworkEvent(new PayrollStateEvent(msg.Pda, view, -1, -1, -1, false, -1, -1, [], Loc.GetString(reason)), session);
        }

        if (IsAdminTopUpDenied(session, msg.Action))
        {
            Deny("payroll-admin-denied");
            return;
        }

        async Task SendShop(string message)
        {
            try
            {
                if (await _db.ChangePayrollBalance(user.UserId, false, 0) is { } wallet &&
                    _players.TryGetSessionById(user, out var current) && current == session)
                {
                    RaiseNetworkEvent(new PayrollStateEvent(msg.Pda, PayrollAction.Shop, wallet.Credits,
                        wallet.Telecrystals, 0, false, 0, 0, [], message, 0, _antagTokens.GetBalance(user)), session);
                }
                else
                    Deny("payroll-unavailable");
            }
            catch (Exception ex)
            {
                Log.Error($"Payroll shop failed for {user}: {ex}");
                Deny("payroll-unavailable");
            }
        }

        try
        {
            if (view == PayrollAction.Shop)
            {
                if (msg.Action is PayrollAction.ExchangeCredits or PayrollAction.ExchangeTelecrystals)
                    await SendShop(await Exchange(session, msg));
                else
                    await SendShop(string.Empty);
                return;
            }

            if (view == PayrollAction.Management)
            {
                if (!_crew.TryGetValue(user, out var employee) || !HasAccess(session, employee, msg.Pda))
                    Deny("payroll-denied");
                else if (!IsManager(employee.Job.ID) || !_jobs.MindHasJobWithId(_minds.GetMind(user), employee.Job.ID))
                    Deny("payroll-denied");
                else
                    Manage(session, msg, employee);
                return;
            }

            // The bank is player-bound: any live body holding a bank PDA or operating a nearby ATM can use it.
            if (session.AttachedEntity is not { } mob || !HasBankAccess(session, mob, msg.Pda))
            {
                Deny("payroll-denied");
                return;
            }

            var isTaipan = BankIsTaipan(mob, user);
            if (!PayrollExchange.IsBankActionAllowed(isTaipan, msg.Action))
            {
                Deny("payroll-wrong-bank");
                return;
            }

            var result = string.Empty;
            if (msg.Action == PayrollAction.BankExchangeTelecrystals)
            {
                result = await Exchange(session, msg);
            }
            else if (msg.Action == PayrollAction.DepositCredits)
            {
                var (error, amount) = await DepositCash(session, mob, msg.Pda);
                result = error.Length != 0 ? error : Loc.GetString("payroll-deposited", ("amount", amount));
            }
            else if (msg.Action == PayrollAction.DepositTelecrystals)
            {
                var (error, amount) = await DepositTelecrystals(session, mob, msg.Pda);
                result = error.Length != 0 ? error : Loc.GetString("payroll-deposited-tc", ("amount", amount));
            }
            else if (msg.Action != PayrollAction.Bank)
            {
                var tc = msg.Action == PayrollAction.WithdrawTelecrystals;
                var remaining = tc
                    ? PayrollExchange.MaxTelecrystalsPerShift - _tcWithdrawn.GetValueOrDefault(user)
                    : int.MaxValue;
                if (msg.Value <= 0)
                    result = Loc.GetString("payroll-amount-invalid");
                else if (msg.Value > remaining)
                    result = Loc.GetString("payroll-limit");
                else if (!_hands.TryGetEmptyHand(mob, out _))
                    result = Loc.GetString("payroll-hand");
                else
                {
                    result = await Spend(session, mob, tc, msg.Value, () =>
                        CanUseBank(session, mob, msg.Pda, msg.Action) && Dispense(mob, tc, msg.Value));
                    if (result.Length == 0)
                    {
                        if (tc)
                            _tcWithdrawn[user] = _tcWithdrawn.GetValueOrDefault(user) + msg.Value;
                        result = Loc.GetString("payroll-withdrawn");
                    }
                }
            }

            var balance = await _db.ChangePayrollBalance(user.UserId, false, 0);
            if (balance == null || !HasBankAccess(session, mob, msg.Pda))
            {
                Deny("payroll-denied");
                return;
            }

            var crew = _crew.GetValueOrDefault(user);
            if (crew != null && crew.Mob != mob)
                crew = null;

            var currentJob = CurrentJobId(mob);
            var isTaipanNow = currentJob is { } jobId
                ? PayrollExchange.IsTypanJob(jobId.Id)
                : crew?.Taipan ?? false;
            var hourlyRate = crew?.HourlyRate ??
                (currentJob is { } job ? PayrollJobGrades.GetHourlyRate(job.Id) : 0);
            RaiseNetworkEvent(new PayrollStateEvent(msg.Pda, PayrollAction.Bank,
                isTaipanNow ? 0 : balance.Value.Credits,
                isTaipanNow ? balance.Value.Telecrystals : 0,
                crew != null ? Salary(crew) : 0,
                isTaipanNow,
                crew?.Managed == true ? _shiftRate : 100,
                _revision, [], result,
                hourlyRate: hourlyRate,
                coins: _antagTokens.GetBalance(user),
                tcRemaining: Math.Max(0, PayrollExchange.MaxTelecrystalsPerShift - _tcWithdrawn.GetValueOrDefault(user))), session);
        }
        catch (Exception ex)
        {
            Log.Error($"Payroll {msg.Action} failed for {user}: {ex}");
            Deny("payroll-unavailable");
        }
    }

    private async Task<string> Exchange(ICommonSession session, PayrollRequestEvent msg)
    {
        var user = session.UserId;
        var tc = msg.Action is PayrollAction.ExchangeTelecrystals or PayrollAction.BankExchangeTelecrystals;
        int coins;
        if (!(tc ? PayrollExchange.TryTelecrystalsCost(msg.Value, out coins) : PayrollExchange.TryCreditsCost(msg.Value, out coins)))
            return Loc.GetString("payroll-exchange-invalid");

        if (!_spending.Add(user))
            return Loc.GetString("payroll-busy");

        try
        {
            if (!_antagTokens.TrySpendBalance(user, coins, out var tokenError))
                return tokenError ?? Loc.GetString("payroll-not-enough-coins");

            var refund = true;
            try
            {
                if (await _db.ChangePayrollBalance(user.UserId, tc, msg.Value) == null)
                    return Loc.GetString("payroll-unavailable");

                refund = false;
                return Loc.GetString(tc ? "payroll-bought-tc" : "payroll-bought-credits",
                    ("amount", msg.Value), ("coins", coins));
            }
            finally
            {
                if (refund)
                    _antagTokens.PayBalance(user, coins);
            }
        }
        finally
        {
            _spending.Remove(user);
        }
    }

    internal bool IsAdminTopUpDenied(ICommonSession session, PayrollAction action) =>
        _adminManager.GetAdminData(session) != null &&
        action is PayrollAction.ExchangeCredits
            or PayrollAction.ExchangeTelecrystals
            or PayrollAction.BankExchangeTelecrystals;

    internal (EntityUid Stack, string ErrorKey) FindDepositCash(EntityUid mob)
    {
        var hasCounterfeit = false;
        foreach (var held in _hands.EnumerateHeld(mob))
        {
            if (!HasComp<CashComponent>(held) || !TryComp<StackComponent>(held, out var stack))
                continue;

            if (stack.Count <= 0)
                continue;

            if (HasComp<CounterfeitComponent>(held))
            {
                hasCounterfeit = true;
                continue;
            }

            return (held, string.Empty);
        }

        return (EntityUid.Invalid, hasCounterfeit ? "payroll-counterfeit" : "payroll-no-cash");
    }

    internal (EntityUid Stack, string ErrorKey) FindDepositTelecrystals(EntityUid mob)
    {
        foreach (var held in _hands.EnumerateHeld(mob))
        {
            if (TryComp<StackComponent>(held, out var stack) &&
                stack.Count > 0 &&
                stack.StackTypeId.Id == TelecrystalStackType)
                return (held, string.Empty);
        }

        return (EntityUid.Invalid, "payroll-no-tc");
    }

    private async Task<(string Error, int Amount)> DepositCash(ICommonSession session, EntityUid mob, NetEntity pda)
    {
        if (!Controls(session, mob) || !_blocker.CanInteract(mob, null))
            return (Loc.GetString("payroll-denied"), 0);

        var (cash, errorKey) = FindDepositCash(mob);
        if (cash == EntityUid.Invalid)
            return (Loc.GetString(errorKey), 0);

        return await DepositHeldStack(session, mob, pda, cash, false, PayrollAction.DepositCredits, "payroll-no-cash");
    }

    private async Task<(string Error, int Amount)> DepositTelecrystals(ICommonSession session, EntityUid mob, NetEntity pda)
    {
        if (!Controls(session, mob) || !_blocker.CanInteract(mob, null))
            return (Loc.GetString("payroll-denied"), 0);

        var (tc, errorKey) = FindDepositTelecrystals(mob);
        if (tc == EntityUid.Invalid)
            return (Loc.GetString(errorKey), 0);

        return await DepositHeldStack(session, mob, pda, tc, true, PayrollAction.DepositTelecrystals, "payroll-no-tc");
    }

    private async Task<(string Error, int Amount)> DepositHeldStack(
        ICommonSession session,
        EntityUid mob,
        NetEntity pda,
        EntityUid held,
        bool telecrystals,
        PayrollAction action,
        string emptyKey)
    {
        var user = session.UserId;
        if (!_spending.Add(user))
            return (Loc.GetString("payroll-busy"), 0);

        try
        {
            var amount = _stacks.GetCount(held);
            if (amount <= 0)
                return (Loc.GetString(emptyKey), 0);

            if (await _db.ChangePayrollBalance(user.UserId, telecrystals, amount) == null)
                return (Loc.GetString("payroll-unavailable"), 0);

            var consumed = false;
            try
            {
                consumed = CanUseBank(session, mob, pda, action) &&
                    Exists(held) && _hands.IsHolding(mob, held) &&
                    _stacks.GetCount(held) == amount &&
                    IsDepositStack(held, telecrystals);
                if (consumed)
                    QueueDel(held);

                return consumed
                    ? (string.Empty, amount)
                    : (Loc.GetString("payroll-cancelled"), 0);
            }
            finally
            {
                if (!consumed && await _db.ChangePayrollBalance(user.UserId, telecrystals, -amount) == null)
                    throw new InvalidOperationException($"Deposit refund failed for {user}: {amount}, TC={telecrystals}");
            }
        }
        finally
        {
            _spending.Remove(user);
        }
    }

    private bool IsDepositStack(EntityUid held, bool telecrystals)
    {
        if (telecrystals)
            return TryComp<StackComponent>(held, out var tcStack) &&
                tcStack.StackTypeId.Id == TelecrystalStackType;

        return HasComp<CashComponent>(held) && !HasComp<CounterfeitComponent>(held);
    }

    private void NotifyPaid(NetUserId user, bool taipan, int amount)
    {
        if (!_players.TryGetSessionById(user, out var session))
            return;

        // The chat message contains the inline [credit/] icon, so send trusted markup instead of escaped text.
        var message = Loc.GetString(taipan ? "payroll-paid-tc" : "payroll-paid", ("amount", amount));
        var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", message));
        _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped, EntityUid.Invalid, false, session.Channel);
        _popup.PopupCursor(Loc.GetString(taipan ? "payroll-paid-tc-popup" : "payroll-paid-popup",
            ("amount", amount)), session, PopupType.Large);
        _audio.PlayGlobal(PayrollPaidSound, session, AudioParams.Default.WithVolume(-4f));
    }

    private bool Dispense(EntityUid actor, bool tc, int amount)
    {
        var cash = Spawn(tc ? "Telecrystal1" : "SpaceCash", Transform(actor).Coordinates);
        _stacks.SetCount((cash, null), amount);
        if (_stacks.GetCount(cash) == amount && _hands.TryPickupAnyHand(actor, cash))
            return true;

        QueueDel(cash);
        return false;
    }

    internal bool CanUseShipyard(EntityUid actor, EntityUid console, out Guid owner)
    {
        owner = default;
        if (!TryComp<ActorComponent>(actor, out var player))
            return false;

        var session = player.PlayerSession;
        owner = session.UserId.UserId;
        var telecrystals = TryComp<ShipyardConsoleComponent>(console, out var consoleComp) && consoleComp.Telecrystals;
        if (consoleComp != null && _lowPop.IsShipyardRestricted(consoleComp, CurrentJobId(actor)?.Id))
            return false;

        return Controls(session, actor) && (!BankIsTaipan(actor, session.UserId) || telecrystals) &&
               _blocker.CanInteract(actor, console) && _interaction.InRangeUnobstructed(actor, console);
    }

    public async void TryPurchase(EntityUid actor, int credits, Func<bool> deliver, bool telecrystals = false, Action<string>? onError = null)
    {
        if (credits <= 0 || !TryComp<ActorComponent>(actor, out var component))
            return;

        var session = component.PlayerSession;
        try
        {
            var error = await Spend(session, actor, telecrystals, credits, deliver);
            if (error.Length != 0)
            {
                if (onError != null)
                    onError(error);
                else if (session.AttachedEntity == actor)
                    _popup.PopupEntity(error, actor, actor);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"Credit purchase failed for {session.UserId}: {ex}");
            if (onError != null)
                onError(Loc.GetString("payroll-unavailable"));
            else if (session.AttachedEntity == actor)
                _popup.PopupEntity(Loc.GetString("payroll-unavailable"), actor, actor);
        }
    }

    private async Task<string> Spend(ICommonSession session, EntityUid actor, bool tc, int amount, Func<bool> deliver)
    {
        var user = session.UserId;
        if (!Controls(session, actor) || !_blocker.CanInteract(actor, null))
            return Loc.GetString("payroll-denied");
        if (!_spending.Add(user))
            return Loc.GetString("payroll-busy");

        try
        {
            if (await _db.ChangePayrollBalance(user.UserId, tc, -amount) == null)
                return Loc.GetString("payroll-insufficient");

            // The buyer, PDA or vendor can change while the database commits.
            var delivered = false;
            try
            {
                delivered = Controls(session, actor) && _blocker.CanInteract(actor, null) && deliver();
                return delivered ? string.Empty : Loc.GetString("payroll-cancelled");
            }
            finally
            {
                if (!delivered && await _db.ChangePayrollBalance(user.UserId, tc, amount) == null)
                    throw new InvalidOperationException($"Refund failed for {user}: {amount}, TC={tc}");
            }
        }
        finally
        {
            _spending.Remove(user);
        }
    }
}
