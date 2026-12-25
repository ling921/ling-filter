using System.Linq.Expressions;
using Ling.Filter.Expressions;

namespace Ling.Filter;

/// <summary>
/// Provides Specification Pattern composition methods (<see cref="And{TEntity}(IFilterable{TEntity}, IFilterable{TEntity})"/>,
/// <see cref="Or{TEntity}(IFilterable{TEntity}, IFilterable{TEntity})"/>, and <see cref="Not{TEntity}(IFilterable{TEntity})"/>)
/// on <see cref="IFilterable{TEntity}"/> while preserving the <see cref="IFilterable{TEntity}"/> contract and zero-compilation <c>IsMatch</c> evaluation.
/// </summary>
public static class FilterExtensions
{
    /// <summary>
    /// Combines two <see cref="IFilterable{TEntity}"/> specifications with logical <c>AND</c> (<c>&amp;&amp;</c>).
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="left">The left filter specification.</param>
    /// <param name="right">The right filter specification.</param>
    /// <returns>A composite <see cref="IFilterable{TEntity}"/> matching entities that satisfy both <paramref name="left"/> and <paramref name="right"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    public static IFilterable<TEntity> And<TEntity>(
        this IFilterable<TEntity> left,
        IFilterable<TEntity> right)
    {
        if (left is null)
        {
            throw new ArgumentNullException(nameof(left));
        }

        if (right is null)
        {
            throw new ArgumentNullException(nameof(right));
        }

        return new AndFilter<TEntity>(left, right);
    }

    /// <summary>
    /// Combines an <see cref="IFilterable{TEntity}"/> specification with an ad-hoc predicate expression using logical <c>AND</c> (<c>&amp;&amp;</c>).
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="left">The base filter specification.</param>
    /// <param name="predicate">The predicate expression to append.</param>
    /// <returns>A composite <see cref="IFilterable{TEntity}"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="left"/> or <paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static IFilterable<TEntity> And<TEntity>(
        this IFilterable<TEntity> left,
        Expression<Func<TEntity, bool>> predicate)
    {
        if (left is null)
        {
            throw new ArgumentNullException(nameof(left));
        }

        if (predicate is null)
        {
            throw new ArgumentNullException(nameof(predicate));
        }

        return new AndFilter<TEntity>(left, new ExpressionFilter<TEntity>(predicate));
    }

    /// <summary>
    /// Combines two <see cref="IFilterable{TEntity}"/> specifications with logical <c>OR</c> (<c>||</c>).
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="left">The left filter specification.</param>
    /// <param name="right">The right filter specification.</param>
    /// <returns>A composite <see cref="IFilterable{TEntity}"/> matching entities that satisfy either <paramref name="left"/> or <paramref name="right"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.</exception>
    public static IFilterable<TEntity> Or<TEntity>(
        this IFilterable<TEntity> left,
        IFilterable<TEntity> right)
    {
        if (left is null)
        {
            throw new ArgumentNullException(nameof(left));
        }

        if (right is null)
        {
            throw new ArgumentNullException(nameof(right));
        }

        return new OrFilter<TEntity>(left, right);
    }

    /// <summary>
    /// Combines an <see cref="IFilterable{TEntity}"/> specification with an ad-hoc predicate expression using logical <c>OR</c> (<c>||</c>).
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="left">The base filter specification.</param>
    /// <param name="predicate">The alternative predicate expression.</param>
    /// <returns>A composite <see cref="IFilterable{TEntity}"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="left"/> or <paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static IFilterable<TEntity> Or<TEntity>(
        this IFilterable<TEntity> left,
        Expression<Func<TEntity, bool>> predicate)
    {
        if (left is null)
        {
            throw new ArgumentNullException(nameof(left));
        }

        if (predicate is null)
        {
            throw new ArgumentNullException(nameof(predicate));
        }

        return new OrFilter<TEntity>(left, new ExpressionFilter<TEntity>(predicate));
    }

    /// <summary>
    /// Negates an <see cref="IFilterable{TEntity}"/> specification using logical <c>NOT</c> (<c>!</c>).
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="filter">The filter specification to negate.</param>
    /// <returns>A negated <see cref="IFilterable{TEntity}"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="filter"/> is <see langword="null"/>.</exception>
    public static IFilterable<TEntity> Not<TEntity>(this IFilterable<TEntity> filter)
    {
        if (filter is null)
        {
            throw new ArgumentNullException(nameof(filter));
        }

        return new NotFilter<TEntity>(filter);
    }

