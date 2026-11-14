// Web Push for the citizen app (CLAUDE.md section 7, step 1; Step 8).
//
// After sign-in the app offers "turn on notifications". With permission, the browser makes
// a push subscription using our VAPID public key, and it is saved on the API
// (push_subscription). From then on every status change of the citizen's complaints arrives
// as a notification - even with the app closed. The service worker (public/sw.js) shows it.
//
// Works on Android Chrome over HTTPS; on iPhone only for an app added to the home screen
// (iOS 16.4+). Needs internet on the phone - push travels through the browser's push service.

import { citizenApi, citizenPost } from "./citizen";

export type PushState =
  | "unsupported"      // no service worker / PushManager, or not HTTPS
  | "not-configured"   // the API has no VAPID keys
  | "default"          // not asked yet
  | "denied"           // the citizen said no (only the browser settings can undo it)
  | "failed"          // the browser's push service or our API did not answer (try again)
  | "on";              // subscribed and saved

function urlBase64ToUint8Array(base64: string): Uint8Array<ArrayBuffer> {
  const padding = "=".repeat((4 - (base64.length % 4)) % 4);
  const raw = atob((base64 + padding).replace(/-/g, "+").replace(/_/g, "/"));
  const out = new Uint8Array(new ArrayBuffer(raw.length));
  for (let i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
  return out;
}

/** Rejects if the promise takes longer than `ms`. subscribe() can hang for good when the
 *  phone's push service (Google Play services on Android) is unreachable - without this the
 *  button would show "…" forever. */
function withTimeout<T>(p: Promise<T>, ms: number): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error("timeout")), ms);
    p.then((v) => { clearTimeout(timer); resolve(v); }, (e) => { clearTimeout(timer); reject(e); });
  });
}

export function pushSupported(): boolean {
  return typeof window !== "undefined" && window.isSecureContext &&
    "serviceWorker" in navigator && "PushManager" in window && "Notification" in window;
}

let cachedKey: string | null | undefined;
async function publicKey(): Promise<string | null> {
  if (cachedKey !== undefined) return cachedKey;
  cachedKey = (await citizenApi<{ publicKey: string | null }>("/api/citizen/push/key")).publicKey;
  return cachedKey;
}

async function save(sub: PushSubscription, lang: string) {
  const json = sub.toJSON();
  await citizenPost("/api/citizen/push/subscribe", {
    endpoint: json.endpoint,
    keys: { p256dh: json.keys?.p256dh, auth: json.keys?.auth },
    lang,
  });
}

/** Where things stand, without asking anything. */
export async function pushState(): Promise<PushState> {
  if (!pushSupported()) return "unsupported";
  try {
    if (!(await publicKey())) return "not-configured";
  } catch {
    return "not-configured";
  }
  if (Notification.permission === "denied") return "denied";
  if (Notification.permission === "default") return "default";
  const reg = await navigator.serviceWorker.getRegistration("/");
  return (await reg?.pushManager.getSubscription()) ? "on" : "default";
}

/**
 * Asks for permission (call from a button tap - browsers ignore it otherwise), subscribes,
 * and saves the subscription. Returns the resulting state.
 */
export async function enablePush(lang: string): Promise<PushState> {
  if (!pushSupported()) return "unsupported";
  const key = await publicKey();
  if (!key) return "not-configured";

  const permission = await Notification.requestPermission();
  if (permission !== "granted") return permission === "denied" ? "denied" : "default";

  try {
    const reg = await navigator.serviceWorker.register("/sw.js", { scope: "/" });
    await withTimeout(navigator.serviceWorker.ready, 15_000);
    let sub = await reg.pushManager.getSubscription();
    if (!sub) {
      sub = await withTimeout(
        reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: urlBase64ToUint8Array(key) }),
        20_000,
      );
    }
    await withTimeout(save(sub, lang), 15_000);
    return "on";
  } catch (e) {
    console.warn("push: could not subscribe", e);
    return "failed";
  }
}

/**
 * On every app start, if permission was already given: re-send the subscription. It may have
 * been renewed by the browser, or the phone may have been signed in as someone else since.
 */
export async function syncPush(lang: string): Promise<void> {
  try {
    if (!pushSupported() || Notification.permission !== "granted" || !(await publicKey())) return;
    const reg = await navigator.serviceWorker.getRegistration("/");
    const sub = await reg?.pushManager.getSubscription();
    if (sub) await save(sub, lang);
  } catch {
    // Offline or the API is restarting: the next start tries again.
  }
}

/** On sign-out: stop this phone receiving the previous citizen's notifications. */
export async function disablePush(): Promise<void> {
  try {
    if (!pushSupported()) return;
    const reg = await navigator.serviceWorker.getRegistration("/");
    const sub = await reg?.pushManager.getSubscription();
    if (!sub) return;
    await citizenPost("/api/citizen/push/unsubscribe", { endpoint: sub.endpoint }).catch(() => undefined);
    await sub.unsubscribe();
  } catch {
    // nothing to undo
  }
}
