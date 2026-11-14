"use client";

// First sign-in after the DDO created the account (or reset the password): the officer must
// set their own password before any other screen opens. The API enforces it too - a token
// with must_change_password opens only /api/auth/me and /api/auth/change-password.

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { ApiError } from "@/lib/api";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";

const input = "mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-3 text-base";

export default function ChangePasswordPage() {
  const { officer, checking, changePassword, signOut } = useAuth();
  const { t, lang, setLang } = useI18n();
  const router = useRouter();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [next2, setNext2] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!checking && !officer) router.replace("/login");
  }, [checking, officer, router]);

  const good = next.length >= 8 && /\p{L}/u.test(next) && /\d/.test(next);

  async function save() {
    setError(null);
    if (next !== next2) { setError(t("cp_mismatch")); return; }
    setBusy(true);
    try {
      const o = await changePassword(current, next);
      router.replace(homeFor(o));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e));
      setBusy(false);
    }
  }

  if (checking || !officer) return <p className="p-8 text-slate-600">{t("loading")}</p>;

  return (
    <main className="mx-auto flex min-h-screen max-w-md flex-col justify-center px-4 py-10">
      <div className="mb-6 flex items-start justify-between gap-3">
        <div>
          <h1 className="text-3xl font-bold text-brand-dark">{t("cp_title")}</h1>
          <p className="mt-1 text-slate-600">{t("cp_intro")}</p>
          <p className="mt-2 text-sm text-slate-500">{officer.code} · {officer.jurisdictionNameGu}</p>
        </div>
        <button onClick={() => setLang(lang === "gu" ? "en" : "gu")}
          className="shrink-0 rounded-md border border-slate-300 bg-white px-3 py-2 text-sm font-medium hover:bg-slate-50">
          {t("language")}
        </button>
      </div>

      <form onSubmit={(e) => { e.preventDefault(); if (current && good && next === next2) void save(); }}
        className="space-y-4 rounded-xl bg-white p-6 shadow-sm ring-1 ring-slate-200">
        <label className="block"><span className="text-sm font-medium text-slate-700">{t("cp_current")}</span>
          <input className={input} type="password" value={current} onChange={(e) => setCurrent(e.target.value)} autoComplete="current-password" required />
        </label>
        <label className="block"><span className="text-sm font-medium text-slate-700">{t("cp_new")}</span>
          <input className={input} type="password" value={next} onChange={(e) => setNext(e.target.value)} autoComplete="new-password" required />
          <span className={`mt-1 block text-xs ${next && !good ? "text-red-700" : "text-slate-500"}`}>{t("cp_rule")}</span>
        </label>
        <label className="block"><span className="text-sm font-medium text-slate-700">{t("cp_new2")}</span>
          <input className={input} type="password" value={next2} onChange={(e) => setNext2(e.target.value)} autoComplete="new-password" required />
          {next2 && next !== next2 && <span className="mt-1 block text-xs text-red-700">{t("cp_mismatch")}</span>}
        </label>
        {error && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{error}</p>}
        <button disabled={busy || !current || !good || next !== next2}
          className="w-full rounded-md bg-brand px-4 py-3 text-lg font-semibold text-white hover:bg-brand-dark disabled:opacity-50">
          {busy ? t("cp_saving") : t("cp_save")}
        </button>
      </form>
      <button onClick={signOut} className="mt-4 text-center text-sm text-slate-600 underline">{t("signOut")}</button>
    </main>
  );
}
