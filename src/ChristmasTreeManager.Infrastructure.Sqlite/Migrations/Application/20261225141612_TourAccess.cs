using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChristmasTreeManager.Infrastructure.Sqlite.Migrations.Application
{
    /// <inheritdoc />
    public partial class TourAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CrewNote",
                table: "Registrations",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupLatitude",
                table: "Registrations",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupLongitude",
                table: "Registrations",
                type: "REAL",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TourPasses",
                columns: table => new
                {
                    Digest = table.Column<string>(type: "TEXT", nullable: false),
                    CollectionTourId = table.Column<string>(type: "TEXT", nullable: false),
                    IssuerId = table.Column<string>(type: "TEXT", nullable: false),
                    ExpiresUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TourPasses", x => x.Digest);
                    table.ForeignKey(
                        name: "FK_TourPasses_CollectionTours_CollectionTourId",
                        column: x => x.CollectionTourId,
                        principalTable: "CollectionTours",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TourPasses_CollectionTourId",
                table: "TourPasses",
                column: "CollectionTourId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TourPasses");

            migrationBuilder.DropColumn(
                name: "CrewNote",
                table: "Registrations");

            migrationBuilder.DropColumn(
                name: "PickupLatitude",
                table: "Registrations");

            migrationBuilder.DropColumn(
                name: "PickupLongitude",
                table: "Registrations");
        }
    }
}
