"use client";

// One complaint's chat (CLAUDE.md section 7, step 5): every status change as a bot bubble,
// the officer's questions with a reply box, the proof-of-work photo, and 👍 / 👎 once the
// work is reported done (👎 within 7 days reopens it).
//
// It polls every 10 seconds while open. Step 8 adds a push notification for each change,
// so the citizen does not have to keep the app open to hear about it.

import Link from "next/link";
import { use, useEffect, useRef, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Bubble, CitizenImage, ServerBubble } from "@/components/citizen/Chat";
import { MicButton } from "@/components/citizen/Recorder";
import { citizenApi, citizenPost, citizenSession, type CitizenTicketDetail, type Transcript } from "@/lib/citizen";
import { formatDate, formatDateTime } from "@/lib/format";
import { CategoryBadge } from "@/components/CategoryIcon";
import { tk, useI18n } from "@/lib/i18n";
import { ArrowLeft, Link2, MessageCircleQuestion, ThumbsDown, ThumbsUp } from "lucide-react";

export default function CitizenTicketPage({ params }: { params: Promise<{ no: string }> }) {
  const { no } = use(params);
  const { t, pick, lang } = useI18n();
  const queryClient = useQueryClient();
  const [signedIn, setSignedIn] = useState<boolean | null>(null);
  const [reply, setReply] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const end = useRef<HTMLDivElement>(null);

  useEffect(() => setSignedIn(!!citizenSession.token()), []);

  const detail = useQuery({
    queryKey: ["citizen-ticket", no],
    queryFn: () => citizenApi<CitizenTicketDetail>(`/api/citizen/tickets/${no}`),
    enabled: signedIn === true,
    refetchInterval: 10_000,
  });

  const count = detail.data?.messages.length ?? 0;
  useEffect(() => { end.current?.scrollIntoView({ block: "end" }); }, [count]);

  if (signedIn === false) {
    return (
      <div className="space-y-3 p-5">
        <p>{t("c_error")}</p>
        <Link href="/citizen" className="text-brand underline">{t("c_title")}</Link> · <Link href={`/status/${no}`} className="text-brand underline">{t("c_publicStatus")}</Link>
      </div>
    );
  }

  const d = detail.data;

  async function send(text: string) {
    if (!text.trim()) return;
    setBusy(true); setError(null);
    try {
      await citizenPost(`/api/citizen/tickets/${no}/messages`, { text: text.trim() });
      setReply("");
      await queryClient.invalidateQueries({ queryKey: ["citizen-ticket", no] });
      void queryClient.invalidateQueries({ queryKey: ["citizen-tickets"] });
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  async function transcribeInto(audio: Blob) {
    setBusy(true); setError(null);
    try {
      const form = new FormData();
      form.set("audio", audio, `voice.${audio.type.includes("mp4") ? "m4a" : "webm"}`);
      const tr = await citizenApi<Transcript>("/api/speech/transcribe", { method: "POST", body: form });
      // Into the box, not straight out: the citizen checks it, then taps send.
      setReply((r) => (r ? `${r} ${tr.textGu}` : tr.textGu));
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  async function feedback(isSatisfied: boolean) {
    setBusy(true); setError(null);
    try {
      await citizenPost(`/api/citizen/tickets/${no}/feedback`, { isSatisfied });
      await queryClient.invalidateQueries({ queryKey: ["citizen-ticket", no] });
      void queryClient.invalidateQueries({ queryKey: ["citizen-tickets"] });
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally { setBusy(false); }
  }

  const proofPhotos = d?.attachments.filter((a) => a.kind === "ProofPhoto") ?? [];
  const finished = d && ["Resolved", "Closed"].includes(d.ticket.status);

  return (
    <div className="flex flex-1 flex-col">
      <div className="sticky top-[60px] z-10 border-b-4 border-saffron-bright bg-white px-4 py-3 shadow-sm">
        <Link href="/citizen" className="inline-flex min-h-9 items-center gap-1 text-sm font-semibold text-brand"><ArrowLeft className="size-4" aria-hidden />{t("c_back")}</Link>
        {d && (
          <div className="mt-1 flex items-start gap-3">
            <CategoryBadge code={d.ticket.categoryCode} />
            <div className="min-w-0">
              <p className="font-semibold text-slate-900">{pick(d.ticket.subCategoryNameGu, d.ticket.subCategoryNameEn) || t("c_notSure")}</p>
              <p className="text-sm text-slate-600">{d.ticket.ticketNo} · {tk(t, `st_${d.ticket.status}`, d.ticket.statusGu)}</p>
              {d.ticket.branchNameGu && <p className="text-sm text-slate-600">{t("c_branch")}: {d.ticket.branchNameGu}</p>}
              {d.ticket.dueAt && !finished && <p className="text-sm text-slate-600">{t("c_due")}: {formatDate(d.ticket.dueAt, lang)}</p>}
              {d.ticket.duplicateOfTicketNo && <p className="text-sm text-slate-600"><Link2 className="mr-1 inline size-4" aria-hidden />{t("c_duplicateOf")} {d.ticket.duplicateOfTicketNo}</p>}
            </div>
          </div>
        )}
      </div>

      <div className="flex-1 space-y-3 p-4">
        {detail.isLoading && <p className="text-slate-600">{t("loading")}</p>}
        {detail.isError && <p className="text-red-800">{(detail.error as Error).message}</p>}
        {d?.messages.map((m) => <ServerBubble key={m.id} m={m} />)}

        {proofPhotos.map((a) => (
          <Bubble key={a.id} from="bot" time={a.createdAt}><CitizenImage id={a.id} alt={t("c_photoAdded")} /></Bubble>
        ))}

        {d?.ticket.canGiveFeedback && (
          <Bubble from="bot">
            <p className="font-semibold">{t("c_feedbackAsk")}</p>
            <div className="mt-3 flex flex-wrap gap-2">
              <button disabled={busy} onClick={() => void feedback(true)} className="min-h-12 rounded-full bg-green-600 px-5 text-base font-semibold text-white disabled:opacity-50"><ThumbsUp className="mr-2 inline size-5" aria-hidden />{t("c_yesDone")}</button>
              <button disabled={busy} onClick={() => void feedback(false)} className="min-h-12 rounded-full bg-red-700 px-5 text-base font-semibold text-white disabled:opacity-50"><ThumbsDown className="mr-2 inline size-5" aria-hidden />{t("c_notDone")}</button>
            </div>
          </Bubble>
        )}

        {d && (
          <details className="rounded bg-white/80 p-3 text-sm">
            <summary className="cursor-pointer font-medium text-slate-800">{t("c_timeline")}</summary>
            <ol className="mt-2 space-y-1">
              {d.timeline.map((e, i) => (
                <li key={i} className="flex gap-2">
                  <span className="shrink-0 text-slate-500">{formatDateTime(e.at, lang)}</span>
                  <span>{e.note ?? tk(t, `ev_${e.type}`, e.type)}</span>
                </li>
              ))}
            </ol>
            <Link href={`/status/${no}`} className="mt-2 inline-block text-brand underline">{t("c_publicStatus")}</Link>
          </details>
        )}

        {error && <p role="alert" className="rounded border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-900">{error}</p>}
        <div ref={end} />
      </div>

      {d && (
        <div className="sticky bottom-0 border-t border-slate-200 bg-[#f0f2f5] p-3 pb-[max(0.75rem,env(safe-area-inset-bottom))]">
          {d.ticket.awaitingReply && <p className="mb-2 text-sm font-medium text-sky-900"><MessageCircleQuestion className="mr-1 inline size-4" aria-hidden />{t("c_officerAsks")}</p>}
          <form className="flex items-center gap-2" onSubmit={(e) => { e.preventDefault(); void send(reply); }}>
            <MicButton size="small" disabled={busy} onRecorded={(b) => void transcribeInto(b)} />
            <input value={reply} onChange={(e) => setReply(e.target.value)} placeholder={t("c_writeReply")}
              className="min-h-12 min-w-0 flex-1 rounded-full border border-slate-300 bg-white px-4 text-base" />
            <button className="min-h-12 shrink-0 rounded-full bg-brand px-4 font-semibold text-white disabled:opacity-50" disabled={busy || !reply.trim()}>
              {t("c_send")}
            </button>
          </form>
        </div>
      )}
    </div>
  );
}
