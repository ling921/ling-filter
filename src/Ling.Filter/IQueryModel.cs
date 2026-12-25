namespace Ling.Filter;

/// <summary>
/// Marker base contract implemented by strongly-typed filter (<see cref="IFilterable{TEntity}"/>)
/// and sort (<see cref="ISortable{TEntity}"/>) query models targeting <typeparamref name="TEntity"/>.
/// </summary>
/// <typeparam name="TEntity">The target entity type being queried.</typeparam>
public interface IQueryModel<TEntity>
{
}
