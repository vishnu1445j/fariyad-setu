// One line icon per complaint category (team build spec: Lucide, no emoji).

import {
  Droplets, FileText, GraduationCap, HandCoins, HeartPulse, House, Route, Trash2, Zap,
} from "lucide-react";
import type { LucideIcon } from "lucide-react";

export const CATEGORY_ICONS: Record<string, LucideIcon> = {
  water: Droplets, roads: Route, sanitation: Trash2, electricity: Zap, pension: HandCoins,
  scheme: House, health: HeartPulse, education: GraduationCap, other: FileText,
};

export function CategoryIcon({ code, className = "size-6" }: { code: string | null | undefined; className?: string }) {
  const Icon = CATEGORY_ICONS[code ?? "other"] ?? FileText;
  return <Icon className={className} aria-hidden />;
}

/** A tinted square with the category icon, used at the start of list rows and headers. */
export function CategoryBadge({ code, size = "md" }: { code: string | null | undefined; size?: "md" | "lg" }) {
  const box = size === "lg" ? "size-12" : "size-10";
  const icon = size === "lg" ? "size-7" : "size-6";
  return (
    <span className={`grid ${box} shrink-0 place-items-center rounded-xl bg-brand/5 text-brand ring-1 ring-brand/15`} aria-hidden>
      <CategoryIcon code={code} className={icon} />
    </span>
  );
}
