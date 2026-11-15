> Reference design from the team (Google Stitch export, 2026-11-15), kept for colours, type and component rules.
> It was written for a municipal portal: its helpline numbers, counts and certifications are NOT ours and are not used.
> What was built from it: web/app/page.tsx, web/app/login/page.tsx, the citizen sign-in in web/app/citizen/page.tsx,
> web/components/portal/PortalChrome.tsx and the tokens in web/app/globals.css.

---
name: Nagarpalika Civic Redressal Portal
colors:
  surface: '#f8f9ff'
  surface-dim: '#ccdbf3'
  surface-bright: '#f8f9ff'
  surface-container-lowest: '#ffffff'
  surface-container-low: '#eff4ff'
  surface-container: '#e6eeff'
  surface-container-high: '#dce9ff'
  surface-container-highest: '#d5e3fc'
  on-surface: '#0d1c2e'
  on-surface-variant: '#43474f'
  inverse-surface: '#233144'
  inverse-on-surface: '#eaf1ff'
  outline: '#747780'
  outline-variant: '#c3c6d0'
  surface-tint: '#405f8e'
  primary: '#001f41'
  on-primary: '#ffffff'
  primary-container: '#0f3460'
  on-primary-container: '#7f9dd0'
  inverse-primary: '#a9c8fc'
  secondary: '#a83900'
  on-secondary: '#ffffff'
  secondary-container: '#fc6018'
  on-secondary-container: '#531800'
  tertiary: '#002416'
  on-tertiary: '#ffffff'
  tertiary-container: '#003c28'
  on-tertiary-container: '#36b080'
  error: '#ba1a1a'
  on-error: '#ffffff'
  error-container: '#ffdad6'
  on-error-container: '#93000a'
  primary-fixed: '#d5e3ff'
  primary-fixed-dim: '#a9c8fc'
  on-primary-fixed: '#001b3c'
  on-primary-fixed-variant: '#274774'
  secondary-fixed: '#ffdbcf'
  secondary-fixed-dim: '#ffb59a'
  on-secondary-fixed: '#380d00'
  on-secondary-fixed-variant: '#802a00'
  tertiary-fixed: '#85f8c4'
  tertiary-fixed-dim: '#68dba9'
  on-tertiary-fixed: '#002114'
  on-tertiary-fixed-variant: '#005137'
  background: '#f8f9ff'
  on-background: '#0d1c2e'
  surface-variant: '#d5e3fc'
typography:
  display-lg:
    fontFamily: Noto Sans
    fontSize: 40px
    fontWeight: '700'
    lineHeight: 52px
  display-lg-mobile:
    fontFamily: Noto Sans
    fontSize: 30px
    fontWeight: '700'
    lineHeight: 38px
  headline-lg:
    fontFamily: Noto Sans
    fontSize: 32px
    fontWeight: '700'
    lineHeight: 40px
  headline-lg-mobile:
    fontFamily: Noto Sans
    fontSize: 24px
    fontWeight: '600'
    lineHeight: 32px
  headline-md:
    fontFamily: Noto Sans
    fontSize: 24px
    fontWeight: '600'
    lineHeight: 32px
  headline-sm:
    fontFamily: Noto Sans
    fontSize: 20px
    fontWeight: '600'
    lineHeight: 28px
  title-md:
    fontFamily: Noto Sans
    fontSize: 18px
    fontWeight: '600'
    lineHeight: 26px
  body-lg:
    fontFamily: Noto Sans
    fontSize: 16px
    fontWeight: '400'
    lineHeight: 26px
  body-md:
    fontFamily: Noto Sans
    fontSize: 14px
    fontWeight: '400'
    lineHeight: 22px
  label-lg:
    fontFamily: Noto Sans
    fontSize: 14px
    fontWeight: '600'
    lineHeight: 20px
  label-md:
    fontFamily: Noto Sans
    fontSize: 12px
    fontWeight: '600'
    lineHeight: 16px
rounded:
  sm: 0.125rem
  DEFAULT: 0.25rem
  md: 0.375rem
  lg: 0.5rem
  xl: 0.75rem
  full: 9999px
