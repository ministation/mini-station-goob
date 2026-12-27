// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.Stack;
using Content.Shared._Mini.SecurityBounty;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Cuffs.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Mini.SecurityBounty;

/// <summary>
/// Reward profile of a wanted target, fixed once per mind per round: task difficulty and
/// currency are random and wealth comes from the target's bank balance. The role bonus is not
/// part of the profile; it is read from the current target so a role change updates the reward.
/// </summary>
public readonly record struct SecurityBountyProfile(
    SecurityBountyDifficulty Difficulty,
    SecurityBountyWealth Wealth,
    SecurityBountyCurrency Currency)
{
    public int Reward => SecurityBountyEntry.RewardFor(Difficulty, Wealth);
    public int Credits => Reward * SecurityBountyEntry.CreditsPerReward;
}

/// <summary>
/// Security wanted board: lists named warrants for pirates and Taipan intruders
/// (selected by SecurityBountyTargets) and pays one reward per target per round,
/// set by the target's difficulty, current role and bank-based wealth, when a cuffed,
/// living suspect is handed in.
/// </summary>
public sealed partial class SecurityBountySystem : EntitySystem
{
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly IServerDbManager _db = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly SharedPinpointerSystem _pinpointer = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly StackSystem _stack = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private static readonly ProtoId<StackPrototype> UplinkCoinStack = "FrontierUplinkCoin";
    private static readonly ProtoId<DepartmentPrototype> SecurityDepartment = "Security";
    private const string SecurityPinpointer = "PinpointerSecurityWanted";

    // One payout per target mind per round, shared by every board on the server.
    private readonly HashSet<EntityUid> _paidMinds = new();

    // One pinpointer per (officer mind, target mind) pair per round.
    private readonly HashSet<(EntityUid Officer, EntityUid Target)> _selectedPairs = new();

    // Profiles and in-flight profile loads per target mind, cleared on round restart.
    private readonly Dictionary<EntityUid, Task<SecurityBountyProfile>> _profileTasks = new();

    private bool _refreshInProgress;
    private float _updateTimer;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SecurityBountyBoardComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<SecurityBountyBoardComponent, AfterActivatableUIOpenEvent>(OnUiOpened);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        Subs.BuiEvents<SecurityBountyBoardComponent>(SecurityBountyUiKey.Key, subs =>
        {
            subs.Event<SecurityBountyRedeemMessage>(OnRedeemMessage);
            subs.Event<SecurityBountySelectMessage>(OnSelectMessage);
        });
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _paidMinds.Clear();
        _selectedPairs.Clear();
        _profileTasks.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _updateTimer += frameTime;
        if (_updateTimer < 1f)
            return;

        _updateTimer = 0f;
        if (_refreshInProgress)
            return;

