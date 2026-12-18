using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace OrderAccumulator.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinancialExposures",
                columns: table => new
                {
                    Symbol = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    CurrentExposure = table.Column<decimal>(type: "numeric(11,2)", precision: 11, scale: 2, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialExposures", x => x.Symbol);
                    table.CheckConstraint("CK_FinancialExposures_CurrentExposure", "\"CurrentExposure\" BETWEEN -100000000 AND 100000000");
                });

            migrationBuilder.CreateTable(
                name: "Orders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClOrdId = table.Column<Guid>(type: "uuid", nullable: false),
                    Symbol = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    Side = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Price = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    RejectionReason = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Orders", x => x.Id);
                    table.CheckConstraint("CK_Orders_Price", "\"Price\" BETWEEN 0.01 AND 999.99");
                    table.CheckConstraint("CK_Orders_Quantity", "\"Quantity\" BETWEEN 1 AND 99999");
                    table.CheckConstraint("CK_Orders_RejectionReason", "\"RejectionReason\" IN ('ExposureLimitExceeded')");
                    table.CheckConstraint("CK_Orders_RejectionReason_Status", "(\"Status\" = 'Rejected') = (\"RejectionReason\" IS NOT NULL)");
                    table.CheckConstraint("CK_Orders_Side", "\"Side\" IN ('Buy', 'Sell')");
                    table.CheckConstraint("CK_Orders_Status", "\"Status\" IN ('Accepted', 'Rejected')");
                    table.ForeignKey(
                        name: "FK_Orders_FinancialExposures_Symbol",
                        column: x => x.Symbol,
                        principalTable: "FinancialExposures",
                        principalColumn: "Symbol",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "FinancialExposures",
                columns: new[] { "Symbol", "CurrentExposure", "UpdatedAt" },
                values: new object[,]
                {
                    { "PETR4", 0m, new DateTimeOffset(new DateTime(2026, 12, 17, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { "VALE3", 0m, new DateTimeOffset(new DateTime(2026, 12, 17, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) },
                    { "VIIA4", 0m, new DateTimeOffset(new DateTime(2026, 12, 17, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_ClOrdId",
                table: "Orders",
                column: "ClOrdId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Symbol",
                table: "Orders",
                column: "Symbol");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Orders");

            migrationBuilder.DropTable(
                name: "FinancialExposures");
        }
    }
}
