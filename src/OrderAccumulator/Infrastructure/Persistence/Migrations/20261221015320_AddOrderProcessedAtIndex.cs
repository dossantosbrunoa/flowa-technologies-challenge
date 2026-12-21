using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderAccumulator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderProcessedAtIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Orders_ProcessedAt_Id",
                table: "Orders",
                columns: new[] { "ProcessedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_ProcessedAt_Id",
                table: "Orders");
        }
    }
}
