using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FariyadSetu.Api.Migrations
{
    /// <summary>
    /// The DDO dashboard's materialised view (CLAUDE.md section 8, screen 4; PROMPTS.md Step 6).
    ///
    /// Hand-written SQL: EF Core reads mv_ticket_facts through the keyless TicketFact entity
    /// but never creates or alters it. If you change this view, change Domain/TicketFact.cs to
    /// match, and write a NEW migration that drops and recreates it - never edit this one.
    ///
    /// One row per ticket, everything pre-joined. Deliberately nothing that depends on "now":
    /// overdue / within-SLA is decided at query time, so the 10-minute refresh cycle never
    /// shows a ticket as on time after its deadline has passed.
    /// </summary>
    public partial class DashboardFacts : Migration
    {
        private const string CreateView = """
            CREATE MATERIALIZED VIEW mv_ticket_facts AS
            WITH latest_feedback AS (
                SELECT DISTINCT ON (ticket_id) ticket_id, is_satisfied
                FROM feedback
                ORDER BY ticket_id, created_at DESC
            ),
            latest_ai AS (
                SELECT DISTINCT ON (ticket_id) ticket_id, engine, confidence, safety_override_code
                FROM ai_prediction
                ORDER BY ticket_id, created_at DESC
            )
            SELECT
                t.id                                   AS ticket_id,
                t.ticket_no,
                t.created_at,
                t.channel,
                t.status,
                t.priority,
                t.sla_started_at,
                t.due_at,
                t.paused_at,
                COALESCE(t.resolved_at, t.closed_at)   AS disposed_at,
                t.sla_days,
                t.sla_stage,
                t.escalation_level,
                t.reopen_count,
                (t.duplicate_of_id IS NOT NULL)        AS is_duplicate,
                (t.status IN ('Resolved', 'Closed'))   AS is_disposed,

                v.id                                   AS village_id,
                v.code                                 AS village_code,
                v.name_gu                              AS village_name_gu,
                v.name_en                              AS village_name_en,
                v.lat,
                v.lng,

                -- The tree is District > Taluka > Gram Panchayat > Village, but look one level
                -- further in case a village ever hangs directly under a taluka.
                COALESCE(CASE WHEN p1.level = 'Taluka' THEN p1.code END,
                         CASE WHEN p2.level = 'Taluka' THEN p2.code END)      AS taluka_code,
                COALESCE(CASE WHEN p1.level = 'Taluka' THEN p1.name_gu END,
                         CASE WHEN p2.level = 'Taluka' THEN p2.name_gu END)   AS taluka_name_gu,
                COALESCE(CASE WHEN p1.level = 'Taluka' THEN p1.name_en END,
                         CASE WHEN p2.level = 'Taluka' THEN p2.name_en END)   AS taluka_name_en,

                c.code                                 AS category_code,
                c.name_gu                              AS category_name_gu,
                c.name_en                              AS category_name_en,
                sc.code                                AS sub_category_code,
                sc.name_gu                             AS sub_category_name_gu,
                sc.name_en                             AS sub_category_name_en,

                b.code                                 AS branch_code,
                b.name_gu                              AS branch_name_gu,
                b.name_en                              AS branch_name_en,

                o.id                                   AS officer_id,
                o.code                                 AS officer_code,
                o.name_gu                              AS officer_name_gu,
                o.name_en                              AS officer_name_en,
                aj.name_gu                             AS assigned_jurisdiction_name_gu,

                fb.is_satisfied,
                ai.engine                              AS ai_engine,
                ai.confidence                          AS ai_confidence,
                ai.safety_override_code,

                now()                                  AS refreshed_at
            FROM ticket t
            LEFT JOIN jurisdiction v   ON v.id  = t.village_id
            LEFT JOIN jurisdiction p1  ON p1.id = v.parent_id
            LEFT JOIN jurisdiction p2  ON p2.id = p1.parent_id
            LEFT JOIN sub_category sc  ON sc.id = t.sub_category_id
            LEFT JOIN category c       ON c.id  = sc.category_id
            LEFT JOIN branch b         ON b.id  = t.assigned_branch_id
            LEFT JOIN officer o        ON o.id  = t.assigned_officer_id
            LEFT JOIN jurisdiction aj  ON aj.id = t.assigned_jurisdiction_id
            LEFT JOIN latest_feedback fb ON fb.ticket_id = t.id
            LEFT JOIN latest_ai ai       ON ai.ticket_id = t.id
            WITH DATA;

            -- REFRESH ... CONCURRENTLY needs a unique index, and lets the dashboard keep reading
            -- the old snapshot while the new one is built.
            CREATE UNIQUE INDEX ux_mv_ticket_facts_ticket_id ON mv_ticket_facts (ticket_id);

            -- The dashboard's filters.
            CREATE INDEX ix_mv_ticket_facts_created_at ON mv_ticket_facts (created_at);
            CREATE INDEX ix_mv_ticket_facts_taluka     ON mv_ticket_facts (taluka_code);
            CREATE INDEX ix_mv_ticket_facts_branch     ON mv_ticket_facts (branch_code);
            CREATE INDEX ix_mv_ticket_facts_category   ON mv_ticket_facts (category_code);
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(CreateView);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP MATERIALIZED VIEW IF EXISTS mv_ticket_facts;");
        }
    }
}
