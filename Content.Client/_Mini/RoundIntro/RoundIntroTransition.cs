// SPDX-FileCopyrightText: 2026 Mini Station
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

namespace Content.Client._Mini.RoundIntro;

/// <summary>
///     Opacity-only UI transition used by the round intro instead of the upstream motion framework.
/// </summary>
internal sealed class RoundIntroTransition
{
    private float _duration;
    private float _from;
    private float _to;
    private float _elapsed;

    public float Opacity { get; private set; } = 1f;
    public bool Finished { get; private set; } = true;

    public void Start(float durationSeconds, float from, float to)
    {
        _duration = Math.Max(0f, durationSeconds);
        _from = from;
        _to = to;
        _elapsed = 0f;
        Opacity = from;
        Finished = _duration <= 0f;
        if (Finished)
            Opacity = to;
    }

    public void Finish()
    {
        Opacity = _to;
        Finished = true;
    }

    public void Advance(float frameTime)
    {
        if (Finished)
            return;

        _elapsed += Math.Max(0f, frameTime);
        var progress = Math.Clamp(_elapsed / _duration, 0f, 1f);
        var eased = 1f - MathF.Pow(1f - progress, 3f);
        Opacity = _from + (_to - _from) * eased;
        if (progress >= 1f)
            Finished = true;
    }
}
