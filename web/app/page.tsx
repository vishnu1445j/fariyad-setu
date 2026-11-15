"use client";

// The public home page, in the team's reference design (Stitch "Nagarpalika Civic Redressal
// Portal", 2026-11-15): utility bar, header, a hero with "track your complaint", citizen and
// officer entry cards, complaint subjects, a navy live-figures band, four steps, a "file a
// complaint" panel, recently resolved complaints and a help band.
//
// Every number comes from GET /api/public/stats (aggregates only, cached 5 minutes) and the
// subjects from /api/masters/sub-categories. Nothing personal reaches this page, and the
// reference's invented parts (helpline numbers, municipality counts, named reviews,
// certifications) are left out on purpose.

import Link from "next/link";
import dynamic from "next/dynamic";
import { useEffect, useMemo, useRef, useState } from "react";
import { useRouter } from "next/navigation";
import { useQuery } from "@tanstack/react-query";
import {
  ArrowRight, BadgeCheck, Bell, Building2, Camera, CheckCircle2, CircleHelp, Clock, FileSearch, Hash, Inbox,
  KeyRound, MapPin, Mic, PhoneCall, Plus, ShieldCheck, Smartphone, Sparkles, Timer, Trophy, UserRound,
  UserRoundCheck, Users,
} from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { CategoryIcon } from "@/components/CategoryIcon";
import { PortalFooter, PortalHeader, UtilityBar } from "@/components/portal/PortalChrome";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

