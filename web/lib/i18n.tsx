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
  username: { gu: "ઈમેલ", en: "Email" },
  password: { gu: "પાસવર્ડ", en: "Password" },
  signingIn: { gu: "પ્રવેશ થાય છે…", en: "Signing in…" },
  navOfficers: { gu: "અધિકારીઓ", en: "Officers" },
  su_noAccount: { gu: "ખાતું નથી? અધિકારી ખાતાં જિલ્લા વિકાસ અધિકારીની કચેરી બનાવે છે.", en: "No account? Officer accounts are created by the DDO office." },
  ao_title: { gu: "અધિકારી ખાતાં", en: "Officer accounts" },
  ao_intro: { gu: "નવું ખાતું બનાવો, બંધ કરો, પાસવર્ડ ફરી સેટ કરો. નવા અધિકારીને કામચલાઉ પાસવર્ડ મળે છે, જે પહેલા પ્રવેશ વખતે બદલવો પડે છે.", en: "Create, disable and reset officer accounts. A new officer gets a temporary password, which must be changed at first sign-in." },
  ao_new: { gu: "નવું અધિકારી ખાતું", en: "New officer account" },
  ao_nameGu: { gu: "નામ (ગુજરાતીમાં)", en: "Name (in Gujarati)" },
  ao_nameEn: { gu: "નામ (અંગ્રેજીમાં, વૈકલ્પિક)", en: "Name (in English, optional)" },
  ao_email: { gu: "સરકારી ઈમેલ", en: "Official email" },
  ao_mobile: { gu: "મોબાઇલ (વૈકલ્પિક, SMS ચેતવણી માટે)", en: "Mobile (optional, for SMS alerts)" },
  ao_role: { gu: "ભૂમિકા", en: "Role" },
  ao_level: { gu: "કાર્યક્ષેત્ર", en: "Works at" },
  ao_district: { gu: "જિલ્લો", en: "District" },
  ao_taluka: { gu: "તાલુકો", en: "Taluka" },
  ao_gp: { gu: "ગ્રામ પંચાયત", en: "Gram Panchayat" },
  ao_branch: { gu: "શાખા", en: "Branch" },
  ao_choose: { gu: "પસંદ કરો…", en: "Choose…" },
  ao_sample: { gu: "નમૂના", en: "sample" },
  ao_create: { gu: "ખાતું બનાવો", en: "Create account" },
  ao_creating: { gu: "બને છે…", en: "Creating…" },
  ao_tempTitle: { gu: "કામચલાઉ પાસવર્ડ - હમણાં જ નોંધી લો", en: "Temporary password - note it now" },
  ao_tempHelp: { gu: "આ પાસવર્ડ ફરી દેખાશે નહીં. અધિકારીને રૂબરૂ અથવા ફોન પર આપો; પહેલા પ્રવેશ વખતે તેમણે નવો પાસવર્ડ રાખવો પડશે.", en: "It will not be shown again. Give it to the officer in person or by phone; they must set their own at first sign-in." },
  ao_copy: { gu: "નકલ કરો", en: "Copy" },
  ao_copied: { gu: "નકલ થઈ", en: "Copied" },
  ao_list: { gu: "બધાં ખાતાં", en: "All accounts" },
  ao_colOfficer: { gu: "અધિકારી", en: "Officer" },
  ao_colArea: { gu: "વિસ્તાર / શાખા", en: "Area / branch" },
  ao_colState: { gu: "સ્થિતિ", en: "State" },
  ao_colActions: { gu: "ક્રિયા", en: "Actions" },
  ao_active: { gu: "ચાલુ", en: "Active" },
  ao_disabled: { gu: "બંધ", en: "Disabled" },
  ao_locked: { gu: "તાળું", en: "Locked" },
  ao_mustChange: { gu: "પાસવર્ડ બદલવાનો બાકી", en: "Password change pending" },
  ao_disable: { gu: "બંધ કરો", en: "Disable" },
  ao_enable: { gu: "ચાલુ કરો", en: "Enable" },
  ao_reset: { gu: "પાસવર્ડ ફરી સેટ", en: "Reset password" },
  ao_unlock: { gu: "તાળું ખોલો", en: "Unlock" },
  ao_confirmDisable: { gu: "આ ખાતું બંધ કરવું છે? અધિકારી પ્રવેશ નહીં કરી શકે.", en: "Disable this account? The officer will not be able to sign in." },
  ao_confirmReset: { gu: "નવો કામચલાઉ પાસવર્ડ બનાવવો છે? જૂનો પાસવર્ડ કામ નહીં કરે.", en: "Make a new temporary password? The old one stops working." },
  cp_title: { gu: "નવો પાસવર્ડ રાખો", en: "Set your own password" },
  cp_intro: { gu: "તમે કામચલાઉ પાસવર્ડથી પ્રવેશ કર્યો છે. આગળ વધતાં પહેલાં તમારો પોતાનો પાસવર્ડ રાખો.", en: "You signed in with a temporary password. Set your own before you continue." },
  cp_current: { gu: "હાલનો (કામચલાઉ) પાસવર્ડ", en: "Current (temporary) password" },
  cp_new: { gu: "નવો પાસવર્ડ", en: "New password" },
  cp_new2: { gu: "નવો પાસવર્ડ ફરી લખો", en: "New password again" },
  cp_rule: { gu: "ઓછામાં ઓછા 8 અક્ષર, જેમાં એક અક્ષર અને એક આંકડો હોય", en: "At least 8 characters, with a letter and a number" },
  cp_mismatch: { gu: "બંને નવા પાસવર્ડ સરખા નથી", en: "The two new passwords are not the same" },
  cp_save: { gu: "પાસવર્ડ બદલો", en: "Change password" },
  cp_saving: { gu: "બદલાય છે…", en: "Changing…" },

  // nav
  navQueue: { gu: "મારી કતાર", en: "My queue" },
  navOperator: { gu: "ઓપરેટર કન્સોલ", en: "Operator console" },
  navDashboard: { gu: "ડેશબોર્ડ", en: "Dashboard" },

  // demo panel: SMS and push log (Step 8)
  demoLog: { gu: "SMS અને પુશ લોગ", en: "SMS & push log" },
  demoLogEmpty: { gu: "હજી કોઈ સંદેશ નથી", en: "No messages yet" },
  demoLogWide: { gu: "મોટું કરો", en: "Wider" },
  demoLogNarrow: { gu: "નાનું કરો", en: "Narrower" },
  demoLogSegments: { gu: "ભાગ", en: "part(s)" },

  // DDO dashboard
  dashTitle: { gu: "જિલ્લા ડેશબોર્ડ", en: "District dashboard" },
  dashPeriod: { gu: "સમયગાળો", en: "Period" },
  dashLast7: { gu: "છેલ્લા 7 દિવસ", en: "Last 7 days" },
  dashLast30: { gu: "છેલ્લા 30 દિવસ", en: "Last 30 days" },
  dashLast60: { gu: "છેલ્લા 60 દિવસ", en: "Last 60 days" },
  dashLast90: { gu: "છેલ્લા 90 દિવસ", en: "Last 90 days" },
  dashCustom: { gu: "તારીખ પસંદ કરો", en: "Custom dates" },
  dashFrom: { gu: "થી", en: "From" },
  dashTo: { gu: "સુધી", en: "To" },
  dashTaluka: { gu: "તાલુકો", en: "Taluka" },
  dashBranch: { gu: "શાખા", en: "Branch" },
  dashCategory: { gu: "વિષય", en: "Category" },
  dashAllTalukas: { gu: "બધા તાલુકા", en: "All talukas" },
  dashAllBranches: { gu: "બધી શાખા", en: "All branches" },
  dashAllCategories: { gu: "બધા વિષય", en: "All categories" },
  dashClear: { gu: "ફિલ્ટર હટાવો", en: "Clear filters" },
  dashScoped: { gu: "તમે ફક્ત તમારા તાલુકાનો ડેટા જોઈ શકો છો", en: "You see your own taluka only" },
  dashDataAsOf: { gu: "ડેટા", en: "Data as of" },
  dashRefresh: { gu: "હમણાં તાજું કરો", en: "Refresh now" },
  dashRefreshing: { gu: "તાજું થાય છે…", en: "Refreshing…" },
  dashPdf: { gu: "સાપ્તાહિક અહેવાલ (PDF)", en: "Weekly report (PDF)" },
  dashExcel: { gu: "Excel", en: "Excel" },
  dashDownloading: { gu: "ડાઉનલોડ…", en: "Downloading…" },
  dashSampleNote: {
    gu: "નમૂના ડેટા: ગામ, અધિકારી અને SLA દિવસ DDO કચેરી પુષ્ટિ કરે ત્યાં સુધી કામચલાઉ છે.",
    en: "Sample data: villages, officers and SLA days are placeholders until the DDO office confirms them.",
  },
  dashError: { gu: "ડેશબોર્ડ લોડ ન થયું", en: "The dashboard did not load" },
  dashNone: { gu: "આ સમયગાળામાં કોઈ નથી", en: "None in this period" },

  kpiWithinSla: { gu: "સમયમર્યાદામાં", en: "Within SLA" },
  kpiWithinSlaHint: {
    gu: "સમયસર નિકાલ + હજી મુદતમાં બાકી, મુદતવાળી બધી ફરિયાદોમાંથી",
    en: "Disposed on time + pending still in time, of all complaints with a deadline",
  },
  kpiDisposedOnTime: { gu: "નિકાલ સમયસર", en: "Disposed on time" },
  kpiReceived: { gu: "મળેલ", en: "Received" },
  kpiPending: { gu: "બાકી", en: "Pending" },
  kpiDisposed: { gu: "નિકાલ", en: "Disposed" },
  kpiOverdue: { gu: "મુદત વીતી", en: "Overdue now" },
  kpiAvgDays: { gu: "સરેરાશ દિવસ", en: "Avg days" },
  kpiReopened: { gu: "ફરી ખૂલી", en: "Reopened" },
  kpiSatisfied: { gu: "સંતોષ", en: "Satisfied" },
  kpiDuplicates: { gu: "નકલ", en: "Duplicates" },
  kpiP1: { gu: "P1 બાકી", en: "P1 pending" },
  kpiFeedback: { gu: "પ્રતિભાવ", en: "responses" },

  secAgeing: { gu: "બાકી કામ - સમયમર્યાદા કેટલી વપરાઈ", en: "Pending work by SLA used" },
  secMatrix: { gu: "તાલુકા × વિષય", en: "Taluka × category" },
  secMatrixHint: { gu: "મોટો આંકડો = કુલ, નાનો = બાકી, ● = મુદત વીતી", en: "Big = total, small = pending, ● = overdue" },
  secMap: { gu: "ગામ પ્રમાણે ફરિયાદો", en: "Complaints by village" },
  secMapHint: {
    gu: "વર્તુળ જેટલું મોટું અને ઘેરું તેટલી વધુ ફરિયાદ; લાલ કિનારી = મુદત વીતી. નમૂના ગામ, અંદાજિત સ્થાન. નકશા માટે ઇન્ટરનેટ જોઈએ.",
    en: "Bigger, darker circle = more complaints; red ring = overdue. Sample villages at approximate positions. Map tiles need internet.",
  },
  secPendency: { gu: "સૌથી વધુ બાકી (ખરાબથી શરૂ)", en: "Pendency, worst first" },
  secByOfficer: { gu: "અધિકારી પ્રમાણે", en: "By officer" },
  secByBranch: { gu: "શાખા પ્રમાણે", en: "By branch" },
  secHotspots: { gu: "વારંવાર આવતી સમસ્યા", en: "Recurring hotspots" },
  secHotspotsHint: { gu: "એક જ ગામમાં એક જ સમસ્યા 3 કે વધુ વખત", en: "The same problem in the same village 3+ times" },
  secAi: { gu: "AI ની કામગીરી", en: "AI health" },
  secTable: { gu: "કોષ્ટક જુઓ", en: "Show as table" },

  colOfficer: { gu: "અધિકારી", en: "Officer" },
  colBranch: { gu: "શાખા", en: "Branch" },
  colPending: { gu: "બાકી", en: "Pending" },
  colOverdue: { gu: "મુદત વીતી", en: "Overdue" },
  colDueToday: { gu: "આજે મુદત", en: "Due today" },
  colTimeUsed: { gu: "સમય વપરાયો (સરેરાશ)", en: "Time used (avg)" },
  colOldest: { gu: "સૌથી જૂની", en: "Oldest" },
  colComplaints: { gu: "ફરિયાદો", en: "Complaints" },
  colLast: { gu: "છેલ્લી", en: "Latest" },
  colBucket: { gu: "સ્થિતિ", en: "Bucket" },
  colCount: { gu: "સંખ્યા", en: "Count" },
  colTaluka: { gu: "તાલુકો", en: "Taluka" },

  aiAnalysed: { gu: "વિશ્લેષણ", en: "Analysed" },
  aiAutoRoute: { gu: "આપોઆપ સોંપણી", en: "Auto-routed" },
  aiAutoRouteHint: { gu: "વિશ્વાસ ≥ 0.75, માણસ વગર", en: "Confidence ≥ 0.75, no human step" },
  aiConfidence: { gu: "સરેરાશ વિશ્વાસ", en: "Avg confidence" },
  aiTriage: { gu: "ચકાસણી બાકી", en: "In triage" },
  aiSafety: { gu: "સલામતી નિયમથી P1", en: "Safety rule → P1" },
  aiEngines: { gu: "કોણે વર્ગીકરણ કર્યું", en: "Who classified" },
  aiService: { gu: "AI સેવા હમણાં", en: "AI service now" },
  aiServiceDown: { gu: "AI સેવા જવાબ આપતી નથી - ઓપરેટર જાતે વર્ગીકરણ કરે છે", en: "AI service not answering - operators classify by hand" },
  aiLive: { gu: "ચાલુ", en: "Live" },
  aiFallback: { gu: "બેકઅપ", en: "Fallback" },
  eng_rules: { gu: "કીવર્ડ નિયમો", en: "Keyword rules" },
  eng_llm: { gu: "LLM", en: "LLM" },
  eng_manual: { gu: "ઓપરેટર", en: "Operator" },
  eng_unavailable: { gu: "AI બંધ હતું", en: "AI was down" },
  eng_other: { gu: "અન્ય", en: "Other" },

  // citizen app (Step 7)
  c_title: { gu: "ફરિયાદ સેતુ", en: "Fariyad Setu" },
  c_tagline: { gu: "તમારી ફરિયાદ - સીધી સાચા અધિકારી સુધી", en: "Your complaint - straight to the right officer" },
  c_mobile: { gu: "તમારો મોબાઇલ નંબર", en: "Your mobile number" },
  c_sendOtp: { gu: "OTP મોકલો", en: "Send OTP" },
  c_otp: { gu: "SMS માં આવેલો 6 આંકડાનો કોડ", en: "The 6-digit code from the SMS" },
  c_verify: { gu: "આગળ વધો", en: "Continue" },
  c_demoOtp: { gu: "ડેમો: કોડ હંમેશા", en: "Demo: the code is always" },
  c_changeNumber: { gu: "નંબર બદલો", en: "Change number" },
  c_resendIn: { gu: "ફરી મોકલો", en: "Resend in" },
  c_resend: { gu: "કોડ ફરી મોકલો", en: "Send the code again" },
  c_seconds: { gu: "સેકન્ડ", en: "s" },
  c_privacy: { gu: "તમારો નંબર ફક્ત તમને જવાબ આપવા માટે વપરાશે. અધિકારીઓને છેલ્લા 4 આંકડા જ દેખાય છે.", en: "Your number is used only to reply to you. Officers see only its last 4 digits." },
  c_tabNew: { gu: "નવી ફરિયાદ", en: "New complaint" },
  c_tabMine: { gu: "મારી ફરિયાદો", en: "My complaints" },
  c_pickVillage: { gu: "પહેલાં તમારું ગામ પસંદ કરો", en: "First, choose your village" },
  c_pickTaluka: { gu: "તાલુકો", en: "Taluka" },
  c_changeVillage: { gu: "ગામ બદલો", en: "Change village" },
  c_village: { gu: "ગામ", en: "Village" },
  c_hello: { gu: "નમસ્તે! તમારી ફરિયાદ બોલો અથવા લખો.", en: "Hello! Speak or write your complaint." },
  c_holdToTalk: { gu: "દબાવી રાખો અને બોલો", en: "Hold and speak" },
  c_tapToStop: { gu: "રોકવા દબાવો", en: "Tap to stop" },
  c_recording: { gu: "રેકોર્ડ થાય છે…", en: "Recording…" },
  c_typeHere: { gu: "અહીં લખો…", en: "Type here…" },
  c_send: { gu: "મોકલો", en: "Send" },
  c_listening: { gu: "સાંભળું છું…", en: "Listening…" },
  c_understanding: { gu: "સમજું છું…", en: "Understanding…" },
  c_iHeard: { gu: "મેં આ સાંભળ્યું:", en: "I heard:" },
  c_demoTranscript: { gu: "ડેમો: વાણી ઓળખ ચાલુ નથી - નમૂનાનું લખાણ બતાવ્યું છે, તમારો અવાજ સાંભળ્યો નથી.", en: "Demo: speech recognition is off - a sample transcript is shown; your voice was not listened to." },
  c_detected: { gu: "વિષય:", en: "Subject:" },
  c_notSure: { gu: "વિષય નક્કી ન થયો - અધિકારી જોઈને યોગ્ય શાખાને મોકલશે.", en: "Subject unclear - an officer will check it and send it to the right branch." },
  c_urgent: { gu: "તાત્કાલિક", en: "Urgent" },
  c_correct: { gu: "✅ સાચું", en: "✅ Correct" },
  c_askPerson: { gu: "🙋 વિષય ખોટો - અધિકારીને મોકલો", en: "🙋 Wrong subject - send to an officer" },
  c_again: { gu: "✏️ ફરી બોલો", en: "✏️ Say again" },
  c_readAloud: { gu: "🔊 સાંભળો", en: "🔊 Listen" },
  c_addExtras: { gu: "ફોટો કે સ્થાન ઉમેરવું હોય તો ઉમેરો, પછી મોકલો.", en: "Add a photo or your location if you like, then send." },
  c_photo: { gu: "📷 ફોટો", en: "📷 Photo" },
  c_location: { gu: "📍 સ્થાન", en: "📍 Location" },
  c_locationAdded: { gu: "📍 સ્થાન ઉમેર્યું", en: "📍 Location added" },
  c_locationFailed: { gu: "સ્થાન ન મળ્યું - તેના વગર પણ ફરિયાદ થઈ શકે છે.", en: "Could not get the location - you can send without it." },
  c_photoAdded: { gu: "📷 ફોટો ઉમેર્યો", en: "📷 Photo added" },
  c_submit: { gu: "ફરિયાદ મોકલો", en: "Send complaint" },
  c_sending: { gu: "મોકલું છું…", en: "Sending…" },
  c_queued: { gu: "નેટ નથી. ફરિયાદ ફોનમાં સાચવી છે - નેટ આવતાં જ આપોઆપ મોકલાશે.", en: "No connection. The complaint is saved on this phone and will be sent automatically when you are back online." },
  c_queuedTitle: { gu: "મોકલવાની બાકી", en: "Waiting to send" },
  c_queuedFailed: { gu: "મોકલી ન શકાઈ", en: "Could not be sent" },
  c_sentFromQueue: { gu: "સાચવેલી ફરિયાદ મોકલાઈ ગઈ", en: "A saved complaint was sent" },
  c_offlineBanner: { gu: "તમે ઓફલાઇન છો - ફરિયાદ સાચવીને પછી મોકલાશે", en: "You are offline - complaints are saved and sent later" },
  c_openTicket: { gu: "ફરિયાદ ખોલો", en: "Open complaint" },
  c_newOne: { gu: "બીજી ફરિયાદ", en: "Another complaint" },
  c_noMic: { gu: "આ ફોન/બ્રાઉઝરમાં માઇક ચાલુ નથી (HTTPS જરૂરી). લખીને ફરિયાદ કરો.", en: "The microphone is not available here (needs HTTPS). Please type the complaint." },
  c_micDenied: { gu: "માઇકની પરવાનગી મળી નથી. ફોનના સેટિંગમાં પરવાનગી આપો અથવા લખો.", en: "Microphone permission was refused. Allow it in the phone settings, or type." },
  c_tooShort: { gu: "રેકોર્ડિંગ બહુ ટૂંકું છે - બટન દબાવી રાખીને બોલો.", en: "The recording is too short - hold the button while you speak." },
  c_maxLength: { gu: "વધુમાં વધુ 2 મિનિટ", en: "2 minutes at most" },
  c_noComplaints: { gu: "હજી કોઈ ફરિયાદ નથી", en: "No complaints yet" },
  c_due: { gu: "નિકાલની છેલ્લી તારીખ", en: "Due by" },
  c_branch: { gu: "શાખા", en: "Branch" },
  c_reply: { gu: "જવાબ આપો", en: "Reply" },
  c_officerAsks: { gu: "અધિકારી માહિતી માગે છે - નીચે જવાબ આપો", en: "The officer needs more information - reply below" },
  c_feedbackAsk: { gu: "કામ થયું? તમારો અભિપ્રાય આપો", en: "Was the work done? Tell us" },
  c_yesDone: { gu: "👍 હા, થયું", en: "👍 Yes, done" },
  c_notDone: { gu: "👎 ના, થયું નથી", en: "👎 No, not done" },
  c_thanksYes: { gu: "તમે 👍 આપ્યો", en: "You gave 👍" },
  c_thanksNo: { gu: "તમે 👎 આપ્યો - ફરિયાદ ફરી ખોલવામાં આવી", en: "You gave 👎 - the complaint was reopened" },
  c_timeline: { gu: "બધી કાર્યવાહી", en: "Full history" },
  c_publicStatus: { gu: "જાહેર સ્થિતિ પાનું", en: "Public status page" },
  c_duplicateOf: { gu: "આ જ વિષયની ફરિયાદ સાથે જોડાઈ", en: "Linked to the same complaint" },
  c_back: { gu: "← પાછા", en: "← Back" },
  c_install: { gu: "📲 એપ ફોનમાં ઉમેરો", en: "📲 Add the app to your phone" },
  c_pushAsk: { gu: "ફરિયાદની દરેક પ્રગતિની સૂચના ફોન પર મેળવો - એપ બંધ હોય ત્યારે પણ.", en: "Get a notification for every step of your complaint - even when the app is closed." },
  c_pushOn: { gu: "🔔 સૂચનાઓ ચાલુ કરો", en: "🔔 Turn on notifications" },
  c_pushEnabled: { gu: "🔔 સૂચનાઓ ચાલુ છે", en: "🔔 Notifications are on" },
  c_pushDenied: { gu: "સૂચનાઓ બંધ છે. ચાલુ કરવા: Chrome ⋮ → સેટિંગ → સાઇટ સેટિંગ → સૂચનાઓ. SMS તો આવશે જ.", en: "Notifications are blocked. To allow: Chrome ⋮ → Settings → Site settings → Notifications. You will still get SMS." },
  tq_citizenFlag: { gu: "🙋 નાગરિકે કહ્યું: AI નો વિષય ખોટો છે - વાંચીને સાચો વિભાગ પસંદ કરો", en: "🙋 The citizen says the AI's subject is wrong - read it and pick the right branch" },
  c_pushFailed: { gu: "સૂચનાઓ ચાલુ ન થઈ (ફોનની push સેવાએ જવાબ ન આપ્યો). ઇન્ટરનેટ તપાસી ફરી પ્રયત્ન કરો. SMS તો આવશે જ.", en: "Notifications could not be turned on (the phone's push service did not answer). Check the internet and try again. You will still get SMS." },
  c_pushLater: { gu: "પછી", en: "Later" },
  c_pushIphone: { gu: "iPhone પર: પહેલાં Share → Add to Home Screen, પછી ત્યાંથી એપ ખોલો.", en: "On iPhone: first Share → Add to Home Screen, then open the app from there." },
  c_writeReply: { gu: "જવાબ લખો…", en: "Write a reply…" },
  c_you: { gu: "તમે", en: "You" },
  c_bot: { gu: "ફરિયાદ સેતુ", en: "Fariyad Setu" },
  c_error: { gu: "કંઈક ખોટું થયું", en: "Something went wrong" },

  // system health page (Step 10)
  h_title: { gu: "સિસ્ટમ સ્થિતિ", en: "System status" },
  h_intro: { gu: "દરેક ભાગ ચાલુ છે કે બેકઅપ પર - દર 15 સેકન્ડે તાજું થાય છે.", en: "Each part: live, or running on its fallback. Refreshes every 15 seconds." },
  h_live: { gu: "ચાલુ", en: "Live" },
  h_fallback: { gu: "બેકઅપ", en: "Fallback" },
  h_down: { gu: "બંધ", en: "Down" },
  h_off: { gu: "બંધ રાખેલ", en: "Off" },
  h_unreachable: { gu: "API જવાબ આપતી નથી", en: "The API is not answering" },
  h_checked: { gu: "તપાસ્યું", en: "Checked" },
  h_api: { gu: "API", en: "API" },
  h_db: { gu: "ડેટાબેઝ", en: "Database" },
  h_ai: { gu: "AI સેવા", en: "AI service" },
  h_llm: { gu: "વર્ગીકરણ (LLM)", en: "Classifier (LLM)" },
  h_asr: { gu: "વાણી ઓળખ (ASR)", en: "Speech recognition (ASR)" },
  h_dup: { gu: "નકલ ઓળખ", en: "Duplicate detection" },
  h_ocr: { gu: "સ્કેન વાંચન (OCR)", en: "Scan reading (OCR)" },
  h_chat: { gu: "નાગરિક ચેટ", en: "Citizen chat" },
  h_push: { gu: "પુશ સૂચના", en: "Push notifications" },
  h_sms: { gu: "SMS", en: "SMS" },
  h_otp: { gu: "OTP પ્રવેશ", en: "OTP sign-in" },
  h_jobs: { gu: "સમયબદ્ધ કામ", en: "Scheduled jobs" },
  h_demo: { gu: "ડેમો મોડ ચાલુ: નિશ્ચિત OTP અને ડેમો નિયંત્રણ. જાહેરમાં વાપરતા પહેલાં બંધ કરો.", en: "Demo mode is on: fixed OTP and demo controls. Turn it off before any real use." },

  // public status page
  s_title: { gu: "ફરિયાદની સ્થિતિ", en: "Complaint status" },
  s_enterNo: { gu: "ફરિયાદ નંબર લખો", en: "Enter the complaint number" },
  s_find: { gu: "જુઓ", en: "Check" },
  s_notFound: { gu: "આ નંબરની ફરિયાદ મળી નથી", en: "No complaint with this number" },
  s_noPersonal: { gu: "આ પાના પર કોઈ વ્યક્તિગત માહિતી બતાવાતી નથી.", en: "This page shows no personal information." },
  s_filed: { gu: "નોંધાઈ", en: "Filed" },
  s_resolved: { gu: "નિકાલ", en: "Resolved" },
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
