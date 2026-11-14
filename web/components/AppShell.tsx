"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect } from "react";
import { homeFor, useAuth } from "@/lib/auth";
import { citizenSession } from "@/lib/citizen";
import { useI18n } from "@/lib/i18n";
import type { Officer } from "@/lib/types";

/**
 * The frame around every signed-in screen: who you are, where you can go, the language
 * toggle. Also the guard - nothing inside renders until we know who is signed in.
 */
export function AppShell({ children, roles }: {
  children: (officer: Officer) => React.ReactNode;
  /** Roles allowed on this screen; others are sent home. Omit for "any officer". */
  roles?: Officer["role"][];
}) {
  const { officer, checking, signOut } = useAuth();
  const { t, lang, setLang, pick } = useI18n();
  const router = useRouter();
  const path = usePathname();

  const wrongRole = !!officer && !!roles && !roles.includes(officer.role);

  // Navigation is a side effect - it belongs in an effect, never in render.
  useEffect(() => {
    if (checking) return;
    // A citizen (signed in on this phone, no officer here) belongs in the citizen app.
    if (!officer) router.replace(citizenSession.token() ? "/citizen" : "/login");
    else if (officer.mustChangePassword) router.replace("/change-password");
    else if (wrongRole) router.replace(homeFor(officer));
  }, [checking, officer, wrongRole, router]);

  if (checking || !officer || wrongRole || officer.mustChangePassword) {
    return <p className="p-8 text-slate-600">{t("loading")}</p>;
  }

  const canOperate = ["Operator", "Admin", "Tdo", "Ddo"].includes(officer.role);
  const seesDashboard = ["Ddo", "Tdo", "Admin"].includes(officer.role);
  const nav = [
    { href: "/dashboard", label: t("navDashboard"), show: seesDashboard },
    { href: "/officer", label: t("navQueue"), show: officer.role !== "Operator" },
    { href: "/operator", label: t("navOperator"), show: canOperate },
    { href: "/admin/officers", label: t("navOfficers"), show: ["Ddo", "Admin"].includes(officer.role) },
    { href: "/admin/audit", label: t("navAudit"), show: ["Ddo", "Admin"].includes(officer.role) },
  ].filter((n) => n.show);

  return (
    <div className="min-h-screen">
      <header className="sticky top-0 z-20 border-b border-brand-dark/20 bg-brand text-white">
        <div className="mx-auto flex max-w-7xl flex-wrap items-center gap-x-6 gap-y-2 px-4 py-3">
          <Link href="/" className="text-xl font-bold">{t("appName")}</Link>
          <nav className="flex gap-1">
            {nav.map((n) => (
              <Link
                key={n.href} href={n.href}
                className={`rounded-md px-3 py-2 text-sm font-medium ${path.startsWith(n.href) ? "bg-white/20" : "hover:bg-white/10"}`}
              >
                {n.label}
              </Link>
            ))}
          </nav>
          <div className="ml-auto flex items-center gap-3 text-sm">
            <span className="hidden text-right leading-tight sm:block">
              <span className="block font-medium">{pick(officer.nameGu, officer.nameEn)}</span>
              <span className="block text-white/75">{officer.code} · {officer.jurisdictionNameGu}</span>
            </span>
            <button
              onClick={() => setLang(lang === "gu" ? "en" : "gu")}
              className="rounded-md bg-white/10 px-3 py-2 font-medium hover:bg-white/20"
            >
              {t("language")}
            </button>
            <button onClick={signOut} className="rounded-md bg-white/10 px-3 py-2 font-medium hover:bg-white/20">
              {t("signOut")}
            </button>
          </div>
        </div>
      </header>
      <main className="mx-auto max-w-7xl px-4 py-6">{children(officer)}</main>
    </div>
  );
}
