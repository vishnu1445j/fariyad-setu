"use client";

// Screen 1 of CLAUDE.md section 8: the officer queue. Colour-coded deadlines, filters, and
// live updates - when anything changes, the hub pings and the queue is fetched again.

import Link from "next/link";
import { useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { DueBadge, PriorityBadge, StatusBadge } from "@/components/Badges";
import { DemoPanel } from "@/components/DemoPanel";
import { api } from "@/lib/api";
import { dueStyles, formatDate } from "@/lib/format";
import { CategoryBadge } from "@/components/CategoryIcon";
import { tk, useI18n } from "@/lib/i18n";
import { useTicketPings } from "@/lib/live";
import type { DueState, Priority, TicketListItem, TicketStatus } from "@/lib/types";

const STATUSES: TicketStatus[] = ["Assigned", "InProgress", "WaitingForCitizen", "Forwarded", "Reopened", "Triage", "Resolved", "Closed"];
const PRIORITIES: Priority[] = ["P1", "P2", "P3"];
const DUE_STATES: DueState[] = ["red", "amber", "green", "paused"];

export default function OfficerQueuePage() {
  return <AppShell>{() => <Queue />}</AppShell>;
}

function Queue() {
  const { t, pick, lang } = useI18n();
  const queryClient = useQueryClient();

  const [status, setStatus] = useState<TicketStatus | "">("");
  const [priority, setPriority] = useState<Priority | "">("");
  const [dueState, setDueState] = useState<DueState | "">("");
  const [includeClosed, setIncludeClosed] = useState(false);
  const [flashing, setFlashing] = useState<Record<string, number>>({});

  const params = new URLSearchParams();
  if (status) params.set("status", status);
  if (priority) params.set("priority", priority);
  if (dueState) params.set("dueState", dueState);
  if (includeClosed) params.set("includeClosed", "true");

  const queue = useQuery({
    queryKey: ["queue", status, priority, dueState, includeClosed],
    queryFn: () => api<TicketListItem[]>(`/api/officer/tickets?${params}`),
  });

  // Every ping refreshes the queue; the changed row flashes so the eye finds it.
  const live = useTicketPings((ping) => {
    void queryClient.invalidateQueries({ queryKey: ["queue"] });
    void queryClient.invalidateQueries({ queryKey: ["ticket", ping.ticketId] });
    setFlashing((f) => ({ ...f, [ping.ticketId]: Date.now() }));
  });

  const counts = useMemo(() => {
    const c: Record<string, number> = { red: 0, amber: 0, green: 0, paused: 0 };
    for (const x of queue.data ?? []) c[x.dueState] = (c[x.dueState] ?? 0) + 1;
    return c;
  }, [queue.data]);

  return (
    <>
      <div className="mb-4 flex flex-wrap items-center gap-3">
        <h1 className="text-2xl font-bold">{t("queueTitle")}</h1>
        <LiveIndicator state={live} />
        <div className="ml-auto flex gap-2 text-sm">
          {(["red", "amber", "green"] as const).map((s) => (
            <button
              key={s} onClick={() => setDueState(dueState === s ? "" : s)}
              aria-pressed={dueState === s}
              className={`rounded-full px-3 py-1 font-semibold ring-1 ring-inset ${dueStyles[s].badge} ${dueState === s ? "ring-2" : ""}`}
            >
              {tk(t, `due_${s}`, s)}: {counts[s] ?? 0}
            </button>
          ))}
        </div>
      </div>

      <div className="mb-4 flex flex-wrap items-end gap-3 rounded-lg bg-white p-3 ring-1 ring-slate-200">
        <Select label={t("filterStatus")} value={status} onChange={(v) => setStatus(v as TicketStatus | "")}
          options={STATUSES.map((s) => ({ value: s, label: tk(t, `st_${s}`, s) }))} all={t("filterAll")} />
        <Select label={t("filterPriority")} value={priority} onChange={(v) => setPriority(v as Priority | "")}
          options={PRIORITIES.map((p) => ({ value: p, label: `${p} · ${tk(t, `pr_${p}`, p)}` }))} all={t("filterAll")} />
        <Select label={t("filterDue")} value={dueState} onChange={(v) => setDueState(v as DueState | "")}
          options={DUE_STATES.map((d) => ({ value: d, label: tk(t, `due_${d}`, d) }))} all={t("filterAll")} />
        <label className="flex items-center gap-2 py-2 text-sm">
          <input type="checkbox" checked={includeClosed} onChange={(e) => setIncludeClosed(e.target.checked)} className="h-5 w-5" />
          {t("includeClosed")}
        </label>
      </div>

      {queue.isLoading && <p className="text-slate-600">{t("loading")}</p>}
      {queue.error && <p role="alert" className="text-red-700">{t("error")}: {String(queue.error)}</p>}
      {queue.data && queue.data.length === 0 && (
        <p className="rounded-lg bg-white p-8 text-center text-slate-600 ring-1 ring-slate-200">{t("emptyQueue")}</p>
      )}

      <ul className="space-y-2">
        {queue.data?.map((x) => (
          <li key={`${x.id}-${flashing[x.id] ?? 0}`} className={flashing[x.id] ? "flash rounded-lg" : ""}>
            <Link
              href={`/officer/tickets/${x.id}`}
              className={`grid grid-cols-[auto_1fr] items-center gap-x-4 gap-y-1 rounded-lg border-l-8 bg-white p-4 ring-1 ring-slate-200 hover:ring-brand sm:grid-cols-[auto_1fr_auto] ${dueStyles[x.dueState]?.row ?? ""}`}
            >
              <span className="row-span-2"><CategoryBadge code={x.labels.categoryCode} /></span>
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-mono text-sm font-semibold text-brand-dark">{x.ticketNo}</span>
                  <PriorityBadge priority={x.priority} />
                  <StatusBadge status={x.status} />
                  {x.escalationLevel > 0 && (
                    <span className="rounded bg-red-700 px-2 py-0.5 text-xs font-bold text-white">L{x.escalationLevel}</span>
                  )}
                  {x.isDuplicate && (
                    <span className="rounded bg-violet-100 px-2 py-0.5 text-xs font-semibold text-violet-900">{t("duplicate")}</span>
                  )}
                </div>
                <p className="mt-1 truncate text-lg font-medium">{pick(x.subCategoryNameGu, x.labels.subCategoryNameEn) || "—"}</p>
                <p className="truncate text-sm text-slate-600">
                  {pick(x.villageNameGu, x.labels.villageNameEn)} · {pick(x.branchNameGu, x.labels.branchNameEn)} · {x.citizenMobileMasked}
                </p>
              </div>
              <div className="col-start-2 flex items-center gap-3 sm:col-start-3 sm:row-span-2 sm:flex-col sm:items-end">
                <DueBadge state={x.dueState} />
                <span className="text-sm text-slate-700">{t("colDue")}: {formatDate(x.dueAt, lang)}</span>
                {x.dueAt && <span className="text-xs text-slate-500">{x.percentUsed}% {t("slaUsed")}</span>}
              </div>
            </Link>
          </li>
        ))}
      </ul>

      <DemoPanel tickets={queue.data} />
    </>
  );
}

function LiveIndicator({ state }: { state: "connecting" | "live" | "offline" }) {
  const { t } = useI18n();
  const style = state === "live" ? "bg-green-100 text-green-900" : state === "connecting" ? "bg-slate-100 text-slate-700" : "bg-red-100 text-red-900";
  return (
    <span className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1 text-xs font-semibold ${style}`} role="status">
      <span className={`h-2 w-2 rounded-full ${state === "live" ? "animate-pulse bg-green-600" : state === "connecting" ? "bg-slate-400" : "bg-red-600"}`} />
      {state === "live" ? t("live") : state === "connecting" ? t("connecting") : t("offline")}
    </span>
  );
}

function Select({ label, value, onChange, options, all }: {
  label: string; value: string; onChange: (v: string) => void;
  options: { value: string; label: string }[]; all: string;
}) {
  return (
    <label className="block text-sm">
      <span className="mb-1 block font-medium text-slate-700">{label}</span>
      <select value={value} onChange={(e) => onChange(e.target.value)}
        className="min-w-40 rounded-md border border-slate-300 bg-white px-3 py-2">
        <option value="">{all}</option>
        {options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
      </select>
    </label>
  );
}
