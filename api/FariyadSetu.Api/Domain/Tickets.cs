namespace FariyadSetu.Api.Domain;

/// <summary>
/// A person who filed a complaint. The mobile number is encrypted at rest and only ever
/// leaves the API masked to its last 4 digits.
/// </summary>
public class Citizen
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? NameGu { get; set; }

    public byte[] MobileEnc { get; set; } = Array.Empty<byte>();
    public string MobileLast4 { get; set; } = "";

    /// <summary>Keyed HMAC, unique - this is how we find a returning citizen without decrypting.</summary>
    public byte[] MobileHash { get; set; } = Array.Empty<byte>();

    public string PreferredLanguage { get; set; } = "gu";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>The citizen's own village, chosen at sign-up (team build spec): the new-complaint screen starts there.</summary>
    public Guid? HomeVillageId { get; set; }
    public Jurisdiction? HomeVillage { get; set; }

    /// <summary>
    /// When this person last proved the number is theirs with an OTP (citizen app). Null for a
    /// number an operator typed in. Real SMS (android_gateway) only ever go to verified numbers,
    /// so a typo at the counter never texts a stranger.
    /// </summary>
    public DateTimeOffset? MobileVerifiedAt { get; set; }
}

public class Ticket
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>BTD-YY-NNNNN, e.g. BTD-26-00412.</summary>
    public string TicketNo { get; set; } = "";

    public Guid CitizenId { get; set; }
    public Citizen Citizen { get; set; } = null!;

    public TicketChannel Channel { get; set; }

    /// <summary>Exactly what the citizen said or wrote, untouched.</summary>
    public string TextOriginal { get; set; } = "";

    /// <summary>The Gujarati version - same as TextOriginal unless it arrived Romanised.</summary>
    public string? TextGu { get; set; }

    public string? SummaryGu { get; set; }
    public string? SummaryEn { get; set; }

    public Guid? VillageId { get; set; }
    public Jurisdiction? Village { get; set; }

    public Guid? SubCategoryId { get; set; }
    public SubCategory? SubCategory { get; set; }

    public Priority Priority { get; set; } = Priority.P3;
    public TicketStatus Status { get; set; } = TicketStatus.New;

    public Guid? AssignedOfficerId { get; set; }
    public Officer? AssignedOfficer { get; set; }

    /// <summary>Kept alongside the officer so the queue can be filtered by branch without a join.</summary>
    public Guid? AssignedBranchId { get; set; }
    public Branch? AssignedBranch { get; set; }

    /// <summary>The jurisdiction the work belongs to - the GP, taluka or district the rule chose.</summary>
    public Guid? AssignedJurisdictionId { get; set; }
    public Jurisdiction? AssignedJurisdiction { get; set; }

    public RoutingLevel? RoutingLevel { get; set; }

    /// <summary>Copied from the routing rule when the ticket was routed, so later rule edits do not move old deadlines.</summary>
    public int? SlaDays { get; set; }

    /// <summary>
    /// When the current SLA run began. Normally the moment the complaint was filed; a reopened
    /// ticket gets a fresh run with the same number of days, so this moves forward then.
    /// </summary>
    public DateTimeOffset? SlaStartedAt { get; set; }

    public DateTimeOffset? DueAt { get; set; }

    /// <summary>
    /// When the escalation job should next look at this ticket - the moment its next rung of
    /// the ladder comes due. Null when nothing is pending: finished, paused, or already at L2.
    /// </summary>
    public DateTimeOffset? NextCheckAt { get; set; }

    /// <summary>Which rungs of the escalation ladder have already fired in this SLA run.</summary>
    public SlaStage SlaStage { get; set; } = SlaStage.None;

    /// <summary>0 = on time, 1 = breached and with the TDO, 2 = breached by 3 working days and with the DDO.</summary>
    public int EscalationLevel { get; set; }

    /// <summary>Set while we wait for the citizen. The clock does not run while this has a value.</summary>
    public DateTimeOffset? PausedAt { get; set; }

    /// <summary>Total time the clock has spent paused, for reporting how much delay was not the office's.</summary>
    public long PausedSeconds { get; set; }
    public int ReopenCount { get; set; }

    /// <summary>An officer may re-route once; the second re-route goes to the TDO instead.</summary>
    public int RerouteCount { get; set; }

    public Guid? DuplicateOfId { get; set; }
    public Ticket? DuplicateOf { get; set; }

    /// <summary>
    /// The citizen tapped "🙋 the subject is wrong - send to a person" in the app: the AI's
    /// subject is ignored and an operator reads the complaint and picks the right branch
    /// (triage queue), however confident the AI was.
    /// </summary>
    public bool CitizenAskedReview { get; set; }

    public string? SwagatRef { get; set; }

    /// <summary>Where the citizen's phone was when they filed - only if they chose to share it.</summary>
    public double? GpsLat { get; set; }
    public double? GpsLng { get; set; }
    public double? GpsAccuracyM { get; set; }

    /// <summary>
    /// An id the citizen app makes up for each complaint before sending it. A complaint sent
    /// again from the offline queue (because the first answer never arrived) carries the same
    /// id, so it is recognised instead of being filed twice. Unique per citizen.
    /// </summary>
    public string? ClientRef { get; set; }

    public string? ResolutionRemark { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }

    public List<TicketEvent> Events { get; set; } = new();
    public List<Attachment> Attachments { get; set; } = new();
}

