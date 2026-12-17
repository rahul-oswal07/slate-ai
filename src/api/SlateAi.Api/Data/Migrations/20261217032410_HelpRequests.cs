using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlateAi.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class HelpRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HelpAt",
                table: "EveningMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HelpChoice",
                table: "EveningMessages",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HelpAt",
                table: "CatchUpAssignments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HelpChoice",
                table: "CatchUpAssignments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HelpAt",
                table: "EveningMessages");

            migrationBuilder.DropColumn(
                name: "HelpChoice",
                table: "EveningMessages");

            migrationBuilder.DropColumn(
                name: "HelpAt",
                table: "CatchUpAssignments");

            migrationBuilder.DropColumn(
                name: "HelpChoice",
                table: "CatchUpAssignments");
        }
    }
}
