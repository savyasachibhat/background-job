namespace ReportJobs.Api.Models.Entities;

// The "load" target of the ETL pipeline in Etl/SalesEtlService - one row per (day, product),
// pre-computed so reporting reads never have to re-run the CTE/window-function query live.
// RevenueRankThatDay and RunningTotalForProduct are themselves window-function results (RANK and
// a running SUM), carried over from the SQL that computed them rather than recomputed in C#.
public class DailySalesSummary
{
    public int Id { get; set; }
    public DateOnly SaleDate { get; set; }
    public required string ProductName { get; set; }
    public decimal TotalAmount { get; set; }
    public int TransactionCount { get; set; }
    public int RevenueRankThatDay { get; set; }
    public decimal RunningTotalForProduct { get; set; }
    public DateTime ComputedAtUtc { get; set; }
}
