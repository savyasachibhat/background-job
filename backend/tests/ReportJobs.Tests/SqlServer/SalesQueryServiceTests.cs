using ReportJobs.Api.Models.Entities;
using ReportJobs.Api.Reporting;
using Xunit;

namespace ReportJobs.Tests.SqlServer;

public class SalesQueryServiceTests : SqlServerTestDatabase
{
    [Fact]
    public async Task GetTopProductsPerDayAsync_ReturnsOnlyTopNPerDay_RankedByRevenue()
    {
        var today = DateTime.UtcNow.Date;
        Db.Sales.AddRange(
            new Sale { ProductName = "ProductA", Amount = 300m, SoldAtUtc = today.AddHours(9) },
            new Sale { ProductName = "ProductB", Amount = 200m, SoldAtUtc = today.AddHours(10) },
            new Sale { ProductName = "ProductC", Amount = 100m, SoldAtUtc = today.AddHours(11) },
            new Sale { ProductName = "ProductD", Amount = 50m, SoldAtUtc = today.AddHours(12) });
        await Db.SaveChangesAsync();

        var top2 = await new SalesQueryService(Db).GetTopProductsPerDayAsync(days: 1, topN: 2);

        Assert.Equal(2, top2.Count); // ProductC and ProductD excluded - only the top 2 by revenue survive
        Assert.Equal("ProductA", top2[0].ProductName);
        Assert.Equal(1, top2[0].RankThatDay);
        Assert.Equal("ProductB", top2[1].ProductName);
        Assert.Equal(2, top2[1].RankThatDay);
    }

    [Fact]
    public async Task GetTopProductsPerDayAsync_ExcludesSalesOlderThanRequestedWindow()
    {
        var now = DateTime.UtcNow;
        Db.Sales.AddRange(
            new Sale { ProductName = "Recent", Amount = 10m, SoldAtUtc = now.AddDays(-1) },
            new Sale { ProductName = "TooOld", Amount = 9999m, SoldAtUtc = now.AddDays(-30) });
        await Db.SaveChangesAsync();

        var rows = await new SalesQueryService(Db).GetTopProductsPerDayAsync(days: 7, topN: 5);

        Assert.Single(rows);
        Assert.Equal("Recent", rows[0].ProductName);
    }
}
