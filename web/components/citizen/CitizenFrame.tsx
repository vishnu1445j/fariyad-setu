"use client";

// The phone-shaped frame around every citizen and status page: brand bar, language toggle,
// an offline banner, and the service worker.

import Link from "next/link";
import { useEffect, useState } from "react";
import { useI18n } from "@/lib/i18n";
import { useServiceWorker } from "./PwaSetup";
import { WifiOff } from "lucide-react";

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
    <div className="mx-auto flex min-h-[100dvh] max-w-md flex-col bg-[#efeae2]">
      <header className="sticky top-0 z-20 flex items-center gap-3 bg-brand px-4 py-3 text-white shadow">
        <Link href="/citizen" className="flex items-center gap-2">
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img src="/icons/icon-192.png" alt="" className="h-9 w-9 rounded-lg" />
          <span className="text-lg font-bold leading-tight">{t("c_title")}</span>
        </Link>
        <button
          onClick={() => setLang(lang === "gu" ? "en" : "gu")}
          className="ml-auto min-h-11 rounded-lg bg-white/15 px-3 text-sm font-semibold hover:bg-white/25"
        >
          {t("language")}
        </button>
      </header>
      {!online && (
        <p role="status" className="bg-amber-100 px-4 py-2 text-center text-sm font-medium text-amber-950">
          <WifiOff className="mr-1.5 inline size-4" aria-hidden />{t("c_offlineBanner")}
        </p>
      )}
      <div className="flex flex-1 flex-col">{children}</div>
    </div>
  );
}
