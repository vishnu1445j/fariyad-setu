"use client";

// Screen 3 of CLAUDE.md section 8: the operator console. Paper letters, phone calls and
// SWAGAT entries become tickets here; a scanned letter fills the text in; and complaints the
// AI was not sure about wait in the triage queue with its top 3 guesses.

import Link from "next/link";
import { useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { PriorityBadge, StatusBadge } from "@/components/Badges";
import { DemoPanel } from "@/components/DemoPanel";
import { api, ApiError, post } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import { useI18n, type MessageKey } from "@/lib/i18n";
import { useTicketPings } from "@/lib/live";
import type { SubCategory, TicketDetail, TicketListItem, Transcript, Village } from "@/lib/types";
import { BadgeCheck, Link2, ScanLine, UserRoundSearch } from "lucide-react";

const CHANNELS = ["Operator", "Paper", "Phone", "Swagat"] as const;

export default function OperatorPage() {
  return (
    <AppShell roles={["Operator", "Admin", "Tdo", "Ddo"]}>
      {() => (
        <div className="grid gap-6 lg:grid-cols-2">
          <QuickEntry />
          <TriageQueue />
          <DemoPanel />
        </div>
      )}
    </AppShell>
  );
}

function useMasters() {
  const villages = useQuery({ queryKey: ["villages"], queryFn: () => api<Village[]>("/api/masters/villages"), staleTime: Infinity });
  const subs = useQuery({ queryKey: ["subcategories"], queryFn: () => api<SubCategory[]>("/api/masters/sub-categories"), staleTime: Infinity });
  return { villages: villages.data ?? [], subs: subs.data ?? [] };
}

function QuickEntry() {
  const { t, pick } = useI18n();
  const queryClient = useQueryClient();
  const { villages, subs } = useMasters();

  const [text, setText] = useState("");
  const [mobile, setMobile] = useState("");
  const [name, setName] = useState("");
  const [village, setVillage] = useState("");
  const [sub, setSub] = useState("");
  const [channel, setChannel] = useState<(typeof CHANNELS)[number]>("Paper");
  const [swagatRef, setSwagatRef] = useState("");
  const [scan, setScan] = useState<File | null>(null);
  const [scanNote, setScanNote] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [created, setCreated] = useState<TicketDetail | null>(null);

  // Villages grouped by taluka, so a clerk finds theirs without scrolling 24 rows.
  const byTaluka = useMemo(() => {
    const groups = new Map<string, Village[]>();
    for (const v of villages) {
      const key = v.talukaNameGu ?? "";
      groups.set(key, [...(groups.get(key) ?? []), v]);
    }
    return [...groups.entries()];
  }, [villages]);

  async function readScan(file: File) {
    setScan(file);
    setScanNote(null);
    setError(null);
    const form = new FormData();
    form.append("image", file);
    try {
      const r = await post<Transcript>("/api/ocr", form);
      setText(r.textGu);
      setChannel("Paper");
      if (r.isDemo) setScanNote(t("scanDemo"));
    } catch (e) {
      setScanNote(e instanceof ApiError ? e.message : String(e));
    }
  }

  async function submit() {
    setBusy(true);
    setError(null);
    try {
      const ticket = await post<TicketDetail>("/api/tickets", {
        text, mobile, citizenNameGu: name || undefined, villageCode: village || undefined,
        subCategoryCode: sub || undefined, channel, swagatRef: swagatRef || undefined,
      });
      // Keep the paper with the ticket, so the officer can see the original letter.
      if (scan) {
        const form = new FormData();
        form.append("file", scan);
        form.append("kind", "Scan");
        await post(`/api/tickets/${ticket.id}/attachments`, form).catch(() => undefined);
      }
      setCreated(ticket);
      setText(""); setMobile(""); setName(""); setSub(""); setSwagatRef(""); setScan(null); setScanNote(null);
      void queryClient.invalidateQueries({ queryKey: ["triage"] });
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="rounded-xl bg-white p-5 ring-1 ring-slate-200">
      <h1 className="mb-4 text-2xl font-bold">{t("quickEntry")}</h1>

      <form onSubmit={(e) => { e.preventDefault(); void submit(); }} className="space-y-4">
        <div className="rounded-lg border-2 border-dashed border-slate-300 p-3">
          <label className="block text-sm">
            <span className="flex items-center gap-1.5 font-medium"><ScanLine className="size-4" aria-hidden />{t("scanLetter")}</span>
            <span className="block text-xs text-slate-500">{t("scanHint")}</span>
            <input
              type="file" accept="image/jpeg,image/png,image/webp"
              onChange={(e) => e.target.files?.[0] && void readScan(e.target.files[0])}
              className="mt-2 block w-full text-sm file:mr-3 file:rounded-md file:border-0 file:bg-slate-100 file:px-3 file:py-2"
            />
          </label>
          {scanNote && <p className="mt-2 rounded bg-amber-50 p-2 text-xs text-amber-900">{scanNote}</p>}
        </div>

        <label className="block text-sm">
          <span className="mb-1 block font-medium">{t("complaintText")}</span>
          <textarea required minLength={5} rows={4} value={text} onChange={(e) => setText(e.target.value)}
            className="w-full rounded-md border border-slate-300 px-3 py-2 text-base" />
        </label>

        <div className="grid gap-4 sm:grid-cols-2">
          <label className="block text-sm">
            <span className="mb-1 block font-medium">{t("citizenMobile")}</span>
            <input required inputMode="tel" pattern="[0-9+ \-]{10,15}" value={mobile} onChange={(e) => setMobile(e.target.value)}
              className="w-full rounded-md border border-slate-300 px-3 py-2 text-base" />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block font-medium">{t("citizenName")}</span>
            <input value={name} onChange={(e) => setName(e.target.value)}
              className="w-full rounded-md border border-slate-300 px-3 py-2 text-base" />
          </label>
        </div>

        <label className="block text-sm">
          <span className="mb-1 block font-medium">{t("village")} <span className="text-xs text-amber-700">({t("sampleData")})</span></span>
          <select required value={village} onChange={(e) => setVillage(e.target.value)} className="w-full rounded-md border border-slate-300 px-3 py-2">
            <option value="">{t("chooseVillage")}</option>
            {byTaluka.map(([taluka, vs]) => (
              <optgroup key={taluka} label={taluka}>
                {vs.map((v) => <option key={v.code} value={v.code}>{pick(v.nameGu, v.nameEn)}</option>)}
              </optgroup>
            ))}
          </select>
        </label>

        <div className="grid gap-4 sm:grid-cols-2">
          <label className="block text-sm">
            <span className="mb-1 block font-medium">{t("subject")}</span>
            <select value={sub} onChange={(e) => setSub(e.target.value)} className="w-full rounded-md border border-slate-300 px-3 py-2">
              <option value="">{t("letAiDecide")}</option>
              {subs.map((s) => <option key={s.code} value={s.code}>{pick(s.nameGu, s.nameEn)}</option>)}
            </select>
          </label>
          <label className="block text-sm">
            <span className="mb-1 block font-medium">{t("channel")}</span>
            <select value={channel} onChange={(e) => setChannel(e.target.value as typeof channel)} className="w-full rounded-md border border-slate-300 px-3 py-2">
              {CHANNELS.map((c) => <option key={c} value={c}>{t(`ch_${c}` as MessageKey)}</option>)}
            </select>
          </label>
        </div>

        {channel === "Swagat" && (
          <label className="block text-sm">
            <span className="mb-1 block font-medium">{t("swagatRef")}</span>
            <input value={swagatRef} onChange={(e) => setSwagatRef(e.target.value)} className="w-full rounded-md border border-slate-300 px-3 py-2" />
          </label>
        )}

        {error && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{error}</p>}
        <button disabled={busy} className="w-full rounded-md bg-brand px-4 py-3 text-lg font-semibold text-white hover:bg-brand-dark disabled:opacity-50">
          {busy ? t("saving") : t("register")}
        </button>
      </form>

      {created && <CreatedCard ticket={created} />}
    </section>
  );
}

function CreatedCard({ ticket }: { ticket: TicketDetail }) {
  const { t, pick } = useI18n();
  const p = ticket.aiPrediction;
  return (
    <div role="status" className="mt-5 rounded-lg bg-green-50 p-4 ring-1 ring-green-200">
      <p className="font-semibold text-green-900"><BadgeCheck className="mr-1 inline size-5" aria-hidden />{t("registered")}: <span className="font-mono">{ticket.ticketNo}</span></p>
      <div className="mt-2 flex flex-wrap items-center gap-2 text-sm">
        <StatusBadge status={ticket.status} />
        <PriorityBadge priority={ticket.priority} />
        <span>{pick(ticket.subCategoryNameGu, ticket.labels.subCategoryNameEn)}</span>
        {ticket.branchNameGu && <span>→ {pick(ticket.branchNameGu, ticket.labels.branchNameEn)}</span>}
      </div>
      {/* Demo step 4: a second complaint about the same problem is linked, not duplicated. */}
      {ticket.duplicateOfTicketNo && (
        <p className="mt-2 rounded-md bg-sky-100 px-3 py-2 text-sm font-semibold text-sky-950">
          <Link2 className="mr-1 inline size-4" aria-hidden />{t("duplicateOf")} <span className="font-mono">{ticket.duplicateOfTicketNo}</span>
        </p>
      )}
      {p && <p className="mt-1 text-xs text-slate-600">{t("engine")}: {p.engine} · {t("confidence")} {Math.round(p.confidence * 100)}%</p>}
    </div>
  );
}

function TriageQueue() {
  const { t, pick, lang } = useI18n();
  const queryClient = useQueryClient();
  const { subs } = useMasters();
  const triage = useQuery({ queryKey: ["triage"], queryFn: () => api<TicketListItem[]>("/api/triage") });
  const [busy, setBusy] = useState<string | null>(null);
  const [other, setOther] = useState<Record<string, string>>({});
  const [error, setError] = useState<string | null>(null);

  useTicketPings(() => void queryClient.invalidateQueries({ queryKey: ["triage"] }));

  async function route(ticketId: string, subCategoryCode: string) {
    setBusy(ticketId);
    setError(null);
    try {
      await post("/api/triage", { ticketId, subCategoryCode });
      await queryClient.invalidateQueries({ queryKey: ["triage"] });
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e));
    } finally {
      setBusy(null);
    }
  }

  return (
    <section className="rounded-xl bg-white p-5 ring-1 ring-slate-200">
      <h2 className="text-2xl font-bold">{t("triageTitle")}</h2>
      <p className="mb-4 text-sm text-slate-600">{t("triageHint")}</p>
      {error && <p role="alert" className="mb-3 rounded-md bg-red-50 p-2 text-sm text-red-800">{error}</p>}
      {triage.data?.length === 0 && <p className="rounded-lg bg-slate-50 p-6 text-center text-slate-600">{t("triageEmpty")}</p>}

      <ul className="space-y-3">
        {triage.data?.map((x) => (
          <li key={x.id} className="rounded-lg border border-slate-200 p-3">
            <div className="flex flex-wrap items-center gap-2">
              <span className="font-mono text-sm font-semibold">{x.ticketNo}</span>
              <PriorityBadge priority={x.priority} />
              <span className="text-sm text-slate-600">{pick(x.villageNameGu, x.labels.villageNameEn)} · {formatDateTime(x.createdAt, lang)}</span>
            </div>
            {x.citizenAskedReview && (
              <p className="mt-2 rounded-md bg-amber-50 px-2 py-1 text-sm font-medium text-amber-950 ring-1 ring-amber-200"><UserRoundSearch className="mr-1 inline size-4" aria-hidden />{t("tq_citizenFlag")}</p>
            )}
            <TriageText id={x.id} />

            <div className="mt-2 flex flex-wrap gap-2">
              {(x.suggestions ?? []).map((s) => (
                <button
                  key={s.subCategoryCode} disabled={busy === x.id} onClick={() => void route(x.id, s.subCategoryCode)}
                  className="rounded-md bg-brand/10 px-3 py-2 text-sm font-medium text-brand-dark hover:bg-brand/20 disabled:opacity-50"
                >
                  {s.nameGu} <span className="text-xs text-slate-500">{Math.round(s.confidence * 100)}%</span>
                </button>
              ))}
            </div>

            <div className="mt-2 flex gap-2">
              <select
                value={other[x.id] ?? ""} onChange={(e) => setOther({ ...other, [x.id]: e.target.value })}
                aria-label={t("orChoose")}
                className="min-w-0 flex-1 rounded-md border border-slate-300 px-2 py-2 text-sm"
              >
                <option value="">{t("orChoose")}</option>
                {subs.map((s) => <option key={s.code} value={s.code}>{pick(s.nameGu, s.nameEn)}</option>)}
              </select>
              <button
                disabled={!other[x.id] || busy === x.id} onClick={() => void route(x.id, other[x.id])}
                className="rounded-md bg-brand px-4 py-2 text-sm font-semibold text-white disabled:opacity-40"
              >
                {t("route")}
              </button>
            </div>
          </li>
        ))}
      </ul>
      <p className="mt-4 text-sm"><Link href="/officer" className="text-brand hover:underline">{t("navQueue")} →</Link></p>
    </section>
  );
}

/** The triage list carries no complaint text, so fetch it - the operator must read before choosing. */
function TriageText({ id }: { id: string }) {
  const d = useQuery({ queryKey: ["ticket", id], queryFn: () => api<TicketDetail>(`/api/tickets/${id}`) });
  return <p className="mt-2 text-base">{d.data?.textOriginal ?? "…"}</p>;
}
