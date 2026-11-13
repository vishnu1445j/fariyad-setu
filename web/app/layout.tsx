import type { Metadata } from "next";
import "./globals.css";
import { Providers } from "./providers";

export const metadata: Metadata = {
  title: "ફરિયાદ સેતુ - Fariyad Setu",
  description: "Citizen complaint routing and deadline tracking - District Development Office, Botad",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    // Gujarati is the default; the language toggle updates this attribute on the client.
    <html lang="gu">
      <body className="min-h-screen antialiased">
        <Providers>{children}</Providers>
      </body>
    </html>
  );
}
