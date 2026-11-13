using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FariyadSetu.Api.Migrations
{
    /// <inheritdoc />
    public partial class SlaClock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paused_at",
                table: "ticket",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "paused_seconds",
                table: "ticket",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "sla_stage",
                table: "ticket",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                // Hand-edited: EF proposed "", which is not a value of the SlaStage enum and
                // would make every existing ticket unreadable.
                defaultValue: "None");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sla_started_at",
                table: "ticket",
                type: "timestamp with time zone",
                nullable: true);

            // Hand-edited: tickets that already exist started their SLA when they were filed,
            // and the escalation job only looks at rows with next_check_at set - so give every
            // open one a check that is due immediately. The first sweep then works out the
            // right rung and the right next time for each.
            migrationBuilder.Sql("""
                UPDATE ticket
                   SET sla_started_at = created_at
                 WHERE due_at IS NOT NULL AND sla_started_at IS NULL;

                UPDATE ticket
                   SET next_check_at = now()
                 WHERE due_at IS NOT NULL
                   AND next_check_at IS NULL
                   AND status NOT IN ('Resolved', 'Closed', 'WaitingForCitizen');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "paused_at",
                table: "ticket");

            migrationBuilder.DropColumn(
                name: "paused_seconds",
                table: "ticket");

            migrationBuilder.DropColumn(
                name: "sla_stage",
                table: "ticket");

            migrationBuilder.DropColumn(
                name: "sla_started_at",
                table: "ticket");
        }
    }
}
