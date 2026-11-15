"use client";

// The public portal frame - utility bar, header and footer - in the team's reference design
// (Google Stitch export "Nagarpalika Civic Redressal Portal", 2026-11-15): deep civic navy,
// saffron call-to-action, white cards with thin borders, 4 px corners.
//
// The reference was made for a municipal portal and carries invented details (toll-free
// numbers, "157 municipalities", certifications). Those are NOT copied: everything shown here
// is true for Fariyad Setu - a prototype for the District Development Office, Botad.

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { usePathname } from "next/navigation";
import { Building2, ChevronDown, Landmark, Languages, LogIn, Menu, Mic, ShieldCheck, UserRound, X } from "lucide-react";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";

const SIZE_KEY = "fs.textsize";
const SIZES = { small: "15px", normal: "17px", large: "19px" } as const;
type Size = keyof typeof SIZES;

/** A- A A+ : the page text size, remembered on this device (GIGW asks for it). */
function TextSize() {
  const [size, setSize] = useState<Size>("normal");
  useEffect(() => {
    try {
      const saved = window.localStorage.getItem(SIZE_KEY) as Size | null;
      if (saved && saved in SIZES) setSize(saved);
    } catch { /* storage blocked: stay normal */ }
  }, []);
  useEffect(() => {
    document.documentElement.style.fontSize = SIZES[size];
    try { window.localStorage.setItem(SIZE_KEY, size); } catch { /* ignore */ }
  }, [size]);
  const btn = (s: Size, label: string, aria: string) => (
    <button key={s} onClick={() => setSize(s)} aria-label={aria} aria-pressed={size === s}
      className={`min-h-8 min-w-8 rounded px-1.5 text-xs font-semibold ${size === s ? "bg-white/20 text-white" : "text-white/80 hover:text-white"}`}>
      {label}
    </button>
  );
  return (
    <div className="hidden items-center gap-0.5 sm:flex" role="group" aria-label="Text size">
      {btn("small", "A-", "Smaller text")}{btn("normal", "A", "Normal text")}{btn("large", "A+", "Larger text")}
    </div>
  );
}

export function UtilityBar() {
  const { lang, setLang, pick } = useI18n();
  return (
    <div className="bg-brand-dark text-white">
      <div className="mx-auto flex max-w-7xl items-center gap-3 px-4 py-1.5 text-xs sm:text-sm">
        <span className="inline-flex items-center gap-1.5 font-semibold">
          <Landmark className="size-4" aria-hidden /> {pick("જિલ્લા પંચાયત, બોટાદ", "District Panchayat, Botad")}
        </span>
        <span className="hidden text-white/70 md:inline">|</span>
        <span className="hidden text-white/80 md:inline">{pick("SFIC 2026 પ્રોટોટાઇપ · ટીમ TM004932", "SFIC 2026 prototype · Team TM004932")}</span>
        <div className="ml-auto flex items-center gap-2">
          <TextSize />
          <button onClick={() => setLang(lang === "gu" ? "en" : "gu")}
            className="inline-flex min-h-8 items-center gap-1 rounded bg-white/10 px-2.5 font-semibold hover:bg-white/20">
            <Languages className="size-3.5" aria-hidden /> {lang === "gu" ? "ગુજરાતી / English" : "English / ગુજરાતી"}
          </button>
        </div>
      </div>
    </div>
  );
}

