"use client";

// Officer sign-in, in the team's reference design (Stitch "official staff portal" screen):
// a form card on the left, today's district figures and the portal's features on the right.
// Email + password only - accounts come from the DDO office (/admin/officers). The
// reference's captcha, Parichay SSO, DSC and GSWAN parts are not ours, so they are left out.

import Link from "next/link";
import { useState } from "react";
import { useRouter } from "next/navigation";
import { useQuery } from "@tanstack/react-query";
import {
  ArrowRight, BadgeCheck, BarChart3, BellRing, Camera, ChevronRight, Eye, EyeOff, Home, KeyRound, Lock, Mail,
  ShieldAlert, ShieldCheck, UserRound,
} from "lucide-react";
import { PortalFooter, PortalHeader, UtilityBar } from "@/components/portal/PortalChrome";
import { api, ApiError } from "@/lib/api";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";

interface Stats { total: number; resolved: number; pending: number; newToday: number; avgResolutionDays: number | null; resolvedWithinSlaPct: number | null }

const card = "rounded border border-slate-200 bg-white shadow-[0_1px_3px_0_rgba(15,52,96,0.05)]";
const input = "min-h-12 w-full rounded border border-slate-300 bg-slate-50 pl-10 pr-3 text-base outline-none focus:border-saffron-bright focus:bg-white";

