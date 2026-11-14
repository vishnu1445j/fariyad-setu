"use client";

// /officer/dashboard (team build spec, section 3): each officer's own start screen - the DDO
// and TDO dashboard, the operator console, or the officer queue. A citizen is sent back to
// the citizen app, and nobody signed in to the login page.

import { useEffect } from "react";
import { useRouter } from "next/navigation";
import { homeFor, useAuth } from "@/lib/auth";
import { citizenSession } from "@/lib/citizen";
import { useI18n } from "@/lib/i18n";

export default function OfficerDashboard() {
  const { officer, checking } = useAuth();
  const { t } = useI18n();
  const router = useRouter();

  useEffect(() => {
    if (checking) return;
    if (officer) router.replace(homeFor(officer));
    else router.replace(citizenSession.token() ? "/citizen" : "/login");
  }, [checking, officer, router]);

  return <p className="p-8 text-slate-600">{t("loading")}</p>;
}
