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

/// <summary>
/// How far up the escalation ladder (CLAUDE.md section 4) a ticket has climbed. Each rung
/// fires exactly once per SLA run; a reopened ticket starts again from None.
/// </summary>
public enum SlaStage
{
    /// <summary>Less than half the time used. Green.</summary>
    None,

    /// <summary>50% used - the assigned officer has been reminded. Still green.</summary>
    Reminder50,

    /// <summary>80% used - officer and branch head warned. Amber.</summary>
    Warning80,

    /// <summary>Deadline passed - escalation L1, the TDO has been told. Red.</summary>
    BreachedL1,

    /// <summary>Deadline passed by 3 working days - escalation L2, the DDO has been told. Red.</summary>
    BreachedL2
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

    /// <summary>50% of the SLA used - reminder to the assigned officer.</summary>
    SlaReminder,

    /// <summary>80% of the SLA used - warning to the officer and the branch head.</summary>
    SlaWarning,

    /// <summary>Deadline breached (L1, TDO) or breached by 3 working days (L2, DDO).</summary>
    Escalated,

    /// <summary>The SLA clock stopped because we are waiting for the citizen.</summary>
    ClockPaused,

    /// <summary>The citizen replied and the clock is running again.</summary>
    ClockResumed,

    DuplicateLinked,

    /// <summary>A file was added: a voice note, a scan, a photo, or the officer's proof of work.</summary>
    AttachmentAdded,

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
