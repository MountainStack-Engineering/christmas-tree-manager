using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChristmasTreeManager.Infrastructure.Sqlite.Migrations.Application
{
    /// <inheritdoc />
    public partial class RunDispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DispatchEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TourId = table.Column<string>(type: "TEXT", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: false),
                    ReplyTo = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DispatchEntries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RunAssignments",
                columns: table => new
                {
                    RegistrationId = table.Column<string>(type: "TEXT", nullable: false),
                    TourId = table.Column<string>(type: "TEXT", nullable: false),
                    Retry = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RunAssignments", x => x.RegistrationId);
                    table.ForeignKey(
                        name: "FK_RunAssignments_CollectionTours_TourId",
                        column: x => x.TourId,
                        principalTable: "CollectionTours",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RunAssignments_Registrations_RegistrationId",
                        column: x => x.RegistrationId,
                        principalTable: "Registrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchEntries_ReplyTo",
                table: "DispatchEntries",
                column: "ReplyTo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DispatchEntries_Year_TourId_Id",
                table: "DispatchEntries",
                columns: new[] { "Year", "TourId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_RunAssignments_TourId",
                table: "RunAssignments",
                column: "TourId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DispatchEntries");

            migrationBuilder.DropTable(
                name: "RunAssignments");
        }
    }
}
