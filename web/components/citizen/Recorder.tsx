"use client";

// The big 🎤 button (CLAUDE.md section 7, step 2). Hold it and speak, let go to send - like a
// voice note in a messaging app. A quick tap instead starts a recording that a second tap
// stops: easier for shaky hands, and what happens anyway the first time, while the browser
// asks for microphone permission. Two minutes at most.
//
// MediaRecorder gives webm/opus on Android Chrome (what the AI service expects) and mp4/aac
// on iPhone Safari. The microphone needs a secure context (HTTPS or localhost) - without
// one the button is replaced by a note, and typing still works. docs/phone-access.md.

import { useCallback, useEffect, useRef, useState } from "react";
import { useI18n } from "@/lib/i18n";
import { Mic, Square } from "lucide-react";

export const MAX_RECORDING_MS = 120_000;
const TAP_MS = 400;
const MIN_MS = 700;

function pickMime(): string | undefined {
  if (typeof MediaRecorder === "undefined") return undefined;
  return ["audio/webm;codecs=opus", "audio/webm", "audio/ogg;codecs=opus", "audio/mp4"].find((m) => MediaRecorder.isTypeSupported(m));
}

export function micAvailable(): boolean {
  return typeof window !== "undefined" && window.isSecureContext && !!navigator.mediaDevices?.getUserMedia && typeof MediaRecorder !== "undefined";
}

export function MicButton({ onRecorded, disabled, size = "big" }: {
  onRecorded: (audio: Blob) => void;
  disabled?: boolean;
  size?: "big" | "small";
}) {
  const { t } = useI18n();
  const [recording, setRecording] = useState(false);
  const [elapsed, setElapsed] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [available, setAvailable] = useState(true);
  // Mirrors mode.current === "toggle", so the button re-renders as ■ "tap to stop".
  const [toggleMode, setToggleMode] = useState(false);

  const recorder = useRef<MediaRecorder | null>(null);
  const chunks = useRef<Blob[]>([]);
  const startedAt = useRef(0);
  const pressedAt = useRef(0);
  const mode = useRef<"idle" | "hold" | "toggle">("idle");
  const timer = useRef<ReturnType<typeof setInterval> | null>(null);
  const limit = useRef<ReturnType<typeof setTimeout> | null>(null);

  useEffect(() => setAvailable(micAvailable()), []);

  const stop = useCallback(() => {
    mode.current = "idle";
    if (recorder.current?.state === "recording") recorder.current.stop();
  }, []);

  const start = useCallback(async () => {
    setError(null);
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true } });
      const mime = pickMime();
      const rec = new MediaRecorder(stream, mime ? { mimeType: mime } : undefined);
      chunks.current = [];
      rec.ondataavailable = (e) => e.data.size > 0 && chunks.current.push(e.data);
      rec.onstop = () => {
        stream.getTracks().forEach((track) => track.stop());
        if (timer.current) clearInterval(timer.current);
        if (limit.current) clearTimeout(limit.current);
        setRecording(false);
        setToggleMode(false);
        const ms = Date.now() - startedAt.current;
        const blob = new Blob(chunks.current, { type: rec.mimeType || mime || "audio/webm" });
        if (ms < MIN_MS || blob.size === 0) setError(t("c_tooShort"));
        else onRecorded(blob);
      };
      rec.start(250);
      recorder.current = rec;
      startedAt.current = Date.now();
      setElapsed(0);
      setRecording(true);
      timer.current = setInterval(() => setElapsed(Date.now() - startedAt.current), 250);
      limit.current = setTimeout(stop, MAX_RECORDING_MS);

      // Let go before the recorder was even ready (the permission prompt): treat as a tap.
      if (mode.current === "idle") { mode.current = "toggle"; setToggleMode(true); }
    } catch (e) {
      mode.current = "idle";
      setRecording(false);
      const name = e instanceof DOMException ? e.name : "";
      setError(name === "NotAllowedError" || name === "SecurityError" ? t("c_micDenied") : t("c_noMic"));
    }
  }, [onRecorded, stop, t]);

  useEffect(() => () => {
    if (recorder.current?.state === "recording") recorder.current.stop();
  }, []);

  if (!available) {
    return <p className="rounded-lg bg-amber-50 px-3 py-2 text-sm text-amber-900 ring-1 ring-amber-200">{t("c_noMic")}</p>;
  }

  const onDown = (e: React.PointerEvent<HTMLButtonElement>) => {
    if (disabled) return;
    e.preventDefault();
    if (recording && mode.current === "toggle") { stop(); return; }
    if (recording) return;
    pressedAt.current = Date.now();
    mode.current = "hold";
    e.currentTarget.setPointerCapture?.(e.pointerId);
    void start();
  };

  const onUp = () => {
    if (mode.current !== "hold") return;
    if (Date.now() - pressedAt.current < TAP_MS) { mode.current = "toggle"; setToggleMode(true); }   // a tap: keep recording
    else stop();
  };

  const seconds = Math.floor(elapsed / 1000);
  const label = recording
    ? (toggleMode ? t("c_tapToStop") : t("c_recording"))
    : t("c_holdToTalk");
  const dim = size === "big" ? "h-20 w-20 text-4xl" : "h-12 w-12 text-2xl";

  return (
    <div className="flex flex-col items-center gap-1">
      <button
        type="button"
        aria-label={label}
        aria-pressed={recording}
        disabled={disabled}
        onPointerDown={onDown}
        onPointerUp={onUp}
        onPointerCancel={() => mode.current === "hold" && stop()}
        onContextMenu={(e) => e.preventDefault()}
        className={`${dim} touch-none select-none rounded-full shadow-lg transition-transform disabled:opacity-50 ${
          recording ? "scale-110 bg-red-600 text-white ring-8 ring-red-200 animate-pulse" : "bg-brand text-white active:scale-95"
        }`}
      >
        {recording && toggleMode ? <Square className="mx-auto size-[38%] fill-current" aria-hidden /> : <Mic className="mx-auto size-[45%]" aria-hidden />}
      </button>
      {size === "big" && (
        <span className={`text-sm font-medium ${recording ? "text-red-700" : "text-slate-700"}`}>
          {recording ? `${label} ${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")} / 2:00` : label}
        </span>
      )}
      {error && <span role="alert" className="max-w-[16rem] text-center text-xs text-red-800">{error}</span>}
    </div>
  );
}
