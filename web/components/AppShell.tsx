"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { ClipboardList, Landmark, LayoutDashboard, ListChecks, LogOut, Menu, ShieldCheck, Users, X } from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { UtilityBar } from "@/components/portal/PortalChrome";
import { homeFor, useAuth } from "@/lib/auth";
import { citizenSession } from "@/lib/citizen";
import { useI18n } from "@/lib/i18n";
import type { Officer } from "@/lib/types";

/**
 * The frame around every signed-in officer screen, in the team's reference design
 * (docs/design-reference.md): the navy utility bar (text size, language) and a white header
 * with the menu and who is signed in. Also the guard - nothing inside renders until we know
 * who is signed in.
 */
export function AppShell({ children, roles }: {
  children: (officer: Officer) => React.ReactNode;
  /** Roles allowed on this screen; others are sent home. Omit for "any officer". */
  roles?: Officer["role"][];
}) {
  const { officer, checking, signOut } = useAuth();
  const { t, pick } = useI18n();
  const router = useRouter();
  const path = usePathname();
  const [menu, setMenu] = useState(false);

  const wrongRole = !!officer && !!roles && !roles.includes(officer.role);

  // Navigation is a side effect - it belongs in an effect, never in render.
  useEffect(() => {
    if (checking) return;
    // A citizen (signed in on this phone, no officer here) belongs in the citizen app.
    if (!officer) router.replace(citizenSession.token() ? "/citizen" : "/login");
    else if (officer.mustChangePassword) router.replace("/change-password");
    else if (wrongRole) router.replace(homeFor(officer));
  }, [checking, officer, wrongRole, router]);

  useEffect(() => { setMenu(false); }, [path]);

  if (checking || !officer || wrongRole || officer.mustChangePassword) {
    return <p className="p-8 text-slate-600">{t("loading")}</p>;
  }

  const canOperate = ["Operator", "Admin", "Tdo", "Ddo"].includes(officer.role);
  const seesDashboard = ["Ddo", "Tdo", "Admin"].includes(officer.role);
  const isAdmin = ["Ddo", "Admin"].includes(officer.role);
  const nav: { href: string; label: string; icon: LucideIcon; show: boolean }[] = [
    { href: "/dashboard", label: t("navDashboard"), icon: LayoutDashboard, show: seesDashboard },
    { href: "/officer", label: t("navQueue"), icon: ListChecks, show: officer.role !== "Operator" },
    { href: "/operator", label: t("navOperator"), icon: ClipboardList, show: canOperate },
    { href: "/admin/officers", label: t("navOfficers"), icon: Users, show: isAdmin },
    { href: "/admin/audit", label: t("navAudit"), icon: ShieldCheck, show: isAdmin },
  ].filter((n) => n.show);

  const initials = (officer.nameEn || officer.code).replace(/^Sample\s+/i, "").split(/\s+/).map((w) => w[0]).slice(0, 2).join("").toUpperCase();

  return (
    <div className="min-h-screen bg-surface">
      <UtilityBar />
      <header className="sticky top-0 z-20 border-b border-slate-200 bg-white/95 backdrop-blur">
        <div className="mx-auto flex max-w-7xl items-center gap-3 px-4 py-2.5">
          <Link href={homeFor(officer)} className="flex shrink-0 items-center gap-2.5">
            <span className="grid size-10 place-items-center rounded bg-brand text-white"><Landmark className="size-5" aria-hidden /></span>
            <span className="leading-tight">
              <span className="block text-lg font-bold text-brand">{t("appName")}</span>
              <span className="hidden text-xs text-slate-600 sm:block">{pick("અધિકારી વર્કસ્પેસ", "Officer workspace")}</span>
            </span>
          </Link>

          <nav className="ml-4 hidden items-center gap-1 lg:flex" aria-label={pick("મુખ્ય મેનુ", "Main menu")}>
            {nav.map((n) => {
              const active = path.startsWith(n.href);
              return (
                <Link key={n.href} href={n.href} aria-current={active ? "page" : undefined}
                  className={`inline-flex min-h-11 items-center gap-1.5 rounded px-3 text-[0.95rem] font-semibold transition-colors duration-150 ${
                    active ? "bg-brand/5 text-brand shadow-[inset_0_-3px_0_0_#e65100]" : "text-slate-700 hover:bg-slate-50 hover:text-brand"}`}>
                  <n.icon className="size-4" aria-hidden /> {n.label}
                </Link>
              );
            })}
          </nav>

          <div className="ml-auto flex items-center gap-3">
            <span className="hidden items-center gap-2.5 md:flex">
              <span className="num grid size-9 place-items-center rounded-full bg-brand text-sm font-bold text-white" aria-hidden>{initials}</span>
              <span className="max-w-56 leading-tight">
                <span className="block truncate text-sm font-semibold text-slate-900">{pick(officer.nameGu, officer.nameEn)}</span>
                <span className="block truncate text-xs text-slate-600">{officer.code} · {officer.jurisdictionNameGu}</span>
              </span>
            </span>
            <button onClick={signOut}
              className="inline-flex min-h-11 items-center gap-1.5 rounded border border-slate-300 px-3 text-sm font-semibold text-slate-800 hover:border-brand hover:text-brand">
              <LogOut className="size-4" aria-hidden /> <span className="hidden sm:inline">{t("signOut")}</span>
            </button>
            <button onClick={() => setMenu((m) => !m)} aria-expanded={menu} aria-label={pick("મેનુ", "Menu")}
              className="grid size-11 place-items-center rounded border border-slate-300 lg:hidden">
              {menu ? <X className="size-5" aria-hidden /> : <Menu className="size-5" aria-hidden />}
            </button>
          </div>
        </div>
        {menu && (
          <nav className="border-t border-slate-200 bg-white px-4 py-2 lg:hidden" aria-label={pick("મુખ્ય મેનુ", "Main menu")}>
            <p className="py-2 text-sm text-slate-600">{pick(officer.nameGu, officer.nameEn)} · {officer.code}</p>
            {nav.map((n) => (
              <Link key={n.href} href={n.href}
                className={`flex min-h-12 items-center gap-2 border-t border-slate-100 font-semibold ${path.startsWith(n.href) ? "text-saffron" : "text-slate-800"}`}>
                <n.icon className="size-5" aria-hidden /> {n.label}
              </Link>
            ))}
          </nav>
        )}
      </header>
      <main className="mx-auto max-w-7xl px-4 py-6">{children(officer)}</main>
    </div>
  );
}