        // Fire-and-forget; RefreshOpenBoardsAsync logs and guards its own failures.
        _ = RefreshOpenBoardsAsync();
    }

    private void OnOpenAttempt(EntityUid uid, SecurityBountyBoardComponent component, ActivatableUIOpenAttemptEvent args)
    {
        if (CanUseBoard(args.User, uid))
            return;

        // ActivatableUIRequiresAccess may have cancelled the attempt first, but its popup
        // is client-predicted only; always show the denial here for the server-side attempt.
        if (!args.Cancelled)
            args.Cancel();

        if (!args.Silent)
            _popup.PopupEntity(Loc.GetString("security-bounty-board-access-denied"), uid, args.User);
    }

    private async void OnUiOpened(EntityUid uid, SecurityBountyBoardComponent component, AfterActivatableUIOpenEvent args)
    {
        try
        {
            UpdateBoardState(uid, await BuildEntriesAsync());
        }
        catch (Exception e)
        {
            Log.Error($"Security bounty board open failed for {uid}: {e}");
        }
    }

    private async void OnRedeemMessage(EntityUid uid, SecurityBountyBoardComponent component, SecurityBountyRedeemMessage args)
    {
        try
        {
            await TryRedeemSecurityBountyAsync(uid, args.Actor, args.Id);
        }
        catch (Exception e)
        {
            Log.Error($"Security bounty redeem failed for {uid}: {e}");
        }
    }

    private async void OnSelectMessage(EntityUid uid, SecurityBountyBoardComponent component, SecurityBountySelectMessage args)
    {
        try
        {
            await TrySelectSecurityBountyAsync(uid, args.Actor, args.Id);
        }
        catch (Exception e)
        {
            Log.Error($"Security bounty select failed for {uid}: {e}");
        }
    }

    /// <summary>Whether the reward for this target mind was already paid this round.</summary>
    public bool IsSecurityBountyPaid(EntityUid mindId) => _paidMinds.Contains(mindId);

    /// <summary>
    /// Reward profile of this target mind: difficulty and currency are rolled once and wealth is
    /// read once from the target's bank balance. Loads are cached by mind, so updates, other boards
    /// and returns reuse the same profile until the round restarts. The role bonus is never cached:
    /// it is taken from the current target when building the board and when paying out.
    /// </summary>
    public Task<SecurityBountyProfile> GetSecurityBountyProfileAsync(SecurityBountyTarget target)
    {
        if (_profileTasks.TryGetValue(target.MindId, out var pending))
            return pending;

        var task = LoadProfileAsync(target);
        _profileTasks[target.MindId] = task;
        return task;
    }

    private async Task<SecurityBountyProfile> LoadProfileAsync(SecurityBountyTarget target)
    {
        var difficulty = RollDifficulty();
        var currency = _random.Prob(0.5f)
            ? SecurityBountyCurrency.Credits
            : SecurityBountyCurrency.UplinkTokens;
        var wealth = SecurityBountyWealth.Modest;

        try
        {
            if (TryComp<MindComponent>(target.MindId, out var mind))
            {
                var owner = mind.UserId ?? mind.OriginalOwnerUserId;
                if (owner is { } userId)
                {
                    // Taipan characters are judged by their telecrystal wallet, everyone else by credits.
                    var wallet = await _db.ChangePayrollBalance(userId.UserId, false, 0);
                    if (wallet is { } balances)
                    {
                        var balance = target.UsesTelecrystals ? balances.Telecrystals : balances.Credits;
                        wealth = SecurityBountyEntry.WealthForBalance(balance, target.UsesTelecrystals);
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log.Error($"Security bounty balance read failed for mind {target.MindId}: {e}");
        }

        return new SecurityBountyProfile(difficulty, wealth, currency);
    }

    // Easy 55%, Normal 30%, Hard 15%.
    private SecurityBountyDifficulty RollDifficulty()
    {
        var roll = _random.Next(100);
        if (roll < 55)
            return SecurityBountyDifficulty.Easy;
        if (roll < 85)
            return SecurityBountyDifficulty.Normal;
        return SecurityBountyDifficulty.Hard;
    }

    /// <summary>
    /// Server-side turn-in of a wanted target. The client only supplies an order id; the
    /// target entity, its mind, cuffs, living state and the board access are all checked here.
    /// </summary>
    public async Task<bool> TryRedeemSecurityBountyAsync(EntityUid board, EntityUid actor, string id)
    {
        if (!TryComp<SecurityBountyBoardComponent>(board, out var boardComp))
            return false;

        if (!actor.Valid || !Exists(actor) || !CanUseBoard(actor, board))
        {
            Notify(board, actor, "security-bounty-redeem-no-access");
            return false;
        }

        if (string.IsNullOrEmpty(id))
        {
            Notify(board, actor, "security-bounty-redeem-not-found");
            return false;
        }

        if (!TryResolveSecurityBountyTarget(id, out var target))
        {
            Notify(board, actor, "security-bounty-redeem-not-found");
            return false;
        }

        if (_paidMinds.Contains(target.MindId))
        {
            Notify(board, actor, "security-bounty-redeem-already");
            return false;
        }

        // Balance lookup is asynchronous; the tick thread is not blocked while it runs.
        await GetSecurityBountyProfileAsync(target);

        // Re-check everything after the await: the board, officer, suspect or cuffs may have changed.
        if (!Exists(board) || !TryComp<SecurityBountyBoardComponent>(board, out boardComp))
            return false;

        if (!actor.Valid || !Exists(actor) || !CanUseBoard(actor, board, logAccess: false))
        {
            Notify(board, actor, "security-bounty-redeem-no-access");
            return false;
        }

        if (!TryResolveSecurityBountyTarget(id, out target))
        {
            Notify(board, actor, "security-bounty-redeem-not-found");
            return false;
        }

        if (!Exists(target.Mob))
        {
            Notify(board, actor, "security-bounty-redeem-no-target");
            return false;
        }

        // Paid by mind: a role change gives a new order id, but the same target is not paid twice.
        if (_paidMinds.Contains(target.MindId))
        {
            Notify(board, actor, "security-bounty-redeem-already");
            return false;
        }

        // Never trust the client: the resolved body must still carry the ordered mind,
        // and a wanted suspect may not hand in themselves or a fellow suspect.
        if (!_mind.TryGetMind(target.Mob, out var targetMind, out _) || targetMind != target.MindId)
        {
            Notify(board, actor, "security-bounty-redeem-no-target");
            return false;
        }

        if (IsForbiddenActor(actor, target.MindId))
        {
            Notify(board, actor, "security-bounty-redeem-denied");
            return false;
        }

        // Alive or critical counts as delivered alive; a corpse does not.
        if (!TryComp<MobStateComponent>(target.Mob, out var mobState) || mobState.CurrentState == MobState.Dead)
        {
            Notify(board, actor, "security-bounty-redeem-dead");
            return false;
        }

        if (!TryComp<CuffableComponent>(target.Mob, out var cuffs) || cuffs.CuffedHandCount <= 0)
        {
            Notify(board, actor, "security-bounty-redeem-not-cuffed");
            return false;
        }

        // Both the officer and the suspect must reach the board without a wall in between.
        var range = boardComp.RedeemRange;
        if (!CanReachBoard(board, actor, range) || !CanReachBoard(board, target.Mob, range))
        {
            Notify(board, actor, "security-bounty-redeem-too-far");
            return false;
        }

        var profile = await GetSecurityBountyProfileAsync(target);

        // Role bonus is read from the freshly resolved target, not from the cached profile.
        var reward = profile.Reward + target.RoleBonus;
        var credits = reward * SecurityBountyEntry.CreditsPerReward;

        // Mark before paying so a second board or click can never pay the same target twice.
        _paidMinds.Add(target.MindId);

        if (profile.Currency == SecurityBountyCurrency.Credits)
        {
            if (credits > 0)
            {
                var cash = SpawnAtPosition("SpaceCash", Transform(actor).Coordinates);
                _stack.SetCount((cash, null), credits);
                _hands.TryPickupAnyHand(actor, cash);
            }

            Notify(board, actor, "security-bounty-redeem-success-credits", ("credits", credits));
        }
        else
        {
            if (reward > 0)
            {
                var coins = _stack.SpawnAtPosition(reward, UplinkCoinStack, Transform(actor).Coordinates);
                _hands.TryPickupAnyHand(actor, coins);
            }

            Notify(board, actor, "security-bounty-redeem-success", ("reward", reward));
        }

        await RefreshOpenBoardsAsync();
        return true;
    }

    /// <summary>
    /// Hands the officer a pinpointer locked onto the wanted target. One pinpointer is issued per
    /// (officer mind, target mind) pair per round; the order must still be active and unpaid.
    /// </summary>
    public async Task<bool> TrySelectSecurityBountyAsync(EntityUid board, EntityUid actor, string id)
    {
        if (!TryComp<SecurityBountyBoardComponent>(board, out _))
            return false;

        if (!actor.Valid || !Exists(actor) || !CanUseBoard(actor, board))
        {
            Notify(board, actor, "security-bounty-redeem-no-access");
            return false;
        }

        if (string.IsNullOrEmpty(id))
        {
            Notify(board, actor, "security-bounty-redeem-not-found");
            return false;
        }

        if (!TryResolveSecurityBountyTarget(id, out var target))
        {
            Notify(board, actor, "security-bounty-redeem-not-found");
            return false;
        }

        if (_paidMinds.Contains(target.MindId))
        {
            Notify(board, actor, "security-bounty-select-redeemed");
            return false;
        }

        if (IsForbiddenActor(actor, target.MindId))
        {
            Notify(board, actor, "security-bounty-redeem-denied");
            return false;
        }

        var pair = (GetActorMindOrSelf(actor), target.MindId);
        if (_selectedPairs.Contains(pair))
        {
            Notify(board, actor, "security-bounty-select-already");
            return false;
        }

        // Make sure the profile is loaded before handing out the pinpointer.
        await GetSecurityBountyProfileAsync(target);

        // Re-validate after the await: the board, officer, target and pair lookup may have changed.
        if (!Exists(board) || !TryComp<SecurityBountyBoardComponent>(board, out _))
            return false;

        if (!actor.Valid || !Exists(actor) || !CanUseBoard(actor, board, logAccess: false))
        {
            Notify(board, actor, "security-bounty-redeem-no-access");
            return false;
        }

        if (!TryResolveSecurityBountyTarget(id, out target))
        {
            Notify(board, actor, "security-bounty-redeem-not-found");
            return false;
        }

        if (_paidMinds.Contains(target.MindId))
        {
            Notify(board, actor, "security-bounty-select-redeemed");
            return false;
        }

        if (IsForbiddenActor(actor, target.MindId))
        {
            Notify(board, actor, "security-bounty-redeem-denied");
            return false;
        }

        pair = (GetActorMindOrSelf(actor), target.MindId);
        if (_selectedPairs.Contains(pair))
        {
            Notify(board, actor, "security-bounty-select-already");
            return false;
        }

        if (!Exists(target.Mob))
        {
            Notify(board, actor, "security-bounty-redeem-no-target");
            return false;
        }

        // Mark the pair before spawning so parallel attempts cannot hand out two pinpointers.
        _selectedPairs.Add(pair);

        var pinpointer = SpawnAtPosition(SecurityPinpointer, Transform(actor).Coordinates);
        if (!TryComp<PinpointerComponent>(pinpointer, out var pinpointerComp))
        {
            Log.Error($"Prototype {SecurityPinpointer} has no PinpointerComponent.");
            QueueDel(pinpointer);
            _selectedPairs.Remove(pair);
            return false;
        }

        _pinpointer.SetTarget(pinpointer, target.Mob, pinpointerComp);
        _pinpointer.TogglePinpointer(pinpointer, pinpointerComp);

        // Hand it to the officer; if both hands are full it stays at their feet.
        _hands.TryPickupAnyHand(actor, pinpointer);

        Notify(board, actor, "security-bounty-select-success", ("target", target.Name));
        return true;
    }

    private bool CanUseBoard(EntityUid user, EntityUid board, bool logAccess = true)
    {
        if (!user.Valid || !Exists(user))
            return false;

        if (TryComp<AccessReaderComponent>(board, out var reader) &&
            reader.Enabled &&
            reader.AccessLists.Count > 0)
        {
            if (logAccess)
                return _access.IsAllowed(user, board, reader);

            // Periodic sweep must not spam the access log.
            var items = _access.FindPotentialAccessItems(user);
            var access = _access.FindAccessTags(user, items);
            _access.FindStationRecordKeys(user, out var keys, items);
            return _access.IsAllowed(access, keys, board, reader);
        }

        // A board without a configured access reader still stays restricted to security staff.
        return IsSecurityStaff(user);
    }

    private bool IsSecurityStaff(EntityUid user)
    {
        if (!_mind.TryGetMind(user, out var mindId, out _) ||
            !_jobs.MindTryGetJobId(mindId, out var jobId) || jobId is not { } job)
        {
            return false;
        }

        return _proto.TryIndex(SecurityDepartment, out var dept) && dept.Roles.Contains(job);
    }

    private bool IsForbiddenActor(EntityUid actor, EntityUid targetMind)
    {
        if (!_mind.TryGetMind(actor, out var actorMind, out _))
            return false;

        return actorMind == targetMind || IsWantedMind(actorMind);
    }

    private EntityUid GetActorMindOrSelf(EntityUid actor)
    {
        return _mind.TryGetMind(actor, out var mindId, out _) ? mindId : actor;
    }

    private bool IsWantedMind(EntityUid mindId)
    {
        foreach (var wanted in GetSecurityBountyTargets())
        {
            if (wanted.MindId == mindId)
                return true;
        }

        return false;
    }

    private bool CanReachBoard(EntityUid board, EntityUid other, float range)
    {
        return Exists(other) && _interaction.InRangeUnobstructed(other, board, range: range);
    }

    private void Notify(EntityUid board, EntityUid actor, string locKey, params (string, object)[] args)
    {
        if (!actor.Valid || !Exists(actor))
            return;

        _popup.PopupEntity(Loc.GetString(locKey, args), board, actor);
    }

    private async Task<List<SecurityBountyEntry>> BuildEntriesAsync()
    {
        var targets = GetSecurityBountyTargets();
        var profileTasks = new List<Task<SecurityBountyProfile>>(targets.Count);
        foreach (var target in targets)
            profileTasks.Add(GetSecurityBountyProfileAsync(target));

        var profiles = await Task.WhenAll(profileTasks);

        var entries = new List<SecurityBountyEntry>(targets.Count);
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            var profile = profiles[i];
            entries.Add(new SecurityBountyEntry
            {
                Id = target.Id,
                Name = target.Name,
                Role = target.Role,
                Difficulty = profile.Difficulty,
                Wealth = profile.Wealth,
                // Current role bonus: not cached, so a role change is reflected on the card immediately.
                RoleBonus = target.RoleBonus,
                Currency = profile.Currency,
                Redeemed = _paidMinds.Contains(target.MindId),
            });
        }

        return entries;
    }

    private void UpdateBoardState(EntityUid uid, List<SecurityBountyEntry> entries)
    {
        if (!Exists(uid))
            return;

        if (_ui.TryGetUiState<SecurityBountyBoardState>(uid, SecurityBountyUiKey.Key, out var current) &&
            EntriesEqual(current.Entries, entries))
        {
            return;
        }

        _ui.SetUiState(uid, SecurityBountyUiKey.Key, new SecurityBountyBoardState(entries));
    }

    private async Task RefreshOpenBoardsAsync()
    {
        if (_refreshInProgress)
            return;

        _refreshInProgress = true;
        try
        {
            var boards = new List<EntityUid>();
            var query = EntityQueryEnumerator<SecurityBountyBoardComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                if (_ui.IsUiOpen(uid, SecurityBountyUiKey.Key))
                    boards.Add(uid);
            }

            if (boards.Count == 0)
                return;

            // Close the window for anyone who lost access to the board while it was open.
            var boardsToUpdate = new List<EntityUid>();
            foreach (var uid in boards)
            {
                var actors = new List<EntityUid>(_ui.GetActors(uid, SecurityBountyUiKey.Key));
                foreach (var actor in actors)
                {
                    if (!CanUseBoard(actor, uid, logAccess: false))
                        _ui.CloseUi(uid, SecurityBountyUiKey.Key, actor);
                }

                if (_ui.IsUiOpen(uid, SecurityBountyUiKey.Key))
                    boardsToUpdate.Add(uid);
            }

            if (boardsToUpdate.Count == 0)
                return;

            var entries = await BuildEntriesAsync();
            foreach (var uid in boardsToUpdate)
                UpdateBoardState(uid, entries);
        }
        catch (Exception e)
        {
            Log.Error($"Security bounty board refresh failed: {e}");
        }
        finally
        {
            _refreshInProgress = false;
        }
    }

    private static bool EntriesEqual(List<SecurityBountyEntry> left, List<SecurityBountyEntry> right)
    {
        if (left.Count != right.Count)
            return false;

        for (var i = 0; i < left.Count; i++)
        {
            var a = left[i];
            var b = right[i];
            if (a.Id != b.Id ||
                a.Name != b.Name ||
                a.Role != b.Role ||
                a.Difficulty != b.Difficulty ||
                a.Wealth != b.Wealth ||
                a.RoleBonus != b.RoleBonus ||
                a.Currency != b.Currency ||
                a.Redeemed != b.Redeemed)
            {
                return false;
            }
        }

        return true;
    }
}
