using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ReportJobs.Tests.Integration;

// Hangfire's SQL Server storage connects and prepares its own schema the moment it's configured,
// which happens too early for the usual "swap the provider in ConfigureServices" trick earlier
// projects use for EF Core alone. Program.cs instead branches on the hosting environment: the
// "Testing" environment (set here) gets fully in-memory EF Core + Hangfire storage - both are
// genuine implementations (real background processing, real retries), just not backed by SQL
// Server, so no live database is needed to run this test suite.
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _testDatabaseName = $"ReportJobsTests-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TestDatabaseName"] = _testDatabaseName,
            });
        });
    }
}
