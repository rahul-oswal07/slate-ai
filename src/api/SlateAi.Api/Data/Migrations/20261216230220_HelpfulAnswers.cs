using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlateAi.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class HelpfulAnswers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Helpful",
                table: "EveningMessages",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Helpful",
                table: "CatchUpAssignments",
                type: "boolean",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Helpful",
                table: "EveningMessages");

            migrationBuilder.DropColumn(
                name: "Helpful",
                table: "CatchUpAssignments");
        }
    }
}
