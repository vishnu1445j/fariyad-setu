"use client";

// The public landing page (team build spec, section 4): a transparency dashboard anyone can
// open, with the two ways in - citizen and officer. Aggregates only, from GET /api/public/stats
// (cached 5 minutes); no names, mobiles, villages or complaint text ever reach this page.

import Link from "next/link";
import dynamic from "next/dynamic";
import { useEffect, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  BadgeCheck, BookOpen, Building2, CalendarClock, ChevronDown, Clock, Droplets, FileText, GraduationCap,
  HandCoins, HeartPulse, Home as HomeIcon, Inbox, Landmark, Languages, Mic, Route, ShieldCheck, Sparkles,
  Timer, Trash2, Trophy, UserRound, Zap,
} from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { api } from "@/lib/api";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";

const TrendChart = dynamic(() => import("@/components/landing/TrendChart"), {
  ssr: false,
  loading: () => <div className="h-[240px] animate-pulse rounded-lg bg-slate-100" />,
});

interface PublicStats {
  total: number; resolved: number; pending: number; newToday: number;
  avgResolutionDays: number | null; resolvedWithinSlaPct: number | null;
  talukas: { code: string; nameGu: string; nameEn: string; resolved: number; pending: number }[];
  categories: { code: string; nameGu: string; nameEn: string; count: number }[];
  weeks: { weekStart: string; received: number; resolved: number }[];
  recentlyResolved: { talukaNameGu: string | null; talukaNameEn: string | null; categoryCode: string | null; categoryNameGu: string | null; categoryNameEn: string | null; days: number }[];
  topTalukas: { code: string; nameGu: string; nameEn: string; onTimePct: number; resolved: number }[];
  sampleData: boolean;
  asOf: string;
}

const CATEGORY_ICON: Record<string, LucideIcon> = {
  water: Droplets, roads: Route, sanitation: Trash2, electricity: Zap, pension: HandCoins,
  scheme: HomeIcon, health: HeartPulse, education: GraduationCap, other: FileText,
};

