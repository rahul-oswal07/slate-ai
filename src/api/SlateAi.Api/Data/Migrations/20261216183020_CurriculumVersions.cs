using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlateAi.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CurriculumVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FromVersion",
                table: "Curricula",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RootId",
                table: "Curricula",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Curricula",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_Curricula_RootId_Version",
                table: "Curricula",
                columns: new[] { "RootId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Curricula_RootId_Version",
                table: "Curricula");

            migrationBuilder.DropColumn(
                name: "FromVersion",
                table: "Curricula");

            migrationBuilder.DropColumn(
                name: "RootId",
                table: "Curricula");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Curricula");
        }
    }
}
