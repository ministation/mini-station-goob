// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.CCVar;
using Content.Shared.FixedPoint;
using Content.Goobstation.Shared.Xenobiology.Components;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Random;
using Content.Shared.Body.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Components;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.Xenobiology.Systems;

// This handles slime breeding and mutation.
public partial class XenobiologySystem
{
    /// <summary>
    /// Hard cap on how many slimes a single mitosis can produce.
    /// </summary>
    private const int MaxOffspringPerMitosis = 6;

    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private StomachSystem _stomach = default!;

    private void SubscribeBreeding()
    {
        SubscribeLocalEvent<RandomSlimeChangeComponent, MapInitEvent>(OnPendingSlimeMapInit, after: new[] { typeof(SharedSolutionContainerSystem) });
        SubscribeLocalEvent<SlimeComponent, MapInitEvent>(OnSlimeMapInit, after: new[] { typeof(SharedSolutionContainerSystem) });
        SubscribeLocalEvent<PendingSlimeSpawnComponent, MapInitEvent>(OnPendingSlimeSpawnMapInit, after: new[] { typeof(SharedSolutionContainerSystem) });
    }

    private void OnPendingSlimeMapInit(Entity<RandomSlimeChangeComponent> ent, ref MapInitEvent args)
    {
        if (!_net.IsServer
            || !TryComp(ent.Owner, out SlimeComponent? slime))
            return;

        // every xenobio slime copy is personalized. feel free to tweak it as you like
        slime.MutationChance *= _random.NextFloat(.5f, 1.5f);
        slime.MaxOffspring += _random.Next(-1, 2);
        slime.ExtractsProduced += _random.Next(0, 2);
        slime.MitosisHunger *= _random.NextFloat(.75f, 1.2f);

        RemComp(ent.Owner, ent.Comp);
    }

    private void OnSlimeMapInit(Entity<SlimeComponent> ent, ref MapInitEvent args)
    {
        var (uid, comp) = ent;

        if (comp.Shader != null)
            _appearance.SetData(uid, XenoSlimeVisuals.Shader, comp.Shader);

        _appearance.SetData(uid, XenoSlimeVisuals.Color, comp.SlimeColor);

        if (!_net.IsServer)
            return;

        _bloodstream.SetBloodColor(uid, comp.SlimeColor);

        Subs.CVar(_configuration, GoobCVars.BreedingInterval, val => ent.Comp.UpdateInterval = TimeSpan.FromSeconds(val), true);
        ent.Comp.NextUpdateTime = _gameTiming.CurTime + ent.Comp.UpdateInterval;
    }

    /// <summary>
    ///     Checks slime entity hunger threshholds, if the threshhold required by SlimeComponent is met -> DoMitosis.
    /// </summary>
    private void UpdateMitosis()
    {
        var mitosisQueue = new List<EntityUid>();

        var query = EntityQueryEnumerator<SlimeComponent, MobGrowthComponent, HungerComponent>();
        while (query.MoveNext(out var uid, out var slime, out var growthComp, out var hungerComp))
        {
            if (HasComp<SlimeClusterComponent>(uid)
                || HasComp<SlimeOvercrowdedComponent>(uid)
                || _gameTiming.CurTime < slime.NextUpdateTime
                || _mobState.IsDead(uid)
                || growthComp.IsFirstStage)
                continue;

            if (_hunger.GetHunger(hungerComp) > slime.MitosisHunger - slime.JitterDifference)
                _jitter.DoJitter(uid, TimeSpan.FromSeconds(1), true);

            if (_hunger.GetHunger(hungerComp) < slime.MitosisHunger)
                continue;

            mitosisQueue.Add(uid);
        }

        foreach (var uid in mitosisQueue)
        {
            if (!TryComp<SlimeComponent>(uid, out var slime))
                continue;

            DoMitosis((uid, slime));
        }
    }

