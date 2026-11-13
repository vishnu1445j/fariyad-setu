"use client";

import { useEffect } from "react";
import { useRouter } from "next/navigation";
import { homeFor, useAuth } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";

/** Sends each officer to where their work is: operators to the console, everyone else to the queue. */
export default function Home() {
  const { officer, checking } = useAuth();
  const { t } = useI18n();
  const router = useRouter();

  useEffect(() => {
    if (checking) return;
    router.replace(officer ? homeFor(officer) : "/login");
  }, [checking, officer, router]);

  return <p className="p-8 text-slate-600">{t("loading")}</p>;
}