/** Counts up once when the page opens; shows the final number at once for reduced motion. */
function useCountUp(target: number | null | undefined, decimals = 0) {
  const [value, setValue] = useState<number | null>(null);
  const started = useRef(false);
  useEffect(() => {
    if (target == null) return;
    const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (reduce || started.current) { setValue(target); return; }
    started.current = true;
    const start = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      const p = Math.min(1, (now - start) / 700);
      setValue(target * (1 - Math.pow(1 - p, 3)));
      if (p < 1) frame = requestAnimationFrame(tick);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [target]);
  if (value == null) return "–";
  return value.toLocaleString("en-IN", { minimumFractionDigits: decimals, maximumFractionDigits: decimals });
}

export default function LandingPage() {
  const { t, lang, setLang, pick } = useI18n();
  const { officer } = useAuth();
  const stats = useQuery({
    queryKey: ["public-stats"],
    queryFn: () => api<PublicStats>("/api/public/stats"),
    staleTime: 5 * 60_000,
  });
  const s = stats.data;

  return (
    <div className="min-h-screen bg-surface text-slate-900">
      <a href="#stats" className="sr-only focus:not-sr-only focus:absolute focus:left-4 focus:top-4 focus:z-50 focus:rounded-md focus:bg-white focus:px-3 focus:py-2">
        {t("lp_statsTitle")}
      </a>
      <NavBar lang={lang} onLang={() => setLang(lang === "gu" ? "en" : "gu")} t={t} officerHome={officer ? homeFor(officer) : null} />

      {/* ------------------------------------------------------------ hero */}
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto grid max-w-6xl items-center gap-10 px-4 py-12 md:grid-cols-[1.2fr_1fr] md:py-16">
          <div>
            <p className="mb-3 inline-flex items-center gap-2 rounded-full bg-brand/5 px-3 py-1 text-sm font-medium text-brand ring-1 ring-brand/15">
              <Landmark className="size-4" aria-hidden /> {t("lp_footerOffice")}
            </p>
            <h1 className="text-3xl font-bold leading-snug text-brand-dark md:text-[2.6rem] md:leading-tight">{t("lp_heroTitle")}</h1>
            <p className="mt-4 max-w-xl text-lg leading-relaxed text-slate-700">{t("lp_heroSub")}</p>
            <div className="mt-7 flex flex-col gap-3 sm:flex-row">
              <Link href="/citizen" className="inline-flex min-h-13 items-center justify-center gap-2 rounded-xl bg-accent px-6 py-3 text-lg font-bold text-slate-950 shadow-sm transition-colors duration-150 hover:bg-amber-400">
                <Mic className="size-5" aria-hidden /> {t("lp_citizenLogin")}
              </Link>
              <Link href={officer ? homeFor(officer) : "/login"} className="inline-flex min-h-13 items-center justify-center gap-2 rounded-xl bg-white px-6 py-3 text-lg font-semibold text-brand ring-2 ring-brand/80 transition-colors duration-150 hover:bg-brand/5">
                <Building2 className="size-5" aria-hidden /> {officer ? t("lp_myDesk") : t("lp_officerLogin")}
              </Link>
            </div>
            <Link href="/status" className="mt-4 inline-block text-base font-medium text-brand underline underline-offset-4">{t("lp_status")}</Link>
          </div>
          <PhoneIllustration />
        </div>
      </header>

      <main id="stats" className="mx-auto max-w-6xl space-y-8 px-4 py-10">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <h2 className="text-2xl font-bold text-brand-dark">{t("lp_statsTitle")}</h2>
            <p className="mt-1 text-sm text-slate-600">{t("lp_statsNote")}</p>
          </div>
        </div>
        {s?.sampleData && (
          <p className="flex items-start gap-2 rounded-lg bg-amber-50 px-4 py-3 text-sm text-amber-950 ring-1 ring-amber-200">
            <Sparkles className="mt-0.5 size-4 shrink-0" aria-hidden /> {t("lp_sample")}
          </p>
        )}
        {stats.isError && <p role="alert" className="rounded-lg bg-red-50 px-4 py-3 text-red-900 ring-1 ring-red-200">{String(stats.error)}</p>}

        {/* ------------------------------------------------------------ stat cards */}
        <section aria-label={t("lp_statsTitle")} className="grid grid-cols-2 gap-3 md:grid-cols-5">
          <StatCard icon={Inbox} label={t("lp_total")} value={useCountUp(s?.total)} />
          <StatCard icon={BadgeCheck} label={t("lp_resolved")} value={useCountUp(s?.resolved)} tone="green" />
          <StatCard icon={Clock} label={t("lp_pending")} value={useCountUp(s?.pending)} tone="amber" />
          <StatCard icon={CalendarClock} label={t("lp_today")} value={useCountUp(s?.newToday)} />
          <StatCard icon={Timer} label={t("lp_avgDays")} value={useCountUp(s?.avgResolutionDays, 1)} unit={t("lp_days")} className="col-span-2 md:col-span-1" />
        </section>

        <div className="grid gap-6 lg:grid-cols-[minmax(0,22rem)_1fr]">
          <OnTimeMeter pct={s?.resolvedWithinSlaPct ?? null} t={t} />
          <TalukaBars rows={s?.talukas ?? []} t={t} pick={pick} />
        </div>

        <div className="grid gap-6 lg:grid-cols-2">
          <CategoryBars rows={s?.categories ?? []} t={t} pick={pick} />
          <Card title={t("lp_trend")} icon={Clock}>
            {s ? (
              <>
                <TrendChart
                  data={s.weeks.map((w) => ({ label: w.weekStart.slice(8, 10) + "/" + w.weekStart.slice(5, 7), received: w.received, resolved: w.resolved }))}
                  receivedLabel={t("lp_received")} resolvedLabel={t("lp_resolved")}
                />
                <details className="mt-2 text-sm">
                  <summary className="cursor-pointer text-brand underline">{t("lp_chartAlt")}</summary>
                  <table className="num mt-2 w-full text-left">
                    <thead><tr className="text-slate-600"><th className="py-1">{t("lp_week")}</th><th>{t("lp_received")}</th><th>{t("lp_resolved")}</th></tr></thead>
                    <tbody>{s.weeks.map((w) => <tr key={w.weekStart}><td className="py-0.5">{w.weekStart}</td><td>{w.received}</td><td>{w.resolved}</td></tr>)}</tbody>
                  </table>
                </details>
              </>
            ) : <div className="h-[240px] animate-pulse rounded-lg bg-slate-100" />}
          </Card>
        </div>

        <div className="grid gap-6 lg:grid-cols-2">
          <Card title={t("lp_recent")} icon={BadgeCheck}>
            <ul className="divide-y divide-slate-100">
              {(s?.recentlyResolved ?? []).map((r, i) => {
                const Icon = CATEGORY_ICON[r.categoryCode ?? "other"] ?? FileText;
                return (
                  <li key={i} className="flex items-center gap-3 py-2.5">
                    <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-green-50 text-green-800 ring-1 ring-green-200"><Icon className="size-5" aria-hidden /></span>
                    <span className="min-w-0 flex-1">
                      <span className="block font-medium">{pick(r.categoryNameGu, r.categoryNameEn) || "-"}</span>
                      <span className="block text-sm text-slate-600">{pick(r.talukaNameGu, r.talukaNameEn) || "-"}</span>
                    </span>
                    <span className="num shrink-0 rounded-md bg-slate-50 px-2 py-1 text-sm text-slate-700 ring-1 ring-slate-200">
                      {t("lp_inDays").replace("{n}", String(r.days))}
                    </span>
                  </li>
                );
              })}
              {s && s.recentlyResolved.length === 0 && <li className="py-3 text-slate-500">-</li>}
            </ul>
          </Card>
          <Card title={t("lp_top")} icon={Trophy}>
            <ol className="space-y-2">
              {(s?.topTalukas ?? []).map((r, i) => (
                <li key={r.code} className="flex items-center gap-3 rounded-lg px-2 py-2 odd:bg-slate-50">
                  <span className="num grid size-8 shrink-0 place-items-center rounded-full bg-brand text-sm font-bold text-white">{i + 1}</span>
                  <span className="flex-1 font-medium">{pick(r.nameGu, r.nameEn)}</span>
                  <span className="num font-semibold text-brand-dark">{r.onTimePct.toFixed(1)}%</span>
                </li>
              ))}
            </ol>
          </Card>
        </div>

        {/* ------------------------------------------------------------ how it works */}
        <section aria-labelledby="how" className="rounded-2xl bg-brand px-5 py-8 text-white md:px-8">
          <h2 id="how" className="text-2xl font-bold">{t("lp_howTitle")}</h2>
          <ol className="mt-6 grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
            {([
              [Mic, "lp_how1", "lp_how1d"], [Sparkles, "lp_how2", "lp_how2d"],
              [UserRound, "lp_how3", "lp_how3d"], [Timer, "lp_how4", "lp_how4d"],
            ] as const).map(([Icon, title, text], i) => (
              <li key={title} className="rounded-xl bg-white/10 p-4 ring-1 ring-white/15">
                <div className="flex items-center gap-3">
                  <span className="num grid size-9 place-items-center rounded-full bg-accent text-base font-bold text-slate-950">{i + 1}</span>
                  <Icon className="size-6 text-amber-300" aria-hidden />
                </div>
                <p className="mt-3 text-lg font-semibold">{t(title)}</p>
                <p className="mt-1 text-base leading-relaxed text-white/85">{t(text)}</p>
              </li>
            ))}
          </ol>
        </section>
      </main>

      <footer className="border-t border-slate-200 bg-white">
        <div className="mx-auto grid max-w-6xl gap-4 px-4 py-8 text-sm text-slate-700 md:grid-cols-3">
          <p className="flex items-start gap-2"><Landmark className="mt-0.5 size-4 shrink-0 text-brand" aria-hidden /> {t("lp_footerOffice")}</p>
          <p className="flex items-start gap-2"><BookOpen className="mt-0.5 size-4 shrink-0 text-brand" aria-hidden /> {t("lp_helpline")}</p>
          <p className="flex items-start gap-2"><ShieldCheck className="mt-0.5 size-4 shrink-0 text-brand" aria-hidden /> {t("lp_privacy")}</p>
        </div>
      </footer>
    </div>
  );
}

// ------------------------------------------------------------------ pieces

type T = ReturnType<typeof useI18n>["t"];
type Pick = ReturnType<typeof useI18n>["pick"];

function NavBar({ lang, onLang, t, officerHome }: { lang: string; onLang: () => void; t: T; officerHome: string | null }) {
  const [open, setOpen] = useState(false);
  const menu = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const close = (e: MouseEvent | KeyboardEvent) => {
      if (e instanceof KeyboardEvent ? e.key === "Escape" : !menu.current?.contains(e.target as Node)) setOpen(false);
    };
    document.addEventListener("mousedown", close);
    document.addEventListener("keydown", close);
    return () => { document.removeEventListener("mousedown", close); document.removeEventListener("keydown", close); };
  }, [open]);

  return (
    <nav className="sticky top-0 z-30 border-b border-brand-dark/30 bg-brand text-white">
      <div className="mx-auto flex max-w-6xl items-center gap-3 px-4 py-2.5">
        <Link href="/" className="flex shrink-0 items-center gap-2 whitespace-nowrap text-lg font-bold sm:text-xl">
          <span className="grid size-9 place-items-center rounded-lg bg-white/10 ring-1 ring-white/20"><Landmark className="size-5" aria-hidden /></span>
          {t("appName")}
        </Link>
        <div className="ml-auto flex items-center gap-2">
          <button onClick={onLang} className="inline-flex min-h-11 items-center gap-1.5 rounded-lg px-3 text-sm font-medium hover:bg-white/10" aria-label={lang === "gu" ? "English" : "ગુજરાતી"}>
            <Languages className="size-4" aria-hidden /> <span>{t("language")}</span>
          </button>
          <div ref={menu} className="relative">
            <button onClick={() => setOpen((o) => !o)} aria-expanded={open} aria-haspopup="menu"
              className="inline-flex min-h-11 items-center gap-1 rounded-lg bg-white/10 px-3 text-sm font-semibold ring-1 ring-white/20 hover:bg-white/20">
              {t("lp_signIn")} <ChevronDown className="size-4" aria-hidden />
            </button>
            {open && (
              <div role="menu" className="absolute right-0 mt-2 w-56 overflow-hidden rounded-xl bg-white text-slate-900 shadow-lg ring-1 ring-slate-200">
                <Link role="menuitem" href="/citizen" className="flex min-h-12 items-center gap-3 px-4 hover:bg-slate-50">
                  <UserRound className="size-5 text-brand" aria-hidden /> {t("lp_citizen")}
                </Link>
                <Link role="menuitem" href={officerHome ?? "/login"} className="flex min-h-12 items-center gap-3 border-t border-slate-100 px-4 hover:bg-slate-50">
                  <Building2 className="size-5 text-brand" aria-hidden /> {t("lp_officer")}
                </Link>
              </div>
            )}
          </div>
          <Link href="/citizen" className="hidden min-h-11 items-center rounded-lg bg-accent px-3 text-sm font-bold text-slate-950 hover:bg-amber-400 sm:inline-flex">
            {t("lp_signUp")}
          </Link>
        </div>
      </div>
    </nav>
  );
}

