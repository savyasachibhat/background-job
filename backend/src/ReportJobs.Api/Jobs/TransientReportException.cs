namespace ReportJobs.Api.Jobs;

// Thrown on purpose by the demo "simulate a flaky downstream service" path - Hangfire's
// AutomaticRetry attribute catches exactly this kind of exception to trigger a retry.
public class TransientReportException(string message) : Exception(message);
