"use client";

// Officer accounts, managed by the DDO (team build spec, 2026-11-14): there is no public
// officer sign-up. The DDO creates an account and gets a temporary password to hand over;
// the officer must change it at first sign-in. Disable / enable, reset password and unlock
// (after five wrong passwords) are one tap per row.

import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { api, ApiError, post } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import type { OfficerAdminRow, OfficerFormOptions } from "@/lib/types";

const input = "mt-1 w-full rounded-md border border-slate-300 bg-white px-3 py-2.5 text-base";
const labelText = "text-sm font-medium text-slate-700";

export default function OfficersPage() {
  return <AppShell roles={["Ddo", "Admin"]}>{() => <Officers />}</AppShell>;
}

function Officers() {
  const { t } = useI18n();
  const [temp, setTemp] = useState<{ who: string; password: string } | null>(null);

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-2xl font-bold text-slate-900">{t("ao_title")}</h1>
        <p className="text-slate-600">{t("ao_intro")}</p>
      </div>
      {temp && <TemporaryPassword who={temp.who} password={temp.password} onDone={() => setTemp(null)} />}
      <div className="grid gap-6 lg:grid-cols-[minmax(0,26rem)_1fr]">
        <CreateForm onCreated={(who, password) => setTemp({ who, password })} />
        <OfficerList onTemporary={(who, password) => setTemp({ who, password })} />
      </div>
    </div>
  );
}

function TemporaryPassword({ who, password, onDone }: { who: string; password: string; onDone: () => void }) {
  const { t } = useI18n();
  const [copied, setCopied] = useState(false);
  return (
    <section role="status" className="rounded-xl bg-amber-50 p-4 ring-1 ring-amber-300">
      <h2 className="font-semibold text-amber-950">{t("ao_tempTitle")} - {who}</h2>
      <div className="mt-2 flex flex-wrap items-center gap-3">
        <code className="rounded-md bg-white px-3 py-2 font-mono text-xl tracking-wider ring-1 ring-amber-300">{password}</code>
        <button className="min-h-11 rounded-md bg-white px-3 text-sm font-medium ring-1 ring-amber-300"
          onClick={() => { void navigator.clipboard?.writeText(password).then(() => setCopied(true)); }}>
          {copied ? t("ao_copied") : t("ao_copy")}
        </button>
        <button className="min-h-11 px-3 text-sm text-amber-950 underline" onClick={onDone}>OK</button>
      </div>
      <p className="mt-2 text-sm text-amber-950">{t("ao_tempHelp")}</p>
    </section>
  );
}

