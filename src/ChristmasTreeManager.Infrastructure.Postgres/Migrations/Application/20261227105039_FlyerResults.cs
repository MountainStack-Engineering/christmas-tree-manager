using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChristmasTreeManager.Infrastructure.Postgres.Migrations.Application
{
    /// <inheritdoc />
    public partial class FlyerResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FlyerResults",
                columns: table => new
                {
                    Year = table.Column<int>(type: "integer", nullable: false),
                    TourId = table.Column<string>(type: "text", nullable: false),
                    TourName = table.Column<string>(type: "text", nullable: false),
                    Planned = table.Column<long>(type: "bigint", nullable: false),
                    LeftOver = table.Column<long>(type: "bigint", nullable: false),
                    Minutes = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FlyerResults", x => new { x.Year, x.TourId });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FlyerResults");
        }
    }
}
