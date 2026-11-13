// Dates are stored in UTC and always SHOWN in Indian time - a deadline is a day in Botad.

const IST = "Asia/Kolkata";

export function formatDate(iso: string | null | undefined, lang: "gu" | "en"): string {
  if (!iso) return "-";
  return new Intl.DateTimeFormat(lang === "gu" ? "gu-IN" : "en-IN", {
    timeZone: IST, day: "2-digit", month: "short", year: "numeric",
  }).format(new Date(iso));
}

export function formatDateTime(iso: string | null | undefined, lang: "gu" | "en"): string {
  if (!iso) return "-";
  return new Intl.DateTimeFormat(lang === "gu" ? "gu-IN" : "en-IN", {
    timeZone: IST, day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit",
  }).format(new Date(iso));
}

/** A picture for every category, so the queue can be read without reading (CLAUDE.md section 8). */
export function categoryIcon(code: string | null | undefined): string {
  switch (code) {
    case "water": return "💧";
    case "roads": return "🛣️";
    case "sanitation": return "🧹";
    case "electricity": return "⚡";
    case "pension": return "🧓";
    case "scheme": return "🏠";
    case "health": return "🩺";
    case "education": return "🏫";
    default: return "📋";
  }
}

/**
 * Colour is never the only signal (GIGW): each due state also has a text label and a left
 * border, and text stays dark on a light tint for contrast.
 */
export const dueStyles: Record<string, { row: string; badge: string }> = {
  green: { row: "border-l-green-600", badge: "bg-green-100 text-green-900 ring-green-600/30" },
  amber: { row: "border-l-amber-500", badge: "bg-amber-100 text-amber-950 ring-amber-600/40" },
  red: { row: "border-l-red-600", badge: "bg-red-100 text-red-900 ring-red-600/40" },
  paused: { row: "border-l-sky-600", badge: "bg-sky-100 text-sky-900 ring-sky-600/30" },
  done: { row: "border-l-slate-400", badge: "bg-slate-100 text-slate-700 ring-slate-400/40" },
  none: { row: "border-l-slate-300", badge: "bg-slate-100 text-slate-700 ring-slate-400/40" },
};

export const priorityStyles: Record<string, string> = {
  P1: "bg-red-700 text-white",
  P2: "bg-amber-200 text-amber-950",
  P3: "bg-slate-200 text-slate-800",
};