function Card({ title, icon: Icon, children }: { title: string; icon: LucideIcon; children: React.ReactNode }) {
  return (
    <section className="rounded-xl bg-white p-5 shadow-sm ring-1 ring-slate-200">
      <h3 className="mb-4 flex items-center gap-2 text-lg font-bold text-slate-900"><Icon className="size-5 text-brand" aria-hidden /> {title}</h3>
      {children}
    </section>
  );
}

function StatCard({ icon: Icon, label, value, unit, tone, className = "" }: {
  icon: LucideIcon; label: string; value: string; unit?: string; tone?: "green" | "amber"; className?: string;
}) {
  const color = tone === "green" ? "text-green-800 bg-green-50 ring-green-200" : tone === "amber" ? "text-amber-900 bg-amber-50 ring-amber-200" : "text-brand bg-brand/5 ring-brand/15";
  return (
    <div className={`rounded-xl bg-white p-4 shadow-sm ring-1 ring-slate-200 ${className}`}>
      <span className={`grid size-9 place-items-center rounded-lg ring-1 ${color}`}><Icon className="size-5" aria-hidden /></span>
      <p className="mt-3 text-sm text-slate-600">{label}</p>
      <p className="num mt-0.5 text-3xl font-bold text-slate-900">{value}{unit && <span className="ml-1 text-base font-medium text-slate-600">{unit}</span>}</p>
    </div>
  );
}

