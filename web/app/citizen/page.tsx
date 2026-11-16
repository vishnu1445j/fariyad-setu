"use client";

// The citizen app (CLAUDE.md section 7). One screen, like a messaging app:
//   1. mobile number + OTP (DEMO_MODE: 123456)
//   2. "speak or write your complaint" - hold the big 🎤, or type
//   3. the bot shows what it heard and what it understood (પાણી → સપ્લાય નથી) with ✅ / ✏️
//   4. optional photo + location, then the ticket number arrives as a bubble
// Every later status change lands in that complaint's chat (/citizen/t/[no]).
// No screen needs typing to finish a complaint: village, subject and sending are all taps.

import Link from "next/link";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Bubble, canSpeak, ServerBubble, speak } from "@/components/citizen/Chat";
import { useOnline } from "@/components/citizen/CitizenFrame";
import { InstallButton } from "@/components/citizen/PwaSetup";
import { MicButton } from "@/components/citizen/Recorder";
import {
  citizenApi, citizenPost, citizenPut, citizenSession, isNetworkError, setCitizenSignedOutHandler,
  type AnalyzePreview, type CitizenMe, type CitizenSession, type CitizenTicket, type OtpRequestResult,
  type SavedVillage, type Transcript, type VillageOption, type FileResult,
} from "@/lib/citizen";
import { formatDate } from "@/lib/format";
import { CategoryBadge, CategoryIcon } from "@/components/CategoryIcon";
import { tk, useI18n } from "@/lib/i18n";
import { flushOutbox, newClientRef, outbox, sendOne, type OutboxItem } from "@/lib/outbox";
import { disablePush, enablePush, pushState, syncPush, type PushState } from "@/lib/push";
import { ArrowLeft, ArrowRight, Bell, Building2, Camera, Check, CheckCircle2, Info, MapPin, MessageCircleQuestion, Mic, Pencil, RotateCcw, Send, ShieldCheck, Smartphone, ThumbsDown, ThumbsUp, Timer, UserRoundSearch, Volume2, WifiOff } from "lucide-react";

export default function CitizenPage() {
  const [me, setMe] = useState<CitizenMe | null>(null);
  const [ready, setReady] = useState(false);

  useEffect(() => {
    setMe(citizenSession.token() ? citizenSession.me() : null);
    setReady(true);
    setCitizenSignedOutHandler(() => setMe(null));
    return () => setCitizenSignedOutHandler(null);
  }, []);

  if (!ready) return null;
  if (!me) return <SignIn onSignedIn={setMe} />;
  // First sign-in: the sign-up details (team build spec section 5) - name, village, language.
  if (!me.nameGu) return <Profile me={me} onSaved={setMe} />;
  // Sign-out also unsubscribes this phone, so it stops getting the previous citizen's news.
  return <CitizenApp me={me} onSignOut={() => { void disablePush().finally(() => { citizenSession.clear(); setMe(null); }); }} />;
}

// ------------------------------------------------------------------ sign-up details

