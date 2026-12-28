using Microsoft.EntityFrameworkCore;
using ReportJobs.Api.Data;
using Xunit;

namespace ReportJobs.Tests.SqlServer;

// The main test suite runs against EF Core's InMemory provider so it needs no real database - but
// Database.SqlQuery&lt;T&gt; (used by SalesEtlService and SalesQueryService for CTEs and window
// functions), and real transaction isolation-level behavior, are both relational-only: InMemory
// doesn't translate or execute them. Tests in this SqlServer/ folder need a reachable SQL Server
// LocalDB instance - unlike the rest of this project's test suite, which needs none.
public abstract class SqlServerTestDatabase : IAsyncLifetime
{
    protected AppDbContext Db { get; private set; } = null!;
    protected string ConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"ReportJobsSqlTests-{Guid.NewGuid():N}";
        ConnectionString = $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;";
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(ConnectionString).Options);
        await Db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await Db.Database.EnsureDeletedAsync();
        await Db.DisposeAsync();
    }
}
