import type { NextConfig } from "next";

// The API, as Node on this laptop sees it. 127.0.0.1 rather than localhost: Node resolves
// localhost to IPv6 first, and the same 2-second stall the API had talking to the AI service
// would hit every page here (see the AI_URL note in infra/.env.example).
const API_URL = process.env.API_URL ?? "http://127.0.0.1:5080";

const nextConfig: NextConfig = {
  // A phone opening the dev server through a Cloudflare quick tunnel or the laptop's LAN IP
  // (docs/phone-access.md) is a "cross-origin" visitor to `next dev`; allow those, so its
  // scripts and hot reload are not blocked. FS_LAN_HOST is set by run-all.ps1 -LanHttps.
  allowedDevOrigins: ["*.trycloudflare.com", ...(process.env.FS_LAN_HOST ? [process.env.FS_LAN_HOST] : [])],
  // Every API call goes through this app's own origin and is proxied on to port 5080.
  //  - the browser never needs CORS, and never learns where the API really is
  //  - a phone reaching this app through ONE tunnel (Step 7: cloudflared exposes only
  //    port 3000) reaches the API too
  // The team build spec's URLs (section 3), mapped onto the screens that already exist. The
  // citizen app signs up and signs in with the same mobile OTP, so both go to /citizen.
  async redirects() {
    return [
      { source: "/citizen/login", destination: "/citizen", permanent: false },
      { source: "/citizen/signup", destination: "/citizen", permanent: false },
      { source: "/citizen/dashboard", destination: "/citizen", permanent: false },
      { source: "/citizen/complaints/new", destination: "/citizen", permanent: false },
      { source: "/citizen/complaints/:no", destination: "/citizen/t/:no", permanent: false },
      { source: "/officer/login", destination: "/login", permanent: false },
      { source: "/officer/complaints/:id", destination: "/officer/tickets/:id", permanent: false },
      { source: "/admin/reports", destination: "/dashboard", permanent: false },
    ];
  },
  async rewrites() {
    return [
      { source: "/api/:path*", destination: `${API_URL}/api/:path*` },
      { source: "/demo/:path*", destination: `${API_URL}/demo/:path*` },
      { source: "/hubs/:path*", destination: `${API_URL}/hubs/:path*` },
      { source: "/health", destination: `${API_URL}/health` },
    ];
  },
  experimental: {
    // An LLM call plus its one retry can take ~40 s; the default proxy timeout is 30 s.
    proxyTimeout: 60_000,
  },
  // Server-Sent Events (the live queue) must stream, not be gzip-buffered by the proxy.
  compress: false,
};

export default nextConfig;
