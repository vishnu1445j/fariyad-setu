using FariyadSetu.Api.Data;
using FariyadSetu.Api.Domain;

namespace FariyadSetu.Api.Services;

/// <summary>
/// The audit log (team build spec, section 6): sign-ins, failed and locked sign-ins, password
/// changes and every officer-account action by the DDO. What happens to a complaint (status
/// changes, re-routing, escalation) is already recorded in ticket_event; the DDO's audit page
/// shows both. The table (audit_entry) is append-only in the database (migration AuditLog).
/// </summary>
public static class AuditActions
{
    public const string LoginOk = "login_ok";
    public const string LoginFailed = "login_failed";
    public const string LoginLocked = "login_locked";
    public const string AccountLocked = "account_locked";
    public const string PasswordChanged = "password_changed";
    public const string OfficerCreated = "officer_created";
    public const string PasswordReset = "password_reset";
    public const string OfficerDisabled = "officer_disabled";
    public const string OfficerEnabled = "officer_enabled";
    public const string OfficerUnlocked = "officer_unlocked";
}

public interface IAuditLog
{
    Task WriteAsync(string action, Officer? actor, Officer? target = null, string? detail = null, CancellationToken ct = default);
}

public class AuditLog : IAuditLog
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _time;

    public AuditLog(AppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    public async Task WriteAsync(string action, Officer? actor, Officer? target = null, string? detail = null, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditEntry
        {
            Action = action,
            ActorOfficerId = actor?.Id,
            ActorCode = actor?.Code,
            TargetOfficerId = target?.Id,
            TargetCode = target?.Code,
            Detail = detail is { Length: > 300 } ? detail[..300] : detail,
            CreatedAt = _time.GetUtcNow(),
        });
        await _db.SaveChangesAsync(ct);
    }
}
