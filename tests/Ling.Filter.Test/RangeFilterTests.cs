using Ling.Filter.Test.Common;
using Ling.Filter.Test.Filters;

namespace Ling.Filter.Test;

public sealed class RangeFilterTests(SqliteTestFixture fixture) : IClassFixture<SqliteTestFixture>
{
    [Fact]
    public async Task ValueRange_SupportsTypeInferredStaticFactory_TupleImplicitConversions_AndEmpty()
    {
        await fixture.AssertEmployeeFilterAsync(new RangeEmployeeFilter(), 1, 2, 3, 4, 5);

        // Static non-generic ValueRange factory (type inferred!)
        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { SalaryRange = ValueRange.Between(18500.50m, 26000.00m) },
            1, 2, 5);

        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { SalaryRange = ValueRange.FromMin(26000.00m) },
            2, 4);

        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { SalaryRange = ValueRange.FromMax(18500.50m) },
            1, 3);

        // Implicit ValueTuple conversions: (min, max), (min, null), (null, max), (null, null)
        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { SalaryRange = (18500.50m, 26000.00m) },
            1, 2, 5);

        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { SalaryRange = (26000.00m, (decimal?)null) },
            2, 4);

        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { SalaryRange = ((decimal?)null, 18500.50m) },
            1, 3);

        ValueRange<decimal> emptyTupleRange = ((decimal?)null, (decimal?)null);
        Assert.True(emptyTupleRange.IsEmpty);
        Assert.False(emptyTupleRange.HasValue);
        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { SalaryRange = emptyTupleRange },
            1, 2, 3, 4, 5);

        // Implicit System.Tuple conversions
        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { SalaryRange = Tuple.Create(18500.50m, 26000.00m) },
            1, 2, 5);

        Tuple<decimal, decimal>? nullSysTuple = null;
        ValueRange<decimal> fromNullSysTuple = nullSysTuple;
        Assert.True(fromNullSysTuple.IsEmpty);
    }

    [Fact]
    public async Task RangeFilter_RespectsExclusiveAndHalfOpenBoundaries()
    {
        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { HalfOpenAge = (28, 35) },
            1, 5);

        await fixture.AssertEmployeeFilterAsync(
            new RangeEmployeeFilter { OpenBonus = ValueRange.Between(1, 5) },
            1, 5);
    }
}
