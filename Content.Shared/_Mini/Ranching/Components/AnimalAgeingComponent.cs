// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.Ranching;

/// <summary>
/// Animals with this component will age up a mob a "year" each ageing update.
/// The real time lifespan is kept the same as the upstream trauma original,
/// but the displayed number of years is randomized between <see cref="MinLifespanYears"/>
/// and <see cref="MaxLifespanYears"/> so that the age looks readable.
/// </summary>
[RegisterComponent, AutoGenerateComponentState, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class AnimalAgeingComponent : Component
{
    /// <summary>
    /// Lowest number of years a chicken lives to.
    /// </summary>
    [DataField]
    public int MinLifespanYears = 10;

    /// <summary>
    /// Highest number of years a chicken lives to.
    /// </summary>
    [DataField]
    public int MaxLifespanYears = 15;

    /// <summary>
    /// How long the animal lives in real time, from birth to old age death.
    /// Upstream trauma has 40 years of 20 seconds each, and the total is kept here.
    /// </summary>
    [DataField]
    public TimeSpan Lifespan = TimeSpan.FromSeconds(800);

    [DataField]
    public int AdultHoodYear = 3;

    [DataField]
    public int SeniorHoodYear = 35;

    [DataField]
    public int DeathYear = 40;

    [DataField, AutoNetworkedField]
    public int YearsOld;

    /// <summary>
    /// The time it takes to age up one year.
    /// </summary>
    [DataField]
    public TimeSpan AgeTime = TimeSpan.FromSeconds(20);

    [DataField]
    public int YearsPerUpdate = 1;

    [DataField, AutoNetworkedField]
    public AnimalAgeState CurrentAgeState = AnimalAgeState.Baby;

    [DataField, AutoPausedField]
    public TimeSpan NextAgeTime = TimeSpan.Zero;
}

[Serializable, NetSerializable]
public enum AnimalAgeState: byte
{
    Baby,
    Adult,
    Senior,
}
