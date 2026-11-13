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

export interface TicketPing {
  ticketId: string;
  ticketNo: string;
  kind: string;
  toStatus: TicketStatus | null;
  slaStage: SlaStage;
  escalationLevel: number;
  at: string;
}
