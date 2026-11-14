"use client";

// The village heat map. Leaflet touches `window` when it loads, so this file is only ever
// imported with next/dynamic and ssr: false (see app/dashboard/page.tsx).
//
// Leaflet is driven directly, not through react-leaflet: with React 19's dev StrictMode,
// react-leaflet's MapContainer is torn down and set up again on a full page load, and its
// layers end up attached to the removed map ("Cannot read properties of undefined (reading
// 'appendChild')"). One effect that creates the map and removes it on cleanup survives that.
//
// Tiles are OpenStreetMap's free public tiles: they need internet. Offline, the circles and
// their tooltips still draw on a blank background, so the widget still answers "where".

import "leaflet/dist/leaflet.css";
import L from "leaflet";
import { useEffect, useRef } from "react";
import type { HeatmapPoint } from "@/lib/types";
import { useI18n } from "@/lib/i18n";
import { categoryIcon } from "@/lib/format";
import { seqStep, status } from "./viz";

// Botad district, roughly - used only until there are points to fit to.
const BOTAD: L.LatLngTuple = [22.1, 71.65];

const escape = (s: string) =>
  s.replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[c]!);

export default function VillageMap({ points }: { points: HeatmapPoint[] }) {
  const { t, pick } = useI18n();
  const el = useRef<HTMLDivElement>(null);
  const mapRef = useRef<L.Map | null>(null);
  const layerRef = useRef<L.LayerGroup | null>(null);
  const fittedFor = useRef<string>("");

  // Create the map once; remove it on unmount (and on StrictMode's dev-only re-run).
  useEffect(() => {
    if (!el.current) return;
    const map = L.map(el.current, { center: BOTAD, zoom: 9, scrollWheelZoom: false });
    L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
      attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>',
      maxZoom: 18,
    }).addTo(map);
    layerRef.current = L.layerGroup().addTo(map);
    mapRef.current = map;
    fittedFor.current = "";

    return () => {
      map.remove();
      mapRef.current = null;
      layerRef.current = null;
    };
  }, []);

  // Redraw the circles whenever the data (or the language of the tooltips) changes.
  useEffect(() => {
    const map = mapRef.current;
    const layer = layerRef.current;
    if (!map || !layer) return;

    layer.clearLayers();
    const max = Math.max(0, ...points.map((p) => p.total));

    // Biggest first, so a small village beside a big one is drawn on top and can be hovered.
    for (const p of [...points].sort((a, b) => b.total - a.total)) {
      const step = seqStep(p.total, max);
      // Area, not radius, follows the count - otherwise big villages look far bigger than they are.
      const radius = 6 + 22 * Math.sqrt(p.total / Math.max(1, max));

      const lines = [
        `<div class="font-semibold">${categoryIcon(p.topCategoryCode)} ${escape(pick(p.nameGu, p.nameEn))}</div>`,
        p.talukaNameGu ? `<div class="text-slate-600">${escape(p.talukaNameGu)}</div>` : "",
        `<div>${escape(t("colComplaints"))}: <b>${p.total}</b> · ${escape(t("colPending"))}: <b>${p.pending}</b></div>`,
        p.overdue > 0 ? `<div class="text-red-800">${escape(t("colOverdue"))}: <b>${p.overdue}</b></div>` : "",
        p.duplicates > 0 ? `<div class="text-slate-600">${escape(t("kpiDuplicates"))}: ${p.duplicates}</div>` : "",
        p.isSample ? `<div class="text-amber-800">${escape(t("sampleData"))}</div>` : "",
      ];

      L.circleMarker([p.lat, p.lng], {
        radius,
        fillColor: step?.fill ?? "#cde2fb",
        fillOpacity: 0.85,
        // Overdue villages carry a red ring; the tooltip says it in words too.
        color: p.overdue > 0 ? status.critical : "#ffffff",
        weight: p.overdue > 0 ? 3 : 2,
      })
        .bindTooltip(`<div class="text-sm leading-snug">${lines.join("")}</div>`, { direction: "top", offset: [0, -radius] })
        .addTo(layer);
    }

    // Refit only when the set of villages changes, not on every count change.
    const key = points.map((p) => p.villageCode).sort().join(",");
    if (points.length > 0 && key !== fittedFor.current) {
      map.fitBounds(points.map((p) => [p.lat, p.lng] as L.LatLngTuple), { padding: [30, 30], maxZoom: 11 });
      fittedFor.current = key;
    }
  }, [points, t, pick]);

  return <div ref={el} className="h-[420px] w-full rounded-lg" role="img" aria-label={t("secMap")} />;
}
