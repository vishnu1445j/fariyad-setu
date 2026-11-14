namespace FariyadSetu.Api.Domain;

/// <summary>
/// One node of the jurisdiction tree. A ticket is attached to a Village; routing then walks
/// up the tree to find the Gram Panchayat, Taluka or District that owns the subject.
/// </summary>
public class Jurisdiction
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Stable code from the master CSV, e.g. T-BOTAD. Used by the seeder, not by users.</summary>
    public string Code { get; set; } = "";

    public JurisdictionLevel Level { get; set; }
    public string NameGu { get; set; } = "";
    public string NameEn { get; set; } = "";

    public Guid? ParentId { get; set; }
    public Jurisdiction? Parent { get; set; }
    public List<Jurisdiction> Children { get; set; } = new();

    /// <summary>Local Government Directory code. Empty until the DDO office confirms it.</summary>
    public string? LgdCode { get; set; }

    public double Lat { get; set; }
    public double Lng { get; set; }

    /// <summary>True for placeholder rows. Villages must always be true until the real LGD list arrives.</summary>
    public bool IsSample { get; set; }

    public string? Notes { get; set; }
}

/// <summary>A Panchayat branch (department). Officers belong to one branch in one jurisdiction.</summary>
public class Branch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string NameGu { get; set; } = "";
    public string NameEn { get; set; } = "";

    /// <summary>Pipe-separated levels this branch operates at, e.g. "GramPanchayat|Taluka".</summary>
    public string Levels { get; set; } = "";

    /// <summary>True for organisations outside the Panchayat system, such as the electricity company.</summary>
    public bool IsExternal { get; set; }

    public List<Officer> Officers { get; set; } = new();

    public bool WorksAt(RoutingLevel level) =>
        Levels.Split('|', StringSplitOptions.RemoveEmptyEntries)
              .Any(l => string.Equals(l, level.ToString(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// An officer is also a login. Citizens are a separate table - they sign in with a mobile OTP
/// from Step 7, officers with a username and password.
/// </summary>
public class Officer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string NameGu { get; set; } = "";
    public string NameEn { get; set; } = "";
    public OfficerRole Role { get; set; }

    /// <summary>Null for roles that are not tied to a branch: TDO, DDO, operator, admin.</summary>
    public Guid? BranchId { get; set; }
    public Branch? Branch { get; set; }

    public Guid JurisdictionId { get; set; }
    public Jurisdiction Jurisdiction { get; set; } = null!;

    public string? DesignationGu { get; set; }
    public string? DesignationEn { get; set; }

    /// <summary>AES-GCM ciphertext. The plain number never touches the database.</summary>
    public byte[]? MobileEnc { get; set; }

    /// <summary>Last 4 digits, kept in the clear so screens can show "XXXXXX1234" without decrypting.</summary>
    public string? MobileLast4 { get; set; }

    /// <summary>Keyed HMAC of the number, so we can look an officer up by mobile without decrypting every row.</summary>
    public byte[]? MobileHash { get; set; }

    public string? Email { get; set; }

    /// <summary>PBKDF2. Sample officers are all seeded with the demo password.</summary>
    public string? PasswordHash { get; set; }

    public bool IsSample { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Set when the DDO creates the account or resets the password: change it at next sign-in.</summary>
    public bool MustChangePassword { get; set; }

    /// <summary>Wrong passwords in a row; the 5th locks the account for 15 minutes.</summary>
    public int FailedLogins { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset? PasswordChangedAt { get; set; }
}

public class Category
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";
    public string NameGu { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string? Icon { get; set; }
    public Priority DefaultPriority { get; set; } = Priority.P3;
    public int SortOrder { get; set; }

    public List<SubCategory> SubCategories { get; set; } = new();
}

public class SubCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "";

    public Guid CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public string NameGu { get; set; } = "";
    public string NameEn { get; set; } = "";
    public Priority DefaultPriority { get; set; } = Priority.P3;
    public int SortOrder { get; set; }

    public RoutingRule? RoutingRule { get; set; }
}

/// <summary>
/// The routing table. CLAUDE.md is explicit that this is data, not code: changing where
/// complaints go must be an edit to this table, never a code change.
/// </summary>
public class RoutingRule
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid SubCategoryId { get; set; }
    public SubCategory SubCategory { get; set; } = null!;

    public RoutingLevel Level { get; set; }

    public Guid BranchId { get; set; }
    public Branch Branch { get; set; } = null!;

    /// <summary>Working days, not calendar days.</summary>
    public int SlaDays { get; set; }

    public Priority Priority { get; set; }
    public bool IsSample { get; set; }
    public string? SourceNote { get; set; }
}

/// <summary>A non-working day for the SLA clock. Weekends are handled in code, not here.</summary>
public class Holiday
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly Date { get; set; }
    public string NameGu { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string? Type { get; set; }

    /// <summary>False for dates we have not been able to confirm - see docs/open-questions.md.</summary>
    public bool IsConfirmed { get; set; }

    public string? Notes { get; set; }
}

/// <summary>
/// One row per year, holding the last ticket number issued. Taken with a row lock so two
/// simultaneous complaints can never be given the same number.
/// </summary>
public class TicketSequence
{
    public int Year { get; set; }
    public int LastNumber { get; set; }
}

/// <summary>One row of the audit log (sign-ins, account actions). Append-only in the database.</summary>
public class AuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>login_ok, login_failed, officer_created ... (AuditActions).</summary>
    public string Action { get; set; } = "";

    /// <summary>Who did it. Null for a failed sign-in with an unknown name.</summary>
    public Guid? ActorOfficerId { get; set; }
    public string? ActorCode { get; set; }

    /// <summary>The officer account acted on, for the DDO's account actions.</summary>
    public Guid? TargetOfficerId { get; set; }
    public string? TargetCode { get; set; }

    public string? Detail { get; set; }
}
