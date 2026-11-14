using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FariyadSetu.Api.Migrations
{
    /// <inheritdoc />
    public partial class CitizenApp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_ticket_citizen_id",
                table: "ticket");

            migrationBuilder.AddColumn<string>(
                name: "client_ref",
                table: "ticket",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "gps_accuracy_m",
                table: "ticket",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "gps_lat",
                table: "ticket",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "gps_lng",
                table: "ticket",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_ticket_citizen_id_client_ref",
                table: "ticket",
                columns: new[] { "citizen_id", "client_ref" },
                unique: true,
                filter: "client_ref IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_ticket_citizen_id_client_ref",
                table: "ticket");

            migrationBuilder.DropColumn(
                name: "client_ref",
                table: "ticket");

            migrationBuilder.DropColumn(
                name: "gps_accuracy_m",
                table: "ticket");

            migrationBuilder.DropColumn(
                name: "gps_lat",
                table: "ticket");

            migrationBuilder.DropColumn(
                name: "gps_lng",
                table: "ticket");

            migrationBuilder.CreateIndex(
                name: "ix_ticket_citizen_id",
                table: "ticket",
                column: "citizen_id");
        }
    }
}
