"use client";

// Screen 1 of CLAUDE.md section 8: the officer queue. Colour-coded deadlines, filters, and
// live updates - when anything changes, the hub pings and the queue is fetched again.
// Styled after the team's reference design (docs/design-reference.md).

import Link from "next/link";
import { useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AlarmClock, Building2, CheckCircle2, Filter, Inbox, MapPin, Phone, TriangleAlert, X } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { AppShell } from "@/components/AppShell";
import { DueBadge, PriorityBadge, SlaBar, StatusBadge } from "@/components/Badges";
import { CategoryBadge } from "@/components/CategoryIcon";
import { DemoPanel } from "@/components/DemoPanel";
import { api } from "@/lib/api";
import { dueStyles, formatDate } from "@/lib/format";
import { tk, useI18n } from "@/lib/i18n";
import { useTicketPings } from "@/lib/live";
import type { DueState, Officer, Priority, TicketListItem, TicketStatus } from "@/lib/types";

const STATUSES: TicketStatus[] = ["Assigned", "InProgress", "WaitingForCitizen", "Forwarded", "Reopened", "Triage", "Resolved", "Closed"];
const PRIORITIES: Priority[] = ["P1", "P2", "P3"];
const DUE_STATES: DueState[] = ["red", "amber", "green", "paused"];

const card = "rounded border border-slate-200 bg-white shadow-[0_1px_3px_0_rgba(15,52,96,0.05)]";

export default function OfficerQueuePage() {
  return <AppShell>{(officer) => <Queue officer={officer} />}</AppShell>;
}

