using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChristmasTreeManager.Infrastructure.Sqlite.Migrations.Application
{
    /// <inheritdoc />
    public partial class SeasonOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "DonationCents",
                table: "Registrations",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            // Convert euros to whole cents before retiring the legacy column.
            migrationBuilder.Sql("""UPDATE "Registrations" SET "DonationCents" = CAST(ROUND("Donation" * 100) AS BIGINT)""");
            migrationBuilder.Sql("""ALTER TABLE "Registrations" DROP COLUMN "Donation" """);

            migrationBuilder.AddColumn<Guid>(
                name: "EditVersion",
                table: "Registrations",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "PickupChanges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PickupId = table.Column<string>(type: "TEXT", nullable: false),
                    Actor = table.Column<string>(type: "TEXT", nullable: false),
                    Action = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PickupChanges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SeasonPlans",
                columns: table => new
                {
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    Pickup = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ImportFrom = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Marker = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonPlans", x => x.Year);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Registrations_RegistrationDate_CreatedAt",
                table: "Registrations",
                columns: new[] { "RegistrationDate", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PickupChanges_Year_AtUtc",
                table: "PickupChanges",
                columns: new[] { "Year", "AtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PickupChanges");

            migrationBuilder.DropTable(
                name: "SeasonPlans");

            migrationBuilder.DropIndex(
                name: "IX_Registrations_RegistrationDate_CreatedAt",
                table: "Registrations");

            migrationBuilder.AddColumn<double>(
                name: "Donation",
                table: "Registrations",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);
            migrationBuilder.Sql("""UPDATE "Registrations" SET "Donation" = "DonationCents" / 100.0""");
            migrationBuilder.Sql("""ALTER TABLE "Registrations" DROP COLUMN "DonationCents" """);
            migrationBuilder.Sql("""ALTER TABLE "Registrations" DROP COLUMN "EditVersion" """);
        }
    }
}
