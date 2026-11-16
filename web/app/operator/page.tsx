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
import { ArrowRight, BadgeCheck, ClipboardPen, Link2, ListChecks, ScanLine, Send, Sparkles, UserRoundSearch } from "lucide-react";
import { PageHeader, Panel, ui } from "@/components/ui/Panel";

const CHANNELS = ["Operator", "Paper", "Phone", "Swagat"] as const;

export default function OperatorPage() {
  return (
    <AppShell roles={["Operator", "Admin", "Tdo", "Ddo"]}>
      {(officer) => (
        <>
          <OperatorHeader area={officer.jurisdictionNameGu} />
          <div className="grid gap-5 lg:grid-cols-2">
            <QuickEntry />
            <TriageQueue />
            <DemoPanel />
          </div>
        </>
      )}
    </AppShell>
  );
}

function OperatorHeader({ area }: { area: string }) {
  const { t, pick } = useI18n();
  return <PageHeader eyebrow={area} title={t("navOperator")}
    sub={pick("કાગળ, ફોન કે SWAGAT ની ફરિયાદ નોંધો, અને AI ને શંકા હોય તેવી ફરિયાદનો વિષય નક્કી કરો.", "File complaints from paper, phone or SWAGAT, and decide the subject where the AI was unsure.")} />;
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
    <Panel icon={ClipboardPen} title={t("quickEntry")} topLine>

      <form onSubmit={(e) => { e.preventDefault(); void submit(); }} className="space-y-4">
        <div className="rounded border-2 border-dashed border-slate-300 bg-slate-50 p-4">
          <label className="block text-sm">
            <span className="flex items-center gap-1.5 font-semibold text-slate-800"><ScanLine className="size-5 text-brand" aria-hidden />{t("scanLetter")}</span>
            <span className="block text-xs text-slate-500">{t("scanHint")}</span>
            <input
              type="file" accept="image/jpeg,image/png,image/webp"
              onChange={(e) => e.target.files?.[0] && void readScan(e.target.files[0])}
              className="mt-2 block w-full text-sm file:mr-3 file:min-h-11 file:rounded file:border file:border-slate-300 file:bg-white file:px-3 file:font-semibold file:text-brand"
            />
          </label>
          {scanNote && <p className={`${ui.alertWarn} mt-2`}>{scanNote}</p>}
        </div>

        <label className="block text-sm">
          <span className={ui.label}>{t("complaintText")}</span>
          <textarea required minLength={5} rows={4} value={text} onChange={(e) => setText(e.target.value)}
            className={ui.textarea} />
        </label>

        <div className="grid gap-4 sm:grid-cols-2">
          <label className="block text-sm">
            <span className={ui.label}>{t("citizenMobile")}</span>
            <input required inputMode="tel" pattern="[0-9+ \-]{10,15}" value={mobile} onChange={(e) => setMobile(e.target.value)}
              className={ui.input} />
          </label>
          <label className="block text-sm">
            <span className={ui.label}>{t("citizenName")}</span>
            <input value={name} onChange={(e) => setName(e.target.value)}
              className={ui.input} />
          </label>
        </div>

        <label className="block text-sm">
          <span className={ui.label}>{t("village")} <span className="text-xs text-amber-700">({t("sampleData")})</span></span>
          <select required value={village} onChange={(e) => setVillage(e.target.value)} className={ui.input}>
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
            <span className={ui.label}>{t("subject")}</span>
            <select value={sub} onChange={(e) => setSub(e.target.value)} className={ui.input}>
              <option value="">{t("letAiDecide")}</option>
              {subs.map((s) => <option key={s.code} value={s.code}>{pick(s.nameGu, s.nameEn)}</option>)}
            </select>
          </label>
          <label className="block text-sm">
            <span className={ui.label}>{t("channel")}</span>
            <select value={channel} onChange={(e) => setChannel(e.target.value as typeof channel)} className={ui.input}>
              {CHANNELS.map((c) => <option key={c} value={c}>{t(`ch_${c}` as MessageKey)}</option>)}
            </select>
          </label>
        </div>

        {channel === "Swagat" && (
          <label className="block text-sm">
            <span className={ui.label}>{t("swagatRef")}</span>
            <input value={swagatRef} onChange={(e) => setSwagatRef(e.target.value)} className={ui.input} />
          </label>
        )}

        {error && <p role="alert" className={ui.alertError}>{error}</p>}
        <button disabled={busy} className={`${ui.btnPrimary} min-h-12 w-full text-lg`}>
          {busy ? t("saving") : <><Send className="size-5" aria-hidden />{t("register")}</>}
        </button>
      </form>

      {created && <CreatedCard ticket={created} />}
    </Panel>
  );
}

