using System.Numerics;

namespace Content.Server._Mini.Typan;

[RegisterComponent]
public sealed partial class TypanSuitGlitchComponent : Component
{
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(90);

    public EntityUid? Wearer;
    public TimeSpan NextGlitch;
    public Vector2 Direction;
    public float Remaining;
    public float DistanceToAfterimage;
}
