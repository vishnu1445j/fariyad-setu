import type { Metadata, Viewport } from "next";
import { CitizenFrame } from "@/components/citizen/CitizenFrame";

// The public status page (CLAUDE.md section 8, screen 6). Same manifest as the citizen app,
// so a status link opened from an SMS can be added to the home screen too.

export const metadata: Metadata = {
  title: "ફરિયાદની સ્થિતિ - ફરિયાદ સેતુ",
  description: "તમારી ફરિયાદ બોલો અથવા લખો - Speak or write your complaint. District Panchayat, Botad.",
  manifest: "/manifest.webmanifest",
  appleWebApp: { capable: true, title: "ફરિયાદની સ્થિતિ - ફરિયાદ સેતુ", statusBarStyle: "default" },
  icons: { icon: "/icons/icon-192.png", apple: "/icons/apple-touch-icon.png" },
};

export const viewport: Viewport = {
  width: "device-width",
  initialScale: 1,
  themeColor: "#0f3460",
  viewportFit: "cover",
};

export default function StatusLayout({ children }: { children: React.ReactNode }) {
  return <CitizenFrame>{children}</CitizenFrame>;
}
