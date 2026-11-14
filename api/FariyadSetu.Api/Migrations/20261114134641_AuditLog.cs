using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FariyadSetu.Api.Migrations
{
    /// <inheritdoc />
    public partial class AuditLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_entry",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_officer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    target_officer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    target_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    detail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_entry", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_entry_created_at",
                table: "audit_entry",
                column: "created_at");

            // Append-only, like ticket_event (migration AuditAppendOnly): no UPDATE, DELETE or
            // TRUNCATE, ever - the demo reset does not touch this table either.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION audit_entry_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'audit_entry is append-only: % is not allowed', TG_OP
                        USING ERRCODE = 'insufficient_privilege';
                END;
                $$;

                CREATE TRIGGER trg_audit_entry_append_only
                    BEFORE UPDATE OR DELETE ON audit_entry
                    FOR EACH ROW EXECUTE FUNCTION audit_entry_append_only();

                CREATE TRIGGER trg_audit_entry_no_truncate
                    BEFORE TRUNCATE ON audit_entry
                    FOR EACH STATEMENT EXECUTE FUNCTION audit_entry_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_audit_entry_no_truncate ON audit_entry;
                DROP TRIGGER IF EXISTS trg_audit_entry_append_only ON audit_entry;
                DROP FUNCTION IF EXISTS audit_entry_append_only();
                """);

            migrationBuilder.DropTable(
                name: "audit_entry");
        }
    }
}
