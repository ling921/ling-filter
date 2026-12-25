using System.Linq.Expressions;

namespace Ling.Filter;

/// <summary>
/// Defines a strongly-typed filter model that can be converted into a LINQ predicate expression,
/// applied onto an <see cref="IQueryable{T}"/> sequence, or evaluated directly in memory for <typeparamref name="TEntity"/>.
/// <para>
/// Declare the implementing type as <see langword="partial"/> to allow the <c>Ling.Filter</c> source generator
/// to synthesize zero-reflection <see cref="ToExpression"/>, <see cref="Apply"/>, and <see cref="IsMatch"/> implementations at compile time.
/// </para>
/// </summary>
/// <typeparam name="TEntity">The target entity type being filtered.</typeparam>
public interface IFilterable<TEntity> : IQueryModel<TEntity>
{
    /// <summary>
    /// Gets a value indicating whether at least one filter criterion on the current instance is active.
    /// </summary>
    bool HasActiveFilter { get; }

    /// <summary>
    /// Builds a combined predicate expression representing all active filter criteria on the current instance.
    /// <para>
    /// When no filter criteria are active, returns an expression equivalent to <c>x =&gt; true</c>.
    /// </para>
    /// </summary>
    /// <returns>
    /// An <see cref="Expression{TDelegate}"/> of type <c>Func&lt;TEntity, bool&gt;</c> suitable for EF Core SQL translation
    /// and specification composition.
    /// </returns>
    Expression<Func<TEntity, bool>> ToExpression();

    /// <summary>
    /// Applies all active filter criteria on the current instance sequentially onto the specified <paramref name="query"/>.
    /// </summary>
    /// <param name="query">The source <see cref="IQueryable{T}"/> to filter.</param>
    /// <returns>A filtered <see cref="IQueryable{T}"/> with active <c>Where</c> clauses appended.</returns>
    IQueryable<TEntity> Apply(IQueryable<TEntity> query);

    /// <summary>
    /// Evaluates all active filter criteria directly against an in-memory <paramref name="entity"/> instance
    /// using short-circuit compiled C# logic without expression compilation overhead.
    /// </summary>
    /// <param name="entity">The entity instance to test.</param>
    /// <returns><see langword="true"/> if <paramref name="entity"/> satisfies all active filter criteria; otherwise, <see langword="false"/>.</returns>
    bool IsMatch(TEntity entity);
}
