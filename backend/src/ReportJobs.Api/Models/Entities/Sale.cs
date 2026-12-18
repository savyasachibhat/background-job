namespace ReportJobs.Api.Models.Entities;

// Minimal data to have something real to aggregate into a report - this project is about the
// job pipeline, not about modeling a sales domain (see project 3 for that).
public class Sale
{
    public int Id { get; set; }
    public required string ProductName { get; set; }
    public decimal Amount { get; set; }
    public DateTime SoldAtUtc { get; set; }
}