export default function LoginPage() {
  const { signIn } = useAuth();
  const { pick } = useI18n();
  const router = useRouter();
  const stats = useQuery({ queryKey: ["public-stats"], queryFn: () => api<Stats>("/api/public/stats"), staleTime: 5 * 60_000 });

  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [show, setShow] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function go() {
    setBusy(true);
    setError(null);
    try {
      const officer = await signIn(username, password);
      router.replace(homeFor(officer));
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e));
      setBusy(false);
    }
  }

  const s = stats.data;
  const feature = (Icon: typeof BellRing, title: string, text: string) => (
    <li className="flex gap-3">
      <span className="grid size-10 shrink-0 place-items-center rounded bg-brand/5 text-brand"><Icon className="size-5" aria-hidden /></span>
      <span><span className="block font-bold text-slate-900">{title}</span><span className="block text-sm text-slate-700">{text}</span></span>
    </li>
  );

  return (
    <div className="min-h-screen bg-surface text-slate-900">
      <UtilityBar />
      <PortalHeader />

      <div className="mx-auto max-w-7xl px-4 py-6">
        <nav aria-label="Breadcrumb" className="flex flex-wrap items-center justify-between gap-3 text-sm">
          <ol className="flex items-center gap-1.5 text-slate-700">
            <li><Link href="/" className="inline-flex items-center gap-1 hover:text-brand"><Home className="size-4" aria-hidden /> {pick("મુખ્ય પૃષ્ઠ", "Home")}</Link></li>
            <li aria-hidden><ChevronRight className="size-4" /></li>
            <li className="font-semibold text-slate-900" aria-current="page">{pick("અધિકારી પ્રવેશ", "Officer sign-in")}</li>
          </ol>
          <span className="inline-flex items-center gap-1.5 rounded-full border border-emerald-200 bg-emerald-50 px-3 py-1 font-semibold text-emerald-800">
            <ShieldCheck className="size-4" aria-hidden /> {pick("દરેક પ્રવેશ ઓડિટ લોગમાં નોંધાય છે", "Every sign-in is recorded in the audit log")}
          </span>
        </nav>

        <div className="mt-6 grid gap-6 lg:grid-cols-[1.35fr_1fr]">
          <div className="space-y-6">
            <section className={`${card} overflow-hidden`} aria-labelledby="login-title">
              <div className="h-1.5 bg-[linear-gradient(90deg,#001f41,#e65100)]" aria-hidden />
              <div className="p-6 sm:p-8">
                <p className="inline-flex items-center gap-1.5 rounded bg-orange-50 px-2.5 py-1 text-sm font-semibold text-saffron ring-1 ring-orange-200">
                  <ShieldAlert className="size-4" aria-hidden /> {pick("ફક્ત અધિકૃત અધિકારીઓ માટે", "Authorised officers only")}
                </p>
                <h1 id="login-title" className="mt-4 text-3xl font-bold text-brand sm:text-4xl">{pick("અધિકારી પ્રવેશ અને વર્કસ્પેસ", "Officer sign-in and workspace")}</h1>
                <p className="mt-2 text-slate-700">{pick("તલાટી, શાખા અધિકારી, TDO, DDO અને ઓપરેટર માટે. ખાતું જિલ્લા વિકાસ અધિકારીની કચેરી બનાવે છે.",
                  "For talatis, branch officers, TDOs, the DDO and operators. Accounts are created by the District Development Office.")}</p>

                <form className="mt-6 space-y-4" onSubmit={(e) => { e.preventDefault(); void go(); }}>
                  <label className="block">
                    <span className="text-sm font-semibold text-slate-800">{pick("સરકારી ઈમેલ", "Official email")} <span className="text-red-600">*</span></span>
                    <span className="relative mt-1 block">
                      <Mail className="pointer-events-none absolute left-3 top-1/2 size-5 -translate-y-1/2 text-slate-500" aria-hidden />
                      <input value={username} onChange={(e) => setUsername(e.target.value)} autoComplete="username" inputMode="email"
                        placeholder="name@gujarat.gov.in" className={input} required />
                    </span>
                  </label>
                  <label className="block">
                    <span className="flex justify-between text-sm font-semibold text-slate-800">
                      <span>{pick("પાસવર્ડ", "Password")} <span className="text-red-600">*</span></span>
                    </span>
                    <span className="relative mt-1 block">
                      <Lock className="pointer-events-none absolute left-3 top-1/2 size-5 -translate-y-1/2 text-slate-500" aria-hidden />
                      <input id="password" type={show ? "text" : "password"} value={password} onChange={(e) => setPassword(e.target.value)}
                        autoComplete="current-password" className={`${input} pr-12`} required />
                      <button type="button" onClick={() => setShow((v) => !v)} aria-label={show ? pick("પાસવર્ડ છુપાવો", "Hide password") : pick("પાસવર્ડ બતાવો", "Show password")}
                        className="absolute right-1 top-1/2 grid size-10 -translate-y-1/2 place-items-center rounded text-slate-600 hover:text-brand">
                        {show ? <EyeOff className="size-5" aria-hidden /> : <Eye className="size-5" aria-hidden />}
                      </button>
                    </span>
                  </label>
                  {error && <p role="alert" className="rounded border border-red-200 bg-red-50 p-3 text-sm font-medium text-red-800">{error}</p>}
                  <button disabled={busy}
                    className="inline-flex min-h-13 w-full items-center justify-center gap-2 rounded bg-brand-dark text-lg font-bold text-white transition-colors duration-150 hover:bg-brand disabled:opacity-60">
                    <KeyRound className="size-5" aria-hidden /> {busy ? pick("પ્રવેશ થાય છે…", "Signing in…") : pick("સુરક્ષિત પ્રવેશ કરો", "Sign in securely")} {!busy && <ArrowRight className="size-5" aria-hidden />}
                  </button>
                  <p className="text-sm text-slate-600">{pick("પાસવર્ડ ભૂલી ગયા કે ખાતું બંધ થયું? જિલ્લા કચેરી નવો કામચલાઉ પાસવર્ડ આપશે.",
                    "Forgot the password or locked out? The district office will give you a new temporary password.")}</p>
                </form>
              </div>
            </section>

            <section className="flex gap-3 rounded border border-blue-100 bg-blue-50/70 p-5 text-sm text-slate-800">
              <ShieldAlert className="mt-0.5 size-5 shrink-0 text-saffron" aria-hidden />
              <p>
                <span className="block font-bold text-slate-900">{pick("સુરક્ષા સૂચના", "Security notice")}</span>
                {pick("આ પોર્ટલ ફક્ત અધિકૃત અધિકારીઓ માટે છે. દરેક પ્રવેશ અને ખોટો પ્રયાસ ઓડિટ લોગમાં નોંધાય છે, જે બદલી કે ભૂંસી શકાતો નથી. 5 ખોટા પાસવર્ડ પછી ખાતું 15 મિનિટ માટે બંધ થાય છે.",
                  "This portal is for authorised officers only. Every sign-in and failed attempt is recorded in an audit log that cannot be changed or deleted. Five wrong passwords lock the account for 15 minutes.")}
              </p>
            </section>
          </div>

          <aside className="space-y-6">
            <section className={`${card} p-6`} aria-labelledby="today-title">
              <div className="flex items-center justify-between">
                <h2 id="today-title" className="flex items-center gap-2 text-lg font-bold text-slate-900">
                  <BarChart3 className="size-5 text-brand" aria-hidden /> {pick("આજે જિલ્લામાં", "In the district today")}
                </h2>
                <span className="rounded bg-brand/5 px-2 py-0.5 text-xs font-semibold text-brand">{pick("બોટાદ", "Botad")}</span>
              </div>
              <div className="mt-4 grid grid-cols-2 gap-3">
                {([
                  [pick("કામ ચાલુ", "In progress"), s?.pending, "text-brand"],
                  [pick("આજે નવી", "New today"), s?.newToday, "text-saffron"],
                  [pick("સમયસર ઉકેલ", "Resolved on time"), s?.resolvedWithinSlaPct != null ? `${s.resolvedWithinSlaPct.toFixed(1)}%` : undefined, "text-emerald-700"],
                  [pick("સરેરાશ દિવસ", "Average days"), s?.avgResolutionDays ?? undefined, "text-slate-900"],
                ] as const).map(([label, value, tone]) => (
                  <div key={label} className="rounded border border-slate-100 bg-slate-50 p-3">
                    <p className="text-sm text-slate-600">{label}</p>
                    <p className={`num mt-1 text-3xl font-bold ${tone}`}>{value ?? "–"}</p>
                  </div>
                ))}
              </div>
              <p className="mt-3 text-xs text-slate-500">{pick("જાહેર આંકડા; દરેક અધિકારીને પ્રવેશ પછી પોતાના વિસ્તારના આંકડા દેખાય છે.", "Public figures; after sign-in each officer sees their own area.")}</p>
            </section>

            <section className={`${card} p-6`} aria-labelledby="features-title">
              <h2 id="features-title" className="flex items-center gap-2 text-lg font-bold text-slate-900">
                <BadgeCheck className="size-5 text-brand" aria-hidden /> {pick("અધિકારી પોર્ટલની સુવિધાઓ", "What the officer portal does")}
              </h2>
              <ul className="mt-4 space-y-4">
                {feature(BellRing, pick("આપમેળે સોંપણી", "Automatic assignment"), pick("તમારા વિસ્તારની નવી ફરિયાદ લાઇવ કતારમાં આવે છે.", "New complaints for your area arrive in your live queue."))}
                {feature(Camera, pick("સમયમર્યાદા અને પુરાવો", "Deadline and proof"), pick("દરેક ફરિયાદની છેલ્લી તારીખ; કામ પછી ફોટો સાથે ઉકેલ.", "Every complaint has a due date; resolve it with a photo."))}
                {feature(ShieldCheck, pick("નાગરિકનો પ્રતિભાવ", "Citizen feedback"), pick("નાગરિક 👎 આપે તો ફરિયાદ ફરી ખૂલે છે.", "If the citizen gives 👎, the complaint reopens."))}
              </ul>
            </section>
          </aside>
        </div>

        <section className="mt-6 flex flex-wrap items-center gap-4 rounded border border-blue-100 bg-blue-50/70 p-5">
          <span className="grid size-12 place-items-center rounded bg-white text-saffron ring-1 ring-orange-100"><UserRound className="size-6" aria-hidden /></span>
          <div className="min-w-0 flex-1">
            <p className="text-lg font-bold text-slate-900">{pick("નાગરિક છો?", "Are you a citizen?")}</p>
            <p className="text-sm text-slate-700">{pick("ફરિયાદ નોંધાવવા કે સ્થિતિ જોવા માટે નાગરિક એપ ખોલો - મોબાઇલ OTP થી.", "Open the citizen app to file or track a complaint - with a mobile OTP.")}</p>
          </div>
          <Link href="/citizen" className="inline-flex min-h-12 items-center gap-2 rounded bg-saffron px-5 font-bold text-white hover:bg-saffron-dark">
            {pick("નાગરિક પોર્ટલ પર જાઓ", "Go to the citizen portal")} <ArrowRight className="size-5" aria-hidden />
          </Link>
        </section>
      </div>

      <PortalFooter />
    </div>
  );
}