export function PortalHeader() {
  const { pick } = useI18n();
  const { officer } = useAuth();
  const path = usePathname();
  const [menu, setMenu] = useState(false);
  const [login, setLogin] = useState(false);
  const loginRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (!login) return;
    const close = (e: MouseEvent | KeyboardEvent) => {
      if (e instanceof KeyboardEvent ? e.key === "Escape" : !loginRef.current?.contains(e.target as Node)) setLogin(false);
    };
    document.addEventListener("mousedown", close);
    document.addEventListener("keydown", close);
    return () => { document.removeEventListener("mousedown", close); document.removeEventListener("keydown", close); };
  }, [login]);

  const links = [
    { href: "/", label: pick("મુખ્ય પૃષ્ઠ", "Home") },
    { href: "/citizen", label: pick("ફરિયાદ નોંધાવો", "File a complaint") },
    { href: "/status", label: pick("ફરિયાદ સ્થિતિ તપાસો", "Track a complaint") },
    { href: "/#stats", label: pick("લાઇવ આંકડા", "Live figures") },
    { href: "/login", label: pick("અધિકારી પોર્ટલ", "Officer portal") },
  ];

  return (
    <header className="sticky top-0 z-30 border-b border-slate-200 bg-white/95 backdrop-blur">
      <div className="mx-auto flex max-w-7xl items-center gap-4 px-4 py-3">
        <Link href="/" className="flex min-w-0 items-center gap-3">
          <span className="grid size-11 shrink-0 place-items-center rounded bg-brand text-white"><Landmark className="size-6" aria-hidden /></span>
          <span className="min-w-0 leading-tight">
            <span className="block truncate text-xl font-bold text-brand">{pick("ફરિયાદ સેતુ", "Fariyad Setu")}</span>
            <span className="block truncate text-xs text-slate-600 sm:text-sm">{pick("જિલ્લા ફરિયાદ નિવારણ પોર્ટલ, બોટાદ", "District grievance portal, Botad")}</span>
          </span>
        </Link>

        <nav className="ml-auto hidden items-center gap-1 lg:flex" aria-label={pick("મુખ્ય મેનુ", "Main menu")}>
          {links.map((l) => (
            <Link key={l.href} href={l.href}
              className={`rounded px-3 py-2 text-[0.95rem] font-semibold transition-colors duration-150 ${path === l.href ? "text-saffron" : "text-slate-800 hover:text-brand"}`}>
              {l.label}
            </Link>
          ))}
        </nav>

        <div ref={loginRef} className="relative ml-auto lg:ml-2">
          <button onClick={() => setLogin((o) => !o)} aria-expanded={login} aria-haspopup="menu"
            className="inline-flex min-h-11 items-center gap-2 rounded bg-saffron px-4 font-semibold text-white transition-colors duration-150 hover:bg-saffron-dark">
            <LogIn className="size-4" aria-hidden /> <span className="hidden sm:inline">{pick("લૉગિન / સાઇન અપ", "Login / Sign up")}</span>
            <ChevronDown className="size-4" aria-hidden />
          </button>
          {login && (
            <div role="menu" className="absolute right-0 mt-2 w-64 overflow-hidden rounded border border-slate-200 bg-white shadow-lg">
              <Link role="menuitem" href="/citizen" className="flex min-h-14 items-center gap-3 px-4 hover:bg-slate-50">
                <UserRound className="size-5 text-saffron" aria-hidden />
                <span><span className="block font-semibold">{pick("નાગરિક", "Citizen")}</span><span className="block text-xs text-slate-600">{pick("મોબાઇલ OTP થી", "Mobile OTP")}</span></span>
              </Link>
              <Link role="menuitem" href={officer ? homeFor(officer) : "/login"} className="flex min-h-14 items-center gap-3 border-t border-slate-100 px-4 hover:bg-slate-50">
                <Building2 className="size-5 text-brand" aria-hidden />
                <span><span className="block font-semibold">{pick("અધિકારી", "Officer")}</span><span className="block text-xs text-slate-600">{officer ? pick("મારા કામ પર જાઓ", "Go to my work") : pick("ઈમેલ અને પાસવર્ડ", "Email and password")}</span></span>
              </Link>
            </div>
          )}
        </div>

        <button onClick={() => setMenu((m) => !m)} aria-expanded={menu} aria-label={pick("મેનુ", "Menu")}
          className="grid size-11 place-items-center rounded border border-slate-300 lg:hidden">
          {menu ? <X className="size-5" aria-hidden /> : <Menu className="size-5" aria-hidden />}
        </button>
      </div>
      {menu && (
        <nav className="border-t border-slate-200 bg-white px-4 py-2 lg:hidden" aria-label={pick("મુખ્ય મેનુ", "Main menu")}>
          {links.map((l) => (
            <Link key={l.href} href={l.href} onClick={() => setMenu(false)} className="flex min-h-12 items-center border-b border-slate-100 font-semibold text-slate-800 last:border-0">
              {l.label}
            </Link>
          ))}
        </nav>
      )}
    </header>
  );
}