    /// <summary>
    ///     Handles slime mitosis.
    ///     For each offspring, a mutation is selected from their potential mutations.
    ///     If mutation is successful, the products of mitosis will have the new mutation.
    /// </summary>
    private void DoMitosis(Entity<SlimeComponent> ent)
    {
        if (_net.IsClient)
            return;

        var maxOffspring = Math.Min(ent.Comp.MaxOffspring, MaxOffspringPerMitosis);
        var offspringCount = _random.Next(1, maxOffspring + 1);
        _audio.PlayPredicted(ent.Comp.MitosisSound, ent, ent);

        List<EntityUid> slimes = [];

        for (var i = 0; i < offspringCount; i++)
        {
            var selectedBreed = ent.Comp.Breed;

            if (_random.Prob(ent.Comp.MutationChance) && ent.Comp.PotentialMutations.Count > 0)
                selectedBreed = _random.Pick(ent.Comp.PotentialMutations);

            if (!_proto.TryIndex(selectedBreed, out var breedProto))
                continue;

            var sl = SpawnSlimeNextTo(ent.Comp.DefaultSlimeProto, ent.Owner, breedProto.Components);
            if (!TryComp(sl, out SlimeComponent? newComp))
                continue;

            newComp.Tamer = ent.Comp.Tamer;
            newComp.MutationChance = ent.Comp.MutationChance;
            newComp.MaxOffspring = ent.Comp.MaxOffspring;
            newComp.ExtractsProduced = ent.Comp.ExtractsProduced;
            _metaData.SetEntityName(sl, XenobiologyLoc.GetBreedName(breedProto));
            slimes.Add(sl);
        }

        // transfer chem bloodstream and stomach chemicals to children evenly
        var slimeScale = 1/(float)slimes.Count;
        var parentStomachList = _body.GetBodyOrganEntityComps<StomachComponent>(ent.Owner);
        var parentStomachSolutionTransfer = new Solution();
        foreach (var stomach in parentStomachList)
        {
            if (_solutionContainer.ResolveSolution(stomach.Owner, StomachSystem.DefaultSolutionName, ref stomach.Comp1.Solution, out var sol))
            {
                parentStomachSolutionTransfer.AddSolution(sol, _proto);
                sol.RemoveAllSolution();
            }
        }
        parentStomachSolutionTransfer.ScaleSolution(slimeScale);

        var parentChemSolutionTransfer = new Solution();
        if (TryComp<BloodstreamComponent>(ent, out var parentBloodstream)
            && _solutionContainer.ResolveSolution(ent.Owner, parentBloodstream.BloodSolutionName, ref parentBloodstream.BloodSolution, out var parentChem))
        {
            parentChemSolutionTransfer.AddSolution(parentChem, _proto);
            parentChem.RemoveAllSolution();
        }
        parentChemSolutionTransfer.ScaleSolution(slimeScale);

        foreach (var s in slimes)
        {
            if (TryComp<BloodstreamComponent>(s, out var childBloodstream)
                && _solutionContainer.ResolveSolution(s, childBloodstream.BloodSolutionName, ref childBloodstream.BloodSolution, out var childChem))
                childChem.AddSolution(parentChemSolutionTransfer, _proto);

            var childStomachList = _body.GetBodyOrganEntityComps<StomachComponent>(s);
            foreach (var stomach in childStomachList)
            {
                _stomach.TryTransferSolution(stomach.Owner, parentStomachSolutionTransfer, stomach);
            }
        }

        _containerSystem.EmptyContainer(ent.Comp.Stomach);
        RaiseLocalEvent(ent, new SlimeMitosisEvent());
        QueueDel(ent);
    }

    /// <summary>
    ///     Маркер спавна превращается в настоящего слайма: апстрим заменил прямые
    ///     прототипы детёнышей на маркеры с <see cref="PendingSlimeSpawnComponent"/>,
    ///     поэтому без этого обработчика слаймы в ксенобиологии не появляются.
    /// </summary>
    private void OnPendingSlimeSpawnMapInit(Entity<PendingSlimeSpawnComponent> ent, ref MapInitEvent args)
    {
        if (SpawnSlime(ent, ent.Comp.BasePrototype, ent.Comp.Breed) is not { } slime)
        {
            QueueDel(ent.Owner);
            return;
        }

        var comp = slime.Comp;
        // Каждый экземпляр слайма немного свой, как и в апстриме.
        comp.MutationChance *= _random.NextFloat(.5f, 1.5f);
        comp.MaxOffspring += _random.Next(-1, 2);
        comp.MitosisHunger *= _random.NextFloat(.75f, 1.2f);
        Dirty(slime);
        QueueDel(ent.Owner);
    }

    /// <summary>
    ///     Spawns a slime next to <paramref name="parent"/> and restores physics collision.
    ///     <see cref="EntitySystem.SpawnNextToOrDrop"/> initializes the entity in nullspace, where
    ///     physics disables collision; the body would otherwise stay non-collidable after being
    ///     placed on the map, letting water vapor and projectiles pass through slimes.
    /// </summary>
    public EntityUid SpawnSlimeNextTo(EntProtoId proto, EntityUid parent, ComponentRegistry? components)
    {
        var uid = SpawnNextToOrDrop(proto, parent, null, components);
        if (!_net.IsServer ||
            _containerSystem.IsEntityOrParentInContainer(uid) ||
            Transform(uid).MapID == MapId.Nullspace ||
            !TryComp<PhysicsComponent>(uid, out var physics) ||
            physics.CanCollide)
            return uid;

        _physics.SetCanCollide(uid, true, body: physics);
        _physics.SetAwake(uid, physics, true);
        return uid;
    }

    /// <summary>
    ///     Спавнит слайма заданной породы рядом с указанной сущностью.
    /// </summary>
    public Entity<SlimeComponent>? SpawnSlime(EntityUid parent, EntProtoId newEntityProto,
        ProtoId<BreedPrototype> selectedBreed)
    {
        if (Deleted(parent) || !_proto.TryIndex(selectedBreed, out var newBreed))
            return null;

        var newEntityUid = SpawnSlimeNextTo(newEntityProto, parent, newBreed.Components);

        if (!TryComp<SlimeComponent>(newEntityUid, out var newSlime))
            return null;

        if (newSlime.ShouldHaveShader && newSlime.Shader != null)
            _appearance.SetData(newEntityUid, XenoSlimeVisuals.Shader, newSlime.Shader);

        _appearance.SetData(newEntityUid, XenoSlimeVisuals.Color, newSlime.SlimeColor);
        _metaData.SetEntityName(newEntityUid, XenobiologyLoc.GetBreedName(newBreed));
        return (newEntityUid, newSlime);
    }
}
