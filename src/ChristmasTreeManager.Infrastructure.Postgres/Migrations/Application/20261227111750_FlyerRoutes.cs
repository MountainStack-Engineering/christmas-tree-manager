using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChristmasTreeManager.Infrastructure.Postgres.Migrations.Application
{
    /// <inheritdoc />
    public partial class FlyerRoutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FlyerRoutes",
                columns: table => new
                {
                    Year = table.Column<int>(type: "integer", nullable: false),
                    TourId = table.Column<string>(type: "text", nullable: false),
                    StreetKey = table.Column<string>(type: "text", nullable: false),
                    Summary = table.Column<string>(type: "text", nullable: false),
                    Directions = table.Column<string>(type: "text", nullable: false),
                    Map = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FlyerRoutes", x => new { x.Year, x.TourId });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FlyerRoutes");
        }
    }
}
