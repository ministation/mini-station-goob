// SPDX-License-Identifier: MIT

using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using JetBrains.Annotations;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client.Cargo.Systems;

public sealed partial class CargoSystem
{
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    private static readonly Animation CargoTelepadBeamAnimation = new()
    {
        Length = TimeSpan.FromSeconds(0.5),
        AnimationTracks =
        {
            new AnimationTrackSpriteFlick
            {
                LayerKey = CargoTelepadLayers.Beam,
                KeyFrames =
                {
                    new AnimationTrackSpriteFlick.KeyFrame(new RSI.StateId("beam"), 0f)
                }
            }
        }
    };

    private const string TelepadBeamKey = "cargo-telepad-beam";

    private void InitializeCargoTelepad()
    {
        SubscribeLocalEvent<CargoTelepadComponent, AppearanceChangeEvent>(OnCargoAppChange);
        SubscribeLocalEvent<CargoTelepadComponent, AnimationCompletedEvent>(OnCargoAnimComplete);
    }

    private void OnCargoAppChange(EntityUid uid, CargoTelepadComponent component, ref AppearanceChangeEvent args)
    {
        OnChangeData(uid, args.Sprite);
    }

    private void OnCargoAnimComplete(EntityUid uid, CargoTelepadComponent component, AnimationCompletedEvent args)
    {
        if (args.Key != TelepadBeamKey)
            return;

        OnChangeData(uid);
    }

    private void OnChangeData(EntityUid uid, SpriteComponent? sprite = null)
    {
        if (!Resolve(uid, ref sprite))
            return;

        if (!TryComp<AnimationPlayerComponent>(uid, out var player))
            return;

        _appearance.TryGetData<CargoTelepadState?>(uid, CargoTelepadVisuals.State, out var state);

        switch (state)
        {
            case CargoTelepadState.Teleporting:
                _sprite.LayerSetVisible((uid, sprite), CargoTelepadLayers.Beam, true);
                if (!_player.HasRunningAnimation(uid, TelepadBeamKey))
                    _player.Play((uid, player), CargoTelepadBeamAnimation, TelepadBeamKey);
                break;
            case CargoTelepadState.Unpowered:
                _sprite.LayerSetVisible((uid, sprite), CargoTelepadLayers.Beam, false);
                _player.Stop(uid, player, TelepadBeamKey);
                break;
            default:
                _sprite.LayerSetVisible((uid, sprite), CargoTelepadLayers.Beam, true);

                if (_player.HasRunningAnimation(uid, player, TelepadBeamKey))
                    return;

                // Idle uses the RSI frame delays directly, so pads with different idle lengths (e.g. Typan) loop correctly.
                _sprite.LayerSetRsiState((uid, sprite), CargoTelepadLayers.Beam, new RSI.StateId("idle"));
                _sprite.LayerSetAutoAnimated((uid, sprite), CargoTelepadLayers.Beam, true);
                break;
        }
    }

    [UsedImplicitly]
    private enum CargoTelepadLayers : byte
    {
        Base = 0,
        Beam = 1,
    }
}
