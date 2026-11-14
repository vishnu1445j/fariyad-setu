"use client";

// Registers the service worker (public/sw.js) and offers "add to home screen" where the
// browser allows it. Only the citizen and status pages render this.

import { useEffect, useState } from "react";
import { useI18n } from "@/lib/i18n";
import { Download } from "lucide-react";

interface InstallPrompt extends Event {
  prompt: () => Promise<void>;
  userChoice: Promise<{ outcome: "accepted" | "dismissed" }>;
}

export function useServiceWorker() {
  useEffect(() => {
    if (!("serviceWorker" in navigator) || !window.isSecureContext) return;
    navigator.serviceWorker.register("/sw.js", { scope: "/" }).catch(() => undefined);
  }, []);
}

export function InstallButton() {
  const { t } = useI18n();
  const [prompt, setPrompt] = useState<InstallPrompt | null>(null);

  useEffect(() => {
    const onPrompt = (e: Event) => { e.preventDefault(); setPrompt(e as InstallPrompt); };
    const onInstalled = () => setPrompt(null);
    window.addEventListener("beforeinstallprompt", onPrompt);
    window.addEventListener("appinstalled", onInstalled);
    return () => {
      window.removeEventListener("beforeinstallprompt", onPrompt);
      window.removeEventListener("appinstalled", onInstalled);
    };
  }, []);

  if (!prompt) return null;
  return (
    <button
      onClick={async () => { await prompt.prompt(); await prompt.userChoice; setPrompt(null); }}
      className="w-full rounded-xl bg-amber-100 px-4 py-3 text-base font-semibold text-amber-950 ring-1 ring-amber-300"
    >
      <Download className="mr-2 inline size-5" aria-hidden />{t("c_install")}
    </button>
  );
}
