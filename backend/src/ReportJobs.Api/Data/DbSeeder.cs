using ReportJobs.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ReportJobs.Api.Data;

public static class DbSeeder
{
    private static readonly string[] Products =
        ["Basmati Rice 5kg", "Parle-G Biscuits", "Wireless Mouse", "Gel Pen Pack", "USB-C Charger", "Cotton Kurta"];

    public static async Task SeedAsync(AppDbContext db)
    {
        if (await db.Sales.AnyAsync())
        {
            return;
        }

        var random = new Random(7);
        var sales = Enumerable.Range(0, 300).Select(i => new Sale
        {
            ProductName = Products[random.Next(Products.Length)],
            Amount = random.Next(50, 5000),
            SoldAtUtc = DateTime.UtcNow.AddHours(-random.Next(0, 24 * 14)),
        });

        db.Sales.AddRange(sales);
        await db.SaveChangesAsync();
    }
}