function CreateForm({ onCreated }: { onCreated: (who: string, password: string) => void }) {
  const { t, pick } = useI18n();
  const qc = useQueryClient();
  const options = useQuery({ queryKey: ["officer-options"], queryFn: () => api<OfficerFormOptions>("/api/admin/officers/options") });

  const [nameGu, setNameGu] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [email, setEmail] = useState("");
  const [mobile, setMobile] = useState("");
  const [role, setRole] = useState("");
  const [level, setLevel] = useState("");
  const [taluka, setTaluka] = useState("");
  const [gp, setGp] = useState("");
  const [branch, setBranch] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const o = options.data;
  const roleInfo = o?.roles.find((r) => r.code === role);
  const effectiveLevel = roleInfo ? (roleInfo.levels.length === 1 ? roleInfo.levels[0] : level) : "";
  const district = o?.jurisdictions.find((j) => j.level === "District");
  const talukas = useMemo(() => o?.jurisdictions.filter((j) => j.level === "Taluka") ?? [], [o]);
  const gps = useMemo(() => o?.jurisdictions.filter((j) => j.level === "GramPanchayat" && j.parentCode === taluka) ?? [], [o, taluka]);
  const branches = useMemo(() => o?.branches.filter((b) => b.levels.includes(effectiveLevel)) ?? [], [o, effectiveLevel]);
  const jurisdictionCode =
    effectiveLevel === "District" ? district?.code ?? "" :
    effectiveLevel === "Taluka" ? taluka :
    effectiveLevel === "GramPanchayat" ? gp : "";
  const complete = nameGu.trim() && email.trim() && role && jurisdictionCode && (!roleInfo?.needsBranch || branch);

  const place = (j: { nameGu: string; nameEn: string; isSample: boolean }) =>
    `${pick(j.nameGu, j.nameEn)}${j.isSample ? ` (${t("ao_sample")})` : ""}`;

  async function create() {
    setBusy(true);
    setError(null);
    try {
      const r = await post<{ officer: OfficerAdminRow; temporaryPassword: string }>("/api/admin/officers", {
        nameGu: nameGu.trim(), nameEn: nameEn.trim() || null, email: email.trim(), mobile: mobile.trim() || null,
        role, jurisdictionCode, branchCode: roleInfo?.needsBranch ? branch : null,
      });
      onCreated(`${r.officer.nameGu} (${r.officer.email})`, r.temporaryPassword);
      setNameGu(""); setNameEn(""); setEmail(""); setMobile(""); setRole(""); setLevel(""); setTaluka(""); setGp(""); setBranch("");
      void qc.invalidateQueries({ queryKey: ["admin-officers"] });
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="rounded-xl bg-white p-5 shadow-sm ring-1 ring-slate-200">
      <h2 className="mb-3 text-lg font-bold">{t("ao_new")}</h2>
      <form className="space-y-3" onSubmit={(e) => { e.preventDefault(); if (complete) void create(); }}>
        <label className="block"><span className={labelText}>{t("ao_nameGu")} *</span>
          <input className={input} value={nameGu} onChange={(e) => setNameGu(e.target.value)} required maxLength={120} />
        </label>
        <label className="block"><span className={labelText}>{t("ao_nameEn")}</span>
          <input className={input} value={nameEn} onChange={(e) => setNameEn(e.target.value)} maxLength={120} lang="en" />
        </label>
        <label className="block"><span className={labelText}>{t("ao_email")} *</span>
          <input className={input} type="email" value={email} onChange={(e) => setEmail(e.target.value)} required maxLength={200} />
        </label>
        <label className="block"><span className={labelText}>{t("ao_mobile")}</span>
          <input className={input} type="tel" inputMode="numeric" value={mobile} onChange={(e) => setMobile(e.target.value)} maxLength={14} />
        </label>
        <label className="block"><span className={labelText}>{t("ao_role")} *</span>
          <select className={input} value={role} onChange={(e) => { setRole(e.target.value); setLevel(""); setTaluka(""); setGp(""); setBranch(""); }}>
            <option value="">{t("ao_choose")}</option>
            {o?.roles.map((r) => <option key={r.code} value={r.code}>{pick(r.nameGu, r.nameEn)}</option>)}
          </select>
        </label>
        {roleInfo && roleInfo.levels.length > 1 && (
          <label className="block"><span className={labelText}>{t("ao_level")} *</span>
            <select className={input} value={level} onChange={(e) => { setLevel(e.target.value); setTaluka(""); setBranch(""); }}>
              <option value="">{t("ao_choose")}</option>
              {roleInfo.levels.map((l) => <option key={l} value={l}>{l === "District" ? t("ao_district") : t("ao_taluka")}</option>)}
            </select>
          </label>
        )}
        {effectiveLevel === "District" && district && <p className="rounded-md bg-slate-50 px-3 py-2 text-sm">{place(district)}</p>}
        {(effectiveLevel === "Taluka" || effectiveLevel === "GramPanchayat") && (
          <label className="block"><span className={labelText}>{t("ao_taluka")} *</span>
            <select className={input} value={taluka} onChange={(e) => { setTaluka(e.target.value); setGp(""); }}>
              <option value="">{t("ao_choose")}</option>
              {talukas.map((j) => <option key={j.code} value={j.code}>{place(j)}</option>)}
            </select>
          </label>
        )}
        {effectiveLevel === "GramPanchayat" && taluka && (
          <label className="block"><span className={labelText}>{t("ao_gp")} *</span>
            <select className={input} value={gp} onChange={(e) => setGp(e.target.value)}>
              <option value="">{t("ao_choose")}</option>
              {gps.map((j) => <option key={j.code} value={j.code}>{place(j)}</option>)}
            </select>
          </label>
        )}
        {roleInfo?.needsBranch && effectiveLevel && (
          <label className="block"><span className={labelText}>{t("ao_branch")} *</span>
            <select className={input} value={branch} onChange={(e) => setBranch(e.target.value)}>
              <option value="">{t("ao_choose")}</option>
              {branches.map((b) => <option key={b.code} value={b.code}>{pick(b.nameGu, b.nameEn)}</option>)}
            </select>
          </label>
        )}
        {error && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{error}</p>}
        <button disabled={!complete || busy}
          className="min-h-12 w-full rounded-md bg-brand px-4 text-base font-semibold text-white hover:bg-brand-dark disabled:opacity-50">
          {busy ? t("ao_creating") : t("ao_create")}
        </button>
      </form>
    </section>
  );
}

function OfficerList({ onTemporary }: { onTemporary: (who: string, password: string) => void }) {
  const { t, pick } = useI18n();
  const qc = useQueryClient();
  const list = useQuery({ queryKey: ["admin-officers"], queryFn: () => api<OfficerAdminRow[]>("/api/admin/officers") });
  const [error, setError] = useState<string | null>(null);

  const act = useMutation({
    mutationFn: async ({ row, what }: { row: OfficerAdminRow; what: "disable" | "enable" | "unlock" | "reset" }) => {
      if (what === "reset") {
        const r = await post<{ temporaryPassword: string }>(`/api/admin/officers/${row.id}/reset-password`, {});
        onTemporary(`${row.nameGu} (${row.email ?? row.code})`, r.temporaryPassword);
      } else {
        await post(`/api/admin/officers/${row.id}/${what}`, {});
      }
    },
    onSuccess: () => { setError(null); void qc.invalidateQueries({ queryKey: ["admin-officers"] }); },
    onError: (e) => setError(e instanceof ApiError ? e.message : String(e)),
  });

  const btn = "min-h-10 rounded-md px-2.5 text-sm font-medium ring-1 disabled:opacity-50";
  const now = Date.now();

  return (
    <section className="rounded-xl bg-white p-5 shadow-sm ring-1 ring-slate-200">
      <h2 className="mb-3 text-lg font-bold">{t("ao_list")} {list.data && <span className="text-slate-500">({list.data.length})</span>}</h2>
      {error && <p role="alert" className="mb-3 rounded-md bg-red-50 p-3 text-sm text-red-800">{error}</p>}
      {list.isLoading && <p className="text-slate-600">{t("loading")}</p>}
      <div className="overflow-x-auto">
        <table className="w-full min-w-[40rem] text-left text-sm">
          <thead className="border-b border-slate-200 text-slate-600">
            <tr><th className="py-2 pr-3">{t("ao_colOfficer")}</th><th className="py-2 pr-3">{t("ao_colArea")}</th><th className="py-2 pr-3">{t("ao_colState")}</th><th className="py-2">{t("ao_colActions")}</th></tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {list.data?.map((r) => {
              const locked = !!r.lockedUntil && new Date(r.lockedUntil).getTime() > now;
              return (
                <tr key={r.id} className={r.isActive ? "" : "text-slate-400"}>
                  <td className="py-2 pr-3">
                    <div className="font-medium">{pick(r.nameGu, r.nameEn)}</div>
                    <div className="text-xs text-slate-500">{r.code} · {r.email ?? "-"} · {r.mobileMasked}</div>
                  </td>
                  <td className="py-2 pr-3">
                    <div>{r.jurisdictionNameGu}</div>
                    <div className="text-xs text-slate-500">{r.role}{r.branchNameGu ? ` · ${r.branchNameGu}` : ""}{r.isSample ? ` · ${t("ao_sample")}` : ""}</div>
                  </td>
                  <td className="py-2 pr-3">
                    <div className="flex flex-wrap gap-1">
                      <span className={`rounded px-1.5 py-0.5 text-xs font-medium ring-1 ${r.isActive ? "bg-green-50 text-green-900 ring-green-200" : "bg-slate-100 text-slate-600 ring-slate-300"}`}>
                        {r.isActive ? `✓ ${t("ao_active")}` : `– ${t("ao_disabled")}`}
                      </span>
                      {locked && <span className="rounded bg-red-50 px-1.5 py-0.5 text-xs font-medium text-red-900 ring-1 ring-red-200">{t("ao_locked")}</span>}
                      {r.mustChangePassword && <span className="rounded bg-amber-50 px-1.5 py-0.5 text-xs font-medium text-amber-950 ring-1 ring-amber-200">{t("ao_mustChange")}</span>}
                    </div>
                  </td>
                  <td className="py-2">
                    <div className="flex flex-wrap gap-1.5">
                      {r.role !== "Admin" && (r.isActive
                        ? <button className={`${btn} ring-slate-300`} disabled={act.isPending}
                            onClick={() => { if (confirm(t("ao_confirmDisable"))) act.mutate({ row: r, what: "disable" }); }}>{t("ao_disable")}</button>
                        : <button className={`${btn} ring-slate-300`} disabled={act.isPending} onClick={() => act.mutate({ row: r, what: "enable" })}>{t("ao_enable")}</button>)}
                      <button className={`${btn} ring-slate-300`} disabled={act.isPending}
                        onClick={() => { if (confirm(t("ao_confirmReset"))) act.mutate({ row: r, what: "reset" }); }}>{t("ao_reset")}</button>
                      {locked && <button className={`${btn} ring-red-300`} disabled={act.isPending} onClick={() => act.mutate({ row: r, what: "unlock" })}>{t("ao_unlock")}</button>}
                    </div>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
    </section>
  );
}
