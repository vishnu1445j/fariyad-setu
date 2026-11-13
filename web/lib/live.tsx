"use client";

// Live queue updates over SignalR (/hubs/tickets). The hub only says "ticket X changed";
// each screen re-fetches what it shows, so the officer's jurisdiction is still decided by
// the API, never by this ping.
//
// ONE connection per browser tab, opened at sign-in and shared by every page. An earlier
// version opened a connection per page; every navigation then tore one down, and with
// Server-Sent Events the closing message could reach the server after it had dropped the
// stream - a 404 in the console on every page change, and a reconnect each time.

import { createContext, useContext, useEffect, useRef, useState } from "react";
import { HttpTransportType, HubConnectionBuilder, HubConnectionState, LogLevel } from "@microsoft/signalr";
import { getToken } from "./api";
import { useAuth } from "./auth";
import type { TicketPing } from "./types";

export type LiveState = "connecting" | "live" | "offline";

type Listener = (ping: TicketPing) => void;

interface Live {
  state: LiveState;
  subscribe: (listener: Listener) => () => void;
}

const LiveContext = createContext<Live | null>(null);

export function LiveProvider({ children }: { children: React.ReactNode }) {
  const { officer } = useAuth();
  const signedIn = !!officer;
  const [state, setState] = useState<LiveState>("connecting");
  const listeners = useRef(new Set<Listener>());
  // Stable across renders, so pages can subscribe in an effect without re-subscribing.
  const subscribe = useRef((listener: Listener) => {
    listeners.current.add(listener);
    return () => { listeners.current.delete(listener); };
  }).current;

  useEffect(() => {
    if (!signedIn) {
      setState("offline");
      return;
    }

    const connection = new HubConnectionBuilder()
      .withUrl("/hubs/tickets", {
        accessTokenFactory: () => getToken() ?? "",
        // WebSockets is left out on purpose: the page talks to the API through the Next.js
        // proxy (one origin, one tunnel for phones), and that proxy does not pass WebSocket
        // upgrades through - a failed attempt would print an error on every page load.
        // Server-Sent Events stream through it fine; long polling is the last resort.
        transport: HttpTransportType.ServerSentEvents | HttpTransportType.LongPolling,
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.None)
      .build();

    connection.on("ticketChanged", (ping: TicketPing) => {
      for (const listener of listeners.current) listener(ping);
    });
    connection.onreconnecting(() => setState("connecting"));
    connection.onreconnected(() => setState("live"));
    connection.onclose(() => setState("offline"));

    let cancelled = false;
    setState("connecting");
    connection
      .start()
      .then(() => !cancelled && setState("live"))
      .catch(() => !cancelled && setState("offline"));

    return () => {
      cancelled = true;
      if (connection.state !== HubConnectionState.Disconnected) void connection.stop();
    };
  }, [signedIn]);

  return <LiveContext.Provider value={{ state, subscribe }}>{children}</LiveContext.Provider>;
}

/** Calls `onPing` for every change while the component is on screen. Returns the connection state. */
export function useTicketPings(onPing: Listener): LiveState {
  const ctx = useContext(LiveContext);
  if (!ctx) throw new Error("useTicketPings must be used inside LiveProvider");

  // Keep the latest callback without re-subscribing every render.
  const handler = useRef(onPing);
  handler.current = onPing;

  const { subscribe } = ctx;
  useEffect(() => subscribe((ping) => handler.current(ping)), [subscribe]);

  return ctx.state;
}
