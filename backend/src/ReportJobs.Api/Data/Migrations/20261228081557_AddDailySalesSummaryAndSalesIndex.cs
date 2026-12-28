using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReportJobs.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDailySalesSummaryAndSalesIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DailySalesSummaries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SaleDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TransactionCount = table.Column<int>(type: "int", nullable: false),
                    RevenueRankThatDay = table.Column<int>(type: "int", nullable: false),
                    RunningTotalForProduct = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    ComputedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailySalesSummaries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sales_SoldAtUtc",
                table: "Sales",
                column: "SoldAtUtc")
                .Annotation("SqlServer:Include", new[] { "ProductName", "Amount" });

            migrationBuilder.CreateIndex(
                name: "IX_DailySalesSummaries_SaleDate_ProductName",
                table: "DailySalesSummaries",
                columns: new[] { "SaleDate", "ProductName" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DailySalesSummaries");

            migrationBuilder.DropIndex(
                name: "IX_Sales_SoldAtUtc",
                table: "Sales");
        }
    }
}
