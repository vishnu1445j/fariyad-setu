"use client";

import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { useState } from "react";
import { AuthProvider } from "@/lib/auth";
import { LiveProvider } from "@/lib/live";
import { I18nProvider } from "@/lib/i18n";
import { ApiError } from "@/lib/api";

export function Providers({ children }: { children: React.ReactNode }) {
  const [client] = useState(() => new QueryClient({
    defaultOptions: {
      queries: {
        // Live pings invalidate queries when something changes, so no background polling.
        staleTime: 30_000,
        refetchOnWindowFocus: true,
        // A 4xx will not fix itself by retrying; a dropped connection might.
        retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 2,
      },
    },
  }));

  return (
    <QueryClientProvider client={client}>
      <I18nProvider>
        <AuthProvider>
          <LiveProvider>{children}</LiveProvider>
        </AuthProvider>
      </I18nProvider>
    </QueryClientProvider>
  );
}
