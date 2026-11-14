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
import { BadgeCheck, Camera, MapPin, Mic, TriangleAlert } from "lucide-react";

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
      <Link href="/officer" className="mb-4 inline-block text-brand hover:underline">{t("back")}</Link>

      <header className="mb-4 rounded-xl bg-white p-5 ring-1 ring-slate-200">
        <div className="flex flex-wrap items-center gap-3">
          <CategoryBadge code={d.labels.categoryCode} size="lg" />
          <div>
            <h1 className="font-mono text-2xl font-bold text-brand-dark">{d.ticketNo}</h1>
            <p className="text-lg">{pick(d.categoryNameGu, d.labels.categoryNameEn)} → {pick(d.subCategoryNameGu, d.labels.subCategoryNameEn) || "—"}</p>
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
              <span>{t("colDue")}: <strong>{formatDate(d.dueAt, lang)}</strong> ({d.slaDays} {t("workingDays")})</span>
              <span>{d.percentUsed}% {t("slaUsed")}</span>
            </div>
            <SlaBar percent={d.percentUsed} state={d.dueState} />
          </div>
        )}
        {d.duplicateOfTicketNo && (
          <p className="mt-3 rounded-md bg-violet-50 p-2 text-sm text-violet-900">{t("duplicateOf")} <strong>{d.duplicateOfTicketNo}</strong></p>
        )}
      </header>

      <div className="grid gap-4 lg:grid-cols-[1fr_380px]">
        <div className="space-y-4">
          <Card title={t("complaint")}>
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
                <p className="mb-1 flex items-center gap-1.5 text-sm font-medium"><Mic className="size-4" aria-hidden />{t("voiceNote")}</p>
                {audio.map((a) => <AttachmentView key={a.id} attachment={a} />)}
              </div>
            )}
          </Card>

          {d.aiPrediction && <AiCard d={d} />}

          <Card title={t("attachments")}>
            {images.length === 0
              ? <p className="text-sm text-slate-500">{t("noAttachments")}</p>
              : <div className="flex flex-wrap gap-3">{images.map((a) => (
                  <figure key={a.id}>
                    <AttachmentView attachment={a} />
                    <figcaption className="mt-1 text-xs text-slate-600">{a.kind === "ProofPhoto" ? <><BadgeCheck className="mr-1 inline size-4 text-green-700" aria-hidden />{t("proofPhoto")}</> : a.kind}</figcaption>
                  </figure>
                ))}</div>}
          </Card>

          <Card title={t("timeline")}>
            <ol className="relative space-y-3 border-l-2 border-slate-200 pl-5">
              {d.timeline.map((e, i) => (
                <li key={i} className="relative">
                  <span className="absolute -left-[27px] top-1.5 h-3 w-3 rounded-full bg-brand ring-4 ring-white" aria-hidden />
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

        <div className="space-y-4">
          <Actions d={d} />
          <Card title={t("routing")}>
            <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-2 text-sm">
              <dt className="text-slate-500">{t("branch")}</dt><dd>{pick(d.branchNameGu, d.labels.branchNameEn) || "—"}</dd>
              <dt className="text-slate-500">{t("officer")}</dt><dd>{pick(d.assignedOfficerNameGu, d.labels.assignedOfficerNameEn) || "—"}</dd>
              <dt className="text-slate-500">{t("level")}</dt><dd>{d.routingLevel ?? "—"}</dd>
              <dt className="text-slate-500">{t("sla")}</dt><dd>{d.slaDays ? `${d.slaDays} ${t("workingDays")}` : "—"}</dd>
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
    <Card title={t("aiPrediction")}>
      <div className="mb-2 flex items-center justify-between text-sm">
        <span>{t("confidence")}: <strong>{pct}%</strong> {pct >= 75 ? "✓" : "?"}</span>
        <span className="text-slate-600">{t("engine")}: {isRules ? t("engineFallback") : p.engine}</span>
      </div>
      <div className="h-2.5 overflow-hidden rounded-full bg-slate-200">
        <div className={`h-full ${pct >= 75 ? "bg-green-600" : "bg-amber-500"}`} style={{ width: `${pct}%` }} />
      </div>
      {p.safetyOverrideCode && (
        <p className="mt-3 rounded-md bg-red-50 p-2 text-sm font-medium text-red-900"><TriangleAlert className="mr-1 inline size-4" aria-hidden />{t("safetyOverride")}: {p.safetyOverrideCode}</p>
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
    <Card title={t("actions")}>
      {actions.length === 0 && <p className="text-sm text-slate-500">{t("noActions")}</p>}

      {!active && (
        <div className="grid gap-2">
          {actions.map((a) => (
            <button
              key={a} disabled={busy}
              onClick={() => (needsForm.includes(a) ? setActive(a) : void run(a))}
              className={`rounded-md px-4 py-3 text-left font-medium disabled:opacity-50 ${
                a === "resolve" ? "bg-green-700 text-white hover:bg-green-800"
                : a === "start" ? "bg-brand text-white hover:bg-brand-dark"
                : "bg-slate-100 hover:bg-slate-200"}`}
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
                <select required value={branch} onChange={(e) => setBranch(e.target.value)} className="w-full rounded-md border border-slate-300 px-3 py-2">
                  <option value="" />
                  {branches.data?.map((b) => <option key={b.code} value={b.code}>{b.nameGu}</option>)}
                </select>
              </label>
              {d.rerouteCount >= 1 && <p className="rounded bg-amber-50 p-2 text-xs text-amber-900">{t("rerouteWarning")}</p>}
            </>
          )}

          <label className="block text-sm">
            <span className="mb-1 block font-medium">
              {t(active === "ask_info" ? "question" : active === "citizen_replied" ? "reply" : active === "resolve" ? "closingRemark" : active === "reroute" ? "reason" : "remark")}
            </span>
            <textarea
              required={active !== "citizen_replied"} value={text} onChange={(e) => setText(e.target.value)} rows={3}
              className="w-full rounded-md border border-slate-300 px-3 py-2"
            />
          </label>

          {active === "resolve" && (
            <label className="block text-sm">
              <span className="mb-1 flex items-center gap-1.5 font-medium"><Camera className="size-4" aria-hidden />{t("proofPhoto")}</span>
              {/* capture opens the camera directly on a phone */}
              <input
                type="file" accept="image/jpeg,image/png,image/webp" capture="environment"
                onChange={(e) => setPhoto(e.target.files?.[0] ?? null)}
                className="block w-full text-sm file:mr-3 file:rounded-md file:border-0 file:bg-slate-100 file:px-3 file:py-2"
              />
              {!photo && <span className="mt-1 block text-xs text-amber-800">{t("proofPhotoMissing")}</span>}
            </label>
          )}

          {error && <p role="alert" className="rounded-md bg-red-50 p-2 text-sm text-red-800">{error}</p>}
          <div className="flex gap-2">
            <button disabled={busy} className="flex-1 rounded-md bg-brand px-4 py-3 font-semibold text-white hover:bg-brand-dark disabled:opacity-50">
              {busy ? t("saving") : t("confirm")}
            </button>
            <button type="button" onClick={reset} className="rounded-md bg-slate-100 px-4 py-3 font-medium hover:bg-slate-200">
              {t("cancel")}
            </button>
          </div>
        </form>
      )}

      {!active && error && <p role="alert" className="mt-2 rounded-md bg-red-50 p-2 text-sm text-red-800">{error}</p>}
    </Card>
  );
}

function Card({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section className="rounded-xl bg-white p-5 ring-1 ring-slate-200">
      <h2 className="mb-3 text-lg font-semibold text-slate-800">{title}</h2>
      {children}
    </section>
  );
}
