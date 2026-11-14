using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FariyadSetu.Api.Migrations
{
    /// <summary>
    /// The audit trail (ticket_event) is append-only in the DATABASE, not just by convention in
    /// the code (Step 9 security pass): any UPDATE is refused, and so is any DELETE - except
    /// inside the demo reset, which sets fariyad.allow_reset for its own transaction only
    /// (SET LOCAL, see DemoService.ResetAsync). A bug, a script, or someone at the psql prompt
    /// cannot quietly rewrite who did what and when.
    /// </summary>
    public partial class AuditAppendOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION ticket_event_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' AND current_setting('fariyad.allow_reset', true) = 'on' THEN
                        RETURN OLD;   -- the DEMO_MODE reset, inside its own transaction
                    END IF;
                    RAISE EXCEPTION 'ticket_event is append-only: % is not allowed', TG_OP
                        USING ERRCODE = 'insufficient_privilege';
                END;
                $$;

                CREATE TRIGGER trg_ticket_event_append_only
                    BEFORE UPDATE OR DELETE ON ticket_event
                    FOR EACH ROW EXECUTE FUNCTION ticket_event_append_only();

                -- TRUNCATE is a separate statement-level event.
                CREATE TRIGGER trg_ticket_event_no_truncate
                    BEFORE TRUNCATE ON ticket_event
                    FOR EACH STATEMENT EXECUTE FUNCTION ticket_event_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS trg_ticket_event_no_truncate ON ticket_event;
                DROP TRIGGER IF EXISTS trg_ticket_event_append_only ON ticket_event;
                DROP FUNCTION IF EXISTS ticket_event_append_only();
                """);
        }
    }
}