spacing:
  gutter: 1.5rem
  margin: 2rem
  space-xs: 0.25rem
  space-sm: 0.5rem
  space-md: 1rem
  space-lg: 1.5rem
  space-xl: 2.5rem
---

## Brand & Style

This design system powers Gujarat's Municipal Corporation & Urban Civic Grievance Redressal platform (નગરપાલિકા ઈ-ફરિયાદ નિવારણ પોર્ટલ). Built to serve millions of diverse citizens across urban municipalities, the design reflects reliability, transparency, swift bureaucratic accountability, and accessible public service.

### Design Aesthetic: Modern Civic & Public Trust
The interface moves decisively away from outdated, cluttered administrative web portals toward a modern, high-contrast, structured e-Governance standard. 
- **Institutional Authority with Warmth:** Deep naval foundations anchored by sharp saffron/amber focal actions instill confidence while feeling warm and responsive.
- **Bilingual Parity:** English and Gujarati text receive equal visual weight, optical balancing, and typographic hierarchy across every interface tier.
- **Action-Led Hierarchy:** Grievance lodging, status tracking, and emergency service contact remain globally accessible above the fold without bureaucratic clutter.

## Colors

The color architecture enforces strict accessibility (WCAG 2.1 AA/AAA compliance) across all text, status surfaces, and interactive states:

- **Primary (`#0f3460` - Deep Civic Navy):** Signifies institutional trust, public authority, and systemic dependability. Applied to persistent top-level navigation, primary headlines, active role triggers, and prominent structural anchors.
- **Secondary (`#e65100` - Vibrant Civic Saffron):** High-priority call-to-actions, primary complaint registration buttons, dynamic focus rings, and urgency callouts. Provides unmistakable visual contrast against navy and white.
- **Tertiary (`#059669` - Emerald Resolution):** Reserved for resolution confirmations, verified status tokens, SLA compliance indicators, and active municipal service status.
- **Neutral (`#475569` - Slate Slate):** Provides high-contrast, legible body copy, subtle divider borders (`#e2e8f0`), and soft canvas groundings (`#f8fafc`).
- **Supportive Status Tokens:**
  - Red / Urgent (`#dc2626`): Critical complaints (water pipe bursts, road cave-ins, structural hazards, emergency helpline numbers).
  - Amber / In-Progress (`#d97706`): Under field investigation, pending citizen verification.

## Typography

Noto Sans is selected for seamless bilingual parity between Gujarati (નૉટો સાન્સ ગુજરાતી) and English. Gujarati vowel signs (matras), conjuncts, and ascenders demand generous vertical line-height ratios to avoid clipping across form controls and status cards.

- **Legibility Standards:** Minimum body size is pinned at 14px on desktop and 16px on form inputs to prevent automatic browser zoom on mobile viewports.
- **Vertical Spacing:** Line-height for bilingual headlines must never drop below 1.25x to comfortably accommodate complex Gujarati conjuncts.
- **Language Switching:** When switching between Gujarati and English, element layout heights must remain rigid to avoid layout shift (CLS).

## Layout & Spacing

A structured 12-column responsive fluid grid designed for density and readability across varying device tiers:

- **Desktop (1024px+):** 12-column layout, 2rem section margins, 1.5rem gutters. Centered content max-width capped at 1280px to preserve comfortable scan lengths for legal grievances and tracking timelines.
- **Tablet (768px – 1023px):** 8-column layout, 1.5rem margins, 1rem gutters. Officer dashboards and citizen tracking cards collapse into full-width modular containers.
- **Mobile (< 768px):** 4-column layout, 1rem margins, 0.75rem gutters. Global quick CTAs (Register Grievance / ઈ-ફરિયાદ નોંધણી and Emergency Helpline) pin to the bottom viewport.
- **Spacing Rhythm:** Based strictly on multiples of 4px / 8px. Use `space-md` (1rem) for standardized intra-card padding, and `space-xl` (2.5rem) to separate administrative service blocks.

## Elevation & Depth

To preserve an official, clean, and low-latency digital government environment, elevation avoids heavy skeumorphism and high-blur drop shadows. Depth is achieved via crisp borders, distinct tonal layers, and ultra-subtle ambient drop shadows.

