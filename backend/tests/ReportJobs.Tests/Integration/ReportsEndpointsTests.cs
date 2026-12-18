using System.Net;
using System.Net.Http.Json;
using ReportJobs.Api.Models.Dtos;
using ReportJobs.Api.Models.Entities;
using Xunit;

namespace ReportJobs.Tests.Integration;

// Hangfire processes jobs on its own background worker threads, in-memory storage or not - a
// test can't assert "completed" the instant it enqueues a job. These tests poll the status
// endpoint with a bounded timeout instead, the same way a real client watching the dashboard would.
public class ReportsEndpointsTests : IAsyncLifetime
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<ReportResponse> WaitForTerminalStateAsync(int reportId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            var report = await _client.GetFromJsonAsync<ReportResponse>($"/api/reports/{reportId}");
            if (report!.Status is "Completed" or "Failed")
            {
                return report;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException($"Report {reportId} did not reach a terminal state within {timeout}.");
    }

    [Fact]
    public async Task Create_NormalReport_EventuallyCompletes()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/reports", new CreateReportRequest(ReportType.DailySummary));
        var created = await createResponse.Content.ReadFromJsonAsync<ReportResponse>();

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal("Pending", created!.Status);

        var finalReport = await WaitForTerminalStateAsync(created.Id, TimeSpan.FromSeconds(10));

        Assert.Equal("Completed", finalReport.Status);
        Assert.Equal(1, finalReport.AttemptCount);
        Assert.False(string.IsNullOrEmpty(finalReport.ResultSummary));
    }

    [Fact]
    public async Task Create_FailsFewerTimesThanMaxAttempts_EventuallyRecovers()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/reports",
            new CreateReportRequest(ReportType.WeeklySummary, SimulateFailuresBeforeSuccess: 2));
        var created = await createResponse.Content.ReadFromJsonAsync<ReportResponse>();

        // Two simulated failures mean two AutomaticRetry delays (2s + 5s nominal) before success.
        var finalReport = await WaitForTerminalStateAsync(created!.Id, TimeSpan.FromSeconds(10));

        Assert.Equal("Completed", finalReport.Status);
        Assert.Equal(3, finalReport.AttemptCount);
        Assert.False(string.IsNullOrEmpty(finalReport.ResultSummary));
    }

    [Fact]
    public async Task Create_FailsAtLeastMaxAttemptsTimes_EndsUpPermanentlyFailed()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/reports",
            new CreateReportRequest(ReportType.DailySummary, SimulateFailuresBeforeSuccess: 3));
        var created = await createResponse.Content.ReadFromJsonAsync<ReportResponse>();

        var finalReport = await WaitForTerminalStateAsync(created!.Id, TimeSpan.FromSeconds(10));

        Assert.Equal("Failed", finalReport.Status);
        Assert.Equal(3, finalReport.AttemptCount);
        Assert.Null(finalReport.ResultSummary);
        Assert.Contains("Gave up", finalReport.ErrorMessage);
    }

    [Fact]
    public async Task GetById_UnknownId_Returns404()
    {
        var response = await _client.GetAsync("/api/reports/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_ReturnsMostRecentFirst()
    {
        var first = await _client.PostAsJsonAsync("/api/reports", new CreateReportRequest(ReportType.DailySummary));
        var firstCreated = await first.Content.ReadFromJsonAsync<ReportResponse>();
        await WaitForTerminalStateAsync(firstCreated!.Id, TimeSpan.FromSeconds(10));

        var second = await _client.PostAsJsonAsync("/api/reports", new CreateReportRequest(ReportType.WeeklySummary));
        var secondCreated = await second.Content.ReadFromJsonAsync<ReportResponse>();
        await WaitForTerminalStateAsync(secondCreated!.Id, TimeSpan.FromSeconds(10));

        var all = await _client.GetFromJsonAsync<List<ReportResponse>>("/api/reports");

        Assert.Equal(secondCreated.Id, all![0].Id);
    }

    [Fact]
    public async Task Schedule_FutureReport_StaysPendingUntilDue()
    {
        var runAt = DateTime.UtcNow.AddSeconds(2);
        var response = await _client.PostAsJsonAsync("/api/reports/schedule",
            new ScheduleReportRequest(ReportType.DailySummary, runAt));
        var created = await response.Content.ReadFromJsonAsync<ReportResponse>();

        Assert.Equal("Pending", created!.Status);

        var finalReport = await WaitForTerminalStateAsync(created.Id, TimeSpan.FromSeconds(10));
        Assert.Equal("Completed", finalReport.Status);
    }
}
