"use client";

// Screen 2 of CLAUDE.md section 8: one ticket. What the citizen said (and the recording), what
// the AI made of it and how sure it was, where it was routed, its history, and what the officer
// can do next - only the moves the status machine allows are offered.

import Link from "next/link";
import { use, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { AppShell } from "@/components/AppShell";
import { AttachmentView } from "@/components/AuthedMedia";
import { DueBadge, PriorityBadge, SlaBar, StatusBadge } from "@/components/Badges";
import { DemoPanel } from "@/components/DemoPanel";
import { api, ApiError, post } from "@/lib/api";
import { formatDate, formatDateTime } from "@/lib/format";
import { CategoryBadge } from "@/components/CategoryIcon";
import { tk, useI18n, type MessageKey } from "@/lib/i18n";
import { useTicketPings } from "@/lib/live";
import type { Branch, TicketDetail } from "@/lib/types";
import {
  ArrowLeft, BadgeCheck, Bot, Camera, CheckCircle2, CircleHelp, History, ListChecks, MapPin, MessageSquareText, Mic, Paperclip,
  Route, TriangleAlert,
} from "lucide-react";
import type { LucideIcon } from "lucide-react";
import { Panel, ui } from "@/components/ui/Panel";

export default function TicketPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = use(params);
  return <AppShell>{() => <Ticket id={id} />}</AppShell>;
}

