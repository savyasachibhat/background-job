using Microsoft.EntityFrameworkCore;
using ReportJobs.Api.Data;
using ReportJobs.Api.Models.Entities;

namespace ReportJobs.Api.Etl;

// Extract: all Sales grouped per (day, product) via a CTE. Transform: two window functions over
// that CTE's output - RANK (that day's revenue leaderboard) and a running SUM (cumulative revenue
// per product over time) - computed in SQL, not re-derived in C#. Load: replace the materialized
// DailySalesSummaries table with the fresh rollup inside one transaction, so a reader never sees
// a half-replaced table.
public class SalesEtlService(AppDbContext db)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        // The SQL text must stay a literal directly inside this interpolated string - factoring
        // it out into a separate `const string` and writing `$"{thatConstant}"` would make EF Core
        // treat the whole query as a single parameter *value* instead of inlined command text
        // (FormattableString only distinguishes "literal" from "interpolated expression" at the
        // point this string is written, not based on what the referenced value contains).
        var rows = await db.Database.SqlQuery<DailySalesRollupRow>($"""
            WITH DailyProductTotals AS (
                SELECT
                    CAST(SoldAtUtc AS DATE) AS SaleDate,
                    ProductName,
                    SUM(Amount) AS TotalAmount,
                    COUNT(*) AS TransactionCount
                FROM Sales
                GROUP BY CAST(SoldAtUtc AS DATE), ProductName
            )
            SELECT
                SaleDate,
                ProductName,
                TotalAmount,
                TransactionCount,
                RANK() OVER (PARTITION BY SaleDate ORDER BY TotalAmount DESC) AS RevenueRankThatDay,
                SUM(TotalAmount) OVER (PARTITION BY ProductName ORDER BY SaleDate ROWS UNBOUNDED PRECEDING) AS RunningTotalForProduct
            FROM DailyProductTotals
            """).ToListAsync(cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Idempotent re-run: this can run more than once over the same data (a manual trigger on
        // top of the daily recurring job, or a retry) - replacing the whole table instead of
        // diffing it keeps that simple and correct, at the cost of being a full rebuild rather
        // than an incremental one. Fine at this data volume; a real high-volume pipeline would
        // only rebuild the affected date range instead.
        await db.DailySalesSummaries.ExecuteDeleteAsync(cancellationToken);

        var computedAtUtc = DateTime.UtcNow;
        db.DailySalesSummaries.AddRange(rows.Select(r => new DailySalesSummary
        {
            SaleDate = r.SaleDate,
            ProductName = r.ProductName,
            TotalAmount = r.TotalAmount,
            TransactionCount = r.TransactionCount,
            RevenueRankThatDay = (int)r.RevenueRankThatDay,
            RunningTotalForProduct = r.RunningTotalForProduct,
            ComputedAtUtc = computedAtUtc,
        }));
        await db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return rows.Count;
    }
}