function OnTimeMeter({ pct, t }: { pct: number | null; t: T }) {
  // Green above 80, amber 60-80, red below 60 - always with a text label, never colour alone.
  const band = pct == null ? null : pct >= 80 ? "good" : pct >= 60 ? "fair" : "poor";
  const color = band === "good" ? "#15803d" : band === "fair" ? "#b45309" : "#b91c1c";
  const label = band === "good" ? t("lp_onTimeGood") : band === "fair" ? t("lp_onTimeFair") : band === "poor" ? t("lp_onTimePoor") : "";
  const r = 70, c = Math.PI * r;   // a half circle
  const shown = useCountUp(pct, 1);
  return (
    <Card title={t("lp_onTime")} icon={ShieldCheck}>
      <div className="flex flex-col items-center">
        <svg viewBox="0 0 180 104" className="w-full max-w-[16rem]" role="img" aria-label={`${t("lp_onTime")}: ${pct ?? "-"}% (${label})`}>
          <path d="M 20 92 A 70 70 0 0 1 160 92" fill="none" stroke="#e2e8f0" strokeWidth="16" strokeLinecap="round" />
          {pct != null && (
            <path d="M 20 92 A 70 70 0 0 1 160 92" fill="none" stroke={color} strokeWidth="16" strokeLinecap="round"
              strokeDasharray={`${(c * Math.min(100, pct)) / 100} ${c}`} />
          )}
        </svg>
        <p className="num -mt-10 text-4xl font-bold text-slate-900">{shown}%</p>
        {band && (
          <p className="mt-2 inline-flex items-center gap-1.5 rounded-full px-3 py-1 text-sm font-semibold ring-1"
            style={{ color, borderColor: color }}>
            {band === "good" ? <BadgeCheck className="size-4" aria-hidden /> : <Clock className="size-4" aria-hidden />} {label}
          </p>
        )}
      </div>
    </Card>
  );
}

