"use client";

// The system health page (PROMPTS.md Step 10): api / db / ai / chat / ASR / LLM / push / SMS,
// each live or on its fallback. Public on purpose - it is what you open first when the demo
// misbehaves, before signing in to anything. It shows engine names and states only, never a
// key or a personal detail (see /health in api/FariyadSetu.Api/Program.cs).

import { useQuery } from "@tanstack/react-query";
import { useI18n, type MessageKey } from "@/lib/i18n";
import { formatDateTime } from "@/lib/format";
import { Activity, Clock, ServerCog, TriangleAlert } from "lucide-react";
import { PortalFooter, PortalHeader, UtilityBar } from "@/components/portal/PortalChrome";

interface Part { state?: string; status?: string; engine?: string; engines?: string[]; model?: string; note?: string | null }

interface Health {
  status: string;
  version?: string;
  db: Part;
  demoMode: boolean;
  jobs: string;
  ai: { status?: string; note?: string; classifier?: Part; embeddings?: Part; asr?: Part; ocr?: Part };
  chat: Part;
  push: Part;
  sms: Part;
  otp: Part;
  time: string;
}

type State = "live" | "fallback" | "down" | "off";

const tone: Record<State, string> = {
  live: "bg-emerald-50 text-emerald-800 ring-emerald-600/30",
  fallback: "bg-amber-100 text-amber-950 ring-amber-600/40",
  down: "bg-red-100 text-red-900 ring-red-600/40",
  off: "bg-slate-100 text-slate-700 ring-slate-400/40",
};
const icon: Record<State, string> = { live: "✓", fallback: "↺", down: "✕", off: "–" };

function stateOf(p: Part | undefined): State {
  const s = (p?.state ?? p?.status ?? "").toLowerCase();
  if (s === "live" || s === "ok" || s === "up") return "live";
  if (s === "fallback" || s === "demo") return "fallback";
  if (s === "off") return "off";
  return "down";
}

async function load(): Promise<Health> {
  const res = await fetch("/health", { cache: "no-store" });
  if (!res.ok) throw new Error(`${res.status}`);
  return res.json();
}

export default function SystemPage() {
  const { t, lang } = useI18n();
  const q = useQuery({ queryKey: ["health"], queryFn: load, refetchInterval: 15_000, retry: false });
  const h = q.data;
  const aiDown = h && (h.ai.status === "down" || !h.ai.classifier);

  const rows: { key: MessageKey; part?: Part; state: State; detail?: string }[] = h
    ? [
        { key: "h_api", state: q.isError ? "down" : "live", detail: h.version ? `v${h.version}` : undefined },
        { key: "h_db", part: h.db, state: stateOf(h.db) },
        { key: "h_ai", state: aiDown ? "down" : "live", detail: aiDown ? h.ai.note : undefined },
        { key: "h_llm", part: h.ai.classifier, state: aiDown ? "down" : stateOf(h.ai.classifier) },
        { key: "h_asr", part: h.ai.asr, state: aiDown ? "down" : stateOf(h.ai.asr), detail: h.ai.asr?.engines?.join(", ") },
        { key: "h_dup", part: h.ai.embeddings, state: aiDown ? "down" : stateOf(h.ai.embeddings) },
        { key: "h_ocr", part: h.ai.ocr, state: aiDown ? "down" : stateOf(h.ai.ocr) },
        { key: "h_chat", part: h.chat, state: stateOf(h.chat) },
        { key: "h_push", part: h.push, state: stateOf(h.push) },
        { key: "h_sms", part: h.sms, state: stateOf(h.sms) },
        { key: "h_otp", part: h.otp, state: stateOf(h.otp) },
        { key: "h_jobs", state: "live", detail: h.jobs },
      ]
    : [];

  const label: Record<State, MessageKey> = { live: "h_live", fallback: "h_fallback", down: "h_down", off: "h_off" };

  const live = rows.filter((r) => r.state === "live").length;

  return (
    <div className="min-h-screen bg-surface">
      <UtilityBar />
      <PortalHeader />
      <main className="mx-auto max-w-4xl space-y-5 px-4 py-8">
        <div className="flex flex-wrap items-end gap-3">
          <div>
            <p className="text-xs font-bold uppercase tracking-wide text-saffron">{t("appName")}</p>
            <h1 className="mt-0.5 flex items-center gap-2 text-3xl font-bold text-brand"><ServerCog className="size-7" aria-hidden />{t("h_title")}</h1>
            <p className="mt-1 text-slate-700">{t("h_intro")}</p>
          </div>
          {h && (
            <span className="num ml-auto inline-flex items-center gap-1.5 rounded-full border border-emerald-200 bg-emerald-50 px-3 py-1 text-sm font-bold text-emerald-800">
              <Activity className="size-4" aria-hidden /> {live} / {rows.length} {t("h_live")}
            </span>
          )}
        </div>

        {q.isError && !h && (
          <p className="flex items-center gap-2 rounded border border-red-200 bg-red-50 px-4 py-3 font-medium text-red-900"><TriangleAlert className="size-5" aria-hidden /> {t("h_unreachable")}</p>
        )}
        {q.isLoading && <p className="text-slate-600">{t("loading")}</p>}

        {h?.demoMode && (
          <p className="flex items-start gap-2 rounded border border-amber-200 bg-amber-50 px-4 py-2 text-sm text-amber-950"><TriangleAlert className="mt-0.5 size-4 shrink-0" aria-hidden /> {t("h_demo")}</p>
        )}

        {h && (
          <ul className="divide-y divide-slate-100 overflow-hidden rounded border border-slate-200 bg-white shadow-[0_1px_3px_0_rgba(15,52,96,0.05)]">
            {rows.map((r) => (
              <li key={r.key} className="flex flex-wrap items-start gap-3 px-5 py-3.5">
                <span className={`mt-0.5 w-28 shrink-0 rounded-full px-2.5 py-0.5 text-center text-sm font-semibold ring-1 ${tone[r.state]}`}>
                  {icon[r.state]} {t(label[r.state])}
                </span>
                <div className="min-w-0 flex-1">
                  <div className="font-bold text-slate-900">{t(r.key)}</div>
                  <div className="text-sm text-slate-600">
                    {[r.part?.engine, r.part?.model, r.detail].filter(Boolean).join(" · ")}
                  </div>
                  {r.part?.note && <div className="text-sm text-slate-500">{r.part.note}</div>}
                </div>
              </li>
            ))}
          </ul>
        )}

        {h && <p className="inline-flex items-center gap-1.5 text-xs text-slate-500"><Clock className="size-3.5" aria-hidden />{t("h_checked")}: <span className="num">{formatDateTime(h.time, lang)}</span></p>}
      </main>
      <PortalFooter />
    </div>
  );
}