function Ticket({ id }: { id: string }) {
  const { t, pick, lang } = useI18n();
  const queryClient = useQueryClient();
  const ticket = useQuery({ queryKey: ["ticket", id], queryFn: () => api<TicketDetail>(`/api/tickets/${id}`) });

  useTicketPings((ping) => {
    if (ping.ticketId === id) void queryClient.invalidateQueries({ queryKey: ["ticket", id] });
  });

  if (ticket.isLoading) return <p className="text-slate-600">{t("loading")}</p>;
  if (ticket.error || !ticket.data) {
    return <p role="alert" className="text-red-700">{t("error")}: {ticket.error instanceof ApiError ? ticket.error.message : String(ticket.error)}</p>;
  }
  const d = ticket.data;
  const audio = d.attachments.filter((a) => a.kind === "Audio");
  const images = d.attachments.filter((a) => a.kind !== "Audio");

  return (
    <>
      <Link href="/officer" className="mb-4 inline-flex min-h-11 items-center gap-1.5 font-semibold text-brand hover:underline"><ArrowLeft className="size-4" aria-hidden />{t("back")}</Link>

      <header className={`${ui.card} mb-5 overflow-hidden`}>
        <div className="h-1.5 bg-[linear-gradient(90deg,#001f41,#e65100)]" aria-hidden />
        <div className="p-5">
        <div className="flex flex-wrap items-center gap-3">
          <CategoryBadge code={d.labels.categoryCode} size="lg" />
          <div>
            <p className={ui.eyebrow}>{pick(d.villageNameGu, d.labels.villageNameEn) || "-"}</p>
            <h1 className="num text-3xl font-bold text-brand">{d.ticketNo}</h1>
            <p className="text-lg font-semibold text-slate-800">{pick(d.categoryNameGu, d.labels.categoryNameEn)} → {pick(d.subCategoryNameGu, d.labels.subCategoryNameEn) || "—"}</p>
          </div>
          <div className="ml-auto flex flex-wrap items-center gap-2">
            <PriorityBadge priority={d.priority} />
            <StatusBadge status={d.status} />
            <DueBadge state={d.dueState} />
            {d.escalationLevel > 0 && <span className="rounded bg-red-700 px-2 py-0.5 text-xs font-bold text-white">{t("escalation")} L{d.escalationLevel}</span>}
          </div>
        </div>
        {d.dueAt && (
          <div className="mt-4">
            <div className="mb-1 flex justify-between text-sm text-slate-700">
              <span>{t("colDue")}: <strong className="num">{formatDate(d.dueAt, lang)}</strong> ({d.slaDays} {t("workingDays")})</span>
              <span className="num">{d.percentUsed}% {t("slaUsed")}</span>
            </div>
            <SlaBar percent={d.percentUsed} state={d.dueState} />
          </div>
        )}
        {d.duplicateOfTicketNo && (
          <p className="mt-3 rounded border border-violet-200 bg-violet-50 p-2 text-sm text-violet-900">{t("duplicateOf")} <strong className="num">{d.duplicateOfTicketNo}</strong></p>
        )}
        </div>
      </header>

      <div className="grid gap-5 lg:grid-cols-[1fr_380px]">
        <div className="space-y-5">
          <Card icon={MessageSquareText} title={t("complaint")}>
            <p className="text-lg leading-relaxed">{d.textOriginal}</p>
            <p className="mt-2 text-sm text-slate-600">
              {tk(t, `ch_${d.channel}`, d.channel)} · {pick(d.villageNameGu, d.labels.villageNameEn)} · {d.citizenMobileMasked} · {formatDateTime(d.createdAt, lang)}
              {d.location && (
                <>
                  {" · "}
                  <a
                    href={`https://www.openstreetmap.org/?mlat=${d.location.lat}&mlon=${d.location.lng}#map=17/${d.location.lat}/${d.location.lng}`}
                    target="_blank" rel="noreferrer" className="underline"
                  >
                    <MapPin className="mr-1 inline size-4" aria-hidden />{d.location.lat.toFixed(5)}, {d.location.lng.toFixed(5)}{d.location.accuracyM ? ` (±${Math.round(d.location.accuracyM)} m)` : ""}
                  </a>
                </>
              )}
            </p>
            {audio.length > 0 && (
              <div className="mt-4">
                <p className="mb-1 flex items-center gap-1.5 text-sm font-semibold"><Mic className="size-4 text-brand" aria-hidden />{t("voiceNote")}</p>
                {audio.map((a) => <AttachmentView key={a.id} attachment={a} />)}
              </div>
            )}
          </Card>

          {d.aiPrediction && <AiCard d={d} />}

          <Card icon={Paperclip} title={t("attachments")}>
            {images.length === 0
              ? <p className="text-sm text-slate-500">{t("noAttachments")}</p>
              : <div className="flex flex-wrap gap-3">{images.map((a) => (
                  <figure key={a.id}>
                    <AttachmentView attachment={a} />
                    <figcaption className="mt-1 text-xs text-slate-600">{a.kind === "ProofPhoto" ? <><BadgeCheck className="mr-1 inline size-4 text-emerald" aria-hidden />{t("proofPhoto")}</> : a.kind}</figcaption>
                  </figure>
                ))}</div>}
          </Card>

          <Card icon={History} title={t("timeline")}>
            <ol className="relative space-y-3 border-l-2 border-slate-200 pl-5">
              {d.timeline.map((e, i) => (
                <li key={i} className="relative">
                  <span className={`absolute -left-[27px] top-1.5 size-3 rounded-full ring-4 ring-white ${i === 0 ? "bg-saffron-bright" : "bg-brand"}`} aria-hidden />
                  <p className="text-sm">
                    <span className="font-semibold">{e.toStatus ? tk(t, `st_${e.toStatus}`, e.toStatus) : tk(t, `ev_${e.type}`, e.type)}</span>
                    {e.note && <span className="text-slate-700"> — {e.note}</span>}
                  </p>
                  <p className="text-xs text-slate-500">
                    {formatDateTime(e.createdAt, lang)} · {e.actorNameGu ?? tk(t, `actor_${e.actorKind}`, e.actorKind)}
                  </p>
                </li>
              ))}
            </ol>
          </Card>
        </div>

        <div className="space-y-5">
          <Actions d={d} />
          <Card icon={Route} title={t("routing")}>
            <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-2 text-sm">
              <dt className="font-semibold text-slate-600">{t("branch")}</dt><dd>{pick(d.branchNameGu, d.labels.branchNameEn) || "—"}</dd>
              <dt className="font-semibold text-slate-600">{t("officer")}</dt><dd>{pick(d.assignedOfficerNameGu, d.labels.assignedOfficerNameEn) || "—"}</dd>
              <dt className="font-semibold text-slate-600">{t("level")}</dt><dd>{d.routingLevel ?? "—"}</dd>
              <dt className="font-semibold text-slate-600">{t("sla")}</dt><dd>{d.slaDays ? `${d.slaDays} ${t("workingDays")}` : "—"}</dd>
            </dl>
          </Card>
        </div>
      </div>

      <DemoPanel ticketNo={d.dueAt && !["Resolved", "Closed"].includes(d.status) ? d.ticketNo : undefined} />
    </>
  );
}

