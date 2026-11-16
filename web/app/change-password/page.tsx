"use client";

// First sign-in after the DDO created the account (or reset the password): the officer must
// set their own password before any other screen opens. The API enforces it too - a token
// with must_change_password opens only /api/auth/me and /api/auth/change-password.

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { ApiError } from "@/lib/api";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";
import { KeyRound, Lock, LogOut, ShieldCheck } from "lucide-react";
import { UtilityBar } from "@/components/portal/PortalChrome";

const input = "mt-1 min-h-12 w-full rounded border border-slate-300 bg-slate-50 pl-10 pr-3 text-base outline-none focus:border-saffron-bright focus:bg-white";

export default function ChangePasswordPage() {
  const { officer, checking, changePassword, signOut } = useAuth();
  const { t, lang } = useI18n();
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
    <div className="min-h-screen bg-surface">
    <UtilityBar />
    <main className="mx-auto flex max-w-md flex-col px-4 py-10">
      <form onSubmit={(e) => { e.preventDefault(); if (current && good && next === next2) void save(); }}
        className="space-y-4 overflow-hidden rounded border border-slate-200 bg-white shadow-[0_1px_3px_0_rgba(15,52,96,0.05)]">
        <div className="h-1.5 bg-[linear-gradient(90deg,#001f41,#e65100)]" aria-hidden />
        <div className="space-y-4 px-6 pb-6">
        <p className="inline-flex items-center gap-1.5 rounded bg-orange-50 px-2.5 py-1 text-sm font-semibold text-saffron ring-1 ring-orange-200">
          <KeyRound className="size-4" aria-hidden /> {lang === "gu" ? "પહેલો પ્રવેશ" : "First sign-in"}
        </p>
        <div>
          <h1 className="text-3xl font-bold text-brand">{t("cp_title")}</h1>
          <p className="mt-1 text-slate-600">{t("cp_intro")}</p>
          <p className="num mt-2 text-sm text-slate-500">{officer.code} · {officer.jurisdictionNameGu}</p>
        </div>
        <label className="block"><span className="text-sm font-semibold text-slate-800">{t("cp_current")}</span>
          <span className="relative block"><Lock className="pointer-events-none absolute left-3 top-1/2 mt-0.5 size-5 -translate-y-1/2 text-slate-500" aria-hidden /><input className={input} type="password" value={current} onChange={(e) => setCurrent(e.target.value)} autoComplete="current-password" required /></span>
        </label>
        <label className="block"><span className="text-sm font-semibold text-slate-800">{t("cp_new")}</span>
          <span className="relative block"><Lock className="pointer-events-none absolute left-3 top-1/2 mt-0.5 size-5 -translate-y-1/2 text-slate-500" aria-hidden /><input className={input} type="password" value={next} onChange={(e) => setNext(e.target.value)} autoComplete="new-password" required /></span>
          <span className={`mt-1 block text-xs ${next && !good ? "text-red-700" : "text-slate-500"}`}>{t("cp_rule")}</span>
        </label>
        <label className="block"><span className="text-sm font-semibold text-slate-800">{t("cp_new2")}</span>
          <span className="relative block"><Lock className="pointer-events-none absolute left-3 top-1/2 mt-0.5 size-5 -translate-y-1/2 text-slate-500" aria-hidden /><input className={input} type="password" value={next2} onChange={(e) => setNext2(e.target.value)} autoComplete="new-password" required /></span>
          {next2 && next !== next2 && <span className="mt-1 block text-xs text-red-700">{t("cp_mismatch")}</span>}
        </label>
        {error && <p role="alert" className="rounded border border-red-200 bg-red-50 p-3 text-sm font-medium text-red-800">{error}</p>}
        <button disabled={busy || !current || !good || next !== next2}
          className="inline-flex min-h-13 w-full items-center justify-center gap-2 rounded bg-brand-dark text-lg font-bold text-white hover:bg-brand disabled:opacity-50">
          <ShieldCheck className="size-5" aria-hidden /> {busy ? t("cp_saving") : t("cp_save")}
        </button>
        </div>
      </form>
      <button onClick={signOut} className="mt-4 inline-flex min-h-11 items-center justify-center gap-1.5 text-sm font-semibold text-slate-700 hover:text-brand"><LogOut className="size-4" aria-hidden />{t("signOut")}</button>
    </main>
    </div>
  );
}
