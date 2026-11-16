"use client";

// The phone-shaped frame around every citizen and status page: brand bar, language toggle,
// an offline banner, and the service worker.

import Link from "next/link";
import { useEffect, useState } from "react";
import { useI18n } from "@/lib/i18n";
import { useServiceWorker } from "./PwaSetup";
import { Landmark, Languages, WifiOff } from "lucide-react";

export function useOnline(): boolean {
  const [online, setOnline] = useState(true);
  useEffect(() => {
    setOnline(navigator.onLine);
    const on = () => setOnline(true);
    const off = () => setOnline(false);
    window.addEventListener("online", on);
    window.addEventListener("offline", off);
    return () => { window.removeEventListener("online", on); window.removeEventListener("offline", off); };
  }, []);
  return online;
}

export function CitizenFrame({ children }: { children: React.ReactNode }) {
  useServiceWorker();
  const { t, lang, setLang } = useI18n();
  const online = useOnline();

  return (
    // Phone-width app; on a wider screen it sits centred on the portal's surface colour.
    <div className="min-h-[100dvh] bg-surface">
    <div className="mx-auto flex min-h-[100dvh] max-w-md flex-col bg-[#efeae2] sm:border-x sm:border-slate-200 sm:shadow-[0_10px_15px_-3px_rgba(15,52,96,0.08)]">
      <header className="sticky top-0 z-20 flex h-[60px] items-center gap-3 border-b-[3px] border-saffron-bright bg-brand-dark px-4 text-white">
        <Link href="/citizen" className="flex min-w-0 items-center gap-2.5">
          <span className="grid size-9 shrink-0 place-items-center rounded bg-white/10 ring-1 ring-white/20"><Landmark className="size-5" aria-hidden /></span>
          <span className="min-w-0 leading-tight">
            <span className="block text-lg font-bold">{t("c_title")}</span>
            <span className="block truncate text-[0.7rem] text-white/75">{lang === "gu" ? "જિલ્લા પંચાયત, બોટાદ" : "District Panchayat, Botad"}</span>
          </span>
        </Link>
        <button
          onClick={() => setLang(lang === "gu" ? "en" : "gu")}
          className="ml-auto inline-flex min-h-10 items-center gap-1 rounded bg-white/10 px-3 text-sm font-semibold hover:bg-white/20"
        >
          <Languages className="size-4" aria-hidden />{t("language")}
        </button>
      </header>
      {!online && (
        <p role="status" className="bg-amber-100 px-4 py-2 text-center text-sm font-medium text-amber-950">
          <WifiOff className="mr-1.5 inline size-4" aria-hidden />{t("c_offlineBanner")}
        </p>
      )}
      <div className="flex flex-1 flex-col">{children}</div>
    </div>
    </div>
  );
}