function TalukaBars({ rows, t, pick }: { rows: PublicStats["talukas"]; t: T; pick: Pick }) {
  const max = Math.max(1, ...rows.map((r) => r.resolved + r.pending));
  return (
    <Card title={t("lp_byTaluka")} icon={Landmark}>
      <div className="mb-3 flex gap-4 text-sm text-slate-700">
        <span className="inline-flex items-center gap-1.5"><span className="inline-block size-3 rounded-sm bg-green-700" /> {t("lp_resolved")}</span>
        <span className="inline-flex items-center gap-1.5"><span className="inline-block size-3 rounded-sm bg-amber-500 bg-[repeating-linear-gradient(45deg,#f59e0b_0_3px,#fbbf24_3px_6px)]" /> {t("lp_pending")}</span>
      </div>
      <ul className="space-y-3">
        {rows.map((r) => (
          <li key={r.code}>
            <div className="flex justify-between text-sm">
              <span className="font-medium">{pick(r.nameGu, r.nameEn)}</span>
              <span className="num text-slate-600">{r.resolved} / {r.resolved + r.pending}</span>
            </div>
            <div className="mt-1 flex h-4 overflow-hidden rounded-full bg-slate-100" role="img"
              aria-label={`${pick(r.nameGu, r.nameEn)}: ${t("lp_resolved")} ${r.resolved}, ${t("lp_pending")} ${r.pending}`}>
              <span className="bg-green-700" style={{ width: `${(100 * r.resolved) / max}%` }} />
              {/* Striped, so pending stays distinct from resolved in greyscale. */}
              <span className="bg-[repeating-linear-gradient(45deg,#f59e0b_0_4px,#fbbf24_4px_8px)]" style={{ width: `${(100 * r.pending) / max}%` }} />
            </div>
          </li>
        ))}
      </ul>
    </Card>
  );
}

