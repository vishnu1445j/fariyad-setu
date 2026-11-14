// Chart colours for the dashboard, in one place so every widget reads as one system.
// Values are the validated reference palette from the dataviz guide (blue sequential ramp,
// fixed categorical order, reserved status colours). The app is light-only (globals.css),
// so only the light steps are used.

/** Reserved for state - never for "series 4". Always shipped with a text label. */
export const status = {
  good: "#0ca30c",
  warning: "#fab219",
  serious: "#ec835a",
  critical: "#d03b3b",
  neutral: "#898781",
} as const;

/** Categorical slots, assigned to an entity once and never by rank. */
export const series = ["#2a78d6", "#eb6834", "#1baf7a"] as const;

/** Engine family -> fixed colour, so "Keyword rules" is always blue whatever the filter. */
export const engineColor: Record<string, string> = {
  rules: series[0],
  llm: series[1],
  manual: series[2],
  unavailable: status.neutral,
  none: status.neutral,
};

/** One hue, light -> dark, for magnitude (matrix cells, map circles). */
const ramp = ["#cde2fb", "#9ec5f4", "#6da7ec", "#3987e5", "#256abf", "#184f95"];

/** Ramp step for a value against the largest value on screen; null for zero (blank cell). */
export function seqStep(value: number, max: number): { fill: string; ink: string } | null {
  if (value <= 0 || max <= 0) return null;
  const i = Math.min(ramp.length - 1, Math.floor((value / max) * ramp.length));
  // White text only where it clears 4.5:1; dark ink on the light steps.
  return { fill: ramp[i], ink: i >= 4 ? "#ffffff" : "#0b0b0b" };
}

export const rampForLegend = ramp;

/** Ageing bucket -> state colour. Paused and triage are neither good nor bad: neutral. */
export const ageingColor: Record<string, string> = {
  lt50: status.good,
  "50to80": status.warning,
  "80to100": status.serious,
  overdue: status.critical,
  l2: "#9b1c1c",
  paused: status.neutral,
  triage: "#c3c2b7",
};

export const ink = {
  primary: "#0b0b0b",
  secondary: "#52514e",
  muted: "#898781",
  grid: "#e1e0d9",
  axis: "#c3c2b7",
} as const;
