using System.Linq.Expressions;

namespace Ling.Filter.Expressions;

/// <summary>
/// Rebinds occurrences of a source <see cref="ParameterExpression"/> to a replacement <see cref="Expression"/>
/// so multiple lambda bodies or nested child predicates can be merged without introducing <see cref="InvocationExpression"/> nodes.
/// </summary>
internal sealed class ParameterRebinder : ExpressionVisitor
{
    private readonly ParameterExpression _source;
    private readonly Expression _replacement;

    /// <summary>
    /// Initializes a new instance of the <see cref="ParameterRebinder"/> class.
    /// </summary>
    /// <param name="source">The parameter expression to replace.</param>
    /// <param name="replacement">The replacement expression.</param>
    public ParameterRebinder(ParameterExpression source, Expression replacement)
    {
        _source = source;
        _replacement = replacement;
    }

    /// <summary>
    /// Replaces all occurrences of <paramref name="source"/> in <paramref name="expression"/> with <paramref name="replacement"/>.
    /// </summary>
    /// <param name="expression">The expression tree to rewrite.</param>
    /// <param name="source">The parameter expression to replace.</param>
    /// <param name="replacement">The replacement expression.</param>
    /// <returns>The rewritten expression tree.</returns>
    public static Expression ReplaceParameter(
        Expression expression,
        ParameterExpression source,
        Expression replacement)
    {
        return ReferenceEquals(source, replacement)
            ? expression
            : new ParameterRebinder(source, replacement).Visit(expression);
    }

    /// <inheritdoc/>
    protected override Expression VisitParameter(ParameterExpression node)
    {
        return ReferenceEquals(node, _source) ? _replacement : base.VisitParameter(node);
    }
}
