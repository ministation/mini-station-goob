// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.Payroll;

[Serializable, NetSerializable]
public enum PayrollAction : byte
{
    Shop,
    Bank,
    Management,
    WithdrawCredits,
    WithdrawTelecrystals,
    DepositCredits,
    ExchangeCredits,
    ExchangeTelecrystals,
    BankExchangeTelecrystals,
    SetRate,
    SetShiftRate,
    Dismiss,
    DepositTelecrystals,
}

[Serializable, NetSerializable]
public sealed class PayrollRequestEvent(
    NetEntity pda, PayrollAction action, int target = 0, int value = 0, int revision = 0) : EntityEventArgs
{
    public NetEntity Pda { get; } = pda;
    public PayrollAction Action { get; } = action;
    public int Target { get; } = target;
    public int Value { get; } = value;
    public int Revision { get; } = revision;
}

[Serializable, NetSerializable]
public sealed class PayrollEmployee(
    int id, string name, string job, int rate, bool dismissed, string jobIcon = "", int hourlyRate = 0)
{
    public int Id { get; } = id;
    public string Name { get; } = name;
    public string Job { get; } = job;
    public int Rate { get; } = rate;
    public bool Dismissed { get; } = dismissed;
    public string JobIcon { get; } = jobIcon;
    public int HourlyRate { get; } = hourlyRate;
}

// Private session response, never part of a replicated PDA component or BUI state.
[Serializable, NetSerializable]
public sealed class PayrollStateEvent(
    NetEntity pda, PayrollAction view, int credits, int telecrystals, int salary, bool isTaipan,
    int shiftRate, int revision, List<PayrollEmployee> employees, string message, int hourlyRate = 0,
    int coins = 0, int tcRemaining = 0) : EntityEventArgs
{
    public NetEntity Pda { get; } = pda;
    public PayrollAction View { get; } = view;
    public int Credits { get; } = credits;
    public int Telecrystals { get; } = telecrystals;
    public int Salary { get; } = salary;
    public bool IsTaipan { get; } = isTaipan;
    public int ShiftRate { get; } = shiftRate;
    public int Revision { get; } = revision;
    public List<PayrollEmployee> Employees { get; } = employees;
    public string Message { get; } = message;
    public int HourlyRate { get; } = hourlyRate;
    public int Coins { get; } = coins;
    public int TcRemaining { get; } = tcRemaining;
}
