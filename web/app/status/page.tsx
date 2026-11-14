"use client";

// The public status page (CLAUDE.md section 8, screen 6): a ticket number in, its timeline
// out. Nobody signs in, and nothing personal is shown - not a name, not even a masked number.

import { useRouter } from "next/navigation";
import { useState } from "react";
import { useI18n } from "@/lib/i18n";

export default function StatusSearch() {
  const { t } = useI18n();
  const router = useRouter();
  const [no, setNo] = useState("");

  // Accept "btd 26 412", "BTD-26-00412", "26-412"...
  function normalise(raw: string): string | null {
    const m = raw.toUpperCase().replace(/[^0-9A-Z]/g, " ").trim().match(/(?:BTD\s*)?(\d{2})\s*(\d{1,5})$/);
    return m ? `BTD-${m[1]}-${m[2].padStart(5, "0")}` : null;
  }
  const ticketNo = normalise(no);

  return (
    <div className="space-y-4 p-5">
      <h1 className="text-2xl font-bold text-slate-900">{t("s_title")}</h1>
      <form className="space-y-3" onSubmit={(e) => { e.preventDefault(); if (ticketNo) router.push(`/status/${ticketNo}`); }}>
        <label htmlFor="no" className="block text-base font-medium text-slate-800">{t("s_enterNo")}</label>
        <input id="no" value={no} onChange={(e) => setNo(e.target.value)} placeholder="BTD-26-00412"
          className="w-full rounded-xl border border-slate-300 bg-white px-4 py-3 text-2xl uppercase tracking-wide" autoCapitalize="characters" />
        {ticketNo && <p className="text-sm text-slate-600">{ticketNo}</p>}
        <button disabled={!ticketNo} className="min-h-14 w-full rounded-xl bg-brand text-lg font-bold text-white disabled:opacity-50">{t("s_find")}</button>
      </form>
      <p className="text-sm text-slate-600">{t("s_noPersonal")}</p>
    </div>
  );
}
