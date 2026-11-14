// What the API sends, as TypeScript. Mirrors api/FariyadSetu.Api/Dtos/Dtos.cs - keep the two
// in step. Mobile numbers only ever arrive masked ("XXXXXX3210").

export type TicketStatus =
  | "New" | "Triage" | "Assigned" | "InProgress" | "WaitingForCitizen"
  | "Resolved" | "Closed" | "Reopened" | "Forwarded";

export type Priority = "P1" | "P2" | "P3";
export type DueState = "green" | "amber" | "red" | "paused" | "done" | "none";
export type SlaStage = "None" | "Reminder50" | "Warning80" | "BreachedL1" | "BreachedL2";

export interface Officer {
  id: string;
  code: string;
  nameGu: string;
  nameEn: string;
  role: "Operator" | "Talati" | "BranchOfficer" | "Tdo" | "Ddo" | "Admin" | "ExternalContact";
  designationGu: string | null;
  branchCode: string | null;
  branchNameGu: string | null;
  jurisdictionCode: string;
  jurisdictionNameGu: string;
  jurisdictionLevel: string;
  mobileMasked: string;
  /** True while the officer holds a temporary password from the DDO: only /change-password works. */
  mustChangePassword?: boolean;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  officer: Officer;
}

export interface Labels {
  categoryCode: string | null;
  categoryNameEn: string | null;
  subCategoryNameEn: string | null;
  villageNameEn: string | null;
  branchNameEn: string | null;
  assignedOfficerNameEn: string | null;
}

export interface Suggestion {
  subCategoryCode: string;
  nameGu: string;
  confidence: number;
}

export interface TicketListItem {
  id: string;
  ticketNo: string;
  status: TicketStatus;
  priority: Priority;
  categoryNameGu: string | null;
  subCategoryNameGu: string | null;
  villageNameGu: string | null;
  branchNameGu: string | null;
  createdAt: string;
  dueAt: string | null;
  dueState: DueState;
  escalationLevel: number;
  isDuplicate: boolean;
  citizenMobileMasked: string;
  slaStage: SlaStage;
  percentUsed: number;
  labels: Labels;
  suggestions?: Suggestion[] | null;
  /** The citizen tapped "🙋 wrong subject - send to an officer". */
  citizenAskedReview?: boolean;
}

export interface TicketEvent {
  type: string;
  fromStatus: TicketStatus | null;
  toStatus: TicketStatus | null;
  actorKind: "System" | "Officer" | "Citizen";
  actorNameGu: string | null;
  note: string | null;
  createdAt: string;
}

export interface Attachment {
  id: string;
  kind: "Audio" | "Photo" | "Scan" | "ProofPhoto" | "Document";
  fileName: string;
  contentType: string;
  sizeBytes: number;
  createdAt: string;
}

export interface AiPrediction {
  engine: string;
  modelVersion: string;
  subCategoryCode: string | null;
  confidence: number;
  safetyOverrideCode: string | null;
  suggestions: Suggestion[];
}

export interface TicketDetail {
  id: string;
  ticketNo: string;
  status: TicketStatus;
  priority: Priority;
  channel: string;
  textOriginal: string;
  summaryGu: string | null;
  summaryEn: string | null;
  categoryNameGu: string | null;
  subCategoryCode: string | null;
  subCategoryNameGu: string | null;
  villageNameGu: string | null;
  villageCode: string | null;
  /** Where the citizen's phone was when they filed - only if they shared it (Step 7). */
  location?: { lat: number; lng: number; accuracyM: number | null } | null;
  branchNameGu: string | null;
  assignedOfficerNameGu: string | null;
  routingLevel: string | null;
  slaDays: number | null;
  createdAt: string;
  dueAt: string | null;
  dueState: DueState;
  escalationLevel: number;
  reopenCount: number;
  rerouteCount: number;
  duplicateOfTicketNo: string | null;
  resolutionRemark: string | null;
  citizenMobileMasked: string;
  slaStage: SlaStage;
  percentUsed: number;
  slaStartedAt: string | null;
  pausedAt: string | null;
  nextCheckAt: string | null;
  aiPrediction: AiPrediction | null;
  timeline: TicketEvent[];
  allowedNextStatuses: TicketStatus[];
  attachments: Attachment[];
  labels: Labels;
}

export interface SubCategory {
  code: string;
  nameGu: string;
  nameEn: string;
  categoryCode: string;
  categoryNameGu: string;
  defaultPriority: Priority;
  routingLevel: string | null;
  branchCode: string | null;
  slaDays: number | null;
}

export interface Village {
  id: string;
  code: string;
  nameGu: string;
  nameEn: string;
  gramPanchayatNameGu: string | null;
  talukaNameGu: string | null;
  isSample: boolean;
}

export interface Branch {
  code: string;
  nameGu: string;
  nameEn: string;
  levels: string;
  isExternal: boolean;
}

export interface Transcript {
  textGu: string;
  confidence: number;
  engine: string;
  isDemo: boolean;
  enginesTried: string[];
}

