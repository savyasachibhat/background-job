using Microsoft.EntityFrameworkCore;
using ReportJobs.Api.Data;

namespace ReportJobs.Api.Reporting;

// Read-only ad-hoc SQL queries, run directly against Sales - distinct from Etl/SalesEtlService,
// which writes a materialized rollup. {since} and {topN} below are genuinely parameterized by EF
// Core's SqlQuery (each interpolated C# value becomes a real @p0/@p1 SQL parameter, not string
// concatenation) - only the literal SQL text around them is sent as-is.
public class SalesQueryService(AppDbContext db)
{
    public async Task<List<TopProductRow>> GetTopProductsPerDayAsync(int days, int topN, CancellationToken cancellationToken = default)
    {
        var since = DateTime.UtcNow.AddDays(-days);

        return await db.Database.SqlQuery<TopProductRow>($"""
            WITH DailyProductTotals AS (
                SELECT
                    CAST(SoldAtUtc AS DATE) AS SaleDate,
                    ProductName,
                    SUM(Amount) AS TotalAmount
                FROM Sales
                WHERE SoldAtUtc >= {since}
                GROUP BY CAST(SoldAtUtc AS DATE), ProductName
            ),
            Ranked AS (
                SELECT
                    SaleDate,
                    ProductName,
                    TotalAmount,
                    ROW_NUMBER() OVER (PARTITION BY SaleDate ORDER BY TotalAmount DESC) AS RankThatDay
                FROM DailyProductTotals
            )
            SELECT SaleDate, ProductName, TotalAmount, RankThatDay
            FROM Ranked
            WHERE RankThatDay <= {topN}
            ORDER BY SaleDate, RankThatDay
            """).ToListAsync(cancellationToken);
    }
}
