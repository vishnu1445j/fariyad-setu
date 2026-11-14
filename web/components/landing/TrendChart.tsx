"use client";

// The 12-week line chart on the landing page. Loaded lazily (next/dynamic) so Recharts is not
// in the first download on a weak phone connection; the page shows the same numbers as a
// table for screen readers either way.

import { CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";

export interface TrendPoint { label: string; received: number; resolved: number }

export default function TrendChart({ data, receivedLabel, resolvedLabel }: {
  data: TrendPoint[]; receivedLabel: string; resolvedLabel: string;
}) {
  return (
    <ResponsiveContainer width="100%" height={240}>
      <LineChart data={data} margin={{ top: 8, right: 12, bottom: 0, left: -16 }}>
        <CartesianGrid stroke="#e2e8f0" vertical={false} />
        <XAxis dataKey="label" tick={{ fontSize: 12, fill: "#475569" }} tickLine={false} axisLine={{ stroke: "#cbd5e1" }} />
        <YAxis allowDecimals={false} tick={{ fontSize: 12, fill: "#475569" }} tickLine={false} axisLine={false} />
        <Tooltip />
        <Legend wrapperStyle={{ fontSize: 13 }} />
        {/* Two series told apart by colour AND by line style, so the chart reads in greyscale. */}
        <Line type="monotone" dataKey="received" name={receivedLabel} stroke="#1e3a8a" strokeWidth={2.5} dot={false} isAnimationActive={false} />
        <Line type="monotone" dataKey="resolved" name={resolvedLabel} stroke="#15803d" strokeWidth={2.5} strokeDasharray="6 4" dot={false} isAnimationActive={false} />
      </LineChart>
    </ResponsiveContainer>
  );
}
