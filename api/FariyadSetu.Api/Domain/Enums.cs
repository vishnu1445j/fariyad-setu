namespace FariyadSetu.Api.Domain;

/// <summary>Levels in the jurisdiction tree: District > Taluka > Gram Panchayat > Village.</summary>
public enum JurisdictionLevel
{
    District,
    Taluka,
    GramPanchayat,
    Village
}

/// <summary>
/// Where a routing rule sends a complaint. External means another organisation entirely
/// (the electricity company, for example) - we still track it, but we do not own the work.
/// </summary>
public enum RoutingLevel
{
    GramPanchayat,
    Taluka,
    District,
    External
}

public enum OfficerRole
{
    Operator,
    Talati,
    BranchOfficer,
    Tdo,
    Ddo,
    Admin,
    ExternalContact
}

/// <summary>P1 અતિ તાકીદ, P2 તાકીદ, P3 સામાન્ય.</summary>
public enum Priority
{
    P1,
    P2,
    P3
}

/// <summary>
/// The only statuses a ticket may hold. Which transitions are legal is decided by
/// <see cref="Services.StatusMachine"/>, not by whoever happens to be calling.
/// </summary>
public enum TicketStatus
{
    New,
    Triage,
    Assigned,
    InProgress,
    WaitingForCitizen,
    Resolved,
    Closed,
    Reopened,
    Forwarded
}

/// <summary>How the complaint reached us.</summary>
public enum TicketChannel
{
    CitizenApp,
    Operator,
    Paper,
    Phone,
    Swagat,
    Import
}

/// <summary>
/// Every row in ticket_event is one of these. The table is append-only: it is the audit
/// trail an officer or the DDO can be shown, so nothing in it is ever updated or deleted.
/// </summary>
public enum TicketEventType
{
    Created,
    Classified,
    Routed,
    Assigned,
    Rerouted,
    StatusChanged,
    RemarkAdded,
    InfoRequested,
    CitizenReplied,
    Forwarded,
    Resolved,
    Closed,
    Reopened,
    Escalated,
    DuplicateLinked,
    FeedbackReceived,
    NotificationSent
}

/// <summary>Who caused an event - shown in the timeline.</summary>
public enum ActorKind
{
    System,
    Officer,
    Citizen
}

public enum AttachmentKind
{
    Audio,
    Photo,
    Scan,
    ProofPhoto,
    Document
}

public enum NotificationChannel
{
    Chat,
    Push,
    Sms
}

public enum NotificationStatus
{
    Pending,
    Sent,
    Failed,
    Skipped
}

public enum ChatDirection
{
    Inbound,
    Outbound
}

public enum ChatMessageKind
{
    Text,
    Audio,
    Image,
    System
}
