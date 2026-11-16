"use client";

// The public status page (CLAUDE.md section 8, screen 6): a ticket number in, its timeline
// out. Nobody signs in, and nothing personal is shown - not a name, not even a masked number.
// Styled as the reference design's "track your complaint" card.

import { useRouter } from "next/navigation";
import { useState } from "react";
import { FileSearch, Hash, ShieldCheck } from "lucide-react";
import { useI18n } from "@/lib/i18n";

export default function StatusSearch() {
  const { t, pick } = useI18n();
  const router = useRouter();
  const [no, setNo] = useState("");

  // Accept "btd 26 412", "BTD-26-00412", "26-412"...
  function normalise(raw: string): string | null {
    const m = raw.toUpperCase().replace(/[^0-9A-Z]/g, " ").trim().match(/(?:BTD\s*)?(\d{2})\s*(\d{1,5})$/);
    return m ? `BTD-${m[1]}-${m[2].padStart(5, "0")}` : null;
  }
  const ticketNo = normalise(no);

  return (
    <div className="flex flex-1 flex-col gap-4 p-4">
      <section className="overflow-hidden rounded border border-slate-200 bg-white shadow-sm">
        <div className="h-1.5 bg-[linear-gradient(90deg,#001f41,#e65100)]" aria-hidden />
        <div className="space-y-4 p-5">
          <div className="flex items-start justify-between gap-3">
            <div>
              <p className="text-xs font-bold text-saffron">{pick("ઝડપી સ્થિતિ તપાસ", "Quick status check")}</p>
              <h1 className="mt-1 text-2xl font-bold text-brand">{t("s_title")}</h1>
            </div>
            <span className="grid size-11 shrink-0 place-items-center rounded bg-brand/5 text-brand"><FileSearch className="size-6" aria-hidden /></span>
          </div>
          <form className="space-y-3" onSubmit={(e) => { e.preventDefault(); if (ticketNo) router.push(`/status/${ticketNo}`); }}>
            <label htmlFor="no" className="flex justify-between text-sm font-semibold text-slate-800">
              {t("s_enterNo")} <span className="font-normal text-slate-500">{pick("દા.ત.", "e.g.")} BTD-26-00412</span>
            </label>
            <div className="flex items-center rounded border border-slate-300 bg-white focus-within:border-saffron-bright">
              <Hash className="ml-3 size-5 text-slate-500" aria-hidden />
              <input id="no" value={no} onChange={(e) => setNo(e.target.value)} placeholder="BTD-26-00412" autoCapitalize="characters"
                className="num min-h-13 w-full bg-transparent px-3 text-2xl uppercase tracking-wide outline-none" />
            </div>
            {ticketNo && <p className="num text-sm text-slate-600">{ticketNo}</p>}
            <button disabled={!ticketNo}
              className="inline-flex min-h-13 w-full items-center justify-center gap-2 rounded bg-brand-dark text-lg font-bold text-white hover:bg-brand disabled:opacity-50">
              <FileSearch className="size-5" aria-hidden /> {t("s_find")}
            </button>
          </form>
        </div>
      </section>
      <p className="flex gap-2 text-sm text-slate-600"><ShieldCheck className="mt-0.5 size-4 shrink-0 text-emerald-700" aria-hidden />{t("s_noPersonal")}</p>
    </div>
  );
}
