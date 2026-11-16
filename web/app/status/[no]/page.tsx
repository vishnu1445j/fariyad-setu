"use client";

// One ticket's public timeline. Same data as GET /api/tickets/{no}/status, which carries no
// personal data at all (TicketMapper.ToPublicStatus). Styled after the reference design, with
// the four-step progress line and deadline countdown the team build spec asks for.

import Link from "next/link";
import { use } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, CalendarCheck, CalendarClock, CalendarPlus, Check, MapPin, ShieldCheck } from "lucide-react";
import { CategoryBadge } from "@/components/CategoryIcon";
import { StatusBadge } from "@/components/Badges";
import { ApiError } from "@/lib/api";
import type { PublicStatus } from "@/lib/citizen";
import { formatDate, formatDateTime } from "@/lib/format";
import { tk, useI18n } from "@/lib/i18n";
import type { TicketStatus } from "@/lib/types";

async function load(no: string): Promise<PublicStatus> {
  const res = await fetch(`/api/tickets/${encodeURIComponent(no)}/status`);
  if (!res.ok) {
    let message = res.statusText;
    try { message = (await res.json()).error ?? message; } catch { /* not JSON */ }
    throw new ApiError(res.status, message);
  }
  return res.json();
}

/** Where a status sits on the citizen's four-step line. */
function stepOf(status: string): number {
  if (["Resolved", "Closed"].includes(status)) return 3;
  if (["InProgress", "WaitingForCitizen", "Forwarded"].includes(status)) return 2;
  if (["Assigned", "Reopened"].includes(status)) return 1;
  return 0;   // New, Triage
}

