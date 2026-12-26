using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChristmasTreeManager.Infrastructure.Postgres.Migrations.Application
{
    /// <inheritdoc />
    public partial class RegistrationParts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OriginId",
                table: "PayPalImports",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RegistrationParts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    RegistrationId = table.Column<string>(type: "text", nullable: false),
                    RegistrationPointId = table.Column<string>(type: "text", nullable: false),
                    RegistrationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TreeCount = table.Column<long>(type: "bigint", nullable: false),
                    DonationCents = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistrationParts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RegistrationParts_RegistrationPoints_RegistrationPointId",
                        column: x => x.RegistrationPointId,
                        principalTable: "RegistrationPoints",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RegistrationParts_Registrations_RegistrationId",
                        column: x => x.RegistrationId,
                        principalTable: "Registrations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RegistrationParts_RegistrationId",
                table: "RegistrationParts",
                column: "RegistrationId");

            migrationBuilder.CreateIndex(
                name: "IX_RegistrationParts_RegistrationPointId",
                table: "RegistrationParts",
                column: "RegistrationPointId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RegistrationParts");

            migrationBuilder.DropColumn(
                name: "OriginId",
                table: "PayPalImports");
        }
    }
}
