"use client";

// Chat bubbles for the citizen app: the bot on the left, the citizen on the right, like the
// messaging apps people already know.

import { useEffect, useState } from "react";
import { citizenObjectUrl, type CitizenMessage } from "@/lib/citizen";
import { formatDateTime } from "@/lib/format";
import { useI18n } from "@/lib/i18n";

export function Bubble({ from, children, time }: { from: "bot" | "me"; children: React.ReactNode; time?: string | null }) {
  const { lang } = useI18n();
  const mine = from === "me";
  return (
    <div className={`flex ${mine ? "justify-end" : "justify-start"}`}>
      <div
        className={`max-w-[85%] rounded-2xl px-4 py-2.5 text-[1.02rem] leading-relaxed shadow-sm ${
          mine ? "rounded-br-sm bg-[#d9fdd3] text-slate-900" : "rounded-bl-sm bg-white text-slate-900 ring-1 ring-slate-200"
        }`}
      >
        {children}
        {time && <div className="mt-1 text-right text-[0.7rem] text-slate-500">{formatDateTime(time, lang)}</div>}
      </div>
    </div>
  );
}

/** Turns bare URLs in a bot message into links (the status link in every template). */
export function Linkify({ text }: { text: string }) {
  const parts = text.split(/(https?:\/\/\S+|\/status\/BTD-\d{2}-\d{5})/g);
  return (
    <>
      {parts.map((p, i) =>
        /^(https?:\/\/|\/status\/)/.test(p)
          ? <a key={i} href={p} className="break-all font-medium text-brand underline">{p}</a>
          : <span key={i}>{p}</span>,
      )}
    </>
  );
}

function useCitizenFile(id: string | null) {
  const [url, setUrl] = useState<string | null>(null);
  useEffect(() => {
    if (!id) return;
    let current: string | null = null;
    let cancelled = false;
    citizenObjectUrl(`/api/citizen/attachments/${id}`)
      .then((u) => { if (cancelled) URL.revokeObjectURL(u); else { current = u; setUrl(u); } })
      .catch(() => undefined);
    return () => { cancelled = true; if (current) URL.revokeObjectURL(current); };
  }, [id]);
  return url;
}

export function CitizenAudio({ id }: { id: string }) {
  const url = useCitizenFile(id);
  return url
    ? <audio controls src={url} preload="metadata" className="h-10 w-60 max-w-full" />
    : <div className="h-10 w-60 animate-pulse rounded-full bg-slate-200" />;
}

export function CitizenImage({ id, alt }: { id: string; alt: string }) {
  const url = useCitizenFile(id);
  // eslint-disable-next-line @next/next/no-img-element
  return url ? <img src={url} alt={alt} className="max-h-64 rounded-lg" /> : <div className="h-40 w-56 animate-pulse rounded-lg bg-slate-200" />;
}

/** One stored message from the server. */
export function ServerBubble({ m }: { m: CitizenMessage }) {
  const { pick } = useI18n();
  const mine = m.direction === "Inbound";
  return (
    <Bubble from={mine ? "me" : "bot"} time={m.createdAt}>
      {m.kind === "Audio" && m.attachmentId && <div className="mb-1"><CitizenAudio id={m.attachmentId} /></div>}
      {m.kind === "Image" && m.attachmentId && <CitizenImage id={m.attachmentId} alt="📷" />}
      {(m.bodyGu || m.bodyEn) && (
        <p className="whitespace-pre-wrap">
          {mine ? m.bodyGu : <Linkify text={pick(m.bodyGu, m.bodyEn)} />}
        </p>
      )}
    </Bubble>
  );
}

/** Reads a text aloud in Gujarati, for citizens who find reading hard (CLAUDE.md section 7, step 3). */
export function speak(text: string, lang: "gu" | "en") {
  if (typeof window === "undefined" || !("speechSynthesis" in window)) return false;
  const u = new SpeechSynthesisUtterance(text);
  u.lang = lang === "gu" ? "gu-IN" : "en-IN";
  const voice = window.speechSynthesis.getVoices().find((v) => v.lang.toLowerCase().startsWith(lang === "gu" ? "gu" : "en-in"));
  if (voice) u.voice = voice;
  u.rate = 0.9;
  window.speechSynthesis.cancel();
  window.speechSynthesis.speak(u);
  return true;
}

export const canSpeak = () => typeof window !== "undefined" && "speechSynthesis" in window;
