"use client";

// Officer sign-up with email + password (decided 2026-11-14). The officer picks their own
// role and area and can work at once - there is no approval step and no email is sent. The
// API checks that the role, jurisdiction and branch fit together (OfficerSignupService).

import Link from "next/link";
import { useMemo, useState } from "react";
import { useRouter } from "next/navigation";
import { useQuery } from "@tanstack/react-query";
import { api, ApiError } from "@/lib/api";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";
import type { SignupOptions } from "@/lib/types";

const input = "mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-3 text-base";
const labelText = "text-sm font-medium text-slate-700";

export default function SignupPage() {
  const { signUp } = useAuth();
  const { t, lang, setLang, pick } = useI18n();
  const router = useRouter();
  const options = useQuery({ queryKey: ["signup-options"], queryFn: () => api<SignupOptions>("/api/auth/signup-options") });

  const [nameGu, setNameGu] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [email, setEmail] = useState("");
  const [mobile, setMobile] = useState("");
  const [password, setPassword] = useState("");
  const [password2, setPassword2] = useState("");
  const [role, setRole] = useState("");
  const [level, setLevel] = useState("");          // District / Taluka, for roles that may hold either
  const [taluka, setTaluka] = useState("");
  const [gp, setGp] = useState("");
  const [branch, setBranch] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const o = options.data;
  const roleInfo = o?.roles.find((r) => r.code === role);
  // A role that holds one level only (talati, TDO, DDO) needs no level question.
  const effectiveLevel = roleInfo ? (roleInfo.levels.length === 1 ? roleInfo.levels[0] : level) : "";

  const district = o?.jurisdictions.find((j) => j.level === "District");
  const talukas = useMemo(() => o?.jurisdictions.filter((j) => j.level === "Taluka") ?? [], [o]);
  const gps = useMemo(() => o?.jurisdictions.filter((j) => j.level === "GramPanchayat" && j.parentCode === taluka) ?? [], [o, taluka]);
  const branches = useMemo(() => o?.branches.filter((b) => b.levels.includes(effectiveLevel)) ?? [], [o, effectiveLevel]);

  const jurisdictionCode =
    effectiveLevel === "District" ? district?.code ?? "" :
    effectiveLevel === "Taluka" ? taluka :
    effectiveLevel === "GramPanchayat" ? gp : "";

  const minLen = o?.minPasswordLength ?? 8;
  const passwordOk = password.length >= minLen && /\p{L}/u.test(password) && /\d/.test(password);
  const complete = nameGu.trim() && email.trim() && passwordOk && password === password2 && role && jurisdictionCode &&
    (!roleInfo?.needsBranch || branch);

  async function submit() {
    setError(null);
    if (password !== password2) { setError(t("su_passwordMismatch")); return; }
    setBusy(true);
    try {
      const officer = await signUp({
        nameGu: nameGu.trim(), nameEn: nameEn.trim() || null, email: email.trim(), password,
        mobile: mobile.trim() || null, role, jurisdictionCode, branchCode: roleInfo?.needsBranch ? branch : null,
      });
      router.replace(homeFor(officer));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e));
      setBusy(false);
    }
  }

  const place = (j: { nameGu: string; nameEn: string; isSample: boolean }) =>
    `${pick(j.nameGu, j.nameEn)}${j.isSample ? ` (${t("su_sample")})` : ""}`;

  return (
    <main className="mx-auto flex min-h-screen max-w-lg flex-col justify-center px-4 py-10">
      <div className="mb-6 flex items-start justify-between gap-3">
        <div>
          <h1 className="text-3xl font-bold text-brand-dark">{t("su_title")}</h1>
          <p className="mt-1 text-slate-600">{t("su_intro")}</p>
        </div>
        <button onClick={() => setLang(lang === "gu" ? "en" : "gu")}
          className="shrink-0 rounded-md border border-slate-300 bg-white px-3 py-2 text-sm font-medium hover:bg-slate-50">
          {t("language")}
        </button>
      </div>

      <form onSubmit={(e) => { e.preventDefault(); if (complete) void submit(); }}
        className="space-y-4 rounded-xl bg-white p-6 shadow-sm ring-1 ring-slate-200">

        <label className="block"><span className={labelText}>{t("su_nameGu")} *</span>
          <input className={input} value={nameGu} onChange={(e) => setNameGu(e.target.value)} autoComplete="name" required maxLength={120} />
        </label>
        <label className="block"><span className={labelText}>{t("su_nameEn")}</span>
          <input className={input} value={nameEn} onChange={(e) => setNameEn(e.target.value)} maxLength={120} lang="en" />
        </label>
        <label className="block"><span className={labelText}>{t("su_email")} *</span>
          <input className={input} type="email" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="email" required maxLength={200} />
        </label>
        <label className="block"><span className={labelText}>{t("su_mobile")}</span>
          <input className={input} type="tel" inputMode="numeric" value={mobile} onChange={(e) => setMobile(e.target.value)} autoComplete="tel-national" maxLength={14} />
        </label>
        <label className="block"><span className={labelText}>{t("su_password")} *</span>
          <input className={input} type="password" value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="new-password" required />
          <span className={`mt-1 block text-xs ${password && !passwordOk ? "text-red-700" : "text-slate-500"}`}>
            {t("su_passwordRule").replace("{n}", String(minLen))}
          </span>
        </label>
        <label className="block"><span className={labelText}>{t("su_password2")} *</span>
          <input className={input} type="password" value={password2} onChange={(e) => setPassword2(e.target.value)} autoComplete="new-password" required />
          {password2 && password !== password2 && <span className="mt-1 block text-xs text-red-700">{t("su_passwordMismatch")}</span>}
        </label>

        <fieldset>
          <legend className={labelText}>{t("su_role")} *</legend>
          <div className="mt-1 grid gap-2">
            {o?.roles.map((r) => (
              <label key={r.code} className={`flex min-h-12 cursor-pointer items-center gap-3 rounded-md px-3 py-2 ring-1 ${role === r.code ? "bg-brand/10 ring-brand" : "ring-slate-300"}`}>
                <input type="radio" name="role" value={r.code} checked={role === r.code}
                  onChange={() => { setRole(r.code); setLevel(""); setTaluka(""); setGp(""); setBranch(""); }} />
                <span>{pick(r.nameGu, r.nameEn)}</span>
              </label>
            ))}
          </div>
        </fieldset>

        {roleInfo && roleInfo.levels.length > 1 && (
          <label className="block"><span className={labelText}>{t("su_level")} *</span>
            <select className={input} value={level} onChange={(e) => { setLevel(e.target.value); setTaluka(""); setBranch(""); }}>
              <option value="">{t("su_choose")}</option>
              {roleInfo.levels.map((l) => (
                <option key={l} value={l}>{l === "District" ? t("su_levelDistrict") : t("su_levelTaluka")}</option>
              ))}
            </select>
          </label>
        )}

        {effectiveLevel === "District" && district && (
          <p className="rounded-md bg-slate-50 px-3 py-2 text-sm text-slate-700">📍 {place(district)}</p>
        )}

        {(effectiveLevel === "Taluka" || effectiveLevel === "GramPanchayat") && (
          <label className="block"><span className={labelText}>{t("su_taluka")} *</span>
            <select className={input} value={taluka} onChange={(e) => { setTaluka(e.target.value); setGp(""); }}>
              <option value="">{t("su_choose")}</option>
              {talukas.map((j) => <option key={j.code} value={j.code}>{place(j)}</option>)}
            </select>
          </label>
        )}

        {effectiveLevel === "GramPanchayat" && taluka && (
          <label className="block"><span className={labelText}>{t("su_gp")} *</span>
            <select className={input} value={gp} onChange={(e) => setGp(e.target.value)}>
              <option value="">{t("su_choose")}</option>
              {gps.map((j) => <option key={j.code} value={j.code}>{place(j)}</option>)}
            </select>
          </label>
        )}

        {roleInfo?.needsBranch && effectiveLevel && (
          <label className="block"><span className={labelText}>{t("su_branch")} *</span>
            <select className={input} value={branch} onChange={(e) => setBranch(e.target.value)}>
              <option value="">{t("su_choose")}</option>
              {branches.map((b) => <option key={b.code} value={b.code}>{pick(b.nameGu, b.nameEn)}</option>)}
            </select>
          </label>
        )}

        {error && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{error}</p>}
        {options.isError && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{String(options.error)}</p>}

        <button disabled={!complete || busy}
          className="w-full rounded-md bg-brand px-4 py-3 text-lg font-semibold text-white hover:bg-brand-dark disabled:opacity-50">
          {busy ? t("su_creating") : t("su_submit")}
        </button>
      </form>

      <p className="mt-4 text-center">
        <Link href="/login" className="font-semibold text-brand underline">{t("su_haveAccount")}</Link>
      </p>
    </main>
  );
}
