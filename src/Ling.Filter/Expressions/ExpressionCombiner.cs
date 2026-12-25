using System.Linq.Expressions;

namespace Ling.Filter.Expressions;

/// <summary>
/// Provides allocation-light, EF Core SQL-translatable combinators for <see cref="Expression{TDelegate}"/> predicates.
/// <para>
/// Unlike naive delegate invocation, <see cref="ExpressionCombiner"/> rebinds lambda parameters directly so the resulting
/// expression tree contains pure <c>AndAlso</c>, <c>OrElse</c>, and <c>Not</c> nodes with zero <see cref="InvocationExpression"/> overhead.
/// </para>
/// </summary>
public static class ExpressionCombiner
{
    /// <summary>
    /// Returns a constant <c>x =&gt; true</c> predicate expression for <typeparamref name="TEntity"/>.
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <returns>An expression equivalent to <c>x =&gt; true</c>.</returns>
    public static Expression<Func<TEntity, bool>> True<TEntity>() => static _ => true;

    /// <summary>
    /// Returns a constant <c>x =&gt; false</c> predicate expression for <typeparamref name="TEntity"/>.
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <returns>An expression equivalent to <c>x =&gt; false</c>.</returns>
    public static Expression<Func<TEntity, bool>> False<TEntity>() => static _ => false;

    /// <summary>
    /// Combines two optional predicate expressions using logical <c>AND</c> (<c>&amp;&amp;</c>).
    /// If either side is <see langword="null"/>, returns the other side without allocation.
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="left">The existing accumulated predicate, or <see langword="null"/>.</param>
    /// <param name="right">The new predicate to append, or <see langword="null"/>.</param>
    /// <returns>The combined predicate, or <see langword="null"/> if both inputs are <see langword="null"/>.</returns>
    public static Expression<Func<TEntity, bool>>? And<TEntity>(
        this Expression<Func<TEntity, bool>>? left,
        Expression<Func<TEntity, bool>>? right)
    {
        if (left is null)
        {
            return right;
        }

        if (right is null)
        {
            return left;
        }

        var parameter = left.Parameters[0];
        var rightBody = ParameterRebinder.ReplaceParameter(right.Body, right.Parameters[0], parameter);
        return Expression.Lambda<Func<TEntity, bool>>(Expression.AndAlso(left.Body, rightBody), parameter);
    }

    /// <summary>
    /// Combines two optional predicate expressions using logical <c>OR</c> (<c>||</c>).
    /// If either side is <see langword="null"/>, returns the other side without allocation.
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="left">The existing accumulated predicate, or <see langword="null"/>.</param>
    /// <param name="right">The new predicate to append, or <see langword="null"/>.</param>
    /// <returns>The combined predicate, or <see langword="null"/> if both inputs are <see langword="null"/>.</returns>
    public static Expression<Func<TEntity, bool>>? Or<TEntity>(
        this Expression<Func<TEntity, bool>>? left,
        Expression<Func<TEntity, bool>>? right)
    {
        if (left is null)
        {
            return right;
        }

        if (right is null)
        {
            return left;
        }

        var parameter = left.Parameters[0];
        var rightBody = ParameterRebinder.ReplaceParameter(right.Body, right.Parameters[0], parameter);
        return Expression.Lambda<Func<TEntity, bool>>(Expression.OrElse(left.Body, rightBody), parameter);
    }

    /// <summary>
    /// Combines two optional predicate expressions using the specified <paramref name="logic"/>.
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="left">The existing accumulated predicate, or <see langword="null"/>.</param>
    /// <param name="right">The new predicate to append, or <see langword="null"/>.</param>
    /// <param name="logic">The boolean combination operator.</param>
    /// <returns>The combined predicate, or <see langword="null"/> if both inputs are <see langword="null"/>.</returns>
    public static Expression<Func<TEntity, bool>>? Combine<TEntity>(
        this Expression<Func<TEntity, bool>>? left,
        Expression<Func<TEntity, bool>>? right,
        CombineLogic logic)
    {
        return logic == CombineLogic.Or ? Or(left, right) : And(left, right);
    }

    /// <summary>
    /// Negates the specified <paramref name="predicate"/> using logical <c>NOT</c> (<c>!</c>).
    /// </summary>
    /// <typeparam name="TEntity">The target entity type.</typeparam>
    /// <param name="predicate">The predicate expression to negate.</param>
    /// <returns>The negated predicate expression.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="predicate"/> is <see langword="null"/>.</exception>
    public static Expression<Func<TEntity, bool>> Not<TEntity>(this Expression<Func<TEntity, bool>> predicate)
    {
        if (predicate is null)
        {
            throw new ArgumentNullException(nameof(predicate));
        }

        return Expression.Lambda<Func<TEntity, bool>>(Expression.Not(predicate.Body), predicate.Parameters[0]);
    }

