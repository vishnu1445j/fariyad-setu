"use client";

// The DDO dashboard (CLAUDE.md section 8, screen 4). One filter row scopes every widget; all
// numbers come from one GET /api/dashboard call, so the widgets always agree with each other.

import dynamic from "next/dynamic";
import { useMemo, useState } from "react";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { Bar, BarChart, Cell, LabelList, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { AppShell } from "@/components/AppShell";
import { api, downloadFile, post } from "@/lib/api";
import { formatDate, formatDateTime } from "@/lib/format";
import { CategoryIcon } from "@/components/CategoryIcon";
import { tk, useI18n } from "@/lib/i18n";
import type { AgeingBucket, AiHealth, Dashboard, DashboardOptions, Kpis, Officer, PendencyRow } from "@/lib/types";
import { ageingColor, engineColor, ink, rampForLegend, seqStep, status } from "@/components/dashboard/viz";
import { TriangleAlert } from "lucide-react";

// Leaflet needs `window`; never render it on the server.
const VillageMap = dynamic(() => import("@/components/dashboard/VillageMap"), {
  ssr: false,
  loading: () => <div className="h-[420px] w-full animate-pulse rounded-lg bg-slate-100" />,
});

type Preset = 7 | 30 | 60 | 90 | "custom";

interface Filters {
  preset: Preset;
  from: string;
  to: string;
  taluka: string;
  branch: string;
  category: string;
}

/** Today's date in Botad, as yyyy-mm-dd. */
function todayIst(offsetDays = 0): string {
  const d = new Date(Date.now() + offsetDays * 86_400_000);
  return new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kolkata" }).format(d);
}

function rangeFor(preset: Exclude<Preset, "custom">) {
  return { from: todayIst(-(preset - 1)), to: todayIst() };
}

function queryString(f: Filters): string {
  const p = new URLSearchParams({ from: f.from, to: f.to });
  if (f.taluka) p.set("taluka", f.taluka);
  if (f.branch) p.set("branch", f.branch);
  if (f.category) p.set("category", f.category);
  return p.toString();
}

const pct = (v: number | null | undefined, digits = 1) => (v == null ? "–" : `${v.toFixed(digits)}%`);

export default function DashboardPage() {
  return <AppShell roles={["Ddo", "Tdo", "Admin"]}>{(officer) => <DashboardBody officer={officer} />}</AppShell>;
}

function DashboardBody({ officer }: { officer: Officer }) {
  const { t, pick, lang } = useI18n();
  const queryClient = useQueryClient();
  const [filters, setFilters] = useState<Filters>(() => ({ preset: 30, ...rangeFor(30), taluka: "", branch: "", category: "" }));
  const [refreshing, setRefreshing] = useState(false);
  const [busy, setBusy] = useState<string | null>(null);
  const [downloadError, setDownloadError] = useState<string | null>(null);

  const qs = queryString(filters);

  const options = useQuery({
    queryKey: ["dashboard-options"],
    queryFn: () => api<DashboardOptions>("/api/dashboard/options"),
    staleTime: 10 * 60_000,
  });

  const dash = useQuery({
    queryKey: ["dashboard", qs],
    queryFn: () => api<Dashboard>(`/api/dashboard?${qs}`),
    // Hold the previous numbers (dimmed) while a new filter loads - no layout jump.
    placeholderData: keepPreviousData,
    // The view itself refreshes every 10 minutes; checking every minute is plenty.
    refetchInterval: 60_000,
  });

  const canRefresh = officer.role === "Ddo" || officer.role === "Admin";

  async function refreshNow() {
    setRefreshing(true);
    try {
      await post("/api/dashboard/refresh");
      await queryClient.invalidateQueries({ queryKey: ["dashboard"] });
    } finally {
      setRefreshing(false);
    }
  }

  async function download(path: string, name: string, key: string) {
    setBusy(key);
    setDownloadError(null);
    try {
      await downloadFile(path, name);
    } catch (e) {
      setDownloadError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(null);
    }
  }

  const exportBtn = (list: string) => (
    <button
      onClick={() => download(`/api/dashboard/export.xlsx?list=${list}&${qs}`, `fariyad-setu-${list}.xlsx`, list)}
      disabled={busy !== null}
      className="rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-800 hover:bg-slate-50 disabled:opacity-60"
      title={`${t("dashExcel")} (.xlsx)`}
    >
      ⬇ {busy === list ? t("dashDownloading") : t("dashExcel")}
    </button>
  );

  const d = dash.data;

  return (
    <div className="space-y-5">
      {/* ------------------------------------------------ title + actions */}
      <div className="flex flex-wrap items-end gap-3">
        <div>
          <h1 className="text-2xl font-bold text-slate-900">{t("dashTitle")}</h1>
          <p className="text-sm text-slate-600">
            {t("dashDataAsOf")}: {d?.dataAsOf ? formatDateTime(d.dataAsOf, lang) : "–"}
          </p>
        </div>
        <div className="ml-auto flex flex-wrap gap-2">
          {canRefresh && (
            <button
              onClick={refreshNow}
              disabled={refreshing}
              className="rounded-md border border-slate-300 bg-white px-4 py-2 text-sm font-medium text-slate-800 hover:bg-slate-50 disabled:opacity-60"
            >
              ⟳ {refreshing ? t("dashRefreshing") : t("dashRefresh")}
            </button>
          )}
          <button
            onClick={() => download(`/api/dashboard/report.pdf?${qs}`, "fariyad-setu-report.pdf", "pdf")}
            disabled={busy !== null}
            className="rounded-md bg-brand px-4 py-2 text-sm font-semibold text-white hover:bg-brand-dark disabled:opacity-60"
          >
            ⬇ {busy === "pdf" ? t("dashDownloading") : t("dashPdf")}
          </button>
        </div>
      </div>

      <p className="rounded-md bg-amber-50 px-4 py-2 text-sm text-amber-900 ring-1 ring-amber-200">{t("dashSampleNote")}</p>
      {downloadError && <p className="rounded-md bg-red-50 px-4 py-2 text-sm text-red-900 ring-1 ring-red-200">{downloadError}</p>}

      {/* ------------------------------------------------ one filter row for everything */}
      <FilterRow filters={filters} setFilters={setFilters} options={options.data} scoped={!!d?.filter.scopedToOwnTaluka} />

      {dash.isError && !d && (
        <p className="rounded-md bg-red-50 px-4 py-3 text-red-900 ring-1 ring-red-200">
          {t("dashError")}: {(dash.error as Error).message}
        </p>
      )}
      {!d && dash.isLoading && <p className="text-slate-600">{t("loading")}</p>}

      {d && (
        <div className={`space-y-5 transition-opacity ${dash.isPlaceholderData ? "opacity-60" : ""}`}>
          <KpiStrip k={d.kpis} />

          <div className="grid gap-5 lg:grid-cols-2">
            <Card title={t("secAgeing")} action={exportBtn("ageing")}>
              <AgeingChart buckets={d.ageing} />
            </Card>
            <Card title={t("secAi")}>
              <AiHealthPanel ai={d.ai} />
            </Card>
          </div>

          <Card title={t("secMatrix")} hint={t("secMatrixHint")} action={exportBtn("matrix")}>
            <MatrixTable d={d} />
          </Card>

          <div className="grid gap-5 lg:grid-cols-5">
            <Card className="lg:col-span-3" title={t("secMap")} hint={t("secMapHint")} action={exportBtn("villages")}>
              <VillageMap points={d.heatmap} />
              <MapLegend />
            </Card>
            <Card className="lg:col-span-2" title={t("secHotspots")} hint={t("secHotspotsHint")} action={exportBtn("hotspots")}>
              {d.hotspots.length === 0 ? (
                <p className="text-slate-600">{t("dashNone")}</p>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full text-sm">
                    <thead>
                      <tr className="border-b border-slate-200 text-left text-slate-600">
                        <th className="py-2 pr-2 font-medium">{t("colVillage")}</th>
                        <th className="py-2 pr-2 font-medium">{t("colSubject")}</th>
                        <th className="py-2 pr-2 text-right font-medium">{t("colComplaints")}</th>
                        <th className="py-2 text-right font-medium">{t("colPending")}</th>
                      </tr>
                    </thead>
                    <tbody className="tabular-nums">
                      {d.hotspots.slice(0, 12).map((h) => (
                        <tr key={`${h.villageCode}-${h.subCategoryCode}`} className="border-b border-slate-100 align-top">
                          <td className="py-2 pr-2">
                            <div className="font-medium text-slate-900">{pick(h.villageNameGu, h.villageNameEn)}</div>
                            <div className="text-xs text-slate-500">{h.talukaNameGu}</div>
                          </td>
                          <td className="py-2 pr-2">
                            <CategoryIcon code={h.categoryCode} className="mr-1 inline size-4 text-brand" />{pick(h.subCategoryNameGu, h.subCategoryNameEn)}
                            {h.p1 > 0 && <span className="ml-1 rounded bg-red-700 px-1.5 text-xs font-semibold text-white">P1×{h.p1}</span>}
                            <div className="text-xs text-slate-500">{t("colLast")}: {formatDate(h.lastAt, lang)}</div>
                          </td>
                          <td className="py-2 pr-2 text-right font-semibold">{h.complaints}</td>
                          <td className="py-2 text-right">{h.pending}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </Card>
          </div>

          <PendencyCard d={d} exportBtn={exportBtn} />
        </div>
      )}
    </div>
  );
}

// ------------------------------------------------------------------ pieces

function Card({ title, hint, action, children, className = "" }: {
  title: string; hint?: string; action?: React.ReactNode; children: React.ReactNode; className?: string;
}) {
  return (
    <section className={`rounded-xl bg-white p-4 shadow-sm ring-1 ring-slate-200 ${className}`}>
      <div className="mb-3 flex flex-wrap items-start gap-2">
        <div className="min-w-0 flex-1">
          <h2 className="text-lg font-semibold text-slate-900">{title}</h2>
          {hint && <p className="text-sm text-slate-600">{hint}</p>}
        </div>
        {action}
      </div>
      {children}
    </section>
  );
}

function FilterRow({ filters, setFilters, options, scoped }: {
  filters: Filters;
  setFilters: React.Dispatch<React.SetStateAction<Filters>>;
  options?: DashboardOptions;
  scoped: boolean;
}) {
  const { t, pick } = useI18n();
  const presets: { value: Preset; label: string }[] = [
    { value: 7, label: t("dashLast7") },
    { value: 30, label: t("dashLast30") },
    { value: 60, label: t("dashLast60") },
    { value: 90, label: t("dashLast90") },
    { value: "custom", label: t("dashCustom") },
  ];

  const select = "rounded-md border border-slate-300 bg-white px-3 py-2 text-sm text-slate-900";
  const hasFilter = filters.taluka || filters.branch || filters.category;

  return (
    <div className="flex flex-wrap items-end gap-3 rounded-xl bg-white p-3 shadow-sm ring-1 ring-slate-200">
      <label className="flex flex-col gap-1 text-sm text-slate-700">
        {t("dashPeriod")}
        <select
          className={select}
          value={String(filters.preset)}
          onChange={(e) => {
            const v = e.target.value === "custom" ? "custom" : (Number(e.target.value) as Exclude<Preset, "custom">);
            setFilters((f) => (v === "custom" ? { ...f, preset: v } : { ...f, preset: v, ...rangeFor(v) }));
          }}
        >
          {presets.map((p) => <option key={p.value} value={String(p.value)}>{p.label}</option>)}
        </select>
      </label>

      {filters.preset === "custom" && (
        <>
          <label className="flex flex-col gap-1 text-sm text-slate-700">
            {t("dashFrom")}
            <input type="date" className={select} value={filters.from} max={filters.to}
              onChange={(e) => e.target.value && setFilters((f) => ({ ...f, from: e.target.value }))} />
          </label>
          <label className="flex flex-col gap-1 text-sm text-slate-700">
            {t("dashTo")}
            <input type="date" className={select} value={filters.to} min={filters.from} max={todayIst()}
              onChange={(e) => e.target.value && setFilters((f) => ({ ...f, to: e.target.value }))} />
          </label>
        </>
      )}

      <label className="flex flex-col gap-1 text-sm text-slate-700">
        {t("dashTaluka")}
        <select className={select} value={filters.taluka} disabled={scoped}
          onChange={(e) => setFilters((f) => ({ ...f, taluka: e.target.value }))}>
          <option value="">{t("dashAllTalukas")}</option>
          {options?.talukas.map((o) => <option key={o.code} value={o.code}>{pick(o.nameGu, o.nameEn)}</option>)}
        </select>
      </label>

      <label className="flex flex-col gap-1 text-sm text-slate-700">
        {t("dashBranch")}
        <select className={`${select} max-w-[16rem]`} value={filters.branch}
          onChange={(e) => setFilters((f) => ({ ...f, branch: e.target.value }))}>
          <option value="">{t("dashAllBranches")}</option>
          {options?.branches.map((o) => <option key={o.code} value={o.code}>{pick(o.nameGu, o.nameEn)}</option>)}
        </select>
      </label>

      <label className="flex flex-col gap-1 text-sm text-slate-700">
        {t("dashCategory")}
        <select className={select} value={filters.category}
          onChange={(e) => setFilters((f) => ({ ...f, category: e.target.value }))}>
          <option value="">{t("dashAllCategories")}</option>
          {options?.categories.map((o) => (
            <option key={o.code} value={o.code}>{pick(o.nameGu, o.nameEn)}</option>
          ))}
        </select>
      </label>

      {hasFilter && (
        <button
          onClick={() => setFilters((f) => ({ ...f, taluka: "", branch: "", category: "" }))}
          className="rounded-md px-3 py-2 text-sm font-medium text-brand hover:bg-slate-100"
        >
          ✕ {t("dashClear")}
        </button>
      )}
      {scoped && <p className="w-full text-sm text-slate-600 sm:w-auto">{t("dashScoped")}</p>}
    </div>
  );
}

function KpiStrip({ k }: { k: Kpis }) {
  const { t } = useI18n();
  const within = k.withinSlaPct;
  // The headline's state, in words as well as colour (GIGW): 90%+ good, 75%+ watch, else poor.
  const tone = within == null ? "border-slate-300" : within >= 90 ? "border-green-600" : within >= 75 ? "border-amber-500" : "border-red-600";

  const tiles: { label: string; value: string; sub?: string; alert?: boolean }[] = [
    { label: t("kpiReceived"), value: String(k.received), sub: k.duplicates ? `${t("kpiDuplicates")} ${k.duplicates}` : undefined },
    { label: t("kpiPending"), value: String(k.pending), sub: k.pendingP1 ? `${t("kpiP1")} ${k.pendingP1}` : undefined },
    { label: t("kpiDisposed"), value: String(k.disposed) },
    { label: t("kpiOverdue"), value: String(k.overdueNow), alert: k.overdueNow > 0 },
    { label: t("kpiAvgDays"), value: k.avgDaysToDispose == null ? "–" : k.avgDaysToDispose.toFixed(1) },
    { label: t("kpiReopened"), value: pct(k.reopenedPct) },
    { label: t("kpiSatisfied"), value: pct(k.satisfactionPct), sub: k.feedbackCount ? `${k.feedbackCount} ${t("kpiFeedback")}` : undefined },
  ];

  return (
    <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-[minmax(15rem,1.3fr)_repeat(7,minmax(0,1fr))]">
      <div className={`rounded-xl border-l-8 bg-white p-4 shadow-sm ring-1 ring-slate-200 ${tone}`}>
        <div className="text-sm font-semibold text-slate-700">{t("kpiWithinSla")}</div>
        <div className="text-5xl font-bold leading-tight text-slate-900">{pct(within)}</div>
        <div className="text-xs text-slate-600">{t("kpiWithinSlaHint")}</div>
        <div className="mt-1 text-sm text-slate-700">{t("kpiDisposedOnTime")}: <b>{pct(k.disposedOnTimePct)}</b></div>
      </div>
      {tiles.map((tile) => (
        <div key={tile.label} className="rounded-xl bg-white p-3 shadow-sm ring-1 ring-slate-200">
          <div className="text-sm text-slate-600">{tile.label}</div>
          <div className={`text-2xl font-bold ${tile.alert ? "text-red-800" : "text-slate-900"}`}>
            {tile.alert && <span aria-hidden>⚠ </span>}{tile.value}
          </div>
          {tile.sub && <div className="text-xs text-slate-500">{tile.sub}</div>}
        </div>
      ))}
    </div>
  );
}

function AgeingChart({ buckets }: { buckets: AgeingBucket[] }) {
  const { t, pick } = useI18n();
  const data = buckets.map((b) => ({ ...b, label: pick(b.labelGu, b.labelEn) }));

  return (
    <>
      {/* Height includes the axis band, so the card never scrolls inside itself. */}
      <div className="h-[290px] w-full">
        <ResponsiveContainer width="100%" height="100%">
          <BarChart data={data} layout="vertical" margin={{ top: 4, right: 40, bottom: 4, left: 4 }} barCategoryGap={6}>
            <XAxis type="number" allowDecimals={false} tick={{ fill: ink.muted, fontSize: 12 }} axisLine={{ stroke: ink.axis }} tickLine={false} />
            <YAxis type="category" dataKey="label" width={190} tick={{ fill: ink.secondary, fontSize: 13 }} axisLine={{ stroke: ink.axis }} tickLine={false} />
            <Tooltip
              cursor={{ fill: "rgba(11,11,11,0.05)" }}
              content={({ active, payload }) => {
                if (!active || !payload?.length) return null;
                const b = payload[0].payload as AgeingBucket & { label: string };
                return (
                  <div className="rounded-md bg-white px-3 py-2 text-sm shadow ring-1 ring-slate-200">
                    <div className="font-medium">{b.label}</div>
                    <div>{t("colCount")}: <b>{b.count}</b></div>
                  </div>
                );
              }}
            />
            <Bar dataKey="count" radius={[0, 4, 4, 0]} maxBarSize={26} isAnimationActive={false}>
              {data.map((b) => <Cell key={b.key} fill={ageingColor[b.key] ?? status.neutral} />)}
              <LabelList dataKey="count" position="right" fill={ink.primary} fontSize={13} />
            </Bar>
          </BarChart>
        </ResponsiveContainer>
      </div>
      <details className="mt-2 text-sm">
        <summary className="cursor-pointer text-brand">{t("secTable")}</summary>
        <table className="mt-2 w-full">
          <tbody className="tabular-nums">
            {data.map((b) => (
              <tr key={b.key} className="border-b border-slate-100">
                <td className="py-1">{b.label}</td><td className="py-1 text-right">{b.count}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </details>
    </>
  );
}

function MatrixTable({ d }: { d: Dashboard }) {
  const { t, pick } = useI18n();
  const { talukas, categories, cells } = d.matrix;
  const byKey = useMemo(() => new Map(cells.map((c) => [`${c.talukaCode}|${c.categoryCode}`, c])), [cells]);
  const max = Math.max(0, ...cells.map((c) => c.total));

  return (
    <div className="overflow-x-auto">
      <table className="w-full min-w-[720px] border-separate border-spacing-[2px] text-sm">
        <thead>
          <tr>
            <th className="px-2 py-2 text-left font-medium text-slate-600">{t("colTaluka")}</th>
            {categories.map((c) => (
              <th key={c.code} className="px-1 py-2 text-center text-xs font-medium text-slate-600">
                <div className="flex justify-center text-brand"><CategoryIcon code={c.code} className="size-5" /></div>
                {pick(c.nameGu, c.nameEn)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className="tabular-nums">
          {talukas.map((tal) => (
            <tr key={tal.code}>
              <th className="whitespace-nowrap px-2 py-2 text-left font-semibold text-slate-800">{pick(tal.nameGu, tal.nameEn)}</th>
              {categories.map((cat) => {
                const cell = byKey.get(`${tal.code}|${cat.code}`);
                const step = cell ? seqStep(cell.total, max) : null;
                const label = cell && cell.total > 0
                  ? `${pick(tal.nameGu, tal.nameEn)} · ${pick(cat.nameGu, cat.nameEn)}: ${t("colComplaints")} ${cell.total}, ${t("colPending")} ${cell.pending}, ${t("colOverdue")} ${cell.overdue}`
                  : undefined;
                return (
                  <td
                    key={cat.code}
                    title={label}
                    className="h-14 rounded text-center"
                    style={step ? { background: step.fill, color: step.ink } : { background: "#f7f7f5", color: ink.muted }}
                  >
                    {cell && cell.total > 0 ? (
                      <div className="leading-tight">
                        <div className="text-base font-bold">{cell.total}</div>
                        <div className="text-xs">
                          {cell.pending}
                          {cell.overdue > 0 && (
                            <span className="ml-1 font-semibold" style={{ color: step && step.ink === "#ffffff" ? "#ffd7d7" : "#9b1c1c" }}>
                              ●{cell.overdue}
                            </span>
                          )}
                        </div>
                      </div>
                    ) : "·"}
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
      <ScaleLegend max={max} />
    </div>
  );
}

function ScaleLegend({ max }: { max: number }) {
  const { t } = useI18n();
  if (max <= 0) return null;
  return (
    <div className="mt-2 flex items-center gap-2 text-xs text-slate-600">
      <span>{t("colComplaints")}: 1</span>
      <div className="flex">
        {rampForLegend.map((c) => <span key={c} className="h-3 w-8" style={{ background: c }} />)}
      </div>
      <span>{max}</span>
    </div>
  );
}

function MapLegend() {
  const { t } = useI18n();
  return (
    <div className="mt-2 flex flex-wrap items-center gap-4 text-xs text-slate-600">
      <span className="flex items-center gap-1">
        <span className="inline-block h-3 w-3 rounded-full" style={{ background: rampForLegend[1] }} />
        <span className="inline-block h-4 w-4 rounded-full" style={{ background: rampForLegend[3] }} />
        <span className="inline-block h-5 w-5 rounded-full" style={{ background: rampForLegend[5] }} />
        {t("colComplaints")}
      </span>
      <span className="flex items-center gap-1">
        <span className="inline-block h-4 w-4 rounded-full border-[3px]" style={{ borderColor: status.critical, background: rampForLegend[2] }} />
        {t("colOverdue")}
      </span>
    </div>
  );
}

function PendencyCard({ d, exportBtn }: { d: Dashboard; exportBtn: (list: string) => React.ReactNode }) {
  const { t } = useI18n();
  const [by, setBy] = useState<"officer" | "branch">("officer");
  const rows = by === "officer" ? d.pendencyByOfficer : d.pendencyByBranch;

  const tab = (value: "officer" | "branch", label: string) => (
    <button
      onClick={() => setBy(value)}
      aria-pressed={by === value}
      className={`rounded-md px-3 py-1.5 text-sm font-medium ${by === value ? "bg-brand text-white" : "bg-slate-100 text-slate-800 hover:bg-slate-200"}`}
    >
      {label}
    </button>
  );

  return (
    <Card
      title={t("secPendency")}
      action={
        <div className="flex flex-wrap gap-2">
          {tab("officer", t("secByOfficer"))}
          {tab("branch", t("secByBranch"))}
          {exportBtn(by === "officer" ? "pendency-officer" : "pendency-branch")}
        </div>
      }
    >
      {rows.length === 0 ? <p className="text-slate-600">{t("dashNone")}</p> : <PendencyTable rows={rows} by={by} />}
    </Card>
  );
}

function PendencyTable({ rows, by }: { rows: PendencyRow[]; by: "officer" | "branch" }) {
  const { t, pick, lang } = useI18n();
  return (
    <div className="max-h-[460px] overflow-auto">
      <table className="w-full min-w-[640px] text-sm">
        <thead className="sticky top-0 bg-white">
          <tr className="border-b border-slate-200 text-left text-slate-600">
            <th className="py-2 pr-2 font-medium">{by === "officer" ? t("colOfficer") : t("colBranch")}</th>
            <th className="py-2 pr-2 text-right font-medium">{t("colPending")}</th>
            <th className="py-2 pr-2 text-right font-medium">{t("colOverdue")}</th>
            <th className="py-2 pr-2 text-right font-medium">{t("colDueToday")}</th>
            <th className="w-48 py-2 pr-2 font-medium">{t("colTimeUsed")}</th>
            <th className="py-2 font-medium">{t("colOldest")}</th>
          </tr>
        </thead>
        <tbody className="tabular-nums">
          {rows.map((r) => {
            const used = r.avgPercentUsed;
            const color = used >= 100 ? status.critical : used >= 80 ? status.serious : used >= 50 ? status.warning : status.good;
            return (
              <tr key={r.key} className="border-b border-slate-100">
                <td className="py-2 pr-2">
                  <div className="font-medium text-slate-900">{pick(r.nameGu, r.nameEn)}</div>
                  {by === "officer" && r.jurisdictionNameGu && <div className="text-xs text-slate-500">{r.jurisdictionNameGu}</div>}
                </td>
                <td className="py-2 pr-2 text-right font-semibold">{r.pending}</td>
                <td className={`py-2 pr-2 text-right ${r.overdue > 0 ? "font-semibold text-red-800" : ""}`}>{r.overdue}</td>
                <td className="py-2 pr-2 text-right">{r.dueToday}</td>
                <td className="py-2 pr-2">
                  <div className="flex items-center gap-2">
                    <div className="h-2 flex-1 rounded-full bg-slate-100">
                      <div className="h-2 rounded-full" style={{ width: `${Math.min(100, used)}%`, background: color }} />
                    </div>
                    <span className="w-12 text-right">{used}%</span>
                  </div>
                </td>
                <td className="py-2 text-slate-600">{formatDate(r.oldestCreatedAt, lang)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

function AiHealthPanel({ ai }: { ai: AiHealth }) {
  const { t } = useI18n();
  const total = ai.engines.reduce((s, e) => s + e.count, 0);
  const svc = ai.service;
  const parts: { key: string; label: string; state?: string; detail?: string }[] = svc
    ? [
        { key: "classifier", label: "Classifier", state: svc.classifier?.state, detail: svc.classifier?.engine },
        { key: "asr", label: "Speech (ASR)", state: svc.asr?.state, detail: svc.asr?.engines?.join(", ") },
        { key: "embeddings", label: "Duplicates", state: svc.embeddings?.state, detail: svc.embeddings?.engine },
        { key: "ocr", label: "OCR", state: svc.ocr?.state, detail: svc.ocr?.engine },
      ]
    : [];

  const tiles = [
    { label: t("aiAnalysed"), value: String(ai.analysed) },
    { label: t("aiAutoRoute"), value: pct(ai.autoRoutePct), hint: t("aiAutoRouteHint") },
    { label: t("aiConfidence"), value: ai.avgConfidence == null ? "–" : `${Math.round(ai.avgConfidence * 100)}%` },
    { label: t("aiTriage"), value: String(ai.triageBacklog) },
    { label: t("aiSafety"), value: String(ai.safetyOverrides) },
  ];

  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-5">
        {tiles.map((tile) => (
          <div key={tile.label} title={tile.hint}>
            <div className="text-xs text-slate-600">{tile.label}</div>
            <div className="text-xl font-bold text-slate-900">{tile.value}</div>
          </div>
        ))}
      </div>

      {total > 0 && (
        <div>
          <div className="mb-1 text-sm font-medium text-slate-700">{t("aiEngines")}</div>
          {/* Part-to-whole in one bar, 2px gaps between segments; the legend names every part. */}
          <div className="flex h-4 w-full gap-[2px] overflow-hidden rounded">
            {ai.engines.map((e) => (
              <div key={e.engine} title={`${tk(t, `eng_${e.engine}`, e.engine)}: ${e.count}`}
                style={{ width: `${(e.count / total) * 100}%`, background: engineColor[e.engine] ?? status.neutral }} />
            ))}
          </div>
          <div className="mt-2 flex flex-wrap gap-4 text-sm text-slate-700">
            {ai.engines.map((e) => (
              <span key={e.engine} className="flex items-center gap-1.5">
                <span className="inline-block h-3 w-3 rounded-sm" style={{ background: engineColor[e.engine] ?? status.neutral }} />
                {tk(t, `eng_${e.engine}`, e.engine)} <b className="tabular-nums">{e.count}</b>
                <span className="text-slate-500">({Math.round((e.count / total) * 100)}%)</span>
              </span>
            ))}
          </div>
        </div>
      )}

      <div>
        <div className="mb-1 text-sm font-medium text-slate-700">{t("aiService")}</div>
        {!svc ? (
          <p className="rounded-md bg-red-50 px-3 py-2 text-sm text-red-900"><TriangleAlert className="mr-1 inline size-4" aria-hidden />{t("aiServiceDown")}</p>
        ) : (
          <ul className="grid gap-1 text-sm sm:grid-cols-2">
            {parts.map((p) => (
              <li key={p.key} className="flex items-center gap-2">
                <span className={`shrink-0 whitespace-nowrap rounded px-1.5 py-0.5 text-xs font-semibold ${p.state === "live" ? "bg-green-100 text-green-900" : "bg-amber-100 text-amber-950"}`}>
                  {p.state === "live" ? `✓ ${t("aiLive")}` : `↺ ${t("aiFallback")}`}
                </span>
                <span className="text-slate-800">{p.label}</span>
                <span className="truncate text-xs text-slate-500">{p.detail}</span>
              </li>
            ))}
          </ul>
        )}
      </div>
    </div>
  );
}