function CategoryBars({ rows, t, pick }: { rows: PublicStats["categories"]; t: T; pick: Pick }) {
  const max = Math.max(1, ...rows.map((r) => r.count));
  return (
    <Card title={t("lp_byCategory")} icon={FileText}>
      <ul className="space-y-2.5">
        {rows.map((r) => {
          const Icon = CATEGORY_ICON[r.code] ?? FileText;
          return (
            <li key={r.code} className="grid grid-cols-[1.75rem_minmax(0,8rem)_1fr_auto] items-center gap-2">
              <Icon className="size-5 text-brand" aria-hidden />
              <span className="truncate text-sm font-medium">{pick(r.nameGu, r.nameEn)}</span>
              <span className="h-3 rounded-full bg-slate-100" aria-hidden>
                <span className="block h-3 rounded-full bg-brand" style={{ width: `${(100 * r.count) / max}%` }} />
              </span>
              <span className="num w-10 text-right text-sm text-slate-700">{r.count}</span>
            </li>
          );
        })}
      </ul>
    </Card>
  );
}

/** A simple phone with a microphone and sound waves - drawn inline, no image download. */
function PhoneIllustration() {
  return (
    <svg viewBox="0 0 320 300" className="mx-auto w-full max-w-sm" aria-hidden>
      <circle cx="160" cy="150" r="130" fill="#1e3a8a" opacity="0.06" />
      <circle cx="160" cy="150" r="95" fill="#1e3a8a" opacity="0.06" />
      <rect x="105" y="30" width="110" height="230" rx="22" fill="#ffffff" stroke="#1e3a8a" strokeWidth="5" />
      <rect x="140" y="42" width="40" height="6" rx="3" fill="#cbd5e1" />
      <rect x="120" y="62" width="70" height="22" rx="11" fill="#e2e8f0" />
      <rect x="132" y="94" width="68" height="22" rx="11" fill="#dbeafe" />
      <rect x="120" y="126" width="58" height="22" rx="11" fill="#e2e8f0" />
      <circle cx="160" cy="205" r="30" fill="#f59e0b" />
      <rect x="152" y="188" width="16" height="26" rx="8" fill="#0f172a" />
      <path d="M145 206a15 15 0 0 0 30 0" fill="none" stroke="#0f172a" strokeWidth="4" strokeLinecap="round" />
      <path d="M160 221v8" stroke="#0f172a" strokeWidth="4" strokeLinecap="round" />
      <path d="M232 180a40 40 0 0 0 0-50" fill="none" stroke="#f59e0b" strokeWidth="6" strokeLinecap="round" />
      <path d="M252 195a62 62 0 0 0 0-80" fill="none" stroke="#f59e0b" strokeWidth="6" strokeLinecap="round" opacity="0.6" />
      <path d="M88 180a40 40 0 0 1 0-50" fill="none" stroke="#1e3a8a" strokeWidth="6" strokeLinecap="round" opacity="0.5" />
    </svg>
  );
}
