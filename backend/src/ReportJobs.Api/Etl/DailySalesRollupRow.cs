namespace ReportJobs.Api.Etl;

// Shape of one row out of SalesEtlService's raw SQL - deliberately not a DbSet/entity. EF Core's
// Database.SqlQuery&lt;T&gt; (EF Core 8+) maps a raw query straight onto a plain record like this one,
// with no OnModelCreating registration needed, which is the whole point: this type only exists to
// carry a CTE + window function's results out of the database, not to be queried or tracked.
public record DailySalesRollupRow(
    DateOnly SaleDate,
    string ProductName,
    decimal TotalAmount,
    int TransactionCount,
    long RevenueRankThatDay,
    decimal RunningTotalForProduct);
