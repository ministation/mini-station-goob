// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared._Mini.Payroll;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._Mini.Payroll;

public sealed partial class PayrollSystem
{
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedStackSystem _stacks = default!;

    private readonly HashSet<NetUserId> _spending = new();
    private readonly Dictionary<(NetUserId, PayrollAction), TimeSpan> _nextRequest = new();

    private async void OnRequest(PayrollRequestEvent msg, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var user = session.UserId;
        var view = msg.Action switch
        {
            PayrollAction.WithdrawCredits or PayrollAction.WithdrawTelecrystals => PayrollAction.Bank,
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

        try
        {
            if (view == PayrollAction.Shop)
            {
                if (await _db.ChangePayrollBalance(user.UserId, false, 0) is { } wallet &&
                    _players.TryGetSessionById(user, out var current) && current == session)
                    RaiseNetworkEvent(new PayrollStateEvent(NetEntity.Invalid, view, wallet.Credits, wallet.Telecrystals,
                        0, false, 0, 0, [], string.Empty), session);
                else
                    Deny("payroll-unavailable");
                return;
            }

            if (!_crew.TryGetValue(user, out var employee) || !HasAccess(session, employee, msg.Pda))
            {
                Deny("payroll-denied");
                return;
            }

            if (view == PayrollAction.Management)
            {
                if (!IsManager(employee.Job.ID) || !_jobs.MindHasJobWithId(_minds.GetMind(user), employee.Job.ID))
                    Deny("payroll-denied");
                else
                    Manage(session, msg, employee);
                return;
            }

            var result = string.Empty;
            if (msg.Action != PayrollAction.Bank)
            {
                var tc = msg.Action == PayrollAction.WithdrawTelecrystals;
                var remaining = tc ? 5 - _tcWithdrawn.GetValueOrDefault(user) : 1000;
                if (msg.Value <= 0 || msg.Value > remaining)
                    result = Loc.GetString("payroll-limit");
                else if (!_hands.TryGetEmptyHand(employee.Mob, out _))
                    result = Loc.GetString("payroll-hand");
                else
                {
                    result = await Spend(session, employee.Mob, tc, msg.Value, () =>
                        HasAccess(session, employee, msg.Pda) && Dispense(employee.Mob, tc, msg.Value));
                    if (result.Length == 0)
                    {
                        if (tc)
                            _tcWithdrawn[user] = _tcWithdrawn.GetValueOrDefault(user) + msg.Value;
                        result = Loc.GetString("payroll-withdrawn");
                    }
                }
            }

            var balance = await _db.ChangePayrollBalance(user.UserId, false, 0);
            if (balance == null || _crew.GetValueOrDefault(user) != employee || !HasAccess(session, employee, msg.Pda))
            {
                Deny("payroll-denied");
                return;
            }

            RaiseNetworkEvent(new PayrollStateEvent(msg.Pda, view, balance.Value.Credits,
                balance.Value.Telecrystals, Salary(employee), employee.Taipan,
                employee.Managed ? _shiftRate : 100, _revision, [], result, employee.HourlyRate), session);
        }
        catch (Exception ex)
        {
            Log.Error($"Payroll {msg.Action} failed for {user}: {ex}");
            Deny("payroll-unavailable");
        }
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

    public async void TryPurchase(EntityUid actor, int credits, Func<bool> deliver)
    {
        if (credits <= 0 || !TryComp<ActorComponent>(actor, out var component))
            return;

        var session = component.PlayerSession;
        try
        {
            var error = await Spend(session, actor, false, credits, deliver);
            if (error.Length != 0 && session.AttachedEntity == actor)
                _popup.PopupEntity(error, actor, actor);
        }
        catch (Exception ex)
        {
            Log.Error($"Vending purchase failed for {session.UserId}: {ex}");
            if (session.AttachedEntity == actor)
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
