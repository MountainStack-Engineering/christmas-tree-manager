using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChristmasTreeManager.Infrastructure.Postgres.Migrations.Application
{
    /// <inheritdoc />
    public partial class CollectionProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CollectionChangedAt",
                table: "Registrations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CollectionChangedBy",
                table: "Registrations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CollectionRevision",
                table: "Registrations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "CollectionStatus",
                table: "Registrations",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CollectionChangedAt",
                table: "Registrations");

            migrationBuilder.DropColumn(
                name: "CollectionChangedBy",
                table: "Registrations");

            migrationBuilder.DropColumn(
                name: "CollectionRevision",
                table: "Registrations");

            migrationBuilder.DropColumn(
                name: "CollectionStatus",
                table: "Registrations");
        }
    }
}