const TrendChart = dynamic(() => import("@/components/landing/TrendChart"), {
  ssr: false,
  loading: () => <div className="h-[240px] animate-pulse rounded bg-slate-100" />,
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
interface SubCategory { code: string; nameGu: string; nameEn: string; categoryCode: string; categoryNameGu: string }

/** Counts up once; shows the final number at once for reduced motion. Indian digit grouping. */
function useCountUp(target: number | null | undefined, decimals = 0) {
  const [value, setValue] = useState<number | null>(null);
  const started = useRef(false);
  useEffect(() => {
    if (target == null) return;
    if (window.matchMedia("(prefers-reduced-motion: reduce)").matches || started.current) { setValue(target); return; }
    started.current = true;
    const start = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      const p = Math.min(1, (now - start) / 800);
      setValue(target * (1 - Math.pow(1 - p, 3)));
      if (p < 1) frame = requestAnimationFrame(tick);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [target]);
  return value == null ? "–" : value.toLocaleString("en-IN", { minimumFractionDigits: decimals, maximumFractionDigits: decimals });
}

const section = "mx-auto max-w-7xl px-4";
const card = "rounded border border-slate-200 bg-white shadow-[0_1px_3px_0_rgba(15,52,96,0.05)]";
const eyebrow = "text-xs font-bold uppercase tracking-wide text-saffron";

export default function HomePage() {
  const { pick } = useI18n();
  const stats = useQuery({ queryKey: ["public-stats"], queryFn: () => api<PublicStats>("/api/public/stats"), staleTime: 5 * 60_000 });
  const subs = useQuery({ queryKey: ["sub-categories"], queryFn: () => api<SubCategory[]>("/api/masters/sub-categories"), staleTime: 60 * 60_000 });
  const s = stats.data;

  return (
    <div className="min-h-screen bg-surface text-slate-900">
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:left-4 focus:top-4 focus:z-50 focus:rounded focus:bg-white focus:px-3 focus:py-2">
        {pick("મુખ્ય વિભાગ પર જાઓ", "Skip to main content")}
      </a>
      <UtilityBar />
      <PortalHeader />

      {/* the reference's alert strip, used for the honest sample-data notice */}
      <div className="bg-saffron text-white">
        <div className={`${section} flex flex-wrap items-center gap-x-4 gap-y-1 py-2 text-sm`}>
          <span className="inline-flex items-center gap-2 font-semibold">
            <Sparkles className="size-4" aria-hidden />
            {pick("ગ્રામ પંચાયત, તાલુકા કે જિલ્લા સ્તરની કોઈ પણ ફરિયાદ - એક જ જગ્યાએ, ગુજરાતીમાં.", "Any Gram Panchayat, taluka or district complaint - in one place, in Gujarati.")}
          </span>
          <span className="ml-auto inline-flex items-center gap-1.5 text-white/90"><Clock className="size-4" aria-hidden /> {pick("24x7 ઑનલાઇન નોંધણી", "24x7 online filing")}</span>
        </div>
      </div>

      <main id="main">
        <Hero s={s} />
        <PortalEntry />
        <Subjects stats={s} subs={subs.data ?? []} />
        <LiveBand s={s} />
        <Insights s={s} />
        <Steps />
        <FilePanel />
        <Recent s={s} />
        <HelpBand />
      </main>
      <PortalFooter />
    </div>
  );
}

// ------------------------------------------------------------------ hero + track

function Hero({ s }: { s?: PublicStats }) {
  const { pick } = useI18n();
  return (
    <section className="relative overflow-hidden border-b border-slate-200 bg-[linear-gradient(180deg,#ffffff_0%,#f8f9ff_100%)]">
      {/* faint grid, like the reference's hero texture */}
      <div aria-hidden className="pointer-events-none absolute inset-0 bg-[linear-gradient(#0f34600a_1px,transparent_1px),linear-gradient(90deg,#0f34600a_1px,transparent_1px)] bg-[size:32px_32px]" />
      <div className={`${section} relative grid items-center gap-10 py-12 lg:grid-cols-[1.25fr_1fr] lg:py-16`}>
        <div>
          <p className="inline-flex items-center gap-2 rounded-full border border-emerald-200 bg-emerald-50 px-3 py-1 text-sm font-semibold text-emerald-800">
            <BadgeCheck className="size-4" aria-hidden /> {pick("AI આધારિત · ગુજરાતી અવાજ અને લખાણ", "AI-powered · Gujarati voice and text")}
          </p>
          <h1 className="mt-4 text-[1.9rem] font-bold leading-[1.3] text-brand sm:text-[2.6rem]">
            {pick("બોલો તમારી ફરિયાદ,", "Speak your complaint,")}<br />
            <span className="text-saffron">{pick("સાચા અધિકારી સુધી - સમયસર.", "it reaches the right officer - on time.")}</span>
          </h1>
          <p className="mt-4 max-w-2xl text-lg leading-relaxed text-slate-700">
            {pick("બોટાદ જિલ્લાના દરેક ગામ માટે: પાણી, ગટર, રસ્તા, લાઇટ, પેન્શન કે યોજનાની ફરિયાદ ગુજરાતીમાં બોલો અથવા લખો. AI વિષય ઓળખે છે, જવાબદાર અધિકારીને સોંપે છે અને સમયમર્યાદા પર નજર રાખે છે.",
              "For every village in Botad district: speak or type a complaint about water, drainage, roads, lights, pensions or schemes in Gujarati. AI finds the subject, assigns the responsible officer and watches the deadline.")}
          </p>
          <div className="mt-7 flex flex-col gap-3 sm:flex-row">
            <Link href="/citizen" className="inline-flex min-h-13 items-center justify-center gap-2 rounded bg-saffron px-6 text-lg font-bold text-white shadow-sm transition-colors duration-150 hover:bg-saffron-dark">
              <Plus className="size-5" aria-hidden /> {pick("નવી ફરિયાદ નોંધાવો", "File a new complaint")}
            </Link>
            <a href="#track" className="inline-flex min-h-13 items-center justify-center gap-2 rounded border border-slate-300 bg-white px-6 text-lg font-semibold text-brand transition-colors duration-150 hover:border-brand">
              <FileSearch className="size-5" aria-hidden /> {pick("સ્થિતિ ટ્રૅક કરો", "Track status")}
            </a>
          </div>
          <ul className="mt-6 flex flex-wrap gap-x-6 gap-y-2 text-sm font-medium text-slate-700">
            <li className="inline-flex items-center gap-1.5"><CheckCircle2 className="size-4 text-emerald" aria-hidden /> {pick("દરેક ફરિયાદની સમયમર્યાદા", "A deadline for every complaint")}</li>
            <li className="inline-flex items-center gap-1.5"><Bell className="size-4 text-emerald" aria-hidden /> {pick("દરેક પગલે SMS અને સૂચના", "SMS and alerts at every step")}</li>
            <li className="inline-flex items-center gap-1.5"><Timer className="size-4 text-emerald" aria-hidden /> {pick("મોડું થાય તો આપમેળે ઉપર", "Delays go up automatically")}</li>
          </ul>
        </div>
        <TrackCard onTime={s?.resolvedWithinSlaPct ?? null} />
      </div>
    </section>
  );
}

function TrackCard({ onTime }: { onTime: number | null }) {
  const { pick } = useI18n();
  const router = useRouter();
  const [no, setNo] = useState("");
  const [error, setError] = useState<string | null>(null);
  const valid = /^BTD-\d{2}-\d{5}$/i;

  function go() {
    const v = no.trim().toUpperCase();
    if (!valid.test(v)) { setError(pick("નંબર આ રીતે લખો: BTD-26-00412", "Write the number like this: BTD-26-00412")); return; }
    router.push(`/status/${v}`);
  }

  return (
    <div id="track" className={`${card} scroll-mt-28 overflow-hidden`}>
      <div className="h-1.5 bg-[linear-gradient(90deg,#0f3460,#e65100)]" aria-hidden />
      <div className="p-6">
        <div className="flex items-start justify-between gap-3">
          <div>
            <p className={eyebrow}>{pick("ઝડપી સ્થિતિ તપાસ", "Quick status check")}</p>
            <h2 className="mt-1 text-2xl font-bold text-brand">{pick("ફરિયાદનું સ્ટેટસ જાણો", "Track your complaint")}</h2>
          </div>
          <span className="grid size-11 place-items-center rounded bg-brand/5 text-brand"><FileSearch className="size-6" aria-hidden /></span>
        </div>
        <p className="mt-2 text-slate-700">{pick("ફરિયાદ નોંધાતાં SMS માં મળેલો નંબર લખો. કોઈ પ્રવેશ જરૂરી નથી.", "Enter the number from your SMS. No sign-in needed.")}</p>
        <form className="mt-4" onSubmit={(e) => { e.preventDefault(); go(); }} noValidate>
          <label htmlFor="track-no" className="flex justify-between text-sm font-semibold text-slate-800">
            {pick("ફરિયાદ નંબર", "Complaint number")} <span className="font-normal text-slate-500">{pick("દા.ત.", "e.g.")} BTD-26-00412</span>
          </label>
          <div className="mt-1 flex items-center rounded border border-slate-300 bg-white focus-within:border-saffron-bright">
            <Hash className="ml-3 size-5 text-slate-500" aria-hidden />
            <input id="track-no" value={no} onChange={(e) => { setNo(e.target.value); setError(null); }}
              placeholder="BTD-YY-NNNNN" autoComplete="off" aria-invalid={!!error} aria-describedby={error ? "track-err" : undefined}
              className="num min-h-12 w-full bg-transparent px-3 text-base uppercase tracking-wide outline-none" />
          </div>
          {error && <p id="track-err" role="alert" className="mt-1.5 text-sm font-medium text-red-700">{error}</p>}
          <button className="mt-3 inline-flex min-h-12 w-full items-center justify-center gap-2 rounded bg-brand-dark font-bold text-white transition-colors duration-150 hover:bg-brand">
            <FileSearch className="size-5" aria-hidden /> {pick("ફરિયાદ સ્થિતિ તપાસો", "Check status")}
          </button>
        </form>
        <div className="mt-4 flex flex-wrap items-center justify-between gap-2 border-t border-slate-100 pt-4 text-sm">
          <span className="text-slate-600">{pick("નંબર ભૂલી ગયા? એપમાં 'મારી ફરિયાદો' જુઓ.", "Lost the number? See 'My complaints' in the app.")}</span>
          {onTime != null && (
            <span className="num inline-flex items-center gap-1 rounded border border-emerald-200 bg-emerald-50 px-2 py-0.5 font-semibold text-emerald-800">
              <ShieldCheck className="size-4" aria-hidden /> {onTime.toFixed(1)}% {pick("સમયસર", "on time")}
            </span>
          )}
        </div>
      </div>
    </div>
  );
}

// ------------------------------------------------------------------ citizen / officer entry

function PortalEntry() {
  const { pick } = useI18n();
  const tick = (text: string, dark = false) => (
    <li className="flex gap-2"><CheckCircle2 className={`mt-0.5 size-4 shrink-0 ${dark ? "text-emerald-300" : "text-saffron"}`} aria-hidden />{text}</li>
  );
  return (
    <section className={`${section} py-14`} aria-labelledby="entry-title">
      <div className="mx-auto max-w-3xl text-center">
        <p className={eyebrow}>{pick("સુરક્ષિત પ્રવેશ", "Secure access")}</p>
        <h2 id="entry-title" className="mt-1 text-3xl font-bold text-brand">{pick("નાગરિક અને અધિકારી પ્રવેશ", "Citizen and officer access")}</h2>
        <p className="mt-2 text-slate-700">{pick("નાગરિકો મોબાઇલ OTP થી પ્રવેશે; અધિકારીઓ જિલ્લા કચેરીએ આપેલા ખાતાથી.", "Citizens sign in with a mobile OTP; officers with the account the district office gives them.")}</p>
      </div>
      <div className="mt-8 grid gap-6 lg:grid-cols-2">
        <div className={`${card} border-l-4 border-l-saffron-bright p-6`}>
          <div className="flex items-start gap-4">
            <span className="grid size-12 shrink-0 place-items-center rounded bg-orange-50 text-saffron"><UserRound className="size-6" aria-hidden /></span>
            <div>
              <span className="rounded bg-orange-50 px-2 py-0.5 text-xs font-bold text-saffron">{pick("નાગરિક સેવા", "Citizen service")}</span>
              <h3 className="mt-1 text-2xl font-bold text-slate-900">{pick("નાગરિક પ્રવેશ અને નવી નોંધણી", "Citizen login and sign-up")}</h3>
              <p className="text-sm text-slate-600">{pick("પાસવર્ડ નહીં - ફક્ત 10 આંકડાનો મોબાઇલ નંબર અને OTP.", "No password - just your 10-digit mobile number and an OTP.")}</p>
            </div>
          </div>
          <ul className="mt-5 space-y-2 text-slate-800">
            {tick(pick("ઘરે બેઠાં 1 મિનિટમાં બોલીને ફરિયાદ", "Speak a complaint from home in a minute"))}
            {tick(pick("ફોટો અને સ્થાન સાથે (વૈકલ્પિક)", "With a photo and location (optional)"))}
            {tick(pick("દરેક પગલે સૂચના અને SMS", "Alerts and SMS at every step"))}
            {tick(pick("કામ પછી 👍 / 👎 - કામ ન થયું તો ફરી ખૂલે", "👍 / 👎 after the work - not done reopens it"))}
          </ul>
          <div className="mt-6 flex flex-col gap-3 sm:flex-row">
            <Link href="/citizen" className="inline-flex min-h-12 flex-1 items-center justify-center gap-2 rounded bg-saffron px-5 font-bold text-white hover:bg-saffron-dark">
              <Smartphone className="size-5" aria-hidden /> {pick("મોબાઇલ OTP થી પ્રવેશ", "Sign in with mobile OTP")}
            </Link>
            <Link href="/citizen/signup" className="inline-flex min-h-12 items-center justify-center gap-2 rounded border border-slate-300 px-5 font-semibold text-brand hover:border-brand">
              <Users className="size-5" aria-hidden /> {pick("નવી નોંધણી", "New sign-up")}
            </Link>
          </div>
        </div>

        <div className="rounded bg-brand p-6 text-white">
          <div className="flex items-start gap-4">
            <span className="grid size-12 shrink-0 place-items-center rounded bg-white/10"><Building2 className="size-6" aria-hidden /></span>
            <div>
              <span className="rounded bg-white/10 px-2 py-0.5 text-xs font-bold text-amber-300">{pick("ફક્ત અધિકૃત સ્ટાફ", "Authorised staff only")}</span>
              <h3 className="mt-1 text-2xl font-bold">{pick("અધિકારી અને કચેરી ડેસ્ક", "Officer and office desk")}</h3>
              <p className="text-sm text-white/80">{pick("તલાટી, શાખા અધિકારી, TDO, DDO અને ઓપરેટર", "Talati, branch officer, TDO, DDO and operator")}</p>
            </div>
          </div>
          <ul className="mt-5 space-y-2 text-white/90">
            {tick(pick("વિસ્તાર પ્રમાણે ફરિયાદોની કતાર, લાઇવ", "A live queue of complaints for your area"), true)}
            {tick(pick("સમયમર્યાદા પર નજર અને આપમેળે એસ્કેલેશન", "Deadline tracking and automatic escalation"), true)}
            {tick(pick("કામના પુરાવા તરીકે ફોટો સાથે ઉકેલ", "Resolve with a proof photo"), true)}
            {tick(pick("DDO ડેશબોર્ડ, અહેવાલ અને ઓડિટ લોગ", "DDO dashboard, reports and audit log"), true)}
          </ul>
          <div className="mt-6 flex flex-col gap-3 sm:flex-row">
            <Link href="/login" className="inline-flex min-h-12 flex-1 items-center justify-center gap-2 rounded bg-white px-5 font-bold text-brand hover:bg-slate-100">
              <KeyRound className="size-5" aria-hidden /> {pick("ઈમેલ અને પાસવર્ડથી પ્રવેશ", "Sign in with email and password")}
            </Link>
            <Link href="/system" className="inline-flex min-h-12 items-center justify-center gap-2 rounded border border-white/30 px-5 font-semibold hover:bg-white/10">
              <CircleHelp className="size-5" aria-hidden /> {pick("સિસ્ટમ સ્થિતિ", "System status")}
            </Link>
          </div>
        </div>
      </div>
    </section>
  );
}

// ------------------------------------------------------------------ subjects

function Subjects({ stats, subs }: { stats?: PublicStats; subs: SubCategory[] }) {
  const { pick } = useI18n();
  // The subjects come from the taxonomy (data/taxonomy.json) via the API: names and examples are real.
  const groups = useMemo(() => {
    const byCode = new Map<string, { code: string; nameGu: string; nameEn: string; examples: SubCategory[] }>();
    for (const sc of subs) {
      const g = byCode.get(sc.categoryCode) ?? { code: sc.categoryCode, nameGu: sc.categoryNameGu, nameEn: sc.categoryCode, examples: [] };
      g.examples.push(sc);
      byCode.set(sc.categoryCode, g);
    }
    for (const c of stats?.categories ?? []) {
      const g = byCode.get(c.code);
      if (g) g.nameEn = c.nameEn;
    }
    return [...byCode.values()].filter((g) => g.code !== "other").slice(0, 8);
  }, [subs, stats]);

  return (
    <section className="border-y border-slate-200 bg-white py-14" aria-labelledby="subjects-title">
      <div className={section}>
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <p className={eyebrow}>{pick("સેવા વર્ગીકરણ", "Service categories")}</p>
            <h2 id="subjects-title" className="mt-1 text-3xl font-bold text-brand">{pick("મુખ્ય ફરિયાદ વિષયો", "Main complaint subjects")}</h2>
            <p className="mt-1 text-slate-700">{pick("વિષય પસંદ કરવાની જરૂર નથી - બોલો, AI જાતે ઓળખશે. અહીં ફક્ત ઉદાહરણો છે.", "No need to pick a subject - just speak and AI finds it. These are examples.")}</p>
          </div>
          <Link href="/citizen" className="inline-flex items-center gap-1 font-semibold text-saffron hover:underline">
            {pick("ફરિયાદ નોંધાવો", "File a complaint")} <ArrowRight className="size-4" aria-hidden />
          </Link>
        </div>
        <ul className="mt-8 grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {(groups.length ? groups : Array.from({ length: 8 }, () => null)).map((g, i) => (
            <li key={g?.code ?? i}>
              {g ? (
                <Link href="/citizen" className={`${card} group flex h-full flex-col p-5 transition-[border-color,box-shadow] duration-150 hover:border-slate-300 hover:shadow-md`}>
                  <span className="grid size-11 place-items-center rounded bg-brand/5 text-brand"><CategoryIcon code={g.code} className="size-6" /></span>
                  <span className="mt-3 text-lg font-bold text-slate-900">{pick(g.nameGu, g.nameEn)}</span>
                  <span className="text-xs font-medium text-slate-500">{g.nameEn}</span>
                  <span className="mt-2 line-clamp-2 text-sm text-slate-700">{g.examples.slice(0, 3).map((x) => pick(x.nameGu, x.nameEn)).join(", ")}</span>
                  <span className="mt-auto flex items-center justify-between pt-4 text-sm font-semibold text-saffron">
                    {pick("ફરિયાદ કરો", "Complain")} <ArrowRight className="size-4 transition-transform duration-150 group-hover:translate-x-0.5" aria-hidden />
                  </span>
                </Link>
              ) : <div className={`${card} h-44 animate-pulse`} />}
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

// ------------------------------------------------------------------ live figures (navy band)

function LiveBand({ s }: { s?: PublicStats }) {
  const { pick } = useI18n();
  const total = useCountUp(s?.total);
  const resolved = useCountUp(s?.resolved);
  const pending = useCountUp(s?.pending);
  const avg = useCountUp(s?.avgResolutionDays, 1);
  const onTime = s?.resolvedWithinSlaPct ?? null;
  const asOf = s ? new Date(s.asOf).toLocaleTimeString("en-IN", { hour: "2-digit", minute: "2-digit", timeZone: "Asia/Kolkata" }) : "–";

  const tile = (icon: LucideIcon, label: string, value: string, note: string, highlight = false) => {
    const Icon = icon;
    return (
      <div className={`rounded p-5 ${highlight ? "bg-emerald-600/20 ring-1 ring-emerald-400/40" : "bg-white/5 ring-1 ring-white/10"}`}>
        <div className="flex items-center justify-between text-sm font-semibold text-white/80">{label}<Icon className="size-5" aria-hidden /></div>
        <p className="num mt-3 text-4xl font-bold">{value}</p>
        <p className="mt-1 text-sm text-white/70">{note}</p>
      </div>
    );
  };

  return (
    <section id="stats" className="scroll-mt-24 bg-brand-dark py-14 text-white" aria-labelledby="live-title">
      <div className={section}>
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <p className="inline-flex items-center gap-2 text-xs font-bold uppercase tracking-wide text-emerald-300">
              <span className="relative flex size-2.5"><span className="absolute inline-flex size-full animate-ping rounded-full bg-emerald-400 opacity-60 motion-reduce:hidden" /><span className="relative inline-flex size-2.5 rounded-full bg-emerald-400" /></span>
              {pick("લાઇવ આંકડા", "Live figures")}
            </p>
            <h2 id="live-title" className="mt-1 text-3xl font-bold">{pick("પારદર્શિતા અને પરિણામો", "Transparency and results")}</h2>
          </div>
          <span className="rounded bg-white/10 px-3 py-1.5 text-sm text-white/85">{pick("છેલ્લે તાજું", "Last refreshed")}: <span className="num">{asOf}</span></span>
        </div>
        {s?.sampleData && (
          <p className="mt-4 inline-flex items-center gap-2 rounded bg-amber-400/15 px-3 py-1.5 text-sm text-amber-200 ring-1 ring-amber-300/30">
            <Sparkles className="size-4" aria-hidden /> {pick("નમૂના માહિતી: ગામો અને ફરિયાદો ડેમો માટે બનાવેલાં છે.", "Sample data: villages and complaints are made up for the demo.")}
          </p>
        )}
        <div className="mt-8 grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
          {tile(Inbox, pick("કુલ નોંધાયેલી ફરિયાદો", "Complaints filed"), total, pick("બોટાદ જિલ્લાનાં બધાં ગામોમાંથી", "From every village in Botad district"))}
          {tile(BadgeCheck, pick("ઉકેલાયેલી", "Resolved"), resolved, onTime != null ? `${onTime.toFixed(1)}% ${pick("સમયમર્યાદામાં", "within the deadline")}` : "", true)}
          {tile(Clock, pick("કામ ચાલુ", "In progress"), pending, `${pick("આજે નવી", "New today")}: ${s?.newToday ?? "–"}`)}
          {tile(Timer, pick("સરેરાશ ઉકેલ સમય", "Average time to resolve"), `${avg} ${pick("દિવસ", "days")}`, pick("નોંધણીથી ઉકેલ સુધી", "From filing to resolution"))}
        </div>
        <div className="mt-6 flex flex-wrap items-center gap-5 rounded bg-white/5 p-5 ring-1 ring-white/10">
          <div className="relative grid size-16 shrink-0 place-items-center">
            <svg viewBox="0 0 36 36" className="absolute inset-0 -rotate-90" aria-hidden>
              <circle cx="18" cy="18" r="15.5" fill="none" stroke="rgba(255,255,255,.15)" strokeWidth="3.5" />
              <circle cx="18" cy="18" r="15.5" fill="none" stroke="#34d399" strokeWidth="3.5" strokeLinecap="round"
                strokeDasharray={`${(97.4 * (onTime ?? 0)) / 100} 97.4`} />
            </svg>
            <span className="num text-sm font-bold">{onTime != null ? `${Math.round(onTime)}%` : "–"}</span>
          </div>
          <div className="min-w-0 flex-1">
            <p className="text-lg font-bold">{pick("સમયમર્યાદામાં ઉકેલ", "Resolved within the deadline")}</p>
            <p className="text-sm text-white/75">{pick("દરેક વિષયની સમયમર્યાદા નિયમ કોષ્ટકમાંથી; મોડું થાય તો TDO અને DDO સુધી આપમેળે જાય છે.", "Each subject's deadline comes from the rules table; delays go up to the TDO and DDO automatically.")}</p>
          </div>
          <Link href="/status" className="inline-flex min-h-11 items-center gap-2 rounded border border-white/30 px-4 font-semibold hover:bg-white/10">
            {pick("કોઈ પણ ફરિયાદની સ્થિતિ", "Any complaint's status")} <ArrowRight className="size-4" aria-hidden />
          </Link>
        </div>
      </div>
    </section>
  );
}

// ------------------------------------------------------------------ charts: taluka, subject, trend, leaderboard

function Insights({ s }: { s?: PublicStats }) {
  const { pick } = useI18n();
  const maxT = Math.max(1, ...(s?.talukas ?? []).map((r) => r.resolved + r.pending));
  const maxC = Math.max(1, ...(s?.categories ?? []).map((r) => r.count));
  return (
    <section className={`${section} grid gap-6 py-14 lg:grid-cols-2`} aria-label={pick("વિગતવાર આંકડા", "Detailed figures")}>
      <div className={`${card} p-6`}>
        <h3 className="flex items-center gap-2 text-lg font-bold text-slate-900"><MapPin className="size-5 text-brand" aria-hidden /> {pick("તાલુકા પ્રમાણે", "By taluka")}</h3>
        <div className="mt-3 flex gap-4 text-sm text-slate-700">
          <span className="inline-flex items-center gap-1.5"><span className="inline-block size-3 rounded-sm bg-emerald" /> {pick("ઉકેલાઈ", "Resolved")}</span>
          <span className="inline-flex items-center gap-1.5"><span className="inline-block size-3 rounded-sm bg-[repeating-linear-gradient(45deg,#e65100_0_3px,#fdba74_3px_6px)]" /> {pick("બાકી", "Pending")}</span>
        </div>
        <ul className="mt-4 space-y-4">
          {(s?.talukas ?? []).map((r) => (
            <li key={r.code}>
              <div className="flex justify-between text-sm"><span className="font-semibold">{pick(r.nameGu, r.nameEn)}</span><span className="num text-slate-600">{r.resolved} / {r.resolved + r.pending}</span></div>
              <div className="mt-1 flex h-3.5 overflow-hidden rounded-sm bg-slate-100" role="img"
                aria-label={`${pick(r.nameGu, r.nameEn)}: ${pick("ઉકેલાઈ", "resolved")} ${r.resolved}, ${pick("બાકી", "pending")} ${r.pending}`}>
                <span className="bg-emerald" style={{ width: `${(100 * r.resolved) / maxT}%` }} />
                <span className="bg-[repeating-linear-gradient(45deg,#e65100_0_4px,#fdba74_4px_8px)]" style={{ width: `${(100 * r.pending) / maxT}%` }} />
              </div>
            </li>
          ))}
        </ul>
      </div>

      <div className={`${card} p-6`}>
        <h3 className="flex items-center gap-2 text-lg font-bold text-slate-900"><Trophy className="size-5 text-brand" aria-hidden /> {pick("સમયસર ઉકેલમાં આગળ", "Best on-time record")}</h3>
        <ol className="mt-4 space-y-2">
          {(s?.topTalukas ?? []).map((r, i) => (
            <li key={r.code} className="flex items-center gap-3 rounded border border-slate-100 px-3 py-2.5">
              <span className={`num grid size-8 shrink-0 place-items-center rounded-full text-sm font-bold ${i === 0 ? "bg-saffron text-white" : "bg-brand/10 text-brand"}`}>{i + 1}</span>
              <span className="flex-1 font-semibold">{pick(r.nameGu, r.nameEn)}</span>
              <span className="num text-sm text-slate-600">{r.resolved} {pick("ઉકેલ", "resolved")}</span>
              <span className="num w-16 text-right font-bold text-brand">{r.onTimePct.toFixed(1)}%</span>
            </li>
          ))}
        </ol>
      </div>

      <div className={`${card} p-6`}>
        <h3 className="flex items-center gap-2 text-lg font-bold text-slate-900"><Sparkles className="size-5 text-brand" aria-hidden /> {pick("વિષય પ્રમાણે", "By subject")}</h3>
        <ul className="mt-4 space-y-2.5">
          {(s?.categories ?? []).map((r) => (
            <li key={r.code} className="grid grid-cols-[1.75rem_minmax(0,9rem)_1fr_auto] items-center gap-2">
              <CategoryIcon code={r.code} className="size-5 text-brand" />
              <span className="truncate text-sm font-medium">{pick(r.nameGu, r.nameEn)}</span>
              <span className="h-2.5 rounded-sm bg-slate-100" aria-hidden><span className="block h-2.5 rounded-sm bg-brand" style={{ width: `${(100 * r.count) / maxC}%` }} /></span>
              <span className="num w-10 text-right text-sm text-slate-700">{r.count}</span>
            </li>
          ))}
        </ul>
      </div>

      <div className={`${card} p-6`}>
        <h3 className="flex items-center gap-2 text-lg font-bold text-slate-900"><Clock className="size-5 text-brand" aria-hidden /> {pick("છેલ્લાં 12 અઠવાડિયાં", "Last 12 weeks")}</h3>
        {s ? (
          <>
            <TrendChart
              data={s.weeks.map((w) => ({ label: `${w.weekStart.slice(8, 10)}/${w.weekStart.slice(5, 7)}`, received: w.received, resolved: w.resolved }))}
              receivedLabel={pick("મળેલી", "Received")} resolvedLabel={pick("ઉકેલાઈ", "Resolved")}
            />
            <details className="mt-2 text-sm">
              <summary className="cursor-pointer text-brand underline">{pick("આંકડા કોષ્ટક રૂપે", "The numbers as a table")}</summary>
              <table className="num mt-2 w-full text-left">
                <thead><tr className="text-slate-600"><th className="py-1">{pick("અઠવાડિયું", "Week")}</th><th>{pick("મળેલી", "Received")}</th><th>{pick("ઉકેલાઈ", "Resolved")}</th></tr></thead>
                <tbody>{s.weeks.map((w) => <tr key={w.weekStart}><td className="py-0.5">{w.weekStart}</td><td>{w.received}</td><td>{w.resolved}</td></tr>)}</tbody>
              </table>
            </details>
          </>
        ) : <div className="h-[240px] animate-pulse rounded bg-slate-100" />}
      </div>
    </section>
  );
}

// ------------------------------------------------------------------ four steps

function Steps() {
  const { pick } = useI18n();
  const steps: [LucideIcon, string, string, string][] = [
    [Smartphone, pick("મોબાઇલ OTP થી પ્રવેશ", "Sign in with a mobile OTP"), pick("10 આંકડાનો નંબર અને SMS માં આવેલો કોડ. પાસવર્ડ નહીં.", "Your 10-digit number and the code from SMS. No password."), "bg-saffron text-white"],
    [Mic, pick("બોલો કે લખો", "Speak or type"), pick("ગુજરાતીમાં ફરિયાદ; ફોટો અને સ્થાન ઉમેરી શકો.", "Your complaint in Gujarati; add a photo and location if you like."), "bg-brand text-white"],
    [UserRoundCheck, pick("સાચા અધિકારીને સોંપણી", "Assigned to the right officer"), pick("AI વિષય અને ગામ ઓળખે; નિયમ પ્રમાણે શાખા અને સમયમર્યાદા.", "AI finds the subject and village; rules set the branch and deadline."), "bg-brand text-white"],
    [BadgeCheck, pick("ઉકેલ અને પ્રતિભાવ", "Resolution and feedback"), pick("કામ પૂરું થતાં ફોટો સાથે સૂચના; તમે 👍 કે 👎 આપો.", "A notice with a photo when it is done; you give 👍 or 👎."), "bg-emerald text-white"],
  ];
  return (
    <section id="how" className="scroll-mt-24 border-y border-slate-200 bg-white py-14" aria-labelledby="steps-title">
      <div className={section}>
        <div className="mx-auto max-w-3xl text-center">
          <p className={eyebrow}>{pick("સરળ પ્રક્રિયા", "Simple process")}</p>
          <h2 id="steps-title" className="mt-1 text-3xl font-bold text-brand">{pick("ફરિયાદ નિવારણ - 4 સરળ પગલાં", "Getting a complaint solved - 4 simple steps")}</h2>
        </div>
        <ol className="mt-10 grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
          {steps.map(([Icon, title, text, tone], i) => (
            <li key={title} className={`${card} relative p-5`}>
              <div className="flex items-center justify-between">
                <span className={`num grid size-9 place-items-center rounded text-base font-bold ${tone}`}>{i + 1}</span>
                <Icon className="size-6 text-slate-400" aria-hidden />
              </div>
              <p className="mt-4 text-lg font-bold text-slate-900">{title}</p>
              <p className="mt-1 text-slate-700">{text}</p>
            </li>
          ))}
        </ol>
        <p className="mt-6 flex flex-wrap items-center gap-2 rounded border border-orange-200 bg-orange-50 px-4 py-3 text-sm font-medium text-orange-950">
          <CircleHelp className="size-5 shrink-0 text-saffron" aria-hidden />
          {pick("સ્માર્ટફોન નથી? ગ્રામ પંચાયત કચેરી કે તાલુકા કચેરીમાં ઓપરેટર કાગળ કે ફોન પરથી તમારી ફરિયાદ નોંધશે - તે પણ આ જ રીતે ટ્રૅક થશે.",
            "No smartphone? The operator at the Gram Panchayat or taluka office files your complaint from paper or a phone call - tracked the same way.")}
        </p>
      </div>
    </section>
  );
}

// ------------------------------------------------------------------ file a complaint panel

function FilePanel() {
  const { pick } = useI18n();
  const point = (Icon: LucideIcon, title: string, text: string) => (
    <li className="flex gap-3">
      <span className="grid size-10 shrink-0 place-items-center rounded bg-brand/5 text-brand"><Icon className="size-5" aria-hidden /></span>
      <span><span className="block font-bold text-slate-900">{title}</span><span className="block text-slate-700">{text}</span></span>
    </li>
  );
  return (
    <section className={`${section} grid items-center gap-10 py-14 lg:grid-cols-2`} aria-labelledby="file-title">
      <div>
        <p className={eyebrow}>{pick("નાગરિક અધિકાર", "Citizen right")}</p>
        <h2 id="file-title" className="mt-1 text-3xl font-bold text-brand">{pick("નવી ફરિયાદ - ફોર્મ વગર", "A new complaint - without a form")}</h2>
        <p className="mt-2 text-lg text-slate-700">{pick("લાંબાં ફોર્મ નહીં. એપમાં માઇક દબાવીને બોલો; બાકીનું સિસ્ટમ સંભાળે છે.", "No long forms. Press the mic in the app and speak; the system does the rest.")}</p>
        <ul className="mt-6 space-y-4">
          {point(MapPin, pick("ચોક્કસ સ્થાન", "Exact place"), pick("તમારું ગામ એક વાર પસંદ કરો; ઇચ્છો તો ફોનનું સ્થાન ઉમેરો.", "Pick your village once; add your phone's location if you like."))}
          {point(Camera, pick("સ્થળનો ફોટો", "A photo of the place"), pick("તૂટેલી પાઇપ, ખાડો કે કચરો - ફોટો કામ ઝડપી બનાવે છે.", "A broken pipe, a pothole, garbage - a photo speeds things up."))}
          {point(ShieldCheck, pick("ગોપનીયતા", "Privacy"), pick("તમારો નંબર ફક્ત તમને જવાબ આપવા માટે. અધિકારીઓને છેલ્લા 4 આંકડા જ દેખાય છે.", "Your number is used only to reply to you. Officers see its last 4 digits."))}
        </ul>
      </div>
      <div className={`${card} overflow-hidden`}>
        <div className="flex items-center justify-between border-b border-slate-200 px-5 py-3">
          <p className="font-bold text-slate-900">{pick("ઈ-ફરિયાદ (નાગરિક એપ)", "e-Complaint (citizen app)")}</p>
          <span className="rounded bg-orange-50 px-2 py-0.5 text-xs font-bold text-saffron">{pick("1 મિનિટ", "1 minute")}</span>
        </div>
        {/* a preview of the real chat screen - what the citizen will see */}
        <div className="space-y-3 bg-[#efeae2] p-5 text-[0.95rem]">
          <p className="max-w-[85%] rounded-lg rounded-tl-none bg-white px-3 py-2 shadow-sm">{pick("નમસ્તે! તમારી ફરિયાદ બોલો અથવા લખો.", "Hello! Speak or type your complaint.")}</p>
          <p className="ml-auto flex max-w-[85%] items-center gap-2 rounded-lg rounded-tr-none bg-[#d9fdd3] px-3 py-2 shadow-sm">
            <Mic className="size-4 text-brand" aria-hidden /> “{pick("અમારા ગામમાં ત્રણ દિવસથી પાણી નથી આવતું", "No water in our village for three days")}”
          </p>
          <div className="max-w-[90%] rounded-lg rounded-tl-none bg-white px-3 py-2 shadow-sm">
            <p className="text-sm text-slate-600">{pick("વિષય", "Subject")}</p>
            <p className="font-bold"><CategoryIcon code="water" className="mr-1 inline size-5 align-[-0.25em] text-brand" />{pick("પાણી → સપ્લાય નથી", "Water → no supply")} <span className="ml-1 rounded bg-red-700 px-1.5 text-xs text-white">P1</span></p>
            <p className="mt-2 rounded border-l-4 border-emerald bg-emerald-50 px-2 py-1 text-sm">
              <span className="num font-semibold">BTD-26-00412</span> · {pick("2 કામકાજના દિવસમાં", "within 2 working days")}
            </p>
          </div>
        </div>
        <div className="p-5">
          <Link href="/citizen" className="inline-flex min-h-13 w-full items-center justify-center gap-2 rounded bg-saffron px-5 text-lg font-bold text-white hover:bg-saffron-dark">
            <Mic className="size-5" aria-hidden /> {pick("આગળ વધો અને ફરિયાદ બોલો", "Continue and speak your complaint")} <ArrowRight className="size-5" aria-hidden />
          </Link>
          <p className="mt-2 text-center text-xs text-slate-500">{pick("ઉપરનું ઉદાહરણ છે; તમારી ફરિયાદનો નંબર અલગ હશે.", "The above is an example; your number will be different.")}</p>
        </div>
      </div>
    </section>
  );
}

// ------------------------------------------------------------------ recently resolved (instead of invented reviews)

function Recent({ s }: { s?: PublicStats }) {
  const { pick } = useI18n();
  return (
    <section className="border-t border-slate-200 bg-white py-14" aria-labelledby="recent-title">
      <div className={section}>
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <p className={eyebrow}>{pick("કામ જે પૂરું થયું", "Work that got done")}</p>
            <h2 id="recent-title" className="mt-1 text-3xl font-bold text-brand">{pick("તાજેતરમાં ઉકેલાયેલી ફરિયાદો", "Recently resolved complaints")}</h2>
            <p className="mt-1 text-slate-700">{pick("કોઈ નામ નહીં, કોઈ સરનામું નહીં - ફક્ત તાલુકો, વિષય અને લાગેલા દિવસ.", "No names, no addresses - just taluka, subject and days taken.")}</p>
          </div>
        </div>
        <ul className="mt-8 grid gap-4 sm:grid-cols-2 lg:grid-cols-5">
          {(s?.recentlyResolved ?? []).map((r, i) => (
            <li key={i} className={`${card} p-4`}>
              <div className="flex items-center justify-between">
                <span className="grid size-10 place-items-center rounded bg-emerald-50 text-emerald-800"><CategoryIcon code={r.categoryCode} className="size-5" /></span>
                <span className="rounded border border-emerald-200 bg-emerald-50 px-2 py-0.5 text-xs font-semibold text-emerald-800">{pick("ઉકેલાઈ", "Resolved")}</span>
              </div>
              <p className="mt-3 font-bold text-slate-900">{pick(r.categoryNameGu, r.categoryNameEn) || "-"}</p>
              <p className="text-sm text-slate-600">{pick(r.talukaNameGu, r.talukaNameEn) || "-"}</p>
              <p className="num mt-2 text-sm font-semibold text-brand">{pick(`${r.days} દિવસમાં`, `in ${r.days} days`)}</p>
            </li>
          ))}
          {s && s.recentlyResolved.length === 0 && <li className="text-slate-600">-</li>}
        </ul>
      </div>
    </section>
  );
}

// ------------------------------------------------------------------ help band

function HelpBand() {
  const { pick } = useI18n();
  return (
    <section className="bg-brand py-10 text-white">
      <div className={`${section} flex flex-wrap items-center gap-6`}>
        <span className="grid size-14 shrink-0 place-items-center rounded bg-saffron-bright"><PhoneCall className="size-7" aria-hidden /></span>
        <div className="min-w-0 flex-1">
          <p className="text-xs font-bold uppercase tracking-wide text-amber-300">{pick("મદદ જોઈએ છે?", "Need help?")}</p>
          <p className="text-2xl font-bold">{pick("ગ્રામ પંચાયત કે તાલુકા કચેરી તમારી ફરિયાદ નોંધશે", "Your Gram Panchayat or taluka office will file it for you")}</p>
          <p className="text-white/80">{pick("જિલ્લાની હેલ્પલાઇનનો નંબર કચેરી નક્કી કરશે ત્યારે અહીં મુકાશે.", "The district helpline number will appear here once the office confirms it.")}</p>
        </div>
        <div className="flex flex-col gap-3 sm:flex-row">
          <Link href="/citizen" className="inline-flex min-h-12 items-center justify-center gap-2 rounded bg-saffron px-5 font-bold text-white hover:bg-saffron-dark">
            <Mic className="size-5" aria-hidden /> {pick("ફરિયાદ નોંધાવો", "File a complaint")}
          </Link>
          <Link href="/status" className="inline-flex min-h-12 items-center justify-center gap-2 rounded border border-white/30 px-5 font-semibold hover:bg-white/10">
            <FileSearch className="size-5" aria-hidden /> {pick("સ્થિતિ જુઓ", "Check status")}
          </Link>
        </div>
      </div>
    </section>
  );
}
