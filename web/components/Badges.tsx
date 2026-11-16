"use client";

import { tk, useI18n } from "@/lib/i18n";
import { dueStyles, priorityStyles } from "@/lib/format";
import type { DueState, Priority, TicketStatus } from "@/lib/types";

export function DueBadge({ state }: { state: DueState }) {
  const { t } = useI18n();
  const style = dueStyles[state] ?? dueStyles.none;
  return (
    <span className={`inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 text-xs font-semibold ring-1 ring-inset ${style.badge}`}>
      <span aria-hidden>{state === "red" ? "●" : state === "amber" ? "▲" : state === "green" ? "✓" : "–"}</span>
      {tk(t, `due_${state}`, state)}
    </span>
  );
}

export function PriorityBadge({ priority }: { priority: Priority }) {
  const { t } = useI18n();
  return (
    <span
      title={tk(t, `pr_${priority}`, priority)}
      className={`inline-flex rounded px-2 py-0.5 text-xs font-bold ${priorityStyles[priority] ?? priorityStyles.P3}`}
    >
      {priority} · {tk(t, `pr_${priority}`, priority)}
    </span>
  );
}

// Status pills from the reference design: green = resolved, amber = in progress, red = needs
// attention, navy = with an officer; always with the status word, never colour alone.
const STATUS_TONE: Partial<Record<TicketStatus, string>> = {
  Resolved: "border-emerald-200 bg-emerald-50 text-emerald-800",
  Closed: "border-slate-200 bg-slate-50 text-slate-700",
  InProgress: "border-amber-200 bg-amber-50 text-amber-900",
  WaitingForCitizen: "border-sky-200 bg-sky-50 text-sky-900",
  Reopened: "border-red-200 bg-red-50 text-red-800",
  Triage: "border-orange-200 bg-orange-50 text-orange-900",
  Forwarded: "border-violet-200 bg-violet-50 text-violet-900",
};

export function StatusBadge({ status }: { status: TicketStatus }) {
  const { t } = useI18n();
  return (
    <span className={`inline-flex rounded-full border px-2.5 py-0.5 text-xs font-semibold ${STATUS_TONE[status] ?? "border-blue-200 bg-blue-50 text-brand"}`}>
      {tk(t, `st_${status}`, status)}
    </span>
  );
}

/** How much of the SLA is gone, as a bar. Turns amber at 80% and red at 100%, like the ladder. */
export function SlaBar({ percent, state }: { percent: number; state: DueState }) {
  const width = Math.min(100, Math.max(0, percent));
  const colour = state === "red" ? "bg-red-600" : state === "amber" ? "bg-amber-500" : state === "paused" ? "bg-sky-500" : "bg-emerald";
  return (
    <div className="h-2 w-full overflow-hidden rounded-full bg-slate-100" role="progressbar" aria-valuenow={percent} aria-valuemin={0} aria-valuemax={100}>
      <div className={`h-full ${colour}`} style={{ width: `${width}%` }} />
    </div>
  );
}
