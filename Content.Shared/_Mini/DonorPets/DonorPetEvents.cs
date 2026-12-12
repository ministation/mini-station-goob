// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;
using System.Collections.Generic;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.DonorPets;

[Serializable, NetSerializable]
public sealed class DonorPetOpenRequestEvent : EntityEventArgs
{
}

/// <summary>
/// Empty pet id clears the selection.
/// </summary>
[Serializable, NetSerializable]
public sealed class DonorPetSelectRequestEvent(string petId) : EntityEventArgs
{
    public string PetId { get; } = petId;
}

[Serializable, NetSerializable]
public sealed class DonorPetStateEvent(DonorPetState state) : EntityEventArgs
{
    public DonorPetState State { get; } = state;
}

[Serializable, NetSerializable]
public sealed class DonorPetState
{
    public int DonorLevel { get; }
    public string? SelectedPetId { get; }
    public List<DonorPetEntry> Pets { get; }
    public string? Error { get; }

    public DonorPetState(int donorLevel, string? selectedPetId, List<DonorPetEntry> pets, string? error = null)
    {
        DonorLevel = donorLevel;
        SelectedPetId = selectedPetId;
        Pets = pets;
        Error = error;
    }
}

[Serializable, NetSerializable]
public sealed class DonorPetEntry
{
    public string Id { get; }
    public int Tier { get; }
    public bool Unlocked { get; }
    public bool Selected { get; }

    public DonorPetEntry(string id, int tier, bool unlocked, bool selected)
    {
        Id = id;
        Tier = tier;
        Unlocked = unlocked;
        Selected = selected;
    }
}