function Queue({ officer }: { officer: Officer }) {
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

  const hasFilter = !!(status || priority || dueState || includeClosed);

  // The summary tiles double as the quickest filter: tap "Overdue" to see only those.
  const tile = (state: "red" | "amber" | "green", icon: LucideIcon, accent: string, iconTone: string) => {
    const Icon = icon;
    const active = dueState === state;
    return (
      <button key={state} onClick={() => setDueState(active ? "" : state)} aria-pressed={active}
        className={`${card} border-l-4 ${accent} p-4 text-left transition-shadow duration-150 hover:shadow-md ${active ? "ring-2 ring-brand" : ""}`}>
        <span className="flex items-center justify-between text-sm font-semibold text-slate-700">
          {tk(t, `due_${state}`, state)} <Icon className={`size-5 ${iconTone}`} aria-hidden />
        </span>
        <span className="num mt-1 block text-3xl font-bold text-slate-900">{counts[state] ?? 0}</span>
      </button>
    );
  };

  return (
    <>
      <div className="mb-5 flex flex-wrap items-end gap-3">
        <div>
          <p className="text-xs font-bold uppercase tracking-wide text-saffron">{officer.jurisdictionNameGu}{officer.branchNameGu ? ` · ${officer.branchNameGu}` : ""}</p>
          <h1 className="mt-0.5 flex flex-wrap items-center gap-3 text-3xl font-bold text-brand">{t("queueTitle")} <LiveIndicator state={live} /></h1>
        </div>
      </div>

      <div className="mb-5 grid grid-cols-2 gap-3 lg:grid-cols-4">
        {tile("red", TriangleAlert, "border-l-red-600", "text-red-700")}
        {tile("amber", AlarmClock, "border-l-amber-500", "text-amber-600")}
        {tile("green", CheckCircle2, "border-l-emerald", "text-emerald")}
        <div className={`${card} border-l-4 border-l-brand p-4`}>
          <span className="flex items-center justify-between text-sm font-semibold text-slate-700">
            {pick("કુલ દેખાતી", "Shown")} <Inbox className="size-5 text-brand" aria-hidden />
          </span>
          <span className="num mt-1 block text-3xl font-bold text-slate-900">{queue.data?.length ?? "–"}</span>
        </div>
      </div>

      <div className={`${card} mb-5 flex flex-wrap items-end gap-3 p-4`}>
        <span className="flex w-full items-center gap-1.5 text-sm font-bold text-slate-800 sm:w-auto sm:self-center"><Filter className="size-4 text-brand" aria-hidden /> {pick("ગાળો", "Filter")}</span>
        <Select label={t("filterStatus")} value={status} onChange={(v) => setStatus(v as TicketStatus | "")}
          options={STATUSES.map((s) => ({ value: s, label: tk(t, `st_${s}`, s) }))} all={t("filterAll")} />
        <Select label={t("filterPriority")} value={priority} onChange={(v) => setPriority(v as Priority | "")}
          options={PRIORITIES.map((p) => ({ value: p, label: `${p} · ${tk(t, `pr_${p}`, p)}` }))} all={t("filterAll")} />
        <Select label={t("filterDue")} value={dueState} onChange={(v) => setDueState(v as DueState | "")}
          options={DUE_STATES.map((d) => ({ value: d, label: tk(t, `due_${d}`, d) }))} all={t("filterAll")} />
        <label className="flex min-h-11 items-center gap-2 text-sm font-medium text-slate-800">
          <input type="checkbox" checked={includeClosed} onChange={(e) => setIncludeClosed(e.target.checked)} className="size-5 accent-[#0f3460]" />
          {t("includeClosed")}
        </label>
        {hasFilter && (
          <button onClick={() => { setStatus(""); setPriority(""); setDueState(""); setIncludeClosed(false); }}
            className="ml-auto inline-flex min-h-11 items-center gap-1 rounded px-3 text-sm font-semibold text-saffron hover:bg-orange-50">
            <X className="size-4" aria-hidden /> {pick("ગાળો હટાવો", "Clear filters")}
          </button>
        )}
      </div>

      {queue.isLoading && <p className="text-slate-600">{t("loading")}</p>}
      {queue.error && <p role="alert" className="rounded border border-red-200 bg-red-50 p-3 text-red-800">{t("error")}: {String(queue.error)}</p>}
      {queue.data && queue.data.length === 0 && (
        <div className={`${card} p-10 text-center`}>
          <CheckCircle2 className="mx-auto size-10 text-emerald" aria-hidden />
          <p className="mt-3 text-lg font-bold text-slate-900">{t("emptyQueue")}</p>
          <p className="text-slate-600">{hasFilter ? pick("ગાળો બદલી જુઓ.", "Try other filters.") : pick("તમારા ડેસ્ક પર હમણાં કોઈ બાકી કામ નથી.", "Nothing is waiting on your desk right now.")}</p>
        </div>
      )}

      <ul className="space-y-3">
        {queue.data?.map((x) => (
          <li key={`${x.id}-${flashing[x.id] ?? 0}`} className={flashing[x.id] ? "flash rounded" : ""}>
            <Link href={`/officer/tickets/${x.id}`}
              className={`${card} grid grid-cols-[auto_1fr] items-center gap-x-4 gap-y-2 border-l-[6px] p-4 transition-shadow duration-150 hover:shadow-md sm:grid-cols-[auto_1fr_15rem] ${dueStyles[x.dueState]?.row ?? ""}`}>
              <span className="row-span-2 self-start"><CategoryBadge code={x.labels.categoryCode} /></span>
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="num text-sm font-bold text-brand">{x.ticketNo}</span>
                  <PriorityBadge priority={x.priority} />
                  <StatusBadge status={x.status} />
                  {x.escalationLevel > 0 && <span className="rounded bg-red-700 px-2 py-0.5 text-xs font-bold text-white">L{x.escalationLevel}</span>}
                  {x.isDuplicate && <span className="rounded border border-violet-200 bg-violet-50 px-2 py-0.5 text-xs font-semibold text-violet-900">{t("duplicate")}</span>}
                  {x.citizenAskedReview && <span className="rounded border border-amber-200 bg-amber-50 px-2 py-0.5 text-xs font-semibold text-amber-950">{pick("નાગરિકે ચકાસણી માગી", "Citizen asked for review")}</span>}
                </div>
                <p className="mt-1 truncate text-lg font-bold text-slate-900">{pick(x.subCategoryNameGu, x.labels.subCategoryNameEn) || "—"}</p>
                <p className="flex flex-wrap gap-x-4 gap-y-0.5 text-sm text-slate-600">
                  <span className="inline-flex items-center gap-1"><MapPin className="size-3.5" aria-hidden />{pick(x.villageNameGu, x.labels.villageNameEn) || "-"}</span>
                  {x.branchNameGu && <span className="inline-flex items-center gap-1"><Building2 className="size-3.5" aria-hidden />{pick(x.branchNameGu, x.labels.branchNameEn)}</span>}
                  <span className="num inline-flex items-center gap-1"><Phone className="size-3.5" aria-hidden />{x.citizenMobileMasked}</span>
                </p>
              </div>
              <div className="col-start-2 space-y-1.5 sm:col-start-3 sm:row-span-2">
                <div className="flex items-center justify-between gap-2">
                  <DueBadge state={x.dueState} />
                  <span className="num text-sm text-slate-700">{formatDate(x.dueAt, lang)}</span>
                </div>
                {x.dueAt && (
                  <>
                    <SlaBar percent={x.percentUsed} state={x.dueState} />
                    <span className="num block text-right text-xs text-slate-500">{x.percentUsed}% {t("slaUsed")}</span>
                  </>
                )}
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
  const style = state === "live" ? "border-emerald-200 bg-emerald-50 text-emerald-800" : state === "connecting" ? "border-slate-200 bg-slate-50 text-slate-700" : "border-red-200 bg-red-50 text-red-800";
  return (
    <span className={`inline-flex items-center gap-1.5 rounded-full border px-3 py-1 text-xs font-semibold ${style}`} role="status">
      <span className={`size-2 rounded-full ${state === "live" ? "animate-pulse bg-emerald" : state === "connecting" ? "bg-slate-400" : "bg-red-600"}`} />
      {state === "live" ? t("live") : state === "connecting" ? t("connecting") : t("offline")}
    </span>
  );
}

function Select({ label, value, onChange, options, all }: {
  label: string; value: string; onChange: (v: string) => void;
  options: { value: string; label: string }[]; all: string;
}) {
  return (
    <label className="block min-w-[7.5rem] flex-1 text-sm sm:flex-none">
      <span className="mb-1 block font-semibold text-slate-700">{label}</span>
      <select value={value} onChange={(e) => onChange(e.target.value)}
        className="min-h-11 w-full rounded border sm:w-auto sm:min-w-44 border-slate-300 bg-white px-3 focus:border-saffron-bright">
        <option value="">{all}</option>
        {options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
      </select>
    </label>
  );
}