export function PortalFooter() {
  const { pick } = useI18n();
  const col = "space-y-2 text-sm text-slate-700";
  return (
    <footer className="border-t border-slate-200 bg-white">
      <div className="mx-auto grid max-w-7xl gap-8 px-4 py-10 sm:grid-cols-2 lg:grid-cols-4">
        <div className={col}>
          <p className="flex items-center gap-2 text-lg font-bold text-brand"><Landmark className="size-5" aria-hidden /> {pick("ફરિયાદ સેતુ", "Fariyad Setu")}</p>
          <p>{pick("બોટાદ જિલ્લાના નાગરિકો ગુજરાતીમાં બોલીને કે લખીને ફરિયાદ નોંધાવી શકે, અને દરેક ફરિયાદ સમયમર્યાદામાં સાચા અધિકારી સુધી પહોંચે - તે માટેનું પોર્ટલ.",
            "A portal where Botad's citizens file complaints by speaking or typing in Gujarati, and every complaint reaches the right officer within a deadline.")}</p>
          <p className="inline-flex items-center gap-1.5 rounded bg-amber-50 px-2 py-1 text-xs font-semibold text-amber-900 ring-1 ring-amber-200">
            {pick("પ્રોટોટાઇપ: ગામો અને ફરિયાદો નમૂના છે", "Prototype: villages and complaints are sample data")}
          </p>
        </div>
        <div className={col}>
          <p className="text-base font-bold text-slate-900">{pick("ઝડપી લિંક્સ", "Quick links")}</p>
          {[
            ["/citizen", pick("નવી ફરિયાદ નોંધાવો", "File a complaint")],
            ["/status", pick("ફરિયાદ સ્થિતિ તપાસો", "Track a complaint")],
            ["/#stats", pick("લાઇવ આંકડા", "Live figures")],
            ["/login", pick("અધિકારી પ્રવેશ", "Officer login")],
            ["/system", pick("સિસ્ટમ સ્થિતિ", "System status")],
          ].map(([href, label]) => <Link key={href} href={href} className="block hover:text-brand hover:underline">› {label}</Link>)}
        </div>
        <div className={col}>
          <p className="text-base font-bold text-slate-900">{pick("સહાયતા", "Help")}</p>
          <p className="rounded border border-slate-200 bg-slate-50 p-3">
            <span className="block text-xs text-slate-600">{pick("હેલ્પલાઇન", "Helpline")}</span>
            <span className="block font-semibold text-slate-900">{pick("નંબર જિલ્લા કચેરી નક્કી કરશે", "Number to be set by the district office")}</span>
          </p>
          <p>{pick("સ્માર્ટફોન નથી? ગ્રામ પંચાયત કચેરીમાં ઓપરેટર તમારી ફરિયાદ નોંધશે.", "No smartphone? The operator at the Gram Panchayat office will file it for you.")}</p>
        </div>
        <div className={col}>
          <p className="text-base font-bold text-slate-900">{pick("ગોપનીયતા", "Privacy")}</p>
          <p className="flex gap-2"><ShieldCheck className="mt-0.5 size-4 shrink-0 text-emerald-700" aria-hidden />
            {pick("જાહેર પાના પર ફક્ત કુલ આંકડા. તમારો નંબર અધિકારીઓને છેલ્લા 4 આંકડા સુધી જ દેખાય છે. આધાર કે બીજો કોઈ ઓળખ નંબર માગવામાં આવતો નથી.",
              "Public pages show totals only. Officers see only the last 4 digits of your number. We never ask for Aadhaar or any other ID number.")}</p>
          <Link href="/citizen" className="inline-flex min-h-11 items-center gap-2 rounded bg-saffron px-4 font-semibold text-white hover:bg-saffron-dark">
            <Mic className="size-4" aria-hidden /> {pick("ફરિયાદ નોંધાવો", "File a complaint")}
          </Link>
        </div>
      </div>
      <div className="border-t border-slate-200 bg-slate-50">
        <p className="mx-auto max-w-7xl px-4 py-3 text-xs text-slate-600">
          {pick("© જિલ્લા વિકાસ અધિકારીની કચેરી, બોટાદ માટે SFIC 2026 પ્રોટોટાઇપ (PS000190) · સરકારી ઇજનેરી કોલેજ, ભાવનગર",
            "© SFIC 2026 prototype (PS000190) for the District Development Office, Botad · Government Engineering College, Bhavnagar")}
        </p>
      </div>
    </footer>
  );
}