function AiCard({ d }: { d: TicketDetail }) {
  const { t } = useI18n();
  const p = d.aiPrediction!;
  const pct = Math.round(p.confidence * 100);
  const isRules = p.engine === "rules" || p.engine.startsWith("manual+rules");
  return (
    <Card icon={Bot} title={t("aiPrediction")}>
      <div className="mb-2 flex items-center justify-between text-sm">
        <span className="inline-flex items-center gap-1">{t("confidence")}: <strong className="num">{pct}%</strong>
          {pct >= 75 ? <CheckCircle2 className="size-4 text-emerald" aria-label="ok" /> : <CircleHelp className="size-4 text-amber-600" aria-label="unsure" />}</span>
        <span className="text-slate-600">{t("engine")}: {isRules ? t("engineFallback") : p.engine}</span>
      </div>
      <div className="h-2 overflow-hidden rounded-full bg-slate-100">
        <div className={`h-full ${pct >= 75 ? "bg-emerald" : "bg-amber-500"}`} style={{ width: `${pct}%` }} />
      </div>
      {p.safetyOverrideCode && (
        <p className="mt-3 rounded border border-red-200 bg-red-50 p-2 text-sm font-medium text-red-900"><TriangleAlert className="mr-1 inline size-4" aria-hidden />{t("safetyOverride")}: {p.safetyOverrideCode}</p>
      )}
      {p.suggestions.length > 0 && (
        <div className="mt-3">
          <p className="text-sm font-medium">{t("suggestions")}</p>
          <ul className="mt-1 space-y-1 text-sm">
            {p.suggestions.map((s) => (
              <li key={s.subCategoryCode} className="flex justify-between">
                <span>{s.nameGu}</span><span className="text-slate-500">{Math.round(s.confidence * 100)}%</span>
              </li>
            ))}
          </ul>
        </div>
      )}
      <p className="mt-2 text-xs text-slate-400">{p.modelVersion}</p>
    </Card>
  );
}

type ActionKey = "start" | "ask_info" | "citizen_replied" | "forward" | "resolve" | "close" | "reopen" | "reroute" | "remark";

/** The moves the status machine allows from here, plus the two that never change status. */
function availableActions(d: TicketDetail): ActionKey[] {
  const next = new Set(d.allowedNextStatuses);
  const out: ActionKey[] = [];
  if (next.has("InProgress")) out.push(d.status === "WaitingForCitizen" ? "citizen_replied" : "start");
  if (next.has("Resolved")) out.push("resolve");
  if (next.has("WaitingForCitizen")) out.push("ask_info");
  if (next.has("Forwarded")) out.push("forward");
  if (next.has("Closed")) out.push("close");
  if (next.has("Reopened")) out.push("reopen");
  if (["Assigned", "InProgress"].includes(d.status)) out.push("reroute");
  if (!["Closed"].includes(d.status)) out.push("remark");
  return out;
}

