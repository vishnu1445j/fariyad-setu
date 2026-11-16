"use client";

// The DDO's audit log (team build spec, section 6): sign-ins, locked accounts, password and
// account changes, merged with the key complaint actions (re-route, status change,
// escalation, resolution, reopening). Newest first. Both sources are append-only in the
// database, so nobody can quietly rewrite who did what.

import Link from "next/link";
import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { FileText, KeyRound, ShieldAlert, UserRound } from "lucide-react";
import { AppShell } from "@/components/AppShell";
import { api } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import { tk, useI18n } from "@/lib/i18n";
import { PageHeader } from "@/components/ui/Panel";

interface AuditRow { at: string; kind: "account" | "ticket"; action: string; actor: string | null; target: string | null; ticketNo: string | null; detail: string | null }

const WARN = new Set(["login_failed", "login_locked", "account_locked", "Escalated", "Reopened"]);

export default function AuditPage() {
  return <AppShell roles={["Ddo", "Admin"]}>{() => <Audit />}</AppShell>;
}

function Audit() {
  const { t, lang, pick } = useI18n();
  const [filter, setFilter] = useState<"all" | "account" | "ticket">("all");
  const q = useQuery({ queryKey: ["audit"], queryFn: () => api<AuditRow[]>("/api/admin/audit?limit=300"), refetchInterval: 30_000 });
  const rows = useMemo(() => (q.data ?? []).filter((r) => filter === "all" || r.kind === filter), [q.data, filter]);

  // Unknown actions (added later on the API) show their raw name rather than crashing.
  const label = (r: AuditRow) => tk(t, `au_${r.action}`, r.action);

  return (
    <div className="space-y-5">
      <PageHeader eyebrow={pick("જિલ્લા વિકાસ અધિકારીની કચેરી", "District Development Office")} title={t("au_title")} sub={t("au_intro")} />
      <div className="flex flex-wrap gap-2" role="group" aria-label={t("au_title")}>
        {(["all", "account", "ticket"] as const).map((f) => (
          <button key={f} onClick={() => setFilter(f)} aria-pressed={filter === f}
            className={`min-h-11 rounded px-4 text-sm font-semibold ring-1 ${filter === f ? "bg-brand text-white ring-brand" : "bg-white text-slate-800 ring-slate-300 hover:ring-brand"}`}>
            {t(f === "all" ? "au_all" : f === "account" ? "au_accounts" : "au_tickets")}
          </button>
        ))}
      </div>
      {q.isLoading && <p className="text-slate-600">{t("loading")}</p>}
      <div className="overflow-x-auto rounded border border-slate-200 bg-white shadow-[0_1px_3px_0_rgba(15,52,96,0.05)]">
        <table className="w-full min-w-[44rem] text-left text-sm">
          <thead className="border-b border-slate-200 bg-brand-dark text-white">
            <tr>
              <th className="px-3 py-2">{t("au_when")}</th>
              <th className="px-3 py-2">{t("au_what")}</th>
              <th className="px-3 py-2">{t("au_who")}</th>
              <th className="px-3 py-2">{t("au_on")}</th>
              <th className="px-3 py-2">{t("au_detail")}</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {rows.map((r, i) => {
              const Icon = r.kind === "ticket" ? FileText : r.action.startsWith("login") || r.action === "account_locked" ? KeyRound : UserRound;
              const warn = WARN.has(r.action);
              return (
                <tr key={i} className={warn ? "bg-red-50/50" : ""}>
                  <td className="whitespace-nowrap px-3 py-2 text-slate-600">{formatDateTime(r.at, lang)}</td>
                  <td className="px-3 py-2">
                    <span className="inline-flex items-center gap-1.5 font-medium">
                      {warn ? <ShieldAlert className="size-4 text-red-700" aria-hidden /> : <Icon className="size-4 text-brand" aria-hidden />}
                      {label(r)}
                    </span>
                  </td>
                  <td className="px-3 py-2 font-mono text-xs">{r.actor ?? "-"}</td>
                  <td className="px-3 py-2">
                    {r.ticketNo
                      ? <Link href={`/status/${r.ticketNo}`} className="font-mono text-xs text-brand underline">{r.ticketNo}</Link>
                      : <span className="font-mono text-xs">{r.target ?? "-"}</span>}
                    {r.ticketNo && r.target && <span className="block text-xs text-slate-500">{r.target}</span>}
                  </td>
                  <td className="px-3 py-2 text-slate-700">{r.detail ?? ""}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </div>
  );
}