/// <summary>
/// Append-only audit trail. Rows are never updated or deleted - the citizen timeline, the
/// officer history and the escalation record are all just projections of this table.
/// </summary>
public class TicketEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    public TicketEventType Type { get; set; }
    public TicketStatus? FromStatus { get; set; }
    public TicketStatus? ToStatus { get; set; }

    public ActorKind ActorKind { get; set; } = ActorKind.System;
    public Guid? ActorOfficerId { get; set; }
    public Officer? ActorOfficer { get; set; }

    /// <summary>Human-readable, Gujarati where a citizen will see it.</summary>
    public string? Note { get; set; }

    /// <summary>Anything structured worth keeping, as JSON. Never personal data.</summary>
    public string? DataJson { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Attachment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    public AttachmentKind Kind { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string StoragePath { get; set; } = "";
    public long SizeBytes { get; set; }

    public Guid? UploadedByOfficerId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>What the AI service said about a ticket, kept for accuracy measurement (CLAUDE.md section 11).</summary>
public class AiPrediction
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    /// <summary>Which prompt and model produced this, so numbers can be compared across versions.</summary>
    public string ModelVersion { get; set; } = "";

    /// <summary>gemini, azure_openai, rules - whichever actually answered.</summary>
    public string Engine { get; set; } = "";

    public string? CategoryCode { get; set; }
    public string? SubCategoryCode { get; set; }
    public Priority? Priority { get; set; }

    /// <summary>0..1. Below 0.75 the ticket goes to the operator triage queue instead of being routed.</summary>
    public double Confidence { get; set; }

    public string? VillageCandidatesJson { get; set; }
    public string? EntitiesJson { get; set; }
    public string? SummaryGu { get; set; }
    public string? SummaryEn { get; set; }
    public string? RawJson { get; set; }

    /// <summary>Set when a safety word forced the priority regardless of what the model said.</summary>
    public string? SafetyOverrideCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Sentence embedding for duplicate detection. Stored as real[] - this project has no
/// pgvector, so the cosine comparison happens in the AI service over a short SQL-filtered
/// candidate list (same village + sub-category + last 30 days).
/// </summary>
public class TicketEmbedding
{
    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    public float[] Embedding { get; set; } = Array.Empty<float>();
    public string Model { get; set; } = "";
    public int Dimensions { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Feedback
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid TicketId { get; set; }
    public Ticket Ticket { get; set; } = null!;

    public Guid CitizenId { get; set; }
    public Citizen Citizen { get; set; } = null!;

    /// <summary>The citizen tapped 👍 or 👎. A 👎 within the reopen window reopens the ticket.</summary>
    public bool IsSatisfied { get; set; }

    /// <summary>1-5 where a star rating is collected; null for a plain thumbs up or down.</summary>
    public int? Rating { get; set; }

    public string? Comment { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>One bubble in the citizen chat screen (Step 7).</summary>
public class ChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? TicketId { get; set; }
    public Ticket? Ticket { get; set; }

    public Guid CitizenId { get; set; }
    public Citizen Citizen { get; set; } = null!;

    public ChatDirection Direction { get; set; }
    public ChatMessageKind Kind { get; set; } = ChatMessageKind.Text;

    public string? BodyGu { get; set; }
    public string? BodyEn { get; set; }

    public Guid? AttachmentId { get; set; }

    /// <summary>Which entry in data/templates.json produced this, when it was generated.</summary>
    public string? TemplateKey { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Every message we tried to send, and whether it got there (Step 8).</summary>
public class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? TicketId { get; set; }
    public Ticket? Ticket { get; set; }

    public Guid? CitizenId { get; set; }
    public Guid? OfficerId { get; set; }

    public NotificationChannel Channel { get; set; }
    public string TemplateKey { get; set; } = "";
    public string? BodyGu { get; set; }
    public string? BodyEn { get; set; }

    /// <summary>Masked - last 4 digits only. The full number is never written to this table.</summary>
    public string? ToMasked { get; set; }

    public NotificationStatus Status { get; set; } = NotificationStatus.Pending;

    /// <summary>
    /// Who carried it: "chat", "webpush", "log", "android_gateway", or "log (not sent: ...)"
    /// when a real SMS was deliberately held back. Shown in the demo panel.
    /// </summary>
    public string? Provider { get; set; }

    /// <summary>For a push row, the push_subscription id; for an SMS, the gateway's message id.</summary>
    public string? ProviderRef { get; set; }

    public int Attempt { get; set; }
    public string? Error { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
}

/// <summary>A browser Web Push subscription belonging to a citizen (Step 8).</summary>
public class PushSubscription
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid CitizenId { get; set; }
    public Citizen Citizen { get; set; } = null!;

    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";

    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastUsedAt { get; set; }
}
