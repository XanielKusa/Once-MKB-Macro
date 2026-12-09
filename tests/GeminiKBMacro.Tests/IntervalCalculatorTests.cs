using GeminiKBMacro.Services;

namespace GeminiKBMacro.Tests;

public class IntervalCalculatorTests
{
    public void CalculateEffectiveIntervalMs_CombinesAndEnforcesMinimum()
    {
        var cases = new (int Minutes, int Seconds, int Milliseconds, int ExpectedMs)[]
        {
            (0, 0, 0, 20),
            (0, 0, 5, 20),
            (0, 0, 19, 20),
            (-1, -5, -100, 20),
            (0, 0, 20, 20),
            (0, 0, 150, 150),
            (0, 2, 500, 2500),
            (1, 30, 250, 90_250)
        };

        foreach (var (minutes, seconds, milliseconds, expectedMs) in cases)
        {
            var actual = IntervalCalculator.CalculateEffectiveIntervalMs(minutes, seconds, milliseconds);
            TestAssert.Equal(expectedMs, actual);
        }
    }

    public void CalculateNextIntervalMs_WhenOffsetDisabled_ReturnsExactBaseInterval()
    {
        var rng = new Random(42);
        for (var i = 0; i < 50; i++)
        {
            var next = IntervalCalculator.CalculateNextIntervalMs(125, false, 50, rng);
            TestAssert.Equal(125, next);
        }
    }

    public void CalculateNextIntervalMs_WhenOffsetEnabled_NeverFallsBelowMinimum()
    {
        var rng = new Random(12345);
        const int baseInterval = 30;
        const int offset = 100; // Larger than baseInterval; lower bound must still clamp to 20 ms

        for (var i = 0; i < 1000; i++)
        {
            var next = IntervalCalculator.CalculateNextIntervalMs(baseInterval, true, offset, rng);
            TestAssert.InRange(next, IntervalCalculator.MinimumIntervalMs, baseInterval + offset);
        }
    }

    public void CalculateNextIntervalMs_StaysWithinSymmetricRangeAboveMinimum()
    {
        var rng = new Random(999);
        const int baseInterval = 200;
        const int offset = 40;

        var sawBelowBase = false;
        var sawAboveBase = false;

        for (var i = 0; i < 1000; i++)
        {
            var next = IntervalCalculator.CalculateNextIntervalMs(baseInterval, true, offset, rng);
            TestAssert.InRange(next, 160, 240);
            if (next < baseInterval) sawBelowBase = true;
            if (next > baseInterval) sawAboveBase = true;
        }

        TestAssert.True(sawBelowBase);
        TestAssert.True(sawAboveBase);
    }

    public void CalculateEffectiveRange_ClampsLowerBoundToMinimum()
    {
        var (minMs, maxMs) = IntervalCalculator.CalculateEffectiveRange(25, true, 15);
        TestAssert.Equal(20, minMs);
        TestAssert.Equal(40, maxMs);
    }
}
