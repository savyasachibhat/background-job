namespace ReportJobs.Api.Reporting;

// Raw-SQL projection for SalesQueryService's ad-hoc "top N products per day" query - a second,
// independent use of a window function (ROW_NUMBER, filtered to the top N per day) alongside the
// ETL pipeline's RANK/running-SUM, run directly against Sales instead of a materialized table.
public record TopProductRow(DateOnly SaleDate, string ProductName, decimal TotalAmount, long RankThatDay);
