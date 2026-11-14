"use client";

// Who is signed in. The token lives in localStorage (see lib/api.ts); the officer profile is
// fetched from /api/auth/me on load, so a stale or forged profile cannot outlive its token.

import { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";
import { useRouter } from "next/navigation";
import { api, getToken, post, setToken, setUnauthorizedHandler } from "./api";
import type { LoginResponse, Officer } from "./types";

interface Auth {
  officer: Officer | null;
  /** True until the first /api/auth/me check has answered. */
  checking: boolean;
  signIn: (username: string, password: string) => Promise<Officer>;
  /** Replace the password (required after the DDO created the account or reset it). */
  changePassword: (currentPassword: string, newPassword: string) => Promise<Officer>;
  signOut: () => void;
}

const AuthContext = createContext<Auth | null>(null);

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const router = useRouter();
  const [officer, setOfficer] = useState<Officer | null>(null);
  const [checking, setChecking] = useState(true);

  const signOut = useCallback(() => {
    setToken(null);
    setOfficer(null);
    router.replace("/login");
  }, [router]);

  useEffect(() => {
    setUnauthorizedHandler(signOut);
    return () => setUnauthorizedHandler(null);
  }, [signOut]);

  useEffect(() => {
    if (!getToken()) {
      setChecking(false);
      return;
    }
    api<Officer>("/api/auth/me")
      .then(setOfficer)
      .catch(() => setToken(null))
      .finally(() => setChecking(false));
  }, []);

  const signIn = useCallback(async (username: string, password: string) => {
    const res = await post<LoginResponse>("/api/auth/login", { username, password });
    setToken(res.token);
    setOfficer(res.officer);
    return res.officer;
  }, []);

  const changePassword = useCallback(async (currentPassword: string, newPassword: string) => {
    const res = await post<LoginResponse>("/api/auth/change-password", { currentPassword, newPassword });
    setToken(res.token);
    setOfficer(res.officer);
    return res.officer;
  }, []);

  const value = useMemo(() => ({ officer, checking, signIn, changePassword, signOut }), [officer, checking, signIn, changePassword, signOut]);
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): Auth {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth must be used inside AuthProvider");
  return ctx;
}

/** Where each role starts. */
export function homeFor(officer: Officer): string {
  // A temporary password from the DDO must be replaced before anything else opens.
  if (officer.mustChangePassword) return "/change-password";
  // The DDO's (and TDO's) first question is "how is the district doing", not "what is on my desk".
  if (officer.role === "Ddo" || officer.role === "Tdo") return "/dashboard";
  return officer.role === "Operator" ? "/operator" : "/officer";
}
