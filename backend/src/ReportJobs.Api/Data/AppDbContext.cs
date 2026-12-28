using ReportJobs.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ReportJobs.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<ReportRequest> ReportRequests => Set<ReportRequest>();
    public DbSet<DailySalesSummary> DailySalesSummaries => Set<DailySalesSummary>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Sale>(e =>
        {
            e.Property(s => s.ProductName).HasMaxLength(200);
            e.Property(s => s.Amount).HasColumnType("decimal(18,2)");

            // Leads with SoldAtUtc (not ProductName) and includes ProductName/Amount so the whole
            // query can be answered from the index alone - this is what SalesQueryService's
            // date-filtered "top products" query actually benefits from. Verified live (see the
            // README's "SQL depth" section): the ETL rollup's full-table GROUP BY gets no benefit
            // from any index here, since it has no WHERE clause to seek on - a real finding from
            // measuring this, not assumed. A (ProductName, SoldAtUtc) key order was tried first
            // and also measured to give no benefit to either query, for the opposite reason (its
            // leading column doesn't match the selective query's filter column).
            e.HasIndex(s => s.SoldAtUtc).IncludeProperties(s => new { s.ProductName, s.Amount });
        });

        builder.Entity<ReportRequest>(e =>
        {
            e.Property(r => r.ReportType).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(r => r.ErrorMessage).HasMaxLength(1000);
            e.Property(r => r.ResultSummary).HasMaxLength(2000);
        });

        builder.Entity<DailySalesSummary>(e =>
        {
            e.Property(s => s.ProductName).HasMaxLength(200);
            e.Property(s => s.TotalAmount).HasColumnType("decimal(18,2)");
            e.Property(s => s.RunningTotalForProduct).HasColumnType("decimal(18,2)");
            e.HasIndex(s => new { s.SaleDate, s.ProductName }).IsUnique();
        });
    }
}