function CreatedCard({ ticket }: { ticket: TicketDetail }) {
  const { t, pick } = useI18n();
  const p = ticket.aiPrediction;
  return (
    <div role="status" className="mt-5 rounded border border-emerald-200 border-l-4 border-l-emerald bg-emerald-50 p-4">
      <p className="font-bold text-emerald-900"><BadgeCheck className="mr-1 inline size-5" aria-hidden />{t("registered")}: <span className="num">{ticket.ticketNo}</span></p>
      <div className="mt-2 flex flex-wrap items-center gap-2 text-sm">
        <StatusBadge status={ticket.status} />
        <PriorityBadge priority={ticket.priority} />
        <span>{pick(ticket.subCategoryNameGu, ticket.labels.subCategoryNameEn)}</span>
        {ticket.branchNameGu && <span>→ {pick(ticket.branchNameGu, ticket.labels.branchNameEn)}</span>}
      </div>
      {/* Demo step 4: a second complaint about the same problem is linked, not duplicated. */}
      {ticket.duplicateOfTicketNo && (
        <p className="mt-2 rounded border border-sky-200 bg-sky-50 px-3 py-2 text-sm font-semibold text-sky-950">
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
    <Panel icon={Sparkles} title={t("triageTitle")} hint={t("triageHint")}
      action={triage.data ? <span className="num rounded-full bg-orange-50 px-3 py-1 text-sm font-bold text-saffron ring-1 ring-orange-200">{triage.data.length}</span> : undefined}>
      {error && <p role="alert" className={`${ui.alertError} mb-3`}>{error}</p>}
      {triage.data?.length === 0 && (
        <div className="rounded border border-slate-100 bg-slate-50 p-6 text-center">
          <BadgeCheck className="mx-auto size-8 text-emerald" aria-hidden />
          <p className="mt-2 text-slate-700">{t("triageEmpty")}</p>
        </div>
      )}

      <ul className="space-y-3">
        {triage.data?.map((x) => (
          <li key={x.id} className={`rounded border border-slate-200 border-l-4 p-4 ${x.citizenAskedReview ? "border-l-amber-500" : "border-l-saffron-bright"}`}>
            <div className="flex flex-wrap items-center gap-2">
              <span className="num text-sm font-bold text-brand">{x.ticketNo}</span>
              <PriorityBadge priority={x.priority} />
              <span className="text-sm text-slate-600">{pick(x.villageNameGu, x.labels.villageNameEn)} · {formatDateTime(x.createdAt, lang)}</span>
            </div>
            {x.citizenAskedReview && (
              <p className="mt-2 rounded border border-amber-200 bg-amber-50 px-2 py-1 text-sm font-medium text-amber-950"><UserRoundSearch className="mr-1 inline size-4" aria-hidden />{t("tq_citizenFlag")}</p>
            )}
            <TriageText id={x.id} />

            <div className="mt-2 flex flex-wrap gap-2">
              {(x.suggestions ?? []).map((s) => (
                <button
                  key={s.subCategoryCode} disabled={busy === x.id} onClick={() => void route(x.id, s.subCategoryCode)}
                  className="inline-flex min-h-11 items-center gap-1.5 rounded border border-blue-200 bg-blue-50 px-3 text-sm font-semibold text-brand hover:border-brand disabled:opacity-50"
                >
                  {s.nameGu} <span className="num rounded bg-white px-1.5 text-xs text-slate-600">{Math.round(s.confidence * 100)}%</span>
                </button>
              ))}
            </div>

            <div className="mt-2 flex gap-2">
              <select
                value={other[x.id] ?? ""} onChange={(e) => setOther({ ...other, [x.id]: e.target.value })}
                aria-label={t("orChoose")}
                className={`${ui.input} min-w-0 flex-1 text-sm`}
              >
                <option value="">{t("orChoose")}</option>
                {subs.map((s) => <option key={s.code} value={s.code}>{pick(s.nameGu, s.nameEn)}</option>)}
              </select>
              <button
                disabled={!other[x.id] || busy === x.id} onClick={() => void route(x.id, other[x.id])}
                className={`${ui.btnNavy} text-sm`}
              >
                {t("route")}
              </button>
            </div>
          </li>
        ))}
      </ul>
      <p className="mt-4 text-sm"><Link href="/officer" className="inline-flex items-center gap-1 font-semibold text-brand hover:underline"><ListChecks className="size-4" aria-hidden />{t("navQueue")} <ArrowRight className="size-4" aria-hidden /></Link></p>
    </Panel>
  );
}

/** The triage list carries no complaint text, so fetch it - the operator must read before choosing. */
function TriageText({ id }: { id: string }) {
  const d = useQuery({ queryKey: ["ticket", id], queryFn: () => api<TicketDetail>(`/api/tickets/${id}`) });
  return <p className="mt-2 text-base leading-relaxed text-slate-900">{d.data?.textOriginal ?? "…"}</p>;
}
