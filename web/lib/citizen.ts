// The citizen app's link to the API. Separate from lib/api.ts on purpose:
//   - the officer token lives in sessionStorage (one sign-in per tab, see api.ts); the
//     citizen's lives in localStorage, because an installed app that forgets you every
//     time you close it sends people back to the office counter;
//   - a citizen token is refused by every officer endpoint anyway (AuthPolicies.cs).

import { ApiError } from "./api";

const TOKEN_KEY = "fs.citizen.token";
const ME_KEY = "fs.citizen.me";
const VILLAGE_KEY = "fs.citizen.village";

export interface CitizenMe {
  mobileMasked: string;
  preferredLanguage: string;
  /** Null until the sign-up details are filled in (name, village, language). */
  nameGu?: string | null;
  homeVillage?: { code: string; nameGu: string; nameEn: string; talukaNameGu: string | null; talukaNameEn: string | null } | null;
}

export interface SavedVillage { code: string; nameGu: string; nameEn: string; talukaNameGu: string | null; talukaNameEn: string | null }

function read(key: string): string | null {
  try { return window.localStorage.getItem(key); } catch { return null; }
}
function write(key: string, value: string | null) {
  try {
    if (value === null) window.localStorage.removeItem(key);
    else window.localStorage.setItem(key, value);
  } catch { /* storage blocked: the session lasts while the page is open */ }
}

export const citizenSession = {
  token: () => (typeof window === "undefined" ? null : read(TOKEN_KEY)),
  me: (): CitizenMe | null => {
    const raw = typeof window === "undefined" ? null : read(ME_KEY);
    try { return raw ? JSON.parse(raw) : null; } catch { return null; }
  },
  save(token: string, me: CitizenMe) { write(TOKEN_KEY, token); write(ME_KEY, JSON.stringify(me)); },
  clear() { write(TOKEN_KEY, null); write(ME_KEY, null); },
  village: (): SavedVillage | null => {
    const raw = typeof window === "undefined" ? null : read(VILLAGE_KEY);
    try { return raw ? JSON.parse(raw) : null; } catch { return null; }
  },
  setVillage(v: SavedVillage | null) { write(VILLAGE_KEY, v ? JSON.stringify(v) : null); },
};

async function readError(res: Response): Promise<ApiError> {
  let message = `${res.status} ${res.statusText}`;
  try {
    const body = await res.json();
    message = body.error ?? body.detail ?? (body.errors ? Object.values(body.errors).flat().join(" ") : null) ?? body.title ?? message;
  } catch { /* not JSON */ }
  return new ApiError(res.status, message);
}

/** Called when the token is rejected, so the app can go back to the sign-in screen. */
let onSignedOut: (() => void) | null = null;
export function setCitizenSignedOutHandler(handler: (() => void) | null) { onSignedOut = handler; }

export async function citizenApi<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  const token = citizenSession.token();
  if (token) headers.set("Authorization", `Bearer ${token}`);
  if (init.body && !(init.body instanceof FormData) && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }

  const res = await fetch(path, { ...init, headers });
  if (res.status === 401 && token) {
    citizenSession.clear();
    onSignedOut?.();
  }
  if (!res.ok) throw await readError(res);
  if (res.status === 204) return undefined as T;
  return (await res.json()) as T;
}

export const citizenPut = <T>(path: string, body: unknown) =>
  citizenApi<T>(path, { method: "PUT", body: JSON.stringify(body) });

export const citizenPost = <T>(path: string, body?: unknown) =>
  citizenApi<T>(path, { method: "POST", body: body instanceof FormData ? body : JSON.stringify(body ?? {}) });

/** A protected recording or photo, as an object URL for <audio> / <img>. Revoke when done. */
export async function citizenObjectUrl(path: string): Promise<string> {
  const token = citizenSession.token();
  const res = await fetch(path, { headers: token ? { Authorization: `Bearer ${token}` } : {} });
  if (!res.ok) throw await readError(res);
  return URL.createObjectURL(await res.blob());
}

/** True for "the network is down", as opposed to "the server said no". */
export function isNetworkError(e: unknown): boolean {
  return e instanceof TypeError || (e instanceof ApiError && (e.status === 502 || e.status === 503 || e.status === 504));
}

// ---------------------------------------------------------------- DTOs (api/.../Dtos/CitizenDtos.cs)

export interface OtpRequestResult { sent: boolean; retryAfterSeconds: number; demoOtp: string | null; error: string | null }
export interface CitizenSession { token: string; expiresAt: string; citizen: CitizenMe }

export interface Transcript { textGu: string; confidence: number; engine: string; isDemo: boolean }

export interface AnalyzePreview {
  categoryCode: string | null; categoryNameGu: string | null; categoryNameEn: string | null;
  subCategoryCode: string | null; subCategoryNameGu: string | null; subCategoryNameEn: string | null;
  priority: string | null; confidence: number; autoRoute: boolean; engine: string;
  safetyOverrideCode: string | null; villageCode: string | null;
}

export interface CitizenMessage {
  id: string; direction: "Inbound" | "Outbound"; kind: "Text" | "Audio" | "Image" | "System";
  bodyGu: string | null; bodyEn: string | null; attachmentId: string | null; templateKey: string | null; createdAt: string;
}

export interface CitizenTicket {
  ticketNo: string; status: string; statusGu: string;
  categoryCode: string | null; categoryNameGu: string | null; categoryNameEn: string | null;
  subCategoryNameGu: string | null; subCategoryNameEn: string | null;
  priority: string; villageNameGu: string | null; villageNameEn: string | null; branchNameGu: string | null;
  createdAt: string; dueAt: string | null; dueState: string; duplicateOfTicketNo: string | null;
  canGiveFeedback: boolean; satisfied: boolean | null; awaitingReply: boolean; lastActivityAt: string;
}

export interface TimelineEntry { type: string; note: string | null; at: string }
export interface AttachmentInfo { id: string; kind: string; fileName: string; contentType: string; sizeBytes: number; createdAt: string }

export interface CitizenTicketDetail {
  ticket: CitizenTicket; timeline: TimelineEntry[]; messages: CitizenMessage[]; attachments: AttachmentInfo[];
}

export interface FileResult { ticket: CitizenTicket; messages: CitizenMessage[]; alreadyFiled: boolean }

export interface VillageOption {
  id: string; code: string; nameGu: string; nameEn: string;
  gramPanchayatNameGu: string | null; talukaNameGu: string | null; talukaCode: string | null; talukaNameEn: string | null;
  isSample: boolean;
}

/** The public, no-personal-data view of any ticket (/status). */
export interface PublicStatus {
  ticketNo: string; status: string; statusGu: string;
  categoryNameGu: string | null; subCategoryNameGu: string | null; villageNameGu: string | null;
  createdAt: string; dueAt: string | null; resolvedAt: string | null; timeline: TimelineEntry[];
}
