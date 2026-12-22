// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini;

[Serializable, NetSerializable]
public enum FateBookKey : byte { Main }

[Serializable, NetSerializable]
public enum FateSpell : byte { Float, Breath, Sparks, Recall, Release, Swap, Flip, Laugh, Rainbow, Bark, Scramble, Blind, Stun, Heal, Throw }

[Serializable, NetSerializable]
public sealed record FateEntry(NetEntity Target, string Name, bool Floating, bool Suffocating, bool CanBreathe, bool Blinded, bool CanBlind);

[Serializable, NetSerializable]
public sealed class FateBookState(FateEntry[] entries) : BoundUserInterfaceState
{
    public readonly FateEntry[] Entries = entries;
}

[Serializable, NetSerializable]
public sealed class FateBookMessage(NetEntity target, FateSpell spell, Direction direction = Direction.Invalid) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
    public readonly FateSpell Spell = spell;
    public readonly Direction ThrowDirection = direction;
}
