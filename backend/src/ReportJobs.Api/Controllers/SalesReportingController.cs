using ReportJobs.Api.Data;
using ReportJobs.Api.Etl;
using ReportJobs.Api.Models.Dtos;
using ReportJobs.Api.Reporting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ReportJobs.Api.Controllers;

// Separate from ReportsController on purpose - that one is about the Hangfire job pipeline
// (pending/processing/failed reports); this one is about the SQL-depth reporting features (ETL
// rollup + ad-hoc window-function queries) layered on top of the same Sales data.
[ApiController]
[Route("api/sales-reporting")]
public class SalesReportingController(AppDbContext db, SalesEtlService etlService, SalesQueryService queryService)
    : ControllerBase
{
    // Normally this only runs on the "etl-daily-sales-rollup" recurring job (see Program.cs), but
    // exposing a manual trigger makes the ETL demoable on demand instead of waiting for midnight.
    [HttpPost("rollup/run")]
    public async Task<ActionResult<object>> RunRollup(CancellationToken cancellationToken)
    {
        var rowCount = await etlService.RunAsync(cancellationToken);
        return Ok(new { rowsComputed = rowCount });
    }

    [HttpGet("rollup")]
    public async Task<ActionResult<IReadOnlyList<DailySalesSummaryResponse>>> GetRollup(CancellationToken cancellationToken)
    {
        var rows = await db.DailySalesSummaries
            .OrderBy(s => s.SaleDate).ThenBy(s => s.RevenueRankThatDay)
            .Select(s => new DailySalesSummaryResponse(
                s.SaleDate, s.ProductName, s.TotalAmount, s.TransactionCount,
                s.RevenueRankThatDay, s.RunningTotalForProduct, s.ComputedAtUtc))
            .ToListAsync(cancellationToken);

        return rows;
    }

    [HttpGet("top-products")]
    public async Task<ActionResult<IReadOnlyList<TopProductResponse>>> GetTopProducts(
        [FromQuery] int days = 7, [FromQuery] int top = 3, CancellationToken cancellationToken = default)
    {
        if (days is < 1 or > 365 || top is < 1 or > 20)
        {
            return BadRequest(new { message = "'days' must be 1-365 and 'top' must be 1-20." });
        }

        var rows = await queryService.GetTopProductsPerDayAsync(days, top, cancellationToken);
        return rows.Select(r => new TopProductResponse(r.SaleDate, r.ProductName, r.TotalAmount, r.RankThatDay)).ToList();
    }
}
