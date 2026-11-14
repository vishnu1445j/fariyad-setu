using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FariyadSetu.Api.Migrations
{
    /// <inheritdoc />
    public partial class CitizenProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "home_village_id",
                table: "citizen",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_citizen_home_village_id",
                table: "citizen",
                column: "home_village_id");

            migrationBuilder.AddForeignKey(
                name: "fk_citizen_jurisdictions_home_village_id",
                table: "citizen",
                column: "home_village_id",
                principalTable: "jurisdiction",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_citizen_jurisdictions_home_village_id",
                table: "citizen");

            migrationBuilder.DropIndex(
                name: "ix_citizen_home_village_id",
                table: "citizen");

            migrationBuilder.DropColumn(
                name: "home_village_id",
                table: "citizen");
        }
    }
}
