using Microsoft.EntityFrameworkCore;
using ReportJobs.Api.Etl;
using ReportJobs.Api.Models.Entities;
using Xunit;

namespace ReportJobs.Tests.SqlServer;

public class SalesEtlServiceTests : SqlServerTestDatabase
{
    // 2026-01-01: ProductA 100 (highest, rank 1), ProductB 50 (rank 2).
    // 2026-01-02: ProductA 200 (rank 1, running total 100+200=300), ProductB 10 (rank 2, running total 50+10=60).
    // Chosen so each window function's output (RANK, running SUM) has a distinct, hand-checkable
    // expected value per row - a naive "it ran without throwing" test wouldn't catch a RANK vs
    // ROW_NUMBER mixup or a PARTITION BY on the wrong column.
    private async Task SeedKnownSalesAsync()
    {
        Db.Sales.AddRange(
            new Sale { ProductName = "ProductA", Amount = 100m, SoldAtUtc = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc) },
            new Sale { ProductName = "ProductB", Amount = 50m, SoldAtUtc = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc) },
            new Sale { ProductName = "ProductA", Amount = 200m, SoldAtUtc = new DateTime(2026, 1, 2, 9, 0, 0, DateTimeKind.Utc) },
            new Sale { ProductName = "ProductB", Amount = 10m, SoldAtUtc = new DateTime(2026, 1, 2, 10, 0, 0, DateTimeKind.Utc) });
        await Db.SaveChangesAsync();
    }

    [Fact]
    public async Task RunAsync_ComputesRankAndRunningTotalCorrectly()
    {
        await SeedKnownSalesAsync();

        var rowCount = await new SalesEtlService(Db).RunAsync();

        Assert.Equal(4, rowCount);

        var day1A = await Db.DailySalesSummaries.SingleAsync(s => s.SaleDate == new DateOnly(2026, 1, 1) && s.ProductName == "ProductA");
        Assert.Equal(100m, day1A.TotalAmount);
        Assert.Equal(1, day1A.TransactionCount);
        Assert.Equal(1, day1A.RevenueRankThatDay);
        Assert.Equal(100m, day1A.RunningTotalForProduct);

        var day1B = await Db.DailySalesSummaries.SingleAsync(s => s.SaleDate == new DateOnly(2026, 1, 1) && s.ProductName == "ProductB");
        Assert.Equal(2, day1B.RevenueRankThatDay);
        Assert.Equal(50m, day1B.RunningTotalForProduct);

        var day2A = await Db.DailySalesSummaries.SingleAsync(s => s.SaleDate == new DateOnly(2026, 1, 2) && s.ProductName == "ProductA");
        Assert.Equal(200m, day2A.TotalAmount);
        Assert.Equal(1, day2A.RevenueRankThatDay);
        Assert.Equal(300m, day2A.RunningTotalForProduct); // 100 (day 1) + 200 (day 2)

        var day2B = await Db.DailySalesSummaries.SingleAsync(s => s.SaleDate == new DateOnly(2026, 1, 2) && s.ProductName == "ProductB");
        Assert.Equal(2, day2B.RevenueRankThatDay);
        Assert.Equal(60m, day2B.RunningTotalForProduct); // 50 (day 1) + 10 (day 2)
    }

    [Fact]
    public async Task RunAsync_RerunReplacesRatherThanDuplicating()
    {
        await SeedKnownSalesAsync();
        var etl = new SalesEtlService(Db);

        await etl.RunAsync();
        var firstRunCount = await Db.DailySalesSummaries.CountAsync();

        await etl.RunAsync();
        var secondRunCount = await Db.DailySalesSummaries.CountAsync();

        Assert.Equal(4, firstRunCount);
        Assert.Equal(firstRunCount, secondRunCount); // not 8 - the rerun replaced, it didn't duplicate
    }
}
