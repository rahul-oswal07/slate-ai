using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlateAi.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class FamilyConsentChangedBy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ConsentChangedBy",
                table: "Children",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Children_ConsentChangedBy",
                table: "Children",
                column: "ConsentChangedBy");

            migrationBuilder.AddForeignKey(
                name: "FK_Children_Teachers_ConsentChangedBy",
                table: "Children",
                column: "ConsentChangedBy",
                principalTable: "Teachers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Children_Teachers_ConsentChangedBy",
                table: "Children");

            migrationBuilder.DropIndex(
                name: "IX_Children_ConsentChangedBy",
                table: "Children");

            migrationBuilder.DropColumn(
                name: "ConsentChangedBy",
                table: "Children");
        }
    }
}
