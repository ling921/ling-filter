namespace Ling.Filter;

/// <summary>
/// Excludes a DTO property or positional <c>record</c> parameter from filter and sort generation,
/// excludes an entity property from automatic convention mapping and dynamic sorting,
/// or ignores a specific model member when applied at the class level on a <see cref="FilterProfileAttribute"/> class.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.Class, AllowMultiple = true, Inherited = true)]
public sealed class FilterIgnoreAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the DTO property name to ignore when this attribute is applied at the class level
    /// on a <see cref="FilterProfileAttribute"/> class.
    /// </summary>
    public string? Member { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="FilterIgnoreAttribute"/> class for a property or record parameter.
    /// </summary>
    public FilterIgnoreAttribute()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FilterIgnoreAttribute"/> class ignoring the specified
    /// <paramref name="member"/> on a <see cref="FilterProfileAttribute"/> class.
    /// </summary>
    /// <param name="member">The name of the property on the profile's model type to ignore.</param>
    public FilterIgnoreAttribute(string member)
    {
        Member = member;
    }
}