function Profile({ me, onSaved }: { me: CitizenMe; onSaved: (me: CitizenMe) => void }) {
  const { t, lang, setLang, pick } = useI18n();
  const villages = useQuery({
    queryKey: ["villages"],
    queryFn: () => citizenApi<VillageOption[]>("/api/masters/villages"),
    staleTime: 60 * 60_000,
  });
  const [name, setName] = useState(me.nameGu ?? "");
  const [taluka, setTaluka] = useState("");
  const [village, setVillage] = useState(me.homeVillage?.code ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const talukas = useMemo(() => {
    const map = new Map<string, { code: string; gu: string; en: string }>();
    for (const v of villages.data ?? []) {
      const code = v.talukaCode ?? "?";
      if (!map.has(code)) map.set(code, { code, gu: v.talukaNameGu ?? code, en: v.talukaNameEn ?? v.talukaNameGu ?? code });
    }
    return [...map.values()];
  }, [villages.data]);
  const inTaluka = (villages.data ?? []).filter((v) => v.talukaCode === taluka);

  async function save() {
    setBusy(true); setError(null);
    try {
      const updated = await citizenPut<CitizenMe>("/api/citizen/me", { nameGu: name.trim(), villageCode: village || null, preferredLanguage: lang });
      const token = citizenSession.token();
      if (token) citizenSession.save(token, updated);
      const v = (villages.data ?? []).find((x) => x.code === village);
      if (v) citizenSession.setVillage({ code: v.code, nameGu: v.nameGu, nameEn: v.nameEn, talukaNameGu: v.talukaNameGu, talukaNameEn: v.talukaNameEn });
      onSaved(updated);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  const field = "mt-1 w-full rounded border border-slate-300 bg-white px-4 py-3 text-lg text-slate-900";
  return (
    <form className="flex flex-1 flex-col gap-4 p-5" onSubmit={(e) => { e.preventDefault(); if (name.trim().length >= 2 && village) void save(); }}>
      <div className="pt-2">
        <h1 className="text-2xl font-bold text-slate-900">{t("cs_title")}</h1>
        <p className="mt-1 text-slate-700">{t("cs_intro")}</p>
      </div>
      <label className="block text-base font-medium text-slate-800">{t("cs_name")}
        <input className={field} value={name} onChange={(e) => setName(e.target.value)} autoComplete="name" maxLength={80} required />
      </label>
      <label className="block text-base font-medium text-slate-800">{t("su_taluka_c")}
        <select className={field} value={taluka} onChange={(e) => { setTaluka(e.target.value); setVillage(""); }}>
          <option value="">{t("cs_choose")}</option>
          {talukas.map((x) => <option key={x.code} value={x.code}>{pick(x.gu, x.en)}</option>)}
        </select>
      </label>
      {taluka && (
        <label className="block text-base font-medium text-slate-800">{t("c_village")}
          <select className={field} value={village} onChange={(e) => setVillage(e.target.value)}>
            <option value="">{t("cs_choose")}</option>
            {inTaluka.map((v) => <option key={v.code} value={v.code}>{pick(v.nameGu, v.nameEn)}{v.isSample ? ` (${t("ao_sample")})` : ""}</option>)}
          </select>
        </label>
      )}
      <fieldset>
        <legend className="text-base font-medium text-slate-800">{t("cs_language")}</legend>
        <div className="mt-1 grid grid-cols-2 gap-2">
          {(["gu", "en"] as const).map((l) => (
            <button type="button" key={l} onClick={() => setLang(l)} aria-pressed={lang === l}
              className={`min-h-12 rounded text-lg font-semibold ring-1 ${lang === l ? "bg-brand text-white ring-brand" : "bg-white text-slate-800 ring-slate-300"}`}>
              {l === "gu" ? "ગુજરાતી" : "English"}
            </button>
          ))}
        </div>
      </fieldset>
      {error && <p role="alert" className="rounded border border-red-200 bg-red-50 px-3 py-2 text-red-900">{error}</p>}
      <button className="mt-2 inline-flex min-h-13 w-full items-center justify-center rounded bg-saffron px-4 text-lg font-bold text-white hover:bg-saffron-dark disabled:opacity-50"
        disabled={busy || name.trim().length < 2 || !village}>{busy ? "…" : t("cs_save")}</button>
      <p className="text-center text-sm text-slate-600">{t("cs_noId")}</p>
    </form>
  );
}

// ------------------------------------------------------------------ sign-in

function SignIn({ onSignedIn }: { onSignedIn: (me: CitizenMe) => void }) {
  const { t } = useI18n();
  const [mobile, setMobile] = useState("");
  const [otp, setOtp] = useState("");
  const [sent, setSent] = useState<OtpRequestResult | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [wait, setWait] = useState(0);

  useEffect(() => {
    if (wait <= 0) return;
    const id = setTimeout(() => setWait((w) => w - 1), 1000);
    return () => clearTimeout(id);
  }, [wait]);

  const digits = mobile.replace(/\D/g, "").slice(-10);
  const validMobile = /^[6-9]\d{9}$/.test(digits);

  async function requestOtp() {
    setBusy(true); setError(null);
    try {
      const r = await citizenPost<OtpRequestResult>("/api/citizen/otp/request", { mobile: digits });
      setSent(r); setWait(r.retryAfterSeconds);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  async function verify() {
    setBusy(true); setError(null);
    try {
      const s = await citizenPost<CitizenSession>("/api/citizen/otp/verify", { mobile: digits, otp: otp.trim() });
      citizenSession.save(s.token, s.citizen);
      onSignedIn(s.citizen);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  // The team's reference design (Stitch "citizen OTP login" screen), fitted to the phone frame:
  // a card with a navy-to-saffron top line, a two-step indicator, six OTP boxes.
  const primary = "inline-flex min-h-13 w-full items-center justify-center gap-2 rounded bg-saffron px-4 text-lg font-bold text-white transition-colors duration-150 hover:bg-saffron-dark disabled:opacity-50";
  const step = (n: number, title: string, sub: string, state: "done" | "active" | "todo") => (
    <div className={`flex min-w-0 flex-1 items-center gap-2 rounded px-2.5 py-2 ${state === "active" ? "bg-brand-dark text-white" : "bg-white text-slate-800"}`}>
      <span className={`grid size-7 shrink-0 place-items-center rounded-full text-sm font-bold ${state === "done" ? "bg-emerald text-white" : state === "active" ? "bg-saffron-bright text-white" : "bg-slate-200 text-slate-700"}`}>
        {state === "done" ? <Check className="size-4" aria-hidden /> : n}
      </span>
      <span className="min-w-0 leading-tight">
        <span className="block truncate text-sm font-bold">{title}</span>
        <span className={`block truncate text-xs ${state === "active" ? "text-white/75" : "text-slate-500"}`}>{sub}</span>
      </span>
    </div>
  );

  return (
    <div className="flex flex-1 flex-col gap-4 p-4">
      <section className="overflow-hidden rounded border border-slate-200 bg-white shadow-sm">
        <div className="h-1.5 bg-[linear-gradient(90deg,#001f41,#e65100)]" aria-hidden />
        <div className="space-y-4 p-5">
          <div>
            <p className="text-xs font-bold text-saffron">{t("c_tagline")}</p>
            <h1 className="mt-1 text-2xl font-bold text-brand">{t("ci_title")}</h1>
            <p className="mt-1 text-sm text-slate-700">{t("ci_sub")}</p>
          </div>

          <div className="flex gap-1.5 rounded bg-slate-100 p-1" aria-label={t("ci_steps")}>
            {step(1, t("ci_step1"), sent ? t("ci_step1Done") : t("ci_step1Sub"), sent ? "done" : "active")}
            {step(2, t("ci_step2"), sent ? t("ci_step2Sub") : "", sent ? "active" : "todo")}
          </div>

          {!sent ? (
            <form className="space-y-3" onSubmit={(e) => { e.preventDefault(); if (validMobile) void requestOtp(); }}>
              <label className="block text-sm font-semibold text-slate-800" htmlFor="mobile">{t("c_mobile")} <span className="text-red-600">*</span></label>
              <div className="flex items-center overflow-hidden rounded border border-slate-300 bg-white focus-within:border-saffron-bright">
                <span className="flex min-h-13 items-center gap-1.5 border-r border-slate-200 bg-slate-50 px-3 text-lg font-semibold text-slate-700">
                  <Smartphone className="size-5 text-slate-500" aria-hidden />+91
                </span>
                <input id="mobile" className="num min-h-13 w-full bg-transparent px-3 text-2xl tracking-wider text-slate-900 outline-none" inputMode="numeric"
                  autoComplete="tel-national" maxLength={14} value={mobile} onChange={(e) => setMobile(e.target.value)} placeholder="98XXXXXXXX" />
              </div>
              <button className={primary} disabled={!validMobile || busy}>{busy ? "…" : <><Send className="size-5" aria-hidden />{t("c_sendOtp")}</>}</button>
            </form>
          ) : (
            <form className="space-y-3" onSubmit={(e) => { e.preventDefault(); if (otp.trim().length === 6) void verify(); }}>
              <div className="flex items-center gap-3 rounded border border-slate-200 bg-slate-50 px-3 py-2.5">
                <Smartphone className="size-5 text-brand" aria-hidden />
                <span className="min-w-0 flex-1"><span className="block text-xs text-slate-600">{t("c_mobile")}</span><span className="num block whitespace-nowrap text-lg font-bold">+91 {digits.slice(0, 5)} {digits.slice(5)}</span></span>
                <button type="button" className="inline-flex min-h-11 shrink-0 items-center gap-1 whitespace-nowrap text-sm font-semibold text-saffron" onClick={() => { setSent(null); setOtp(""); }}>
                  <Pencil className="size-4" aria-hidden />{t("c_changeNumber")}
                </button>
              </div>
              <p className="flex gap-2 rounded border border-emerald-200 bg-emerald-50 px-3 py-2 text-sm text-emerald-900">
                <CheckCircle2 className="mt-0.5 size-4 shrink-0" aria-hidden />{t("ci_sent")}
              </p>
              <label className="flex justify-between text-sm font-semibold text-slate-800" htmlFor="otp">
                <span>{t("c_otp")} <span className="text-red-600">*</span></span><span className="font-normal text-slate-500">{t("ci_valid")}</span>
              </label>
              {/* One real input (so the phone can fill the SMS code), shown as six boxes. */}
              <div className="relative">
                <div className="grid grid-cols-6 gap-2" aria-hidden>
                  {Array.from({ length: 6 }, (_, i) => (
                    <span key={i} className={`num grid h-14 place-items-center rounded border text-2xl font-bold ${
                      otp[i] ? "border-brand bg-white text-slate-900" : i === otp.length ? "border-saffron-bright bg-white" : "border-slate-200 bg-slate-50 text-slate-400"}`}>
                      {otp[i] ?? (i === otp.length ? "" : "•")}
                    </span>
                  ))}
                </div>
                <input id="otp" className="absolute inset-0 h-full w-full cursor-text opacity-0" inputMode="numeric" autoComplete="one-time-code" maxLength={6}
                  value={otp} onChange={(e) => setOtp(e.target.value.replace(/\D/g, "").slice(0, 6))} autoFocus />
              </div>
              {sent.demoOtp && (
                <p className="rounded bg-amber-50 px-3 py-2 text-center text-sm text-amber-900 ring-1 ring-amber-200">
                  {t("c_demoOtp")} <b className="num tracking-widest">{sent.demoOtp}</b>
                </p>
              )}
              <div className="flex items-center justify-between text-sm">
                <span className="inline-flex items-center gap-1.5 text-slate-700">
                  <Timer className="size-4 text-saffron" aria-hidden />
                  {wait > 0 ? <>{t("c_resendIn")} <span className="num rounded bg-slate-100 px-1.5 font-semibold">00:{String(wait).padStart(2, "0")}</span></> : t("ci_noCode")}
                </span>
                <button type="button" className="inline-flex min-h-11 items-center gap-1 font-semibold text-brand disabled:text-slate-400" disabled={wait > 0 || busy} onClick={() => void requestOtp()}>
                  <RotateCcw className="size-4" aria-hidden />{t("c_resend")}
                </button>
              </div>
              <button className={primary} disabled={otp.trim().length !== 6 || busy}>
                {busy ? "…" : <><ShieldCheck className="size-5" aria-hidden />{t("ci_verify")}<ArrowRight className="size-5" aria-hidden /></>}
              </button>
            </form>
          )}

          {error && <p role="alert" className="rounded border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-900">{error}</p>}

          <p className="flex gap-2 rounded bg-blue-50/70 px-3 py-2.5 text-sm text-slate-800">
            <Info className="mt-0.5 size-4 shrink-0 text-saffron" aria-hidden />
            <span><b className="block text-slate-900">{t("ci_newTitle")}</b>{t("ci_newText")}</span>
          </p>
        </div>
      </section>

      <Link href="/login" className="flex items-center gap-3 rounded border border-blue-100 bg-blue-50/70 p-3">
        <span className="grid size-10 place-items-center rounded bg-brand-dark text-white"><Building2 className="size-5" aria-hidden /></span>
        <span className="min-w-0 flex-1"><span className="block font-bold text-slate-900">{t("ci_officer")}</span><span className="block text-xs text-slate-600">{t("ci_officerSub")}</span></span>
        <ArrowRight className="size-5 text-brand" aria-hidden />
      </Link>
      <p className="mt-auto flex gap-2 text-center text-sm text-slate-600"><ShieldCheck className="mt-0.5 size-4 shrink-0 text-emerald-700" aria-hidden />{t("c_privacy")}</p>
    </div>
  );
}

// ------------------------------------------------------------------ signed in

function CitizenApp({ me, onSignOut }: { me: CitizenMe; onSignOut: () => void }) {
  const { t } = useI18n();
  const queryClient = useQueryClient();
  const online = useOnline();
  const [tab, setTab] = useState<"new" | "mine">("new");
  const [village, setVillage] = useState<SavedVillage | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [queued, setQueued] = useState<OutboxItem[]>([]);

  const refreshQueue = useCallback(async () => setQueued(await outbox.all()), []);

  useEffect(() => {
    setVillage(citizenSession.village() ?? (me.homeVillage ? { ...me.homeVillage } : null));
    void refreshQueue();
  }, [refreshQueue, me.homeVillage]);

  // Send whatever was saved offline: on opening the app, and whenever the signal returns.
  useEffect(() => {
    if (!online) return;
    let cancelled = false;
    void flushOutbox().then(async ({ sent }) => {
      if (cancelled) return;
      await refreshQueue();
      if (sent.length > 0) {
        setNotice(`${t("c_sentFromQueue")}: ${sent.map((s) => s.ticket.ticketNo).join(", ")}`);
        void queryClient.invalidateQueries({ queryKey: ["citizen-tickets"] });
      }
    });
    return () => { cancelled = true; };
  }, [online, queryClient, refreshQueue, t]);

  const tabClass = (active: boolean) =>
    `flex-1 min-h-12 text-base font-semibold ${active ? "border-b-4 border-saffron-bright text-brand" : "border-b-4 border-transparent text-slate-600"}`;

  return (
    <div className="flex flex-1 flex-col">
      <nav className="sticky top-[60px] z-10 flex bg-white shadow-sm">
        <button className={tabClass(tab === "new")} onClick={() => setTab("new")}>{t("c_tabNew")}</button>
        <button className={tabClass(tab === "mine")} onClick={() => setTab("mine")}>
          {t("c_tabMine")}{queued.length > 0 && <span className="ml-1 rounded-full bg-amber-500 px-2 text-sm text-white">{queued.length}</span>}
        </button>
      </nav>

      <PushCard />

      {notice && (
        <button onClick={() => setNotice(null)} className="bg-green-100 px-4 py-2 text-left text-sm text-green-900">{notice}</button>
      )}

      {tab === "new" ? (
        village
          ? <NewComplaint village={village} onChangeVillage={() => { citizenSession.setVillage(null); setVillage(null); }} onQueued={refreshQueue} />
          : <VillagePicker onPick={(v) => { citizenSession.setVillage(v); setVillage(v); }} />
      ) : (
        <MyComplaints queued={queued} me={me} onSignOut={onSignOut} />
      )}
    </div>
  );
}

// ------------------------------------------------------------------ notifications (Step 8)

function PushCard() {
  const { t, lang } = useI18n();
  const [state, setState] = useState<PushState | null>(null);
  const [busy, setBusy] = useState(false);
  const [later, setLater] = useState(false);

  useEffect(() => {
    let cancelled = false;
    void pushState().then((s) => { if (!cancelled) setState(s); });
    void syncPush(lang);
    return () => { cancelled = true; };
  }, [lang]);

  if (!state || state === "not-configured" || later) return null;

  // iPhone Safari only offers push to an app added to the home screen.
  if (state === "unsupported") {
    const ios = /iPhone|iPad/.test(navigator.userAgent) && !window.matchMedia("(display-mode: standalone)").matches;
    return ios ? <p className="bg-sky-50 px-4 py-2 text-sm text-sky-900">{t("c_pushIphone")}</p> : null;
  }
  if (state === "on") return null;
  if (state === "denied") return <p className="bg-slate-100 px-4 py-2 text-xs text-slate-700">{t("c_pushDenied")}</p>;

  return (
    <div className="flex flex-wrap items-center gap-2 bg-sky-50 px-4 py-3 ring-1 ring-sky-200">
      <p className="w-full text-sm text-sky-950">{t("c_pushAsk")}</p>
      {state === "failed" && <p role="alert" className="w-full text-sm font-medium text-red-800">{t("c_pushFailed")}</p>}
      <button
        disabled={busy}
        onClick={async () => { setBusy(true); try { setState(await enablePush(lang)); } catch { setState("failed"); } finally { setBusy(false); } }}
        className="min-h-11 rounded-full bg-brand px-4 text-base font-semibold text-white disabled:opacity-50"
      >
        {busy ? "…" : <span className="inline-flex items-center gap-2"><Bell className="size-5" aria-hidden />{t("c_pushOn")}</span>}
      </button>
      <button onClick={() => setLater(true)} className="min-h-11 px-3 text-sm text-slate-700">{t("c_pushLater")}</button>
    </div>
  );
}

// ------------------------------------------------------------------ village

function VillagePicker({ onPick }: { onPick: (v: SavedVillage) => void }) {
  const { t, pick } = useI18n();
  const [taluka, setTaluka] = useState<string | null>(null);
  const villages = useQuery({
    queryKey: ["villages"],
    queryFn: () => citizenApi<VillageOption[]>("/api/masters/villages"),
    staleTime: 60 * 60_000,
  });

  const talukas = useMemo(() => {
    const map = new Map<string, { code: string; gu: string; en: string }>();
    for (const v of villages.data ?? []) {
      const code = v.talukaCode ?? v.talukaNameGu ?? "?";
      if (!map.has(code)) map.set(code, { code, gu: v.talukaNameGu ?? code, en: v.talukaNameEn ?? v.talukaNameGu ?? code });
    }
    return [...map.values()];
  }, [villages.data]);

  const chip = "min-h-12 rounded-full bg-white px-4 py-2 text-base font-medium text-slate-900 shadow-sm ring-1 ring-slate-300 active:bg-slate-100";

  return (
    <div className="flex flex-col gap-3 p-4">
      <Bubble from="bot">{t("c_hello")}</Bubble>
      <Bubble from="bot">
        <p className="font-semibold">{t("c_pickVillage")}</p>
        {villages.isLoading && <p className="text-slate-500">{t("loading")}</p>}
        {villages.isError && <p className="text-red-800">{t("c_error")}</p>}
        {!taluka ? (
          <div className="mt-2 flex flex-wrap gap-2">
            <span className="w-full text-sm text-slate-600">{t("c_pickTaluka")}</span>
            {talukas.map((tal) => <button key={tal.code} className={chip} onClick={() => setTaluka(tal.code)}>{pick(tal.gu, tal.en)}</button>)}
          </div>
        ) : (
          <div className="mt-2 flex flex-wrap gap-2">
            <button className="inline-flex min-h-11 items-center gap-1 text-sm font-semibold text-brand" onClick={() => setTaluka(null)}><ArrowLeft className="size-4" aria-hidden />{t("c_back")}</button>
            {(villages.data ?? []).filter((v) => (v.talukaCode ?? v.talukaNameGu) === taluka).map((v) => (
              <button key={v.code} className={chip}
                onClick={() => onPick({ code: v.code, nameGu: v.nameGu, nameEn: v.nameEn, talukaNameGu: v.talukaNameGu, talukaNameEn: v.talukaNameEn })}>
                {pick(v.nameGu, v.nameEn)}
              </button>
            ))}
          </div>
        )}
        {(villages.data ?? []).some((v) => v.isSample) && <p className="mt-2 text-xs text-amber-800">{t("sampleData")}</p>}
      </Bubble>
      <InstallButton />
    </div>
  );
}

// ------------------------------------------------------------------ a new complaint

type Step = "compose" | "transcribing" | "analyzing" | "confirm" | "extras" | "sending" | "done" | "queued";

interface Draft {
  text: string;
  audio: Blob | null;
  audioUrl: string | null;
  transcript: Transcript | null;
  preview: AnalyzePreview | null;
  photo: Blob | null;
  photoUrl: string | null;
  location: { lat: number; lng: number; accuracy: number } | null;
  /** "🙋 Wrong subject - send to an officer": a person picks the branch, not the AI. */
  askPerson: boolean;
}

const EMPTY: Draft = { text: "", audio: null, audioUrl: null, transcript: null, preview: null, photo: null, photoUrl: null, location: null, askPerson: false };

/** Phone photos are 3-5 MB; a 1600 px JPEG is plenty for an officer and kind to a slow line. */
async function shrinkPhoto(file: File): Promise<Blob> {
  try {
    const bitmap = await createImageBitmap(file);
    const scale = Math.min(1, 1600 / Math.max(bitmap.width, bitmap.height));
    const canvas = document.createElement("canvas");
    canvas.width = Math.round(bitmap.width * scale);
    canvas.height = Math.round(bitmap.height * scale);
    canvas.getContext("2d")!.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    const blob = await new Promise<Blob | null>((r) => canvas.toBlob(r, "image/jpeg", 0.8));
    return blob && blob.size < file.size ? blob : file;
  } catch {
    return file;
  }
}

function NewComplaint({ village, onChangeVillage, onQueued }: {
  village: SavedVillage; onChangeVillage: () => void; onQueued: () => void;
}) {
  const { t, pick, lang } = useI18n();
  const queryClient = useQueryClient();
  const [step, setStep] = useState<Step>("compose");
  const [draft, setDraft] = useState<Draft>(EMPTY);
  const [typed, setTyped] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [locating, setLocating] = useState(false);
  const [result, setResult] = useState<FileResult | null>(null);
  const photoInput = useRef<HTMLInputElement>(null);
  const end = useRef<HTMLDivElement>(null);

  useEffect(() => { end.current?.scrollIntoView({ behavior: "smooth", block: "end" }); }, [step, draft, result]);
  useEffect(() => () => {
    if (draft.audioUrl) URL.revokeObjectURL(draft.audioUrl);
    if (draft.photoUrl) URL.revokeObjectURL(draft.photoUrl);
  }, [draft.audioUrl, draft.photoUrl]);

  async function understand(text: string, base: Draft) {
    setStep("analyzing");
    try {
      const preview = await citizenPost<AnalyzePreview>("/api/citizen/analyze", { text, villageCode: village.code });
      setDraft({ ...base, text, preview });
    } catch (e) {
      // Offline, or the AI is down: the complaint can still be filed; the office classifies it.
      setDraft({ ...base, text, preview: null });
      if (!isNetworkError(e)) setError(e instanceof Error ? e.message : String(e));
    }
    setStep("confirm");
  }

  async function onRecorded(audio: Blob) {
    setError(null);
    const base: Draft = { ...EMPTY, audio, audioUrl: URL.createObjectURL(audio) };
    setDraft(base);
    setStep("transcribing");
    if (!navigator.onLine) { setStep("extras"); return; }   // transcribed later, when sent

    try {
      const form = new FormData();
      form.set("audio", audio, `voice.${audio.type.includes("mp4") ? "m4a" : "webm"}`);
      const transcript = await citizenApi<Transcript>("/api/speech/transcribe", { method: "POST", body: form });
      await understand(transcript.textGu, { ...base, transcript });
    } catch (e) {
      if (isNetworkError(e)) { setStep("extras"); return; }   // keep the recording; queue it
      setError(e instanceof Error ? e.message : String(e));
      setStep("compose");
    }
  }

  function onTyped() {
    const text = typed.trim();
    if (!text) return;
    setTyped("");
    setError(null);
    void understand(text, { ...EMPTY });
  }

  function again() {
    if (draft.audioUrl) URL.revokeObjectURL(draft.audioUrl);
    setDraft(EMPTY);
    setStep("compose");
    setError(null);
  }

  function addLocation() {
    if (!navigator.geolocation) { setError(t("c_locationFailed")); return; }
    setLocating(true);
    navigator.geolocation.getCurrentPosition(
      (pos) => {
        setLocating(false);
        setDraft((d) => ({ ...d, location: { lat: pos.coords.latitude, lng: pos.coords.longitude, accuracy: Math.round(pos.coords.accuracy) } }));
      },
      () => { setLocating(false); setError(t("c_locationFailed")); },
      { enableHighAccuracy: true, timeout: 15_000, maximumAge: 60_000 },
    );
  }

  async function onPhoto(file: File | undefined) {
    if (!file) return;
    const photo = await shrinkPhoto(file);
    setDraft((d) => {
      if (d.photoUrl) URL.revokeObjectURL(d.photoUrl);
      return { ...d, photo, photoUrl: URL.createObjectURL(photo) };
    });
  }

  async function submit() {
    setError(null);
    setStep("sending");
    const item: OutboxItem = {
      clientRef: newClientRef(),
      createdAt: new Date().toISOString(),
      text: draft.text,
      villageCode: village.code,
      audio: draft.audio,
      photo: draft.photo,
      lat: draft.location?.lat ?? null,
      lng: draft.location?.lng ?? null,
      accuracy: draft.location?.accuracy ?? null,
      askPerson: draft.askPerson,
      error: null,
    };

    const queue = async () => { await outbox.add(item); onQueued(); setStep("queued"); };
    if (!navigator.onLine) { await queue(); return; }

    try {
      const r = await sendOne(item);
      setResult(r);
      setStep("done");
      void queryClient.invalidateQueries({ queryKey: ["citizen-tickets"] });
    } catch (e) {
      if (isNetworkError(e)) { await queue(); return; }
      setError(e instanceof Error ? e.message : String(e));
      setStep("extras");
    }
  }

  const p = draft.preview;
  const subject = p?.subCategoryCode
    ? `${pick(p.categoryNameGu, p.categoryNameEn)} → ${pick(p.subCategoryNameGu, p.subCategoryNameEn)}`
    : null;
  const action = "inline-flex min-h-12 items-center gap-2 rounded-full px-5 py-2 text-base font-semibold shadow-sm";

  return (
    <div className="flex flex-1 flex-col">
      <div className="flex-1 space-y-3 overflow-y-auto p-4">
        <div className="flex items-center justify-between text-sm text-slate-700">
          <span className="inline-flex items-center gap-1.5"><MapPin className="size-4 text-brand" aria-hidden /> {t("c_village")}: <b>{pick(village.nameGu, village.nameEn)}</b></span>
          <button className="min-h-11 text-brand" onClick={onChangeVillage}>{t("c_changeVillage")}</button>
        </div>

        <Bubble from="bot">{t("c_hello")}</Bubble>

        {/* what the citizen said */}
        {draft.audioUrl && (
          <Bubble from="me"><audio controls src={draft.audioUrl} className="h-10 w-60 max-w-full" /></Bubble>
        )}
        {!draft.audio && draft.text && <Bubble from="me"><p className="whitespace-pre-wrap">{draft.text}</p></Bubble>}

        {step === "transcribing" && <Bubble from="bot"><span className="animate-pulse">{t("c_listening")}</span></Bubble>}

        {draft.transcript && (
          <Bubble from="bot">
            <p className="text-sm text-slate-600">{t("c_iHeard")}</p>
            <p className="text-lg font-medium">“{draft.transcript.textGu}”</p>
            {draft.transcript.isDemo && <p className="mt-1 text-xs text-amber-800">{t("c_demoTranscript")}</p>}
          </Bubble>
        )}

        {step === "analyzing" && <Bubble from="bot"><span className="animate-pulse">{t("c_understanding")}</span></Bubble>}

        {(step === "confirm" || step === "extras" || step === "sending" || step === "done" || step === "queued") && draft.text && (
          <Bubble from="bot">
            {subject ? (
              <>
                <p className="text-sm text-slate-600">{t("c_detected")}</p>
                <p className="text-lg font-semibold">
                  <CategoryIcon code={p?.categoryCode} className="mr-1.5 inline size-6 align-[-0.3em] text-brand" />
                  {subject}
                  {p?.priority === "P1" && <span className="ml-2 rounded bg-red-700 px-2 py-0.5 text-sm text-white">{t("c_urgent")} P1</span>}
                </p>
              </>
            ) : (
              <p>{t("c_notSure")}</p>
            )}
            {step === "confirm" && (
              <div className="mt-3 flex flex-wrap gap-2">
                <button className={`${action} bg-green-600 text-white`} onClick={() => { setDraft((d) => ({ ...d, askPerson: false })); setStep("extras"); }}><Check className="size-5" aria-hidden />{t("c_correct")}</button>
                <button className={`${action} bg-white text-slate-900 ring-1 ring-slate-300`} onClick={again}><RotateCcw className="size-5" aria-hidden />{t("c_again")}</button>
                <button className={`${action} bg-amber-100 text-amber-950 ring-1 ring-amber-300`} onClick={() => { setDraft((d) => ({ ...d, askPerson: true })); setStep("extras"); }}><UserRoundSearch className="size-5" aria-hidden />{t("c_askPerson")}</button>
                {canSpeak() && (
                  <button className={`${action} bg-white text-slate-900 ring-1 ring-slate-300`}
                    onClick={() => speak(`${draft.text}. ${subject ?? t("c_notSure")}`, lang)}><Volume2 className="size-5" aria-hidden />{t("c_readAloud")}</button>
                )}
              </div>
            )}
          </Bubble>
        )}

        {/* recorded with no signal: nothing to confirm yet */}
        {draft.audio && !draft.text && (step === "extras" || step === "sending") && (
          <Bubble from="bot"><p className="flex items-center gap-2"><WifiOff className="size-5 shrink-0" aria-hidden />{t("c_offlineBanner")}</p></Bubble>
        )}

        {step !== "compose" && step !== "confirm" && step !== "transcribing" && step !== "analyzing" && draft.text && (
          <Bubble from="me"><span className="inline-flex items-center gap-1.5">{draft.askPerson ? <UserRoundSearch className="size-4" aria-hidden /> : <Check className="size-4" aria-hidden />}{draft.askPerson ? t("c_askPerson") : t("c_correct")}</span></Bubble>
        )}

        {draft.photoUrl && (
          // eslint-disable-next-line @next/next/no-img-element
          <Bubble from="me"><img src={draft.photoUrl} alt={t("c_photoAdded")} className="max-h-56 rounded-lg" /></Bubble>
        )}
        {draft.location && (
          <Bubble from="me"><MapPin className="mr-1 inline size-4" aria-hidden />{t("c_locationAdded")} <span className="text-xs text-slate-600">(±{draft.location.accuracy} m)</span></Bubble>
        )}

        {step === "extras" && (
          <Bubble from="bot">
            <p>{t("c_addExtras")}</p>
            <div className="mt-3 flex flex-wrap gap-2">
              <button className={`${action} bg-white text-slate-900 ring-1 ring-slate-300`} onClick={() => photoInput.current?.click()}><Camera className="size-5" aria-hidden />{t("c_photo")}</button>
              <button className={`${action} bg-white text-slate-900 ring-1 ring-slate-300 disabled:opacity-50`} disabled={locating || !!draft.location} onClick={addLocation}>
                {locating ? "…" : <><MapPin className="size-5" aria-hidden />{t("c_location")}</>}
              </button>
            </div>
            <button className="mt-3 inline-flex min-h-14 w-full items-center justify-center rounded bg-saffron px-4 text-lg font-bold text-white hover:bg-saffron-dark" onClick={() => void submit()}>
              {t("c_submit")} <Send className="ml-1 inline size-5" aria-hidden />
            </button>
            <input ref={photoInput} type="file" accept="image/*" capture="environment" className="hidden"
              onChange={(e) => { void onPhoto(e.target.files?.[0]); e.target.value = ""; }} />
          </Bubble>
        )}

        {step === "sending" && <Bubble from="bot"><span className="animate-pulse">{t("c_sending")}</span></Bubble>}

        {step === "queued" && (
          <Bubble from="bot">
            <p className="flex items-center gap-2"><WifiOff className="size-5 shrink-0" aria-hidden />{t("c_queued")}</p>
            <button className={`${action} mt-3 bg-brand text-white`} onClick={again}>{t("c_newOne")}</button>
          </Bubble>
        )}

        {step === "done" && result && (
          <>
            {result.messages.filter((m) => m.direction === "Outbound").map((m) => <ServerBubble key={m.id} m={m} />)}
            <div className="flex flex-wrap gap-2">
              <Link href={`/citizen/t/${result.ticket.ticketNo}`} className={`${action} bg-brand text-white`}>
                {t("c_openTicket")} {result.ticket.ticketNo}
              </Link>
              <button className={`${action} bg-white text-slate-900 ring-1 ring-slate-300`} onClick={() => { setResult(null); again(); }}>{t("c_newOne")}</button>
            </div>
          </>
        )}

        {error && <p role="alert" className="rounded border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-900">{error}</p>}
        <div ref={end} />
      </div>

      {step === "compose" && (
        <div className="sticky bottom-0 space-y-3 border-t border-slate-200 bg-[#f0f2f5] p-3 pb-[max(0.75rem,env(safe-area-inset-bottom))]">
          <div className="flex justify-center"><MicButton onRecorded={(b) => void onRecorded(b)} /></div>
          <form className="flex gap-2" onSubmit={(e) => { e.preventDefault(); onTyped(); }}>
            <input value={typed} onChange={(e) => setTyped(e.target.value)} placeholder={t("c_typeHere")}
              className="min-h-12 min-w-0 flex-1 rounded-full border border-slate-300 bg-white px-4 text-base" />
            <button className="min-h-12 shrink-0 rounded-full bg-brand px-5 font-semibold text-white disabled:opacity-50" disabled={!typed.trim()}>
              {t("c_send")}
            </button>
          </form>
        </div>
      )}
    </div>
  );
}

// ------------------------------------------------------------------ my complaints

const dueTone: Record<string, string> = {
  green: "bg-green-100 text-green-900", amber: "bg-amber-100 text-amber-950", red: "bg-red-100 text-red-900",
  paused: "bg-sky-100 text-sky-900", done: "bg-slate-100 text-slate-700", none: "bg-slate-100 text-slate-700",
};

function MyComplaints({ queued, me, onSignOut }: { queued: OutboxItem[]; me: CitizenMe; onSignOut: () => void }) {
  const { t, pick, lang } = useI18n();
  const list = useQuery({
    queryKey: ["citizen-tickets"],
    queryFn: () => citizenApi<CitizenTicket[]>("/api/citizen/tickets"),
    refetchInterval: 20_000,
  });

  return (
    <div className="space-y-3 p-4">
      {queued.length > 0 && (
        <section className="space-y-2">
          <h2 className="flex items-center gap-1.5 text-sm font-semibold text-amber-900"><WifiOff className="size-4" aria-hidden />{t("c_queuedTitle")}</h2>
          {queued.map((q) => (
            <div key={q.clientRef} className="rounded border border-amber-200 border-l-4 border-l-amber-500 bg-amber-50 p-3">
              <p className="text-base">{q.text || <Mic className="size-5" aria-label={t("voiceNote")} />}</p>
              <p className="text-xs text-slate-600">{formatDate(q.createdAt, lang)}</p>
              {q.error && <p className="text-xs text-red-800">{t("c_queuedFailed")}: {q.error}</p>}
            </div>
          ))}
        </section>
      )}

      {list.isLoading && <p className="text-slate-600">{t("loading")}</p>}
      {list.isError && <p className="text-red-800">{t("c_error")}: {(list.error as Error).message}</p>}
      {list.data?.length === 0 && queued.length === 0 && <p className="py-10 text-center text-slate-600">{t("c_noComplaints")}</p>}

      {list.data?.map((c) => (
        <Link key={c.ticketNo} href={`/citizen/t/${c.ticketNo}`}
          className="block rounded border border-slate-200 border-l-4 border-l-brand bg-white p-4 shadow-sm active:bg-slate-50">
          <div className="flex items-start gap-3">
            <CategoryBadge code={c.categoryCode} />
            <div className="min-w-0 flex-1">
              <p className="font-semibold text-slate-900">{pick(c.subCategoryNameGu, c.subCategoryNameEn) || t("c_notSure")}</p>
              <p className="text-sm text-slate-600">{c.ticketNo} · {pick(c.villageNameGu, c.villageNameEn)}</p>
              <div className="mt-2 flex flex-wrap items-center gap-2 text-sm">
                <span className={`rounded-full px-2.5 py-0.5 font-medium ${dueTone[c.dueState] ?? dueTone.none}`}>{tk(t, `st_${c.status}`, c.statusGu)}</span>
                {c.dueAt && !["Resolved", "Closed"].includes(c.status) && <span className="text-slate-600">{t("c_due")}: {formatDate(c.dueAt, lang)}</span>}
              </div>
              {c.awaitingReply && <p className="mt-2 rounded border border-sky-200 bg-sky-50 px-2 py-1 text-sm font-medium text-sky-900"><MessageCircleQuestion className="mr-1 inline size-4" aria-hidden />{t("c_officerAsks")}</p>}
              {c.canGiveFeedback && <p className="mt-2 rounded border border-emerald-200 bg-emerald-50 px-2 py-1 text-sm font-medium text-emerald-900"><ThumbsUp className="mr-1 inline size-4" aria-hidden /><ThumbsDown className="mr-1 inline size-4" aria-hidden />{t("c_feedbackAsk")}</p>}
            </div>
          </div>
        </Link>
      ))}

      <div className="flex items-center justify-between pt-4 text-sm text-slate-600">
        <span className="inline-flex items-center gap-1.5"><Smartphone className="size-4" aria-hidden />{me.mobileMasked}</span>
        <button className="min-h-11 text-brand" onClick={onSignOut}>{t("signOut")}</button>
      </div>
      <InstallButton />
      <p className="text-center text-sm"><Link href="/status" className="text-brand underline">{t("c_publicStatus")}</Link></p>
    </div>
  );
}
