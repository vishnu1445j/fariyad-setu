import type { Metadata, Viewport } from "next";
import { CitizenFrame } from "@/components/citizen/CitizenFrame";

// The installable citizen app (CLAUDE.md section 7). The manifest and theme colour are only
// declared here and on /status, so the officer screens are never offered as an app.

export const metadata: Metadata = {
  title: "ફરિયાદ સેતુ",
  description: "તમારી ફરિયાદ બોલો અથવા લખો - Speak or write your complaint. District Panchayat, Botad.",
  manifest: "/manifest.webmanifest",
  appleWebApp: { capable: true, title: "ફરિયાદ સેતુ", statusBarStyle: "default" },
  icons: { icon: "/icons/icon-192.png", apple: "/icons/apple-touch-icon.png" },
};

export const viewport: Viewport = {
  width: "device-width",
  initialScale: 1,
  themeColor: "#0f3460",
  viewportFit: "cover",
};

export default function CitizenLayout({ children }: { children: React.ReactNode }) {
  return <CitizenFrame>{children}</CitizenFrame>;
}