#pragma warning disable LF0001 // Internal manual generic IFilterable<TEntity> composition implementations
    private sealed class AndFilter<TEntity>(IFilterable<TEntity> left, IFilterable<TEntity> right) : IFilterable<TEntity>
    {
        public bool HasActiveFilter => left.HasActiveFilter || right.HasActiveFilter;

        public Expression<Func<TEntity, bool>> ToExpression()
        {
            if (!left.HasActiveFilter)
            {
                return right.HasActiveFilter ? right.ToExpression() : ExpressionCombiner.True<TEntity>();
            }

            if (!right.HasActiveFilter)
            {
                return left.ToExpression();
            }

            return ExpressionCombiner.And(left.ToExpression(), right.ToExpression())!;
        }

        public IQueryable<TEntity> Apply(IQueryable<TEntity> query)
        {
            if (query is null)
            {
                throw new ArgumentNullException(nameof(query));
            }

            if (left.HasActiveFilter)
            {
                query = left.Apply(query);
            }

            if (right.HasActiveFilter)
            {
                query = right.Apply(query);
            }

            return query;
        }

        public bool IsMatch(TEntity entity) => left.IsMatch(entity) && right.IsMatch(entity);
    }

    private sealed class OrFilter<TEntity>(IFilterable<TEntity> left, IFilterable<TEntity> right) : IFilterable<TEntity>
    {
        public bool HasActiveFilter => left.HasActiveFilter || right.HasActiveFilter;

        public Expression<Func<TEntity, bool>> ToExpression()
        {
            if (!left.HasActiveFilter || !right.HasActiveFilter)
            {
                return ExpressionCombiner.True<TEntity>();
            }

            return ExpressionCombiner.Or(left.ToExpression(), right.ToExpression())!;
        }

        public IQueryable<TEntity> Apply(IQueryable<TEntity> query)
        {
            if (query is null)
            {
                throw new ArgumentNullException(nameof(query));
            }

            if (!left.HasActiveFilter || !right.HasActiveFilter)
            {
                return query;
            }

            return query.Where(ToExpression());
        }

        public bool IsMatch(TEntity entity) => left.IsMatch(entity) || right.IsMatch(entity);
    }

    private sealed class NotFilter<TEntity>(IFilterable<TEntity> inner) : IFilterable<TEntity>
    {
        public bool HasActiveFilter => true;

        public Expression<Func<TEntity, bool>> ToExpression()
        {
            return inner.HasActiveFilter
                ? ExpressionCombiner.Not(inner.ToExpression())
                : ExpressionCombiner.False<TEntity>();
        }

        public IQueryable<TEntity> Apply(IQueryable<TEntity> query)
        {
            if (query is null)
            {
                throw new ArgumentNullException(nameof(query));
            }

            return query.Where(ToExpression());
        }

        public bool IsMatch(TEntity entity) => !inner.IsMatch(entity);
    }

    private sealed class ExpressionFilter<TEntity>(Expression<Func<TEntity, bool>> predicate) : IFilterable<TEntity>
    {
        private Func<TEntity, bool>? _compiled;

        public bool HasActiveFilter => true;

        public Expression<Func<TEntity, bool>> ToExpression() => predicate;

        public IQueryable<TEntity> Apply(IQueryable<TEntity> query)
        {
            if (query is null)
            {
                throw new ArgumentNullException(nameof(query));
            }

            return query.Where(predicate);
        }

        public bool IsMatch(TEntity entity)
        {
            _compiled ??= predicate.Compile();
            return _compiled(entity);
        }
    }
#pragma warning restore LF0001
}
