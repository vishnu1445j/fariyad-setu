"use client";

// The jury demo's buttons (CLAUDE.md section 8, screen 8 and section 12, step 5).
// Rendered only when the API says DEMO_MODE=true; the API refuses these calls otherwise anyway.

import { useEffect, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { api, ApiError, post } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import type { AppConfig, FastForwardResult, TicketListItem } from "@/lib/types";

type Step = { label: "ff50" | "ff80" | "ff100" | "ffL2"; percent: number; days: number };
const STEPS: Step[] = [
  { label: "ff50", percent: 50, days: 0 },
  { label: "ff80", percent: 80, days: 0 },
  { label: "ff100", percent: 100, days: 0 },
  { label: "ffL2", percent: 100, days: 3 },
];

export function DemoPanel({ ticketNo, tickets }: {
  /** Pre-selected ticket - the one open on the detail page. */
  ticketNo?: string;
  /** Candidates to choose from - the officer's queue. */
  tickets?: TicketListItem[];
}) {
  const { t } = useI18n();
  const queryClient = useQueryClient();
  const config = useQuery({ queryKey: ["config"], queryFn: () => api<AppConfig>("/api/config") });

  // Collapsed until opened, and the choice is remembered: open, it covers the bottom-right of
  // the screen - which is exactly where the action buttons are on a laptop.
  const [open, setOpenState] = useState(false);
  useEffect(() => {
    try { setOpenState(window.localStorage.getItem("fs.demoPanel") === "open"); } catch { /* stay closed */ }
  }, []);
  const setOpen = (next: boolean) => {
    setOpenState(next);
    try { window.localStorage.setItem("fs.demoPanel", next ? "open" : "closed"); } catch { /* not remembered */ }
  };
  const [chosen, setChosen] = useState<string>("");
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  if (!config.data?.demoMode) return null;

  const target = ticketNo ?? chosen;
  const choices = (tickets ?? []).filter((x) => x.dueAt && !["Resolved", "Closed"].includes(x.status));

  async function fastForward(step: Step) {
    if (!target) { setMessage(t("pickTicket")); return; }
    setBusy(true);
    setMessage(null);
    try {
      const r = await post<FastForwardResult>("/demo/fast-forward", {
        ticketNo: target, percent: step.percent, workingDaysPastDeadline: step.days,
      });
      setMessage(`${r.ticketNo}: ${r.rungsFired.length ? `${t("rungsFired")} ${r.rungsFired.join(" → ")}` : t("nothingFired")} · ${r.percentUsed}%`);
      await queryClient.invalidateQueries();
    } catch (e) {
      setMessage(e instanceof ApiError ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  }

  async function reset() {
    if (!window.confirm(t("demoResetConfirm"))) return;
    setBusy(true);
    try {
      await post("/demo/reset");
      setMessage(t("done"));
      await queryClient.invalidateQueries();
    } catch (e) {
      setMessage(e instanceof ApiError ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <aside
      aria-label={t("demoPanel")}
      className="fixed bottom-4 right-4 z-30 w-80 max-w-[calc(100vw-2rem)] rounded-xl bg-slate-900 text-white shadow-2xl"
    >
      <button
        onClick={() => setOpen(!open)}
        className="flex w-full items-center justify-between rounded-t-xl px-4 py-3 text-left"
        aria-expanded={open}
      >
        <span className="font-semibold">🎬 {t("demoPanel")}</span>
        <span aria-hidden>{open ? "▾" : "▴"}</span>
      </button>

      {open && (
        <div className="space-y-3 border-t border-white/10 px-4 pb-4 pt-3">
          {ticketNo ? (
            <p className="text-sm">{t("demoTicket")}: <strong>{ticketNo}</strong></p>
          ) : (
            <select
              value={chosen} onChange={(e) => setChosen(e.target.value)}
              className="w-full rounded-md bg-slate-800 px-2 py-2 text-sm ring-1 ring-white/20"
              aria-label={t("demoTicket")}
            >
              <option value="">{t("pickTicket")}</option>
              {choices.map((x) => (
                <option key={x.id} value={x.ticketNo}>{x.ticketNo} · {x.subCategoryNameGu}</option>
              ))}
            </select>
          )}

          <div className="grid grid-cols-2 gap-2">
            {STEPS.map((s) => (
              <button
                key={s.label} disabled={busy} onClick={() => void fastForward(s)}
                className="rounded-md bg-white/10 px-2 py-2 text-sm font-medium hover:bg-white/20 disabled:opacity-50"
              >
                {t(s.label)}
              </button>
            ))}
          </div>

          <button
            disabled={busy} onClick={() => void reset()}
            className="w-full rounded-md bg-red-700 px-2 py-2 text-sm font-semibold hover:bg-red-600 disabled:opacity-50"
          >
            {t("demoReset")}
          </button>

          {message && <p role="status" className="rounded bg-white/10 p-2 text-xs">{message}</p>}
          <p className="text-[11px] text-white/50">{t("demoOnly")}</p>
        </div>
      )}
    </aside>
  );
}
