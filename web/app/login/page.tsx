"use client";

import Link from "next/link";
import { useState } from "react";
import { useRouter } from "next/navigation";
import { ApiError } from "@/lib/api";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";
import { Smartphone } from "lucide-react";


export default function LoginPage() {
  const { signIn } = useAuth();
  const { t, lang, setLang } = useI18n();
  const router = useRouter();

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
            value={username} onChange={(e) => setUsername(e.target.value)} autoComplete="username" type="text" inputMode="email"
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

      <p className="mt-4 text-center text-sm text-slate-600">{t("su_noAccount")}</p>

      {/* The citizen side of the demo, one tap away on the same laptop. */}
      <nav className="mt-6 flex justify-center gap-6 text-sm">
        <Link href="/citizen" className="inline-flex items-center gap-1.5 font-medium text-brand underline"><Smartphone className="size-4" aria-hidden />{t("c_tabNew")} ({t("c_title")})</Link>
        <Link href="/status" className="font-medium text-brand underline">{t("s_title")}</Link>
      </nav>
    </main>
  );
}