export interface FastForwardResult {
  ticketNo: string;
  status: TicketStatus;
  slaStage: SlaStage;
  escalationLevel: number;
  percentUsed: number;
  dueState: DueState;
  dueAt: string | null;
  nextCheckAt: string | null;
  rungsFired: string[];
  newEvents: TicketEvent[];
}

export interface AppConfig {
  demoMode: boolean;
  version: string;
}

/** GET /api/admin/officers/options - the choices on the DDO's create-officer form. */
export interface OfficerFormOptions {
  roles: { code: string; nameGu: string; nameEn: string; levels: string[]; needsBranch: boolean }[];
  jurisdictions: { code: string; level: string; nameGu: string; nameEn: string; parentCode: string | null; isSample: boolean }[];
  branches: { code: string; nameGu: string; nameEn: string; levels: string[] }[];
}

/** GET /api/admin/officers */
export interface OfficerAdminRow {
  id: string; code: string; nameGu: string; nameEn: string; role: Officer["role"];
  jurisdictionCode: string; jurisdictionNameGu: string; jurisdictionLevel: string;
  branchCode: string | null; branchNameGu: string | null; email: string | null; mobileMasked: string;
  isActive: boolean; isSample: boolean; mustChangePassword: boolean; lockedUntil: string | null;
}

export interface TicketPing {
  ticketId: string;
  ticketNo: string;
  kind: string;
  toStatus: TicketStatus | null;
  slaStage: SlaStage;
  escalationLevel: number;
  at: string;
}

// ---------------------------------------------------------------- DDO dashboard (Step 6)

export interface DashboardFilter {
  from: string; to: string;
  taluka: string | null; branch: string | null; category: string | null;
  /** A TDO only ever sees their own taluka, whatever they pick. */
  scopedToOwnTaluka: boolean;
}

export interface Kpis {
  received: number; duplicates: number; pending: number; disposed: number;
  overdueNow: number; pendingP1: number;
  withinSlaPct: number | null; disposedOnTimePct: number | null;
  avgDaysToDispose: number | null; reopenedPct: number | null;
  satisfactionPct: number | null; feedbackCount: number;
}

export interface AgeingBucket { key: string; labelGu: string; labelEn: string; count: number }
export interface Axis { code: string; nameGu: string; nameEn: string }
export interface MatrixCell { talukaCode: string; categoryCode: string; total: number; pending: number; overdue: number }

export interface HeatmapPoint {
  villageCode: string; nameGu: string; nameEn: string; talukaNameGu: string | null;
  lat: number; lng: number; total: number; pending: number; overdue: number; duplicates: number;
  topCategoryCode: string | null; isSample: boolean;
}

export interface PendencyRow {
  key: string; nameGu: string; nameEn: string;
  branchNameGu: string | null; jurisdictionNameGu: string | null;
  pending: number; overdue: number; dueToday: number; avgPercentUsed: number;
  oldestCreatedAt: string | null;
}

export interface Hotspot {
  villageCode: string; villageNameGu: string; villageNameEn: string; talukaNameGu: string | null;
  subCategoryCode: string; subCategoryNameGu: string; subCategoryNameEn: string; categoryCode: string | null;
  complaints: number; pending: number; duplicates: number; p1: number;
  firstAt: string; lastAt: string;
}

export interface AiEngineState { engine?: string; engines?: string[]; state?: string; note?: string | null }

export interface AiHealth {
  analysed: number;
  engines: { engine: string; count: number }[];
  autoRoutePct: number | null; avgConfidence: number | null;
  triageBacklog: number; safetyOverrides: number;
  /** What the AI service reports right now; null when it is not answering. */
  service: { status?: string; classifier?: AiEngineState; embeddings?: AiEngineState; asr?: AiEngineState; ocr?: AiEngineState } | null;
}

export interface Dashboard {
  filter: DashboardFilter;
  dataAsOf: string | null;
  kpis: Kpis;
  ageing: AgeingBucket[];
  matrix: { talukas: Axis[]; categories: Axis[]; cells: MatrixCell[] };
  heatmap: HeatmapPoint[];
  pendencyByOfficer: PendencyRow[];
  pendencyByBranch: PendencyRow[];
  hotspots: Hotspot[];
  ai: AiHealth;
}

export interface DashboardOptions { talukas: Axis[]; branches: Axis[]; categories: Axis[] }

/** One row of the demo panel's "SMS & push log" (GET /demo/notifications). */
export interface DemoNotification {
  id: string; createdAt: string; sentAt: string | null;
  channel: "Push" | "Sms" | "Chat"; templateKey: string;
  bodyGu: string | null; bodyEn: string | null; toMasked: string | null;
  provider: string | null; status: "Pending" | "Sent" | "Failed" | "Skipped";
  attempt: number; error: string | null; ticketNo: string | null;
  audience: "citizen" | "officer"; smsSegments: number | null;
}
