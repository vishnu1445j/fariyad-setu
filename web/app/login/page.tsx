"use client";

import Link from "next/link";
import { useState } from "react";
import { useRouter } from "next/navigation";
import { useQuery } from "@tanstack/react-query";
import { api, ApiError } from "@/lib/api";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";
import type { AppConfig } from "@/lib/types";

// The seeded SAMPLE officers (data/masters/officers.csv). Shown only in DEMO_MODE.
const DEMO_USERS = [
  { code: "OP_BOT", gu: "ઇનવર્ડ ક્લાર્ક, બોટાદ", en: "Inward clerk, Botad" },
  { code: "TAL_GP_BOT_01", gu: "તલાટી, ગ્રા.પં. બોટાદ-૧", en: "Talati, GP Botad-1" },
  { code: "BO_BOT_WATER_SUPPLY", gu: "પાણી પુરવઠા અધિકારી, બોટાદ", en: "Water officer, Botad" },
  { code: "TDO_BOT", gu: "તાલુકા વિકાસ અધિકારી, બોટાદ", en: "TDO, Botad" },
  { code: "DDO_BTD", gu: "જિલ્લા વિકાસ અધિકારી", en: "DDO" },
];
const DEMO_PASSWORD = "demo1234";

export default function LoginPage() {
  const { signIn } = useAuth();
  const { t, lang, setLang } = useI18n();
  const router = useRouter();
  const config = useQuery({ queryKey: ["config"], queryFn: () => api<AppConfig>("/api/config") });

  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function go(user: string, pass: string) {
    setBusy(true);
    setError(null);
    try {
      const officer = await signIn(user, pass);
      router.replace(homeFor(officer));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e));
      setBusy(false);
    }
  }

  return (
    <main className="mx-auto flex min-h-screen max-w-md flex-col justify-center px-4 py-10">
      <div className="mb-6 flex items-start justify-between">
        <div>
          <h1 className="text-3xl font-bold text-brand-dark">{t("appName")}</h1>
          <p className="mt-1 text-slate-600">{t("appTagline")}</p>
        </div>
        <button
          onClick={() => setLang(lang === "gu" ? "en" : "gu")}
          className="rounded-md border border-slate-300 bg-white px-3 py-2 text-sm font-medium hover:bg-slate-50"
        >
          {t("language")}
        </button>
      </div>

      <form
        onSubmit={(e) => { e.preventDefault(); void go(username, password); }}
        className="space-y-4 rounded-xl bg-white p-6 shadow-sm ring-1 ring-slate-200"
      >
        <label className="block">
          <span className="text-sm font-medium text-slate-700">{t("username")}</span>
          <input
            value={username} onChange={(e) => setUsername(e.target.value)} autoComplete="username"
            className="mt-1 w-full rounded-md border border-slate-300 px-3 py-3 text-base" required
          />
        </label>
        <label className="block">
          <span className="text-sm font-medium text-slate-700">{t("password")}</span>
          <input
            id="password" type="password" value={password} onChange={(e) => setPassword(e.target.value)}
            autoComplete="current-password"
            className="mt-1 w-full rounded-md border border-slate-300 px-3 py-3 text-base" required
          />
        </label>
        {error && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{error}</p>}
        <button
          disabled={busy}
          className="w-full rounded-md bg-brand px-4 py-3 text-lg font-semibold text-white hover:bg-brand-dark disabled:opacity-60"
        >
          {busy ? t("signingIn") : t("signIn")}
        </button>
      </form>

      {config.data?.demoMode && (
        <section className="mt-6 rounded-xl bg-amber-50 p-4 ring-1 ring-amber-200">
          <h2 className="font-semibold text-amber-950">{t("demoUsers")}</h2>
          <p className="mb-3 text-xs text-amber-900">
            {t("sampleData")}
            {/* On a public server the password is private: no hint, and no one-click sign-in. */}
            {config.data.oneClickDemoLogin && <> · {t("demoPasswordHint")}: <code>{DEMO_PASSWORD}</code></>}
          </p>
          <div className="grid gap-2">
            {DEMO_USERS.map((u) => (
              <button
                key={u.code} disabled={busy}
                onClick={() => {
                  if (config.data?.oneClickDemoLogin) void go(u.code, DEMO_PASSWORD);
                  else { setUsername(u.code); document.getElementById("password")?.focus(); }
                }}
                className="flex items-center justify-between rounded-md bg-white px-3 py-3 text-left ring-1 ring-amber-200 hover:bg-amber-100 disabled:opacity-60"
              >
                <span>{lang === "gu" ? u.gu : u.en}</span>
                <code className="text-xs text-slate-500">{u.code}</code>
              </button>
            ))}
          </div>
        </section>
      )}

      {/* The citizen side of the demo, one tap away on the same laptop. */}
      <nav className="mt-6 flex justify-center gap-6 text-sm">
        <Link href="/citizen" className="font-medium text-brand underline">📱 {t("c_tabNew")} ({t("c_title")})</Link>
        <Link href="/status" className="font-medium text-brand underline">{t("s_title")}</Link>
      </nav>
    </main>
  );
}
