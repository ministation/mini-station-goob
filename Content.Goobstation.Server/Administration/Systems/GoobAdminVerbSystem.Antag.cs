// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Goobstation.Common.Blob;
using Content.Goobstation.Server.BloodBrother;
using Content.Goobstation.Server.Changeling.GameTicking.Rules;
using Content.Goobstation.Server.Devil.GameTicking.Rules;
using Content.Goobstation.Shared.Gangwars.Components;
using Content.Goobstation.Server.Shadowling.Rules;
using Content.Shared._Mini.Spy;
using Content.Server.Administration.Managers;
using Content.Server.Antag;
using Content.Server.RPSX.GameTicking.Rules.Ratvar;
using Content.Server.WhiteDream.BloodCult.Gamerule;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Mind.Components;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server.Administration.Systems;

public sealed partial class GoobAdminVerbSystem
{
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private IAdminManager _admin = default!;

    private void AddAntagVerbs(GetVerbsEvent<Verb> args)
    {
        if (!AntagVerbAllowed(args, out var targetPlayer))
            return;

        // Changelings
        Verb ling = new()
        {
            Text = Loc.GetString("admin-verb-text-make-changeling"),
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_Goobstation/Changeling/changeling_abilities.rsi"), "transform"),
            Act = () =>
            {
                if (!HasComp<SiliconComponent>(args.Target))
                    _antag.ForceMakeAntag<ChangelingRuleComponent>(targetPlayer, "Changeling");
            },
            Impact = LogImpact.High,
            Message = Loc.GetString("admin-verb-make-changeling"),
        };
        if (!HasComp<SiliconComponent>(args.Target))
            args.Verbs.Add(ling);

        // Blob
        Verb blobAntag = new()
        {
            Text = Loc.GetString("admin-verb-text-make-blob"),
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(new("/Textures/_Goobstation/Blob/Actions/blob.rsi"), "blobFactory"),
            Act = () =>
            {
                EnsureComp<BlobCarrierComponent>(args.Target).HasMind = HasComp<ActorComponent>(args.Target);
            },
            Impact = LogImpact.High,
            Message = Loc.GetString("admin-verb-text-make-blob"),
        };
        if (!HasComp<SiliconComponent>(args.Target))
            args.Verbs.Add(blobAntag);

        // Devil
        Verb devilAntag = new()
        {
            Text = Loc.GetString("admin-verb-text-make-devil"),
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(new("_Goobstation/Actions/devil.rsi"), "summon-contract"),
            Act = () =>
            {
                _antag.ForceMakeAntag<DevilRuleComponent>(targetPlayer, "Devil");
            },
            Impact = LogImpact.High,
            Message = Loc.GetString("admin-verb-make-devil"),
        };
        args.Verbs.Add(devilAntag);

        // Einstein Engines - Shadowlings
        Verb shadowling = new()
        {
            Text = Loc.GetString("admin-verb-text-make-shadowling"),
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(
                new("/Textures/_EinsteinEngines/Shadowling/shadowling_abilities.rsi"),
                "engage_hatch"),
            Act = () =>
            {
                _antag.ForceMakeAntag<ShadowlingRuleComponent>(targetPlayer, "Shadowling");
            },
            Impact = LogImpact.High,
            Message = Loc.GetString("admin-verb-make-shadowling"),
        };
        args.Verbs.Add(shadowling);

        // WhiteDream - Blood Cult
        var bloodCultistName = Loc.GetString("admin-verb-text-make-blood-cultist");
        Verb bloodCultist = new()
        {
            Text = bloodCultistName,
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(
                new ResPath("/Textures/WhiteDream/BloodCult/cult_hud.rsi"),
                "cult_member"),
            Act = () =>
            {
                _antag.ForceMakeAntag<BloodCultRuleComponent>(targetPlayer, "BloodCult");
            },
            Impact = LogImpact.High,
            Message = string.Join(": ", bloodCultistName, Loc.GetString("admin-verb-make-blood-cultist")),
        };
        args.Verbs.Add(bloodCultist);

        // RPSX - Ratvar
        var ratvarRighteousName = Loc.GetString("admin-verb-text-make-ratvar-righteous");
        Verb ratvarRighteous = new()
        {
            Text = ratvarRighteousName,
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(
                new ResPath("/Textures/DarkStation/MainGame/DarkForces/Ratvar/actions.rsi"),
                "ratvar"),
            Act = () =>
            {
                _antag.ForceMakeAntag<RatvarRuleComponent>(targetPlayer, "Ratvar");
            },
            Impact = LogImpact.High,
            Message = string.Join(": ", ratvarRighteousName, Loc.GetString("admin-verb-make-ratvar-righteous")),
        };
        args.Verbs.Add(ratvarRighteous);

        // Gangwars
        Verb gangLeader = new()
        {
            Text = Loc.GetString("admin-verb-text-make-gang-leader"),
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_Goobstation/Gangs/spray_cans.rsi"), "icon"),
            Act = () =>
            {
                _antag.ForceMakeAntag<GangwarRuleComponent>(targetPlayer, "Gangwars");
            },
            Impact = LogImpact.High,
            Message = Loc.GetString("admin-verb-make-gang-leader"),
        };
        args.Verbs.Add(gangLeader);

        // Blood Brothers
        var bloodBrotherName = Loc.GetString("admin-verb-text-make-blood-brother");
        Verb bloodBrother = new()
        {
            Text = bloodBrotherName,
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(new ResPath("/Textures/_Goobstation/Interface/Misc/blood_brother_icons.rsi"), "heart"),
            Act = () =>
            {
                _antag.ForceMakeAntag<BloodBrotherRuleComponent>(targetPlayer, "BloodBrothers");
            },
            Impact = LogImpact.High,
            Message = string.Join(": ", bloodBrotherName, Loc.GetString("admin-verb-make-blood-brother")),
        };
        args.Verbs.Add(bloodBrother);

        // Spy
        Verb spy = new()
        {
            Text = Loc.GetString("admin-verb-text-make-spy"),
            Category = VerbCategory.Antag,
            Icon = new SpriteSpecifier.Rsi(
                new ResPath("/Textures/_ShitChap/Objects/Weapons/Nullrod/atheist.rsi"),
                "icon"),
            Act = () =>
            {
                _antag.ForceMakeAntag<SpyRuleComponent>(targetPlayer, "SpyRule");
            },
            Impact = LogImpact.High,
            Message = Loc.GetString("admin-verb-make-spy"),
        };
        args.Verbs.Add(spy);
    }

    public bool AntagVerbAllowed(GetVerbsEvent<Verb> args, [NotNullWhen(true)] out ICommonSession? target)
    {
        target = null;

        if (!TryComp<ActorComponent>(args.User, out var actor))
            return false;

        var player = actor.PlayerSession;

        if (!_admin.HasAdminFlag(player, AdminFlags.Fun))
            return false;

        if (!HasComp<MindContainerComponent>(args.Target) || !TryComp<ActorComponent>(args.Target, out var targetActor))
            return false;

        target = targetActor.PlayerSession;
        return true;
    }
}