    /// <summary>
    /// Rebinds a child entity predicate <paramref name="childPredicate"/> onto a parent single-navigation selector
    /// <paramref name="navigationSelector"/>, producing a pure SQL-translatable expression with zero <see cref="InvocationExpression"/> nodes.
    /// </summary>
    /// <typeparam name="TParent">The parent entity type.</typeparam>
    /// <typeparam name="TChild">The child navigation property type.</typeparam>
    /// <param name="navigationSelector">Selector accessing the child navigation property on <typeparamref name="TParent"/>.</param>
    /// <param name="childPredicate">The child filter predicate targeting <typeparamref name="TChild"/>.</param>
    /// <param name="parentNavigationGuard">Optional null-guard expression for intermediate navigation hops before the leaf child.</param>
    /// <returns>A parent-level predicate expression targeting <typeparamref name="TParent"/>.</returns>
    public static Expression<Func<TParent, bool>> ComposeNavigation<TParent, TChild>(
        Expression<Func<TParent, TChild?>> navigationSelector,
        Expression<Func<TChild, bool>> childPredicate,
        Expression<Func<TParent, bool>>? parentNavigationGuard = null)
    {
        if (navigationSelector is null)
        {
            throw new ArgumentNullException(nameof(navigationSelector));
        }

        if (childPredicate is null)
        {
            throw new ArgumentNullException(nameof(childPredicate));
        }

        var parentParam = navigationSelector.Parameters[0];
        var navBody = navigationSelector.Body;
        var reboundChildBody = ParameterRebinder.ReplaceParameter(childPredicate.Body, childPredicate.Parameters[0], navBody);

        Expression body = reboundChildBody;
        if (!typeof(TChild).IsValueType)
        {
            body = Expression.AndAlso(
                Expression.NotEqual(navBody, Expression.Constant(null, navBody.Type)),
                body);
        }

        if (parentNavigationGuard is not null)
        {
            var reboundGuard = ParameterRebinder.ReplaceParameter(
                parentNavigationGuard.Body,
                parentNavigationGuard.Parameters[0],
                parentParam);
            body = Expression.AndAlso(reboundGuard, body);
        }

        return Expression.Lambda<Func<TParent, bool>>(body, parentParam);
    }

    /// <summary>
    /// Composes a child element predicate <paramref name="elementPredicate"/> onto a parent collection navigation selector
    /// <paramref name="collectionSelector"/> using <see cref="CollectionQuantifier.Any"/>, <see cref="CollectionQuantifier.All"/>,
    /// or <see cref="CollectionQuantifier.None"/> with zero reflection or <c>MakeGenericMethod</c> calls (100% Native AOT safe).
    /// </summary>
    /// <typeparam name="TParent">The parent entity type.</typeparam>
    /// <typeparam name="TElement">The element type of the child collection navigation.</typeparam>
    /// <param name="collectionSelector">Selector accessing the child collection navigation on <typeparamref name="TParent"/>.</param>
    /// <param name="elementPredicate">The predicate targeting each <typeparamref name="TElement"/>.</param>
    /// <param name="quantifier">The collection quantifier (<c>Any</c>, <c>All</c>, or <c>None</c>).</param>
    /// <param name="parentNavigationGuard">Optional guard expression for intermediate single-reference navigation hops before the collection.</param>
    /// <returns>A parent-level predicate expression targeting <typeparamref name="TParent"/>.</returns>
    public static Expression<Func<TParent, bool>> ComposeCollection<TParent, TElement>(
        Expression<Func<TParent, IEnumerable<TElement>>> collectionSelector,
        Expression<Func<TElement, bool>> elementPredicate,
        CollectionQuantifier quantifier = CollectionQuantifier.Any,
        Expression<Func<TParent, bool>>? parentNavigationGuard = null)
    {
        if (collectionSelector is null)
        {
            throw new ArgumentNullException(nameof(collectionSelector));
        }

        if (elementPredicate is null)
        {
            throw new ArgumentNullException(nameof(elementPredicate));
        }

        var parentParam = collectionSelector.Parameters[0];
        var collBody = collectionSelector.Body;

        // Extract the closed generic Enumerable.Any<TElement> / All<TElement> MethodInfo from a compile-time lambda
        // so Native AOT / Trimming needs zero MakeGenericMethod reflection.
        Expression<Func<IEnumerable<TElement>, Func<TElement, bool>, bool>> template = quantifier == CollectionQuantifier.All
            ? static (col, pred) => Enumerable.All(col, pred)
            : static (col, pred) => Enumerable.Any(col, pred);

        var closedMethod = ((MethodCallExpression)template.Body).Method;
        Expression callExpr = Expression.Call(closedMethod, collBody, elementPredicate);
        if (quantifier == CollectionQuantifier.None)
        {
            callExpr = Expression.Not(callExpr);
        }

        Expression body = callExpr;
        if (parentNavigationGuard is not null)
        {
            var reboundGuard = ParameterRebinder.ReplaceParameter(
                parentNavigationGuard.Body,
                parentNavigationGuard.Parameters[0],
                parentParam);
            body = quantifier == CollectionQuantifier.None
                ? Expression.OrElse(Expression.Not(reboundGuard), body)
                : Expression.AndAlso(reboundGuard, body);
        }

        return Expression.Lambda<Func<TParent, bool>>(body, parentParam);
    }
}
