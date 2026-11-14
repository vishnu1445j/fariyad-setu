// The citizen app's offline queue (CLAUDE.md section 7, step 6).
//
// A complaint that cannot be sent - no signal in the field - is kept here, in IndexedDB,
// with its recording and photo, and sent the moment the connection returns. Each one carries
// a clientRef made up on the phone; the API recognises a resend by it (Ticket.ClientRef), so
// a complaint whose first answer was lost on a bad line is never filed twice.
//
// No library: IndexedDB's own API, wrapped in three promises.

import { ApiError } from "./api";
import { citizenApi, citizenSession, isNetworkError, type FileResult, type Transcript } from "./citizen";

export interface OutboxItem {
  clientRef: string;
  createdAt: string;
  /** The confirmed words. Empty for a recording made offline - it is transcribed on send. */
  text: string;
  villageCode: string | null;
  audio: Blob | null;
  photo: Blob | null;
  lat: number | null;
  lng: number | null;
  accuracy: number | null;
  /** The citizen said the AI's subject is wrong: an officer picks the branch (triage). */
  askPerson?: boolean;
  /** Set when the server refused it for a reason a retry will not fix. */
  error: string | null;
}

const DB_NAME = "fariyad-setu";
const STORE = "outbox";

function open(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open(DB_NAME, 1);
    req.onupgradeneeded = () => req.result.createObjectStore(STORE, { keyPath: "clientRef" });
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error);
  });
}

async function tx<T>(mode: IDBTransactionMode, run: (store: IDBObjectStore) => IDBRequest<T>): Promise<T> {
  const db = await open();
  try {
    return await new Promise<T>((resolve, reject) => {
      const t = db.transaction(STORE, mode);
      const req = run(t.objectStore(STORE));
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => reject(req.error);
    });
  } finally {
    db.close();
  }
}

export const outbox = {
  add: (item: OutboxItem) => tx("readwrite", (s) => s.put(item)),
  remove: (clientRef: string) => tx("readwrite", (s) => s.delete(clientRef)),
  all: async (): Promise<OutboxItem[]> => {
    try {
      const items = await tx<OutboxItem[]>("readonly", (s) => s.getAll() as IDBRequest<OutboxItem[]>);
      return items.sort((a, b) => a.createdAt.localeCompare(b.createdAt));
    } catch {
      return [];   // private mode / IndexedDB blocked: nothing queued
    }
  },
};

/** A fresh id for a complaint, made on the phone. */
export function newClientRef(): string {
  const random = typeof crypto !== "undefined" && "randomUUID" in crypto
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
  return `app-${random}`;
}

export function toForm(item: OutboxItem, text: string): FormData {
  const form = new FormData();
  form.set("text", text);
  form.set("clientRef", item.clientRef);
  if (item.villageCode) form.set("villageCode", item.villageCode);
  if (item.lat != null && item.lng != null) {
    form.set("lat", String(item.lat));
    form.set("lng", String(item.lng));
    if (item.accuracy != null) form.set("accuracy", String(item.accuracy));
  }
  if (item.askPerson) form.set("needsReview", "true");
  if (item.audio) form.set("audio", item.audio, `voice.${extensionFor(item.audio.type)}`);
  if (item.photo) form.set("photo", item.photo, `photo.${item.photo.type.includes("png") ? "png" : "jpg"}`);
  return form;
}

export function extensionFor(mime: string): string {
  if (mime.includes("webm")) return "webm";
  if (mime.includes("ogg")) return "ogg";
  if (mime.includes("mp4") || mime.includes("aac")) return "m4a";
  if (mime.includes("wav")) return "wav";
  return "webm";
}

/** Files one queued complaint. Throws on a network failure, so the caller keeps it queued. */
export async function sendOne(item: OutboxItem): Promise<FileResult> {
  let text = item.text;
  if (!text && item.audio) {
    // Recorded with no signal: it could not be transcribed then, so it is now. The citizen
    // did not get to check this transcript - the officer listens to the recording anyway.
    const form = new FormData();
    form.set("audio", item.audio, `voice.${extensionFor(item.audio.type)}`);
    text = (await citizenApi<Transcript>("/api/speech/transcribe", { method: "POST", body: form })).textGu;
  }
  return citizenApi<FileResult>("/api/citizen/tickets", { method: "POST", body: toForm(item, text) });
}

let flushing = false;

/**
 * Sends everything queued, oldest first. Stops at the first network failure (still
 * offline); a complaint the server refuses is kept with its error so the citizen sees it.
 */
export async function flushOutbox(): Promise<{ sent: FileResult[]; left: number }> {
  if (flushing || !citizenSession.token()) return { sent: [], left: (await outbox.all()).length };
  flushing = true;
  const sent: FileResult[] = [];
  try {
    for (const item of await outbox.all()) {
      if (item.error) continue;
      try {
        sent.push(await sendOne(item));
        await outbox.remove(item.clientRef);
      } catch (e) {
        // Still offline, signed out, or told to slow down: keep it and try again later.
        if (isNetworkError(e) || (e instanceof ApiError && (e.status === 401 || e.status === 429))) break;
        await outbox.add({ ...item, error: e instanceof Error ? e.message : String(e) });
      }
    }
  } finally {
    flushing = false;
  }
  return { sent, left: (await outbox.all()).length };
}
