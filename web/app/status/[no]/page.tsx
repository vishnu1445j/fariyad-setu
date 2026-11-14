"use client";

// One ticket's public timeline. Same data as GET /api/tickets/{no}/status, which carries no
// personal data at all (TicketMapper.ToPublicStatus).

import Link from "next/link";
import { use } from "react";
import { useQuery } from "@tanstack/react-query";
import { ApiError } from "@/lib/api";
import type { PublicStatus } from "@/lib/citizen";
import { formatDate, formatDateTime } from "@/lib/format";
import { tk, useI18n } from "@/lib/i18n";
import { MapPin } from "lucide-react";

async function load(no: string): Promise<PublicStatus> {
  const res = await fetch(`/api/tickets/${encodeURIComponent(no)}/status`);
  if (!res.ok) {
    let message = res.statusText;
    try { message = (await res.json()).error ?? message; } catch { /* not JSON */ }
    throw new ApiError(res.status, message);
  }
  return res.json();
}

export default function StatusPage({ params }: { params: Promise<{ no: string }> }) {
  const { no } = use(params);
  const { t, lang } = useI18n();
  const q = useQuery({ queryKey: ["public-status", no], queryFn: () => load(no), refetchInterval: 30_000 });
  const s = q.data;

  return (
    <div className="space-y-4 p-5">
      <Link href="/status" className="text-sm text-brand">{t("c_back")}</Link>
      <h1 className="text-2xl font-bold text-slate-900">{t("s_title")}: {no}</h1>

      {q.isLoading && <p className="text-slate-600">{t("loading")}</p>}
      {q.isError && (
        <p className="rounded-lg bg-red-50 px-3 py-2 text-red-900 ring-1 ring-red-200">
          {q.error instanceof ApiError && q.error.status === 404 ? t("s_notFound") : (q.error as Error).message}
        </p>
      )}

      {s && (
        <>
          <section className="rounded-xl bg-white p-4 shadow-sm ring-1 ring-slate-200">
            <p className="text-xl font-semibold text-slate-900">{tk(t, `st_${s.status}`, s.statusGu)}</p>
            <p className="text-base text-slate-800">{s.categoryNameGu}{s.subCategoryNameGu ? ` → ${s.subCategoryNameGu}` : ""}</p>
            {s.villageNameGu && <p className="text-sm text-slate-600"><MapPin className="mr-1 inline size-4" aria-hidden />{s.villageNameGu}</p>}
            <dl className="mt-3 grid grid-cols-2 gap-2 text-sm">
              <div><dt className="text-slate-500">{t("s_filed")}</dt><dd>{formatDate(s.createdAt, lang)}</dd></div>
              {s.dueAt && <div><dt className="text-slate-500">{t("c_due")}</dt><dd>{formatDate(s.dueAt, lang)}</dd></div>}
              {s.resolvedAt && <div><dt className="text-slate-500">{t("s_resolved")}</dt><dd>{formatDate(s.resolvedAt, lang)}</dd></div>}
            </dl>
          </section>

          <ol className="relative space-y-4 border-l-2 border-brand/30 pl-5">
            {s.timeline.map((e, i) => (
              <li key={i}>
                <span className="absolute -left-[7px] mt-1.5 h-3 w-3 rounded-full bg-brand" aria-hidden />
                <p className="text-sm text-slate-500">{formatDateTime(e.at, lang)}</p>
                <p className="text-base text-slate-900">{e.note ?? tk(t, `ev_${e.type}`, e.type)}</p>
              </li>
            ))}
          </ol>
          <p className="text-sm text-slate-600">{t("s_noPersonal")}</p>
        </>
      )}
    </div>
  );
}
