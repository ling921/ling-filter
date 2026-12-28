using System.Linq.Expressions;
using Ling.Filter;
using Ling.Filter.Test.Common;

namespace Ling.Filter.Test.Filters;

public sealed partial class DerivedCustomEmployeeFilter : BaseAgeFilter, IFilterable<EmployeeEntity>
{
    [FilterIgnore]
    public bool OnlyHighEarnersOrAdmins { get; set; }

    [StringFilter(StringFilterMode.Contains, Target = nameof(EmployeeEntity.Name))]
    public string? NameKeyword { get; set; }

    [CustomFilter]
    public Expression<Func<EmployeeEntity, bool>>? BuildSpecialRule()
    {
        if (!OnlyHighEarnersOrAdmins)
        {
            return null;
        }

        return e => e.Salary >= 25000m || ((int)e.Permissions & (int)AccountPermissions.Admin) != 0;
    }
}

public abstract partial class BaseProtectedCustomFilter : IFilterable<EmployeeEntity>
{
    [FilterIgnore]
    public bool ActiveOnly { get; set; }

    [CustomFilter]
    protected Expression<Func<EmployeeEntity, bool>>? FilterActiveOnly()
    {
        return ActiveOnly ? e => e.Status == AccountStatus.Active : null;
    }
}

public sealed partial class PrivateAndProtectedCustomEmployeeFilter : BaseProtectedCustomFilter, IFilterable<EmployeeEntity>
{
    [FilterIgnore]
    public decimal? MinimumSalary { get; set; }

    [CustomFilter]
    private Expression<Func<EmployeeEntity, bool>>? FilterMinimumSalary()
    {
        if (!MinimumSalary.HasValue)
        {
            return null;
        }

        var min = MinimumSalary.Value;
        return e => e.Salary >= min;
    }
}
