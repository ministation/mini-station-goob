// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared._Mini.Payroll;
using Robust.Shared.Timing;

namespace Content.Client._Mini.Payroll.UI;

/// <summary>
/// Client view that receives private payroll state for its own PDA or for the lobby shop widget.
/// </summary>
public interface IPayrollView
{
    PayrollAction View { get; }
    NetEntity Pda { get; }
    void ApplyState(PayrollStateEvent state);
    void Clear();
}

/// <summary>
/// Sends private payroll requests and routes personal state responses to the open views.
/// Account data is never stored on entities or passed through shared BUI state.
/// </summary>
public sealed class PayrollUiSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;

    // The server accepts one request per view per 300 ms; leave a little margin for network jitter.
    private static readonly TimeSpan RequestInterval = TimeSpan.FromMilliseconds(350);

    private readonly List<IPayrollView> _views = new();
    private readonly Dictionary<PayrollAction, PayrollRequestEvent> _pending = new();
    private readonly Dictionary<PayrollAction, TimeSpan> _lastRequest = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<PayrollStateEvent>(OnState);
    }

    public void Open(IPayrollView view)
    {
        Attach(view);
        Enqueue(new PayrollRequestEvent(view.Pda, view.View));
    }

    public void Attach(IPayrollView view)
    {
        for (var i = _views.Count - 1; i >= 0; i--)
        {
            if (_views[i].View == view.View && _views[i].Pda == view.Pda)
                _views.RemoveAt(i);
        }

        _views.Add(view);
        _pending.Remove(view.View);
    }

    public void Detach(IPayrollView view)
    {
        var wasAttached = _views.Remove(view);
        if (wasAttached && _pending.TryGetValue(view.View, out var pending) && IsFor(pending, view))
            _pending.Remove(view.View);
        view.Clear();
    }

    public void RequestRefresh(NetEntity pda, PayrollAction view) =>
        Enqueue(new PayrollRequestEvent(pda, view));

    public void RequestAction(NetEntity pda, PayrollAction action, int target = 0, int value = 0, int revision = 0) =>
        Enqueue(new PayrollRequestEvent(pda, action, target, value, revision));

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_pending.Count == 0)
            return;

        var now = _timing.CurTime;
        foreach (var (view, request) in _pending.ToArray())
        {
            if (!CanSend(view, now))
                continue;

            _pending.Remove(view);
            Send(request);
        }
    }

    private void OnState(PayrollStateEvent state)
    {
        if (state.View is not (PayrollAction.Shop or PayrollAction.Bank or PayrollAction.Management))
            return;

        foreach (var view in _views.ToArray())
        {
            if (view.View == state.View && view.Pda == state.Pda)
                view.ApplyState(state);
        }
    }

    private void Enqueue(PayrollRequestEvent request)
    {
        var view = ViewOf(request.Action);
        if (!_pending.ContainsKey(view) && CanSend(view, _timing.CurTime))
        {
            Send(request);
            return;
        }

        _pending[view] = request;
    }

    private void Send(PayrollRequestEvent request)
    {
        _lastRequest[ViewOf(request.Action)] = _timing.CurTime;
        RaiseNetworkEvent(request);
    }

    private bool CanSend(PayrollAction view, TimeSpan now) =>
        !_lastRequest.TryGetValue(view, out var last) || now - last >= RequestInterval;

    private static bool IsFor(PayrollRequestEvent request, IPayrollView view) =>
        request.Pda == view.Pda && ViewOf(request.Action) == view.View;

    private static PayrollAction ViewOf(PayrollAction action) => action switch
    {
        PayrollAction.WithdrawCredits or PayrollAction.WithdrawTelecrystals or PayrollAction.DepositCredits or PayrollAction.DepositTelecrystals => PayrollAction.Bank,
        PayrollAction.BankExchangeTelecrystals => PayrollAction.Bank,
        PayrollAction.ExchangeCredits or PayrollAction.ExchangeTelecrystals => PayrollAction.Shop,
        PayrollAction.SetRate or PayrollAction.SetShiftRate or PayrollAction.Dismiss => PayrollAction.Management,
        _ => action,
    };
}
