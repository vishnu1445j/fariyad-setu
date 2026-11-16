// Shared building blocks of the team's reference design (docs/design-reference.md), so every
// screen uses the same card, heading, buttons and fields: white cards with a thin border and a
// faint navy shadow, 4 px corners, navy headings, saffron for the main action.

import type { LucideIcon } from "lucide-react";

export const ui = {
  card: "rounded border border-slate-200 bg-white shadow-[0_1px_3px_0_rgba(15,52,96,0.05)]",
  input: "min-h-11 w-full rounded border border-slate-300 bg-white px-3 text-base text-slate-900 outline-none focus:border-saffron-bright",
  textarea: "w-full rounded border border-slate-300 bg-white px-3 py-2 text-base text-slate-900 outline-none focus:border-saffron-bright",
  label: "mb-1 block text-sm font-semibold text-slate-800",
  /** The one main action on a screen. */
  btnPrimary: "inline-flex min-h-11 items-center justify-center gap-2 rounded bg-saffron px-4 font-bold text-white transition-colors duration-150 hover:bg-saffron-dark disabled:opacity-50",
  btnNavy: "inline-flex min-h-11 items-center justify-center gap-2 rounded bg-brand px-4 font-semibold text-white transition-colors duration-150 hover:bg-brand-dark disabled:opacity-50",
  btnSuccess: "inline-flex min-h-11 items-center justify-center gap-2 rounded bg-emerald-700 px-4 font-semibold text-white transition-colors duration-150 hover:bg-emerald-800 disabled:opacity-50",
  btnOutline: "inline-flex min-h-11 items-center justify-center gap-2 rounded border border-slate-300 bg-white px-4 font-semibold text-slate-800 transition-colors duration-150 hover:border-brand hover:text-brand disabled:opacity-50",
  btnGhost: "inline-flex min-h-11 items-center justify-center gap-1.5 rounded px-3 font-semibold text-saffron hover:bg-orange-50",
  eyebrow: "text-xs font-bold uppercase tracking-wide text-saffron",
  alertError: "rounded border border-red-200 bg-red-50 p-3 text-sm font-medium text-red-800",
  alertWarn: "rounded border border-amber-200 bg-amber-50 p-3 text-sm text-amber-950",
  alertOk: "rounded border border-emerald-200 bg-emerald-50 p-3 text-sm text-emerald-900",
};

/** A section card with an icon badge, a title, an optional hint and an optional action on the right. */
export function Panel({ title, icon: Icon, hint, action, children, className = "", topLine = false }: {
  title?: string; icon?: LucideIcon; hint?: string; action?: React.ReactNode; children: React.ReactNode;
  className?: string; topLine?: boolean;
}) {
  return (
    <section className={`${ui.card} overflow-hidden ${className}`}>
      {topLine && <div className="h-1.5 bg-[linear-gradient(90deg,#001f41,#e65100)]" aria-hidden />}
      <div className="p-5">
        {(title || action) && (
          <div className="mb-4 flex flex-wrap items-start gap-3">
            {Icon && <span className="grid size-10 shrink-0 place-items-center rounded bg-brand/5 text-brand"><Icon className="size-5" aria-hidden /></span>}
            <div className="min-w-0 flex-1">
              {title && <h2 className="text-lg font-bold text-slate-900">{title}</h2>}
              {hint && <p className="text-sm text-slate-600">{hint}</p>}
            </div>
            {action}
          </div>
        )}
        {children}
      </div>
    </section>
  );
}

/** The heading of a screen: a saffron eyebrow, a navy title, a line of context and actions on the right. */
export function PageHeader({ eyebrow, title, sub, actions, children }: {
  eyebrow?: React.ReactNode; title: React.ReactNode; sub?: React.ReactNode; actions?: React.ReactNode; children?: React.ReactNode;
}) {
  return (
    <div className="mb-5 flex flex-wrap items-end gap-3">
      <div className="min-w-0">
        {eyebrow && <p className={ui.eyebrow}>{eyebrow}</p>}
        <h1 className="mt-0.5 flex flex-wrap items-center gap-3 text-3xl font-bold text-brand">{title}</h1>
        {sub && <p className="mt-1 text-slate-600">{sub}</p>}
        {children}
      </div>
      {actions && <div className="ml-auto flex flex-wrap gap-2">{actions}</div>}
    </div>
  );
}
