namespace GeminiKBMacro.Tests;

internal static class TestAssert
{
    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"Expected <{expected}>, but got <{actual}>.");
        }
    }

    public static void True(bool condition, string? message = null)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message ?? "Expected condition to be true.");
        }
    }

    public static void False(bool condition, string? message = null)
    {
        if (condition)
        {
            throw new InvalidOperationException(message ?? "Expected condition to be false.");
        }
    }

    public static void Null(object? value)
    {
        if (value is not null)
        {
            throw new InvalidOperationException($"Expected null, but got <{value}>.");
        }
    }

    public static void NotNull(object? value)
    {
        if (value is null)
        {
            throw new InvalidOperationException("Expected non-null value.");
        }
    }

    public static void InRange(int actual, int low, int high)
    {
        if (actual < low || actual > high)
        {
            throw new InvalidOperationException($"Expected {actual} to be in range [{low}, {high}].");
        }
    }

    public static void Empty<T>(IEnumerable<T> collection)
    {
        if (collection.Any())
        {
            throw new InvalidOperationException("Expected collection to be empty.");
        }
    }

    public static void NotEmpty<T>(IEnumerable<T> collection)
    {
        if (!collection.Any())
        {
            throw new InvalidOperationException("Expected collection not to be empty.");
        }
    }

    public static void Contains<T>(IEnumerable<T> collection, Predicate<T> match)
    {
        if (!collection.Any(item => match(item)))
        {
            throw new InvalidOperationException("Expected collection to contain a matching item.");
        }
    }
}
