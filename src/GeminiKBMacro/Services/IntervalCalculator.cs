namespace GeminiKBMacro.Services;

/// <summary>
/// Pure calculation helpers for spam interval clamping and randomized jitter offsets.
/// </summary>
public static class IntervalCalculator
{
    public const int MinimumIntervalMs = 20;
    public const int MaxIntervalMs = 86_400_000; // 24 hours

    /// <summary>
    /// Computes the raw interval in milliseconds from minutes, seconds, and milliseconds
    /// (clamping negative inputs to 0).
    /// </summary>
    public static long CalculateRawIntervalMs(int minutes, int seconds, int milliseconds)
    {
        long safeMin = Math.Max(0, minutes);
        long safeSec = Math.Max(0, seconds);
        long safeMs = Math.Max(0, milliseconds);

        return (safeMin * 60_000L) + (safeSec * 1_000L) + safeMs;
    }

    /// <summary>
    /// Computes the effective base interval clamped to [<see cref="MinimumIntervalMs"/>, <see cref="MaxIntervalMs"/>].
    /// </summary>
    public static int CalculateEffectiveIntervalMs(int minutes, int seconds, int milliseconds)
    {
        var raw = CalculateRawIntervalMs(minutes, seconds, milliseconds);
        return (int)Math.Clamp(raw, MinimumIntervalMs, MaxIntervalMs);
    }

    /// <summary>
    /// Computes the next interval in milliseconds, applying an optional uniform ±offset
    /// and guaranteeing the result never falls below <see cref="MinimumIntervalMs"/>.
    /// </summary>
    public static int CalculateNextIntervalMs(
        int baseIntervalMs,
        bool randomOffsetEnabled,
        int randomOffsetMs,
        Random rng)
    {
        ArgumentNullException.ThrowIfNull(rng);

        var clampedBase = Math.Clamp(baseIntervalMs, MinimumIntervalMs, MaxIntervalMs);
        if (!randomOffsetEnabled || randomOffsetMs <= 0)
        {
            return clampedBase;
        }

        var safeOffset = Math.Clamp(randomOffsetMs, 0, MaxIntervalMs);
        long minBound = (long)clampedBase - safeOffset;
        long maxBound = (long)clampedBase + safeOffset;

        long delta = rng.NextInt64(-safeOffset, (long)safeOffset + 1);
        long candidate = Math.Clamp(clampedBase + delta, minBound, maxBound);
        return (int)Math.Clamp(candidate, MinimumIntervalMs, MaxIntervalMs);
    }

    /// <summary>
    /// Computes the effective (MinMs, MaxMs) interval bounds for UI preview.
    /// </summary>
    public static (int MinMs, int MaxMs) CalculateEffectiveRange(
        int baseIntervalMs,
        bool randomOffsetEnabled,
        int randomOffsetMs)
    {
        var clampedBase = Math.Clamp(baseIntervalMs, MinimumIntervalMs, MaxIntervalMs);
        if (!randomOffsetEnabled || randomOffsetMs <= 0)
        {
            return (clampedBase, clampedBase);
        }

        var safeOffset = Math.Clamp(randomOffsetMs, 0, MaxIntervalMs);
        var minMs = (int)Math.Clamp((long)clampedBase - safeOffset, MinimumIntervalMs, MaxIntervalMs);
        var maxMs = (int)Math.Clamp((long)clampedBase + safeOffset, MinimumIntervalMs, MaxIntervalMs);
        return (minMs, maxMs);
    }
}
