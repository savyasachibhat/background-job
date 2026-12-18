using Hangfire;
using ReportJobs.Api.Data;
using ReportJobs.Api.Jobs;
using ReportJobs.Api.Models.Dtos;
using ReportJobs.Api.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ReportJobs.Api.Controllers;

[ApiController]
[Route("api/reports")]
public class ReportsController(AppDbContext db, IBackgroundJobClient jobClient) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ReportResponse>> Create(CreateReportRequest request)
    {
        var report = new ReportRequest
        {
            ReportType = request.ReportType,
            SimulateFailuresBeforeSuccess = Math.Clamp(request.SimulateFailuresBeforeSuccess, 0, ReportProcessor.MaxAttempts),
        };
        db.ReportRequests.Add(report);
        await db.SaveChangesAsync();

        report.HangfireJobId = jobClient.Enqueue<ReportProcessor>(p => p.ProcessAsync(report.Id));
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = report.Id }, ToResponse(report));
    }

    [HttpPost("schedule")]
    public async Task<ActionResult<ReportResponse>> Schedule(ScheduleReportRequest request)
    {
        var report = new ReportRequest
        {
            ReportType = request.ReportType,
            SimulateFailuresBeforeSuccess = Math.Clamp(request.SimulateFailuresBeforeSuccess, 0, ReportProcessor.MaxAttempts),
        };
        db.ReportRequests.Add(report);
        await db.SaveChangesAsync();

        var delay = request.RunAtUtc - DateTime.UtcNow;
        if (delay < TimeSpan.Zero)
        {
            delay = TimeSpan.Zero;
        }

        report.HangfireJobId = jobClient.Schedule<ReportProcessor>(p => p.ProcessAsync(report.Id), delay);
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = report.Id }, ToResponse(report));
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReportResponse>>> GetAll()
    {
        var reports = await db.ReportRequests.OrderByDescending(r => r.RequestedAtUtc).Take(50).ToListAsync();
        return reports.Select(ToResponse).ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ReportResponse>> GetById(int id)
    {
        var report = await db.ReportRequests.FindAsync(id);
        return report is null ? NotFound() : ToResponse(report);
    }

    private static ReportResponse ToResponse(ReportRequest r) => new(
        r.Id, r.ReportType.ToString(), r.Status.ToString(), r.RequestedAtUtc, r.StartedAtUtc, r.CompletedAtUtc,
        r.AttemptCount, r.SimulateFailuresBeforeSuccess, r.ResultSummary, r.ErrorMessage, r.TriggeredByRecurringJob);
}