- **Base Canvas:** Flat `#f8fafc` backdrop providing crisp contrast against content cards.
- **Layer 1 (Card & Containers):** Pure `#ffffff` background with a crisp `1px solid #e2e8f0` border and a delicate ambient shadow (`0 1px 3px 0 rgba(15, 52, 96, 0.05)`).
- **Layer 2 (Hover States, Menus, Modals):** Pure `#ffffff` with a reinforced border (`#cbd5e1`) and elevation shadow (`0 10px 15px -3px rgba(15, 52, 96, 0.08), 0 4px 6px -2px rgba(15, 52, 96, 0.04)`).
- **Layer 3 (Role Selector & Sticky Alert Banners):** Full-bleed navy surfaces (`#0f3460`) with zero shadow, prioritizing pure color contrast and structural anchoring.

## Shapes

The interface adopts a disciplined **Soft (Level 1)** geometric standard. This conveys public-sector order, modern efficiency, and institutional discipline without appearing playful or casual.

- **Standard Components (Inputs, Buttons, Cards):** `0.25rem` (4px) rounded corners.
- **Badges, Status Pills, and Citizen/Officer Role Toggle Segmented Control:** Retain a subtle `0.5rem` (8px) curve (`rounded-lg`) to differentiate micro-controls from structural data cards.
- **Form Controls:** Clean right-angle precision tempered with minimal corner radiuses ensures rapid scanning on low-spec municipal monitors and mobile screens alike.

## Components

### Role Selection Segmented Control (નાગરિક / Citizen vs અધિકારી / Officer)
- Positioned in the header navigation or the top portal band.
- Container: Background `#e2e8f0`, padding `0.25rem`, border-radius `0.5rem`.
- Active State: Background `#0f3460`, text `#ffffff`, weight 600, with an energetic transition.
- Inactive State: Transparent background, text `#475569`, hover text `#0f3460`.

### Grievance Filing CTA & Action Triggers
- **Primary CTA ("નવી ફરિયાદ નોંધાવો / Register New Grievance"):**
  - Background `#e65100`, text `#ffffff`, hover background `#cc4600`.
  - Icon: Prominent plus or clipboard icon aligned to the left of the bilingual label.
  - Generous target size: Minimum 48px height for accessibility on touchscreens.

### Grievance Tracking Search Bar (ફરિયાદ સ્થિતિ તપાસો)
- High-visibility input block placed prominently on the homepage hero.
- Clean text input with a high-contrast `#0f3460` integrated button.
- Includes quick-action token examples (e.g., "Example: AMC-2024-9821").

### Status Badges & SLA Indicators
- Compact, high-legibility pills (`label-md`).
- **Resolved (નિરાકરણ):** Background `#d1fae5`, text `#065f46`, border `1px solid #a7f3d0`.
- **In-Progress (કાર્ય પ્રગતિમાં):** Background `#fef3c7`, text `#92400e`, border `1px solid #fde68a`.
- **Urgent / Delayed (તાત્કાલિક):** Background `#fee2e2`, text `#991b1b`, border `1px solid #fecaca`.

### Form Fields & Citizen Grievance Inputs
- Borders: `1px solid #cbd5e1`, background `#ffffff`.
- Focus Ring: `2px solid #e65100` with an offset of `2px`.
- Bilingual labels stacked above inputs with required markers clearly indicated in red (`#dc2626`).
- Integrated document/photo upload drop zone with clear indicators for Gujarati voice-typing or location/GPS tagging.

### Emergency Civic Helpline Banner
- High-alert strip surfaced in deep red-tinted navy or safety saffron (`#fff7ed` with `#c2410c` border).
- Global 1916 / 112 toll-free touch-to-call numbers with dedicated 24x7 Municipal Control Room tags.

### Citizen Auth Modal
- Clean, focused sheet with dual tabs (OTP Mobile Login / અધિકારી Single Sign-On).
- Large 6-digit verification code input blocks, 48px minimum touch target, high-contrast visual countdown for resending SMS tokens.