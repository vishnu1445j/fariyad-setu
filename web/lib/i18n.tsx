"use client";

// Gujarati first, English as a toggle (CLAUDE.md section 8). Every label on screen comes from
// this dictionary; master-data names (villages, branches, sub-categories) come from the API in
// both languages and are picked with pick() below.

import { createContext, useCallback, useContext, useEffect, useMemo, useState } from "react";

export type Lang = "gu" | "en";

const dict = {
  appName: { gu: "ફરિયાદ સેતુ", en: "Fariyad Setu" },
  appTagline: { gu: "જિલ્લા વિકાસ અધિકારીની કચેરી, બોટાદ", en: "District Development Office, Botad" },
  sampleData: { gu: "નમૂના ડેટા - વાસ્તવિક નથી", en: "Sample data - not real" },

  // auth
  signIn: { gu: "પ્રવેશ કરો", en: "Sign in" },
  signOut: { gu: "બહાર નીકળો", en: "Sign out" },
  username: { gu: "અધિકારી કોડ અથવા ઈમેલ", en: "Officer code or email" },
  password: { gu: "પાસવર્ડ", en: "Password" },
  signingIn: { gu: "પ્રવેશ થાય છે…", en: "Signing in…" },
  demoUsers: { gu: "ડેમો વપરાશકર્તા (એક ક્લિકમાં પ્રવેશ)", en: "Demo users (one-click sign-in)" },
  demoPasswordHint: { gu: "બધા નમૂના અધિકારીઓનો પાસવર્ડ", en: "Password for every sample officer" },

  // nav
  navQueue: { gu: "મારી કતાર", en: "My queue" },
  navOperator: { gu: "ઓપરેટર કન્સોલ", en: "Operator console" },
  language: { gu: "English", en: "ગુજરાતી" },

  // queue
  queueTitle: { gu: "ફરિયાદોની કતાર", en: "Complaint queue" },
  live: { gu: "લાઇવ", en: "Live" },
  connecting: { gu: "જોડાય છે…", en: "Connecting…" },
  offline: { gu: "લાઇવ અપડેટ બંધ", en: "Live updates off" },
  filterAll: { gu: "બધી", en: "All" },
  filterStatus: { gu: "સ્થિતિ", en: "Status" },
  filterPriority: { gu: "અગ્રતા", en: "Priority" },
  filterDue: { gu: "સમયમર્યાદા", en: "Deadline" },
  includeClosed: { gu: "પૂર્ણ થયેલી પણ બતાવો", en: "Show finished too" },
  emptyQueue: { gu: "કોઈ ફરિયાદ નથી", en: "No complaints" },
  loading: { gu: "લોડ થાય છે…", en: "Loading…" },
  colTicket: { gu: "ફરિયાદ નં.", en: "Ticket" },
  colSubject: { gu: "વિષય", en: "Subject" },
  colVillage: { gu: "ગામ", en: "Village" },
  colDue: { gu: "છેલ્લી તારીખ", en: "Due" },
  colCitizen: { gu: "નાગરિક", en: "Citizen" },
  duplicate: { gu: "નકલ", en: "Duplicate" },
  updatedJustNow: { gu: "હમણાં બદલાઈ", en: "Just changed" },

  // due states
  due_green: { gu: "સમયસર", en: "On time" },
  due_amber: { gu: "મુદત નજીક", en: "Due soon" },
  due_red: { gu: "મુદત વીતી", en: "Overdue" },
  due_paused: { gu: "નાગરિકની રાહ", en: "Waiting for citizen" },
  due_done: { gu: "પૂર્ણ", en: "Done" },
  due_none: { gu: "મુદત નથી", en: "No deadline" },

  // statuses
  st_New: { gu: "નવી", en: "New" },
  st_Triage: { gu: "ચકાસણી બાકી", en: "Triage" },
  st_Assigned: { gu: "સોંપાયેલ", en: "Assigned" },
  st_InProgress: { gu: "કામ ચાલુ", en: "In progress" },
  st_WaitingForCitizen: { gu: "નાગરિકના જવાબની રાહ", en: "Waiting for citizen" },
  st_Resolved: { gu: "કામ પૂર્ણ", en: "Resolved" },
  st_Closed: { gu: "બંધ", en: "Closed" },
  st_Reopened: { gu: "ફરી ખોલેલી", en: "Reopened" },
  st_Forwarded: { gu: "બહાર મોકલેલ", en: "Forwarded" },

  // priorities
  pr_P1: { gu: "અતિ તાકીદ", en: "Critical" },
  pr_P2: { gu: "તાકીદ", en: "High" },
  pr_P3: { gu: "સામાન્ય", en: "Normal" },

  // detail
  back: { gu: "← કતાર પર પાછા", en: "← Back to queue" },
  complaint: { gu: "ફરિયાદ", en: "Complaint" },
  asTyped: { gu: "જેમ લખાયું/બોલાયું", en: "As written / spoken" },
  inGujarati: { gu: "ગુજરાતીમાં", en: "In Gujarati" },
  voiceNote: { gu: "અવાજની ફરિયાદ", en: "Voice note" },
  aiPrediction: { gu: "AI નો અંદાજ", en: "AI prediction" },
  confidence: { gu: "વિશ્વાસ", en: "Confidence" },
  engine: { gu: "એન્જિન", en: "Engine" },
  engineFallback: { gu: "કીવર્ડ નિયમો (LLM નથી)", en: "Keyword rules (no LLM)" },
  safetyOverride: { gu: "સલામતી નિયમ - P1", en: "Safety rule - P1" },
  suggestions: { gu: "સૂચનો", en: "Suggestions" },
  routing: { gu: "સોંપણી", en: "Routing" },
  branch: { gu: "શાખા", en: "Branch" },
  officer: { gu: "અધિકારી", en: "Officer" },
  level: { gu: "સ્તર", en: "Level" },
  sla: { gu: "સમયમર્યાદા", en: "SLA" },
  workingDays: { gu: "કામકાજના દિવસ", en: "working days" },
  slaUsed: { gu: "સમય વપરાયો", en: "of time used" },
  escalation: { gu: "એસ્કેલેશન", en: "Escalation" },
  duplicateOf: { gu: "આની નકલ:", en: "Duplicate of" },
  attachments: { gu: "ફોટા અને ફાઇલો", en: "Photos and files" },
  noAttachments: { gu: "કોઈ ફાઇલ નથી", en: "No files" },
  timeline: { gu: "ઇતિહાસ", en: "History" },
  actions: { gu: "કાર્યવાહી", en: "Actions" },
  noActions: { gu: "હવે કોઈ કાર્યવાહી બાકી નથી", en: "Nothing left to do" },
  actor_System: { gu: "સિસ્ટમ", en: "System" },
  actor_Citizen: { gu: "નાગરિક", en: "Citizen" },
  actor_Officer: { gu: "અધિકારી", en: "Officer" },

  // actions
  act_start: { gu: "કામ શરૂ કરો", en: "Start work" },
  act_ask_info: { gu: "નાગરિક પાસે માહિતી માગો", en: "Ask the citizen" },
  act_citizen_replied: { gu: "નાગરિકનો જવાબ નોંધો", en: "Record citizen's reply" },
  act_forward: { gu: "બહારની સંસ્થાને મોકલો", en: "Forward outside" },
  act_resolve: { gu: "કામ પૂર્ણ - ફોટા સાથે", en: "Resolve with proof photo" },
  act_close: { gu: "બંધ કરો", en: "Close" },
  act_reopen: { gu: "ફરી ખોલો", en: "Reopen" },
  act_reroute: { gu: "બીજી શાખાને મોકલો", en: "Re-route" },
  act_remark: { gu: "નોંધ ઉમેરો", en: "Add remark" },
  question: { gu: "શું પૂછવું છે?", en: "What do you need to know?" },
  reply: { gu: "નાગરિકનો જવાબ", en: "Citizen's reply" },
  remark: { gu: "નોંધ", en: "Remark" },
  closingRemark: { gu: "શું કામ કર્યું? (નાગરિકને મોકલાશે)", en: "What was done? (sent to the citizen)" },
  proofPhoto: { gu: "કામનો ફોટો", en: "Proof photo" },
  proofPhotoMissing: { gu: "ફોટો નથી - ફોટો હોય તો નાગરિકને ભરોસો વધે", en: "No photo - a photo builds the citizen's trust" },
  reason: { gu: "કારણ", en: "Reason" },
  toBranch: { gu: "કઈ શાખાને?", en: "Which branch?" },
  rerouteWarning: { gu: "બીજી વખત ફેરબદલ તાલુકા વિકાસ અધિકારીને જશે", en: "A second re-route goes to the TDO" },
  confirm: { gu: "ખાતરી કરો", en: "Confirm" },
  cancel: { gu: "રદ કરો", en: "Cancel" },
  saving: { gu: "સાચવે છે…", en: "Saving…" },
  done: { gu: "થઈ ગયું", en: "Done" },

  // timeline events that are not a status change
  ev_Created: { gu: "નોંધાઈ", en: "Registered" },
  ev_Classified: { gu: "વિષય નક્કી થયો", en: "Classified" },
  ev_Routed: { gu: "શાખા નક્કી થઈ", en: "Routed" },
  ev_Rerouted: { gu: "બીજી શાખાને મોકલી", en: "Re-routed" },
  ev_RemarkAdded: { gu: "નોંધ", en: "Remark" },
  ev_InfoRequested: { gu: "માહિતી માગી", en: "Information requested" },
  ev_CitizenReplied: { gu: "નાગરિકનો જવાબ", en: "Citizen replied" },
  ev_Forwarded: { gu: "બહાર મોકલી", en: "Forwarded" },
  ev_SlaReminder: { gu: "સ્મરણપત્ર (50%)", en: "Reminder (50%)" },
  ev_SlaWarning: { gu: "ચેતવણી (80%)", en: "Warning (80%)" },
  ev_Escalated: { gu: "એસ્કેલેશન", en: "Escalated" },
  ev_ClockPaused: { gu: "ઘડિયાળ અટકી", en: "Clock paused" },
  ev_ClockResumed: { gu: "ઘડિયાળ ફરી ચાલુ", en: "Clock resumed" },
  ev_DuplicateLinked: { gu: "નકલ જોડી", en: "Duplicate linked" },
  ev_AttachmentAdded: { gu: "ફાઇલ ઉમેરી", en: "File added" },
  ev_FeedbackReceived: { gu: "નાગરિકનો અભિપ્રાય", en: "Citizen feedback" },
  ev_NotificationSent: { gu: "સંદેશ મોકલ્યો", en: "Message sent" },

  // operator
  operatorTitle: { gu: "ઓપરેટર કન્સોલ", en: "Operator console" },
  quickEntry: { gu: "નવી ફરિયાદ નોંધો", en: "Register a complaint" },
  complaintText: { gu: "ફરિયાદ (ગુજરાતી અથવા રોમન)", en: "Complaint (Gujarati or Romanised)" },
  citizenMobile: { gu: "નાગરિકનો મોબાઇલ", en: "Citizen's mobile" },
  citizenName: { gu: "નાગરિકનું નામ (વૈકલ્પિક)", en: "Citizen's name (optional)" },
  village: { gu: "ગામ", en: "Village" },
  chooseVillage: { gu: "ગામ પસંદ કરો", en: "Choose a village" },
  subject: { gu: "વિષય", en: "Subject" },
  letAiDecide: { gu: "AI નક્કી કરે", en: "Let the AI decide" },
  channel: { gu: "કેવી રીતે આવી", en: "Received by" },
  ch_Operator: { gu: "રૂબરૂ", en: "In person" },
  ch_Paper: { gu: "કાગળ / પત્ર", en: "Paper letter" },
  ch_Phone: { gu: "ફોન", en: "Phone" },
  ch_Swagat: { gu: "સ્વાગત", en: "SWAGAT" },
  ch_CitizenApp: { gu: "નાગરિક એપ", en: "Citizen app" },
  ch_Import: { gu: "આયાત", en: "Import" },
  swagatRef: { gu: "સ્વાગત સંદર્ભ નં.", en: "SWAGAT reference" },
  scanLetter: { gu: "પત્ર સ્કેન કરો", en: "Scan a letter" },
  scanHint: { gu: "ફોટો પસંદ કરો - લખાણ આપોઆપ ભરાશે", en: "Choose a photo - the text fills in" },
  scanDemo: { gu: "ડેમો: નમૂના સ્કેનનું લખાણ, ફોટો વાંચ્યો નથી", en: "Demo: sample scan transcript, the image was not read" },
  register: { gu: "ફરિયાદ નોંધો", en: "Register complaint" },
  registered: { gu: "ફરિયાદ નોંધાઈ", en: "Complaint registered" },
  openTicket: { gu: "ફરિયાદ ખોલો", en: "Open ticket" },
  triageTitle: { gu: "ચકાસણી કતાર", en: "Triage queue" },
  triageHint: { gu: "AI ને પૂરતો વિશ્વાસ નહોતો - સાચો વિષય પસંદ કરો", en: "The AI was not sure - choose the right subject" },
  triageEmpty: { gu: "ચકાસણી માટે કંઈ બાકી નથી", en: "Nothing waiting for triage" },
  orChoose: { gu: "અથવા બીજો વિષય:", en: "Or another subject:" },
  route: { gu: "સોંપો", en: "Route" },

  // demo panel
  demoPanel: { gu: "ડેમો નિયંત્રણ", en: "Demo controls" },
  demoOnly: { gu: "ફક્ત DEMO_MODE માં દેખાય છે", en: "Only shown in DEMO_MODE" },
  demoTicket: { gu: "ફરિયાદ", en: "Ticket" },
  ff50: { gu: "50% - સ્મરણ", en: "50% - reminder" },
  ff80: { gu: "80% - ચેતવણી", en: "80% - warning" },
  ff100: { gu: "100% - મુદત વીતી (L1)", en: "100% - breached (L1)" },
  ffL2: { gu: "+3 દિવસ (L2)", en: "+3 days (L2)" },
  demoReset: { gu: "ડેમો શરૂઆતથી", en: "Reset demo" },
  demoResetConfirm: { gu: "બધી ફરિયાદો કાઢી નાખીને શરૂઆતથી? (ફક્ત ડેમો ડેટા)", en: "Delete every complaint and start again? (demo data only)" },
  rungsFired: { gu: "થયું:", en: "Fired:" },
  nothingFired: { gu: "કંઈ નવું નહીં", en: "Nothing new" },
  pickTicket: { gu: "પહેલાં ફરિયાદ પસંદ કરો", en: "Pick a ticket first" },

  error: { gu: "ભૂલ", en: "Error" },
  retry: { gu: "ફરી પ્રયાસ", en: "Try again" },
} as const;

export type MessageKey = keyof typeof dict;

interface I18n {
  lang: Lang;
  setLang: (lang: Lang) => void;
  t: (key: MessageKey) => string;
  /** Gujarati or English version of a value that the API sends in both. */
  pick: (gu: string | null | undefined, en: string | null | undefined) => string;
}

const I18nContext = createContext<I18n | null>(null);
const LANG_KEY = "fs.lang";

export function I18nProvider({ children }: { children: React.ReactNode }) {
  const [lang, setLangState] = useState<Lang>("gu");

  useEffect(() => {
    try {
      const saved = window.localStorage.getItem(LANG_KEY);
      if (saved === "en" || saved === "gu") setLangState(saved);
    } catch {
      // stay on Gujarati
    }
  }, []);

  useEffect(() => {
    document.documentElement.lang = lang;
  }, [lang]);

  const setLang = useCallback((next: Lang) => {
    setLangState(next);
    try {
      window.localStorage.setItem(LANG_KEY, next);
    } catch {
      // the choice lasts for this tab only
    }
  }, []);

  const value = useMemo<I18n>(() => ({
    lang,
    setLang,
    t: (key) => dict[key][lang],
    pick: (gu, en) => (lang === "en" ? en || gu || "" : gu || en || ""),
  }), [lang, setLang]);

  return <I18nContext.Provider value={value}>{children}</I18nContext.Provider>;
}

export function useI18n(): I18n {
  const ctx = useContext(I18nContext);
  if (!ctx) throw new Error("useI18n must be used inside I18nProvider");
  return ctx;
}

/** For keys built at run time, e.g. `st_${status}`. Falls back to the raw value if unknown. */
export function tk(t: I18n["t"], key: string, fallback: string): string {
  return key in dict ? t(key as MessageKey) : fallback;
}
