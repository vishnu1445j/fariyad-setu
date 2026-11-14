using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FariyadSetu.Api.Migrations
{
    /// <inheritdoc />
    public partial class OfficerEmailUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_officer_email",
                table: "officer");

            migrationBuilder.CreateIndex(
                name: "ix_officer_email",
                table: "officer",
                column: "email",
                unique: true,
                filter: "email IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_officer_email",
                table: "officer");

            migrationBuilder.CreateIndex(
                name: "ix_officer_email",
                table: "officer",
                column: "email");
        }
    }
}
