// One fetch wrapper for every API call. Relative URLs only: next.config.ts proxies /api,
// /demo and /hubs to the API, so the browser talks to one origin.

const TOKEN_KEY = "fs.token";

// sessionStorage, not localStorage: one sign-in per TAB. The jury demo runs the operator
// console and the officer queue side by side on one laptop; with a shared localStorage token,
// signing in as the operator would quietly turn the officer's tab into the operator's.
// A reload keeps the session; closing the tab ends it.

export function getToken(): string | null {
  if (typeof window === "undefined") return null;
  try {
    return window.sessionStorage.getItem(TOKEN_KEY);
  } catch {
    return null; // private mode or blocked storage - behave as signed out
  }
}

export function setToken(token: string | null) {
  try {
    if (token) window.sessionStorage.setItem(TOKEN_KEY, token);
    else window.sessionStorage.removeItem(TOKEN_KEY);
  } catch {
    // storage unavailable: the session lasts as long as this page stays open
  }
}

/** An error the API explained. `status` 409 means the status machine said no. */
export class ApiError extends Error {
  constructor(public status: number, message: string, public title?: string) {
    super(message);
  }
}

/** Called when the API says the token is no longer good, so the app can go to /login. */
let onUnauthorized: (() => void) | null = null;
export function setUnauthorizedHandler(handler: (() => void) | null) {
  onUnauthorized = handler;
}

async function readError(res: Response): Promise<ApiError> {
  let message = `${res.status} ${res.statusText}`;
  let title: string | undefined;
  try {
    const body = await res.json();
    // ASP.NET ProblemDetails, or our { error: "..." } shape, or a validation map.
    title = body.title;
    message =
      body.detail ??
      body.error ??
      (body.errors ? Object.values(body.errors).flat().join(" ") : null) ??
      body.title ??
      message;
  } catch {
    // not JSON - keep the status line
  }
  return new ApiError(res.status, message, title);
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  const token = getToken();
  if (token) headers.set("Authorization", `Bearer ${token}`);
  if (init.body && !(init.body instanceof FormData) && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }

  const res = await fetch(path, { ...init, headers });

  if (res.status === 401 && token) {
    onUnauthorized?.();
  }
  if (!res.ok) throw await readError(res);
  if (res.status === 204) return undefined as T;

  const type = res.headers.get("Content-Type") ?? "";
  return (type.includes("application/json") ? await res.json() : await res.text()) as T;
}

export const post = <T>(path: string, body?: unknown) =>
  api<T>(path, { method: "POST", body: body instanceof FormData ? body : JSON.stringify(body ?? {}) });

/**
 * Fetches a protected file (audio, photo) with the bearer token and hands back an object URL.
 * An <img src> or <audio src> cannot send an Authorization header, so it is fetched here.
 * The caller must URL.revokeObjectURL() it when done.
 */
export async function fetchObjectUrl(path: string): Promise<string> {
  const token = getToken();
  const res = await fetch(path, { headers: token ? { Authorization: `Bearer ${token}` } : {} });
  if (!res.ok) throw await readError(res);
  return URL.createObjectURL(await res.blob());
}

/**
 * Downloads a protected file (the weekly PDF, an Excel export). A plain <a href> cannot send
 * the bearer token, so the file is fetched here and handed to the browser as a download.
 */
export async function downloadFile(path: string, fallbackName: string): Promise<void> {
  const token = getToken();
  const res = await fetch(path, { headers: token ? { Authorization: `Bearer ${token}` } : {} });
  if (!res.ok) throw await readError(res);

  // Use the server's file name (it carries the period), else ours.
  const disposition = res.headers.get("Content-Disposition") ?? "";
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition);
  const name = match ? decodeURIComponent(match[1]) : fallbackName;

  const url = URL.createObjectURL(await res.blob());
  const a = document.createElement("a");
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  // Give the browser a moment to start the download before the URL goes away.
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}