export default function StatusPage({ params }: { params: Promise<{ no: string }> }) {
  const { no } = use(params);
  const { t, lang, pick } = useI18n();
  const q = useQuery({ queryKey: ["public-status", no], queryFn: () => load(no), refetchInterval: 30_000 });
  const s = q.data;

  const steps = [pick("નોંધાઈ", "Filed"), pick("સોંપાઈ", "Assigned"), pick("કામ ચાલુ", "In progress"), pick("ઉકેલાઈ", "Resolved")];
  const current = s ? stepOf(s.status) : 0;
  const done = s ? ["Resolved", "Closed"].includes(s.status) : false;
  // Whole days to the deadline, counted on the calendar (the SLA itself counts working days).
  const daysLeft = s?.dueAt && !done ? Math.ceil((new Date(s.dueAt).getTime() - Date.now()) / 86_400_000) : null;

  return (
    <div className="flex flex-1 flex-col gap-4 p-4">
      <Link href="/status" className="inline-flex min-h-11 items-center gap-1.5 text-sm font-semibold text-brand"><ArrowLeft className="size-4" aria-hidden />{t("c_back")}</Link>

      {q.isLoading && <p className="text-slate-600">{t("loading")}</p>}
      {q.isError && (
        <p className="rounded border border-red-200 bg-red-50 px-3 py-2 text-red-900">
          {q.error instanceof ApiError && q.error.status === 404 ? t("s_notFound") : (q.error as Error).message}
        </p>
      )}

      {s && (
        <>
          <section className="overflow-hidden rounded border border-slate-200 bg-white shadow-sm">
            <div className="h-1.5 bg-[linear-gradient(90deg,#001f41,#e65100)]" aria-hidden />
            <div className="space-y-4 p-5">
              <div className="flex items-start gap-3">
                <CategoryBadge code={null} />
                <div className="min-w-0 flex-1">
                  <p className="text-xs font-bold text-saffron">{t("s_title")}</p>
                  <h1 className="num text-2xl font-bold text-brand">{no}</h1>
                  <p className="text-base font-semibold text-slate-900">{s.categoryNameGu}{s.subCategoryNameGu ? ` → ${s.subCategoryNameGu}` : ""}</p>
                  {s.villageNameGu && <p className="text-sm text-slate-600"><MapPin className="mr-1 inline size-4" aria-hidden />{s.villageNameGu}</p>}
                </div>
              </div>
              <StatusBadge status={s.status as TicketStatus} />

              {/* four steps: filed, assigned, in progress, resolved */}
              <ol className="grid grid-cols-4 gap-1" aria-label={pick("પ્રગતિ", "Progress")}>
                {steps.map((label, i) => (
                  <li key={label} className="text-center" aria-current={i === current ? "step" : undefined}>
                    <span className={`mx-auto grid size-8 place-items-center rounded-full text-sm font-bold ${
                      i < current || (i === current && done) ? "bg-emerald text-white" : i === current ? "bg-saffron-bright text-white" : "bg-slate-200 text-slate-600"}`}>
                      {i < current || (i === current && done) ? <Check className="size-4" aria-hidden /> : i + 1}
                    </span>
                    <span className={`mt-1 block text-xs ${i <= current ? "font-semibold text-slate-900" : "text-slate-500"}`}>{label}</span>
                  </li>
                ))}
              </ol>
              <div className="h-1.5 overflow-hidden rounded-full bg-slate-100" aria-hidden>
                <div className={`h-full ${done ? "bg-emerald" : "bg-saffron-bright"}`} style={{ width: `${(current / 3) * 100}%` }} />
              </div>

              <dl className="grid grid-cols-2 gap-2 text-sm">
                <div className="rounded border border-slate-100 bg-slate-50 p-2.5">
                  <dt className="flex items-center gap-1 text-slate-600"><CalendarPlus className="size-4" aria-hidden />{t("s_filed")}</dt>
                  <dd className="num font-semibold">{formatDate(s.createdAt, lang)}</dd>
                </div>
                {s.resolvedAt ? (
                  <div className="rounded border border-emerald-200 bg-emerald-50 p-2.5">
                    <dt className="flex items-center gap-1 text-emerald-800"><CalendarCheck className="size-4" aria-hidden />{t("s_resolved")}</dt>
                    <dd className="num font-semibold text-emerald-900">{formatDate(s.resolvedAt, lang)}</dd>
                  </div>
                ) : s.dueAt && (
                  <div className={`rounded border p-2.5 ${daysLeft != null && daysLeft < 0 ? "border-red-200 bg-red-50" : "border-amber-200 bg-amber-50"}`}>
                    <dt className="flex items-center gap-1 text-slate-700"><CalendarClock className="size-4" aria-hidden />{t("c_due")}</dt>
                    <dd className="num font-semibold">{formatDate(s.dueAt, lang)}</dd>
                    {daysLeft != null && (
                      <dd className={`text-xs font-semibold ${daysLeft < 0 ? "text-red-800" : "text-amber-900"}`}>
                        {daysLeft < 0 ? pick(`${-daysLeft} દિવસ મોડું`, `${-daysLeft} days late`) : daysLeft === 0 ? pick("આજે", "Today") : pick(`${daysLeft} દિવસ બાકી`, `${daysLeft} days left`)}
                      </dd>
                    )}
                  </div>
                )}
              </dl>
            </div>
          </section>

          <section className="rounded border border-slate-200 bg-white p-5 shadow-sm">
            <h2 className="mb-3 text-lg font-bold text-slate-900">{pick("અત્યાર સુધી શું થયું", "What has happened")}</h2>
            <ol className="relative space-y-4 border-l-2 border-slate-200 pl-5">
              {s.timeline.map((e, i) => (
                <li key={i} className="relative">
                  <span className={`absolute -left-[27px] top-1.5 size-3 rounded-full ring-4 ring-white ${i === s.timeline.length - 1 ? "bg-saffron-bright" : "bg-brand"}`} aria-hidden />
                  <p className="num text-xs text-slate-500">{formatDateTime(e.at, lang)}</p>
                  <p className="text-base text-slate-900">{e.note ?? tk(t, `ev_${e.type}`, e.type)}</p>
                </li>
              ))}
            </ol>
          </section>
          <p className="flex gap-2 text-sm text-slate-600"><ShieldCheck className="mt-0.5 size-4 shrink-0 text-emerald-700" aria-hidden />{t("s_noPersonal")}</p>
        </>
      )}
    </div>
  );
}