function Actions({ d }: { d: TicketDetail }) {
  const { t } = useI18n();
  const queryClient = useQueryClient();
  const [active, setActive] = useState<ActionKey | null>(null);
  const [text, setText] = useState("");
  const [branch, setBranch] = useState("");
  const [photo, setPhoto] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const branches = useQuery({
    queryKey: ["branches"], queryFn: () => api<Branch[]>("/api/masters/branches"), enabled: active === "reroute",
  });

  const actions = availableActions(d);
  // One-click moves; the rest open a small form first.
  const needsForm: ActionKey[] = ["ask_info", "citizen_replied", "resolve", "reroute", "remark"];

  function reset() {
    setActive(null); setText(""); setBranch(""); setPhoto(null); setError(null);
  }

  async function run(action: ActionKey) {
    setBusy(true);
    setError(null);
    try {
      // The proof photo goes up first, so the "resolved" message can already point at it.
      if (action === "resolve" && photo) {
        const form = new FormData();
        form.append("file", photo);
        form.append("kind", "ProofPhoto");
        await post(`/api/tickets/${d.id}/attachments`, form);
      }
      const body: Record<string, string | undefined> = { action };
      if (action === "ask_info") body.question = text;
      else if (action === "resolve") body.remark = text;
      else if (action === "reroute") { body.branchCode = branch; body.note = text; }
      else if (text) body.note = text;

      const updated = await post<TicketDetail>(`/api/tickets/${d.id}/actions`, body);
      queryClient.setQueryData(["ticket", d.id], updated);
      void queryClient.invalidateQueries({ queryKey: ["queue"] });
      reset();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Card icon={ListChecks} title={t("actions")}>
      {actions.length === 0 && <p className="text-sm text-slate-500">{t("noActions")}</p>}

      {!active && (
        <div className="grid gap-2">
          {actions.map((a) => (
            <button
              key={a} disabled={busy}
              onClick={() => (needsForm.includes(a) ? setActive(a) : void run(a))}
              className={`${a === "resolve" ? ui.btnSuccess : a === "start" ? ui.btnNavy : ui.btnOutline} w-full !justify-start text-left`}
            >
              {t(`act_${a}` as MessageKey)}
            </button>
          ))}
        </div>
      )}

      {active && (
        <form onSubmit={(e) => { e.preventDefault(); void run(active); }} className="space-y-3">
          <p className="font-semibold">{t(`act_${active}` as MessageKey)}</p>

          {active === "reroute" && (
            <>
              <label className="block text-sm">
                <span className="mb-1 block font-medium">{t("toBranch")}</span>
                <select required value={branch} onChange={(e) => setBranch(e.target.value)} className={ui.input}>
                  <option value="" />
                  {branches.data?.map((b) => <option key={b.code} value={b.code}>{b.nameGu}</option>)}
                </select>
              </label>
              {d.rerouteCount >= 1 && <p className={ui.alertWarn}>{t("rerouteWarning")}</p>}
            </>
          )}

          <label className="block text-sm">
            <span className="mb-1 block font-medium">
              {t(active === "ask_info" ? "question" : active === "citizen_replied" ? "reply" : active === "resolve" ? "closingRemark" : active === "reroute" ? "reason" : "remark")}
            </span>
            <textarea
              required={active !== "citizen_replied"} value={text} onChange={(e) => setText(e.target.value)} rows={3}
              className={ui.textarea}
            />
          </label>

          {active === "resolve" && (
            <label className="block text-sm">
              <span className="mb-1 flex items-center gap-1.5 font-medium"><Camera className="size-4" aria-hidden />{t("proofPhoto")}</span>
              {/* capture opens the camera directly on a phone */}
              <input
                type="file" accept="image/jpeg,image/png,image/webp" capture="environment"
                onChange={(e) => setPhoto(e.target.files?.[0] ?? null)}
                className="block w-full text-sm file:mr-3 file:min-h-11 file:rounded file:border file:border-slate-300 file:bg-white file:px-3 file:font-semibold file:text-brand"
              />
              {!photo && <span className="mt-1 block text-xs text-amber-800">{t("proofPhotoMissing")}</span>}
            </label>
          )}

          {error && <p role="alert" className={ui.alertError}>{error}</p>}
          <div className="flex gap-2">
            <button disabled={busy} className={`${ui.btnPrimary} flex-1`}>
              {busy ? t("saving") : t("confirm")}
            </button>
            <button type="button" onClick={reset} className={ui.btnOutline}>
              {t("cancel")}
            </button>
          </div>
        </form>
      )}

      {!active && error && <p role="alert" className={`${ui.alertError} mt-2`}>{error}</p>}
    </Card>
  );
}

function Card({ title, icon, children }: { title: string; icon?: LucideIcon; children: React.ReactNode }) {
  return <Panel title={title} icon={icon}>{children}</Panel>;
}
