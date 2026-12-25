namespace Ling.Filter;

/// <summary>
/// Marks a <see langword="static"/> <see langword="partial"/> class as a compile-time external filter/sort/paging profile
/// binding a query model (<see cref="ModelType"/>) to a target entity (<see cref="EntityType"/>).
/// <para>
/// Designed for layered / multi-assembly architectures where the query DTO lives in a contracts project
/// without referencing the domain entity. The <c>FilterProfileGenerator</c> synthesizes strongly-typed
/// <c>ToExpression</c>, <c>IsMatch</c>, <c>ApplyFilter</c>, <c>ApplySort</c>, <c>ApplyFilterAndSort</c>,
/// and <c>ApplyQuery</c> extension methods directly on the annotated static class.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class FilterProfileAttribute : Attribute
{
    /// <summary>
    /// Gets the query model (DTO) type whose properties supply filter, sort, and pagination inputs.
    /// </summary>
    public Type ModelType { get; }

    /// <summary>
    /// Gets the target entity type being queried.
    /// </summary>
    public Type EntityType { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="FilterProfileAttribute"/> class.
    /// </summary>
    /// <param name="modelType">The query model (DTO) type.</param>
    /// <param name="entityType">The target entity type.</param>
    public FilterProfileAttribute(Type modelType, Type entityType)
    {
        ModelType = modelType;
        EntityType = entityType;
    }
}
