namespace Ling.Filter;

/// <summary>
/// Represents an optional lower and upper bound range for comparable value types such as numbers and dates.
/// <para>
/// Construct ranges via <see cref="ValueRange.Between{T}(T, T)"/>, <see cref="ValueRange.FromMin{T}(T)"/>,
/// <see cref="ValueRange.FromMax{T}(T)"/>, or implicit tuple conversions such as <c>(100m, 500m)</c> and <c>(100m, null)</c>.
/// </para>
/// </summary>
/// <typeparam name="T">The underlying value type of the range endpoints.</typeparam>
/// <param name="Min">The optional lower bound of the range.</param>
/// <param name="Max">The optional upper bound of the range.</param>
public readonly record struct ValueRange<T>(T? Min = null, T? Max = null)
    where T : struct
{
    /// <summary>
    /// Gets an empty range with neither <see cref="Min"/> nor <see cref="Max"/> specified.
    /// </summary>
    public static ValueRange<T> Empty => default;

    /// <summary>
    /// Gets a value indicating whether either <see cref="Min"/> or <see cref="Max"/> has a value.
    /// </summary>
    public bool HasValue => Min.HasValue || Max.HasValue;

    /// <summary>
    /// Gets a value indicating whether neither <see cref="Min"/> nor <see cref="Max"/> has a value.
    /// </summary>
    public bool IsEmpty => !HasValue;

    /// <summary>
    /// Implicitly converts a value tuple <c>(Min, Max)</c> into a <see cref="ValueRange{T}"/>.
    /// </summary>
    /// <param name="range">The lower and upper bound tuple.</param>
    public static implicit operator ValueRange<T>((T Min, T Max) range) => new(range.Min, range.Max);

    /// <summary>
    /// Implicitly converts a half-nullable value tuple <c>(Min, Max)</c> into a <see cref="ValueRange{T}"/>.
    /// </summary>
    /// <param name="range">The lower and optional upper bound tuple.</param>
    public static implicit operator ValueRange<T>((T Min, T? Max) range) => new(range.Min, range.Max);

    /// <summary>
    /// Implicitly converts a half-nullable value tuple <c>(Min, Max)</c> into a <see cref="ValueRange{T}"/>.
    /// </summary>
    /// <param name="range">The optional lower and upper bound tuple.</param>
    public static implicit operator ValueRange<T>((T? Min, T Max) range) => new(range.Min, range.Max);

    /// <summary>
    /// Implicitly converts a nullable value tuple <c>(Min, Max)</c> into a <see cref="ValueRange{T}"/>.
    /// </summary>
    /// <param name="range">The optional lower and optional upper bound tuple.</param>
    public static implicit operator ValueRange<T>((T? Min, T? Max) range) => new(range.Min, range.Max);

    /// <summary>
    /// Implicitly converts a <see cref="Tuple{T1, T2}"/> of <c>(T, T)</c> into a <see cref="ValueRange{T}"/>.
    /// When <paramref name="tuple"/> is <see langword="null"/>, returns <see cref="Empty"/>.
    /// </summary>
    /// <param name="tuple">The tuple containing lower and upper bounds, or <see langword="null"/>.</param>
    public static implicit operator ValueRange<T>(Tuple<T, T>? tuple) =>
        tuple is null ? default : new(tuple.Item1, tuple.Item2);

    /// <summary>
    /// Implicitly converts a <see cref="Tuple{T1, T2}"/> of <c>(T?, T?)</c> into a <see cref="ValueRange{T}"/>.
    /// When <paramref name="tuple"/> is <see langword="null"/>, returns <see cref="Empty"/>.
    /// </summary>
    /// <param name="tuple">The tuple containing optional lower and upper bounds, or <see langword="null"/>.</param>
    public static implicit operator ValueRange<T>(Tuple<T?, T?>? tuple) =>
        tuple is null ? default : new(tuple.Item1, tuple.Item2);
}

/// <summary>
/// Provides type-inferred factory methods for creating <see cref="ValueRange{T}"/> instances without specifying explicit generic type arguments.
/// </summary>
public static class ValueRange
{
    /// <summary>
    /// Creates a range with both minimum and maximum bounds.
    /// </summary>
    /// <typeparam name="T">The underlying value type of the range endpoints.</typeparam>
    /// <param name="min">The lower bound value.</param>
    /// <param name="max">The upper bound value.</param>
    /// <returns>A <see cref="ValueRange{T}"/> with both <see cref="ValueRange{T}.Min"/> and <see cref="ValueRange{T}.Max"/> populated.</returns>
    public static ValueRange<T> Between<T>(T min, T max)
        where T : struct => new(Min: min, Max: max);

    /// <summary>
    /// Creates a range with only a minimum bound.
    /// </summary>
    /// <typeparam name="T">The underlying value type of the range endpoint.</typeparam>
    /// <param name="min">The lower bound value.</param>
    /// <returns>A <see cref="ValueRange{T}"/> with <see cref="ValueRange{T}.Min"/> populated.</returns>
    public static ValueRange<T> FromMin<T>(T min)
        where T : struct => new(Min: min, Max: null);

    /// <summary>
    /// Creates a range with only a maximum bound.
    /// </summary>
    /// <typeparam name="T">The underlying value type of the range endpoint.</typeparam>
    /// <param name="max">The upper bound value.</param>
    /// <returns>A <see cref="ValueRange{T}"/> with <see cref="ValueRange{T}.Max"/> populated.</returns>
    public static ValueRange<T> FromMax<T>(T max)
        where T : struct => new(Min: null, Max: max);

    /// <summary>
    /// Creates a range from optional minimum and maximum bounds.
    /// </summary>
    /// <typeparam name="T">The underlying value type of the range endpoints.</typeparam>
    /// <param name="min">The optional lower bound value.</param>
    /// <param name="max">The optional upper bound value.</param>
    /// <returns>A <see cref="ValueRange{T}"/> initialized with <paramref name="min"/> and <paramref name="max"/>.</returns>
    public static ValueRange<T> Create<T>(T? min, T? max)
        where T : struct => new(Min: min, Max: max);
}
