using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FariyadSetu.Api.Controllers;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using FariyadSetu.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FariyadSetu.Tests;

/// <summary>
/// Officer accounts as the team's build spec asks (2026-11-14): only the DDO creates them,
/// with a temporary password that must be changed at first sign-in, and five wrong passwords
/// lock the account for 15 minutes.
/// </summary>
public class OfficerAccountTests
{
    private static readonly Pbkdf2PasswordHasher Hasher = new();

    private static OfficerAccountService Accounts(TestWorld w) => new(w.Db, Hasher, w.Protector, w.Clock);

    private static OfficerCreateRequest Talati(TestWorld w, string email = "new.talati@example.org") =>
        new("નવા તલાટી", "New Talati", email, "98765 43210", "talati", w.GramPanchayat.Code, null);

    private static AuthController Auth(TestWorld w) =>
        new(w.Db, Hasher, new JwtTokenService(new string('k', 40)), w.Protector, Accounts(w), new AuditLog(w.Db, w.Clock), w.Clock,
            NullLogger<AuthController>.Instance);

    private static LoginResponse Body(ActionResult<LoginResponse> r) =>
        Assert.IsType<LoginResponse>(Assert.IsType<OkObjectResult>(r.Result).Value);

    private static int? Status(IActionResult? r) => r switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        _ => null,
    };

    // ---------------------------------------------------------------- creating accounts

    [Fact]
    public async Task The_DDO_creates_a_talati_with_a_temporary_password()
    {
        using var w = new TestWorld();
        var (o, temporary) = await Accounts(w).CreateAsync(Talati(w, " New.Talati@Example.org "));

        Assert.Equal(OfficerRole.Talati, o.Role);
        Assert.Equal("new.talati@example.org", o.Email);
        Assert.Equal(w.GramPanchayat.Id, o.JurisdictionId);
        Assert.Equal(w.PanchayatBranch.Id, o.BranchId);
        Assert.True(o.MustChangePassword);
        Assert.False(o.IsSample);
        Assert.StartsWith("TAL-", o.Code);
        Assert.Equal("3210", o.MobileLast4);
        Assert.Null(OfficerAccountService.PasswordProblem(temporary, o.Email));   // the temporary one meets the rules
        Assert.True(Hasher.Verify(temporary, o.PasswordHash));
        Assert.DoesNotContain(temporary, o.PasswordHash);
    }

    [Fact]
    public async Task The_same_email_cannot_be_used_twice_whatever_its_case()
    {
        using var w = new TestWorld();
        await Accounts(w).CreateAsync(Talati(w, "a@b.in"));

        var e = await Assert.ThrowsAsync<AccountRejectedException>(() => Accounts(w).CreateAsync(Talati(w, "A@B.IN")));
        Assert.True(e.Conflict);
    }

    [Theory]
    [InlineData("tdo", "GP")]
    [InlineData("ddo", "T")]
    [InlineData("talati", "D")]
    [InlineData("admin", "D")]
    [InlineData("external_contact", "D")]
    public async Task A_role_must_match_its_level(string role, string level)
    {
        using var w = new TestWorld();
        var code = level switch { "GP" => w.GramPanchayat.Code, "T" => w.Taluka.Code, _ => w.District.Code };
        await Assert.ThrowsAsync<AccountRejectedException>(() =>
            Accounts(w).CreateAsync(Talati(w) with { Role = role, JurisdictionCode = code }));
    }

    [Fact]
    public async Task A_branch_officer_needs_a_branch_that_works_at_that_level()
    {
        using var w = new TestWorld();
        var a = Accounts(w);
        var bo = Talati(w) with { Role = "branch_officer", JurisdictionCode = w.Taluka.Code };

        await Assert.ThrowsAsync<AccountRejectedException>(() => a.CreateAsync(bo with { BranchCode = null }));
        await Assert.ThrowsAsync<AccountRejectedException>(() => a.CreateAsync(bo with { BranchCode = w.SocialJusticeBranch.Code }));
        await Assert.ThrowsAsync<AccountRejectedException>(() => a.CreateAsync(bo with { BranchCode = w.ElectricityExternal.Code }));

        var (ok, _) = await a.CreateAsync(bo with { BranchCode = w.ConstructionBranch.Code });
        Assert.Equal(w.ConstructionBranch.Id, ok.BranchId);
    }

    [Fact]
    public async Task A_real_officer_takes_over_the_desk_from_the_sample_one()
    {
        using var w = new TestWorld();
        w.Talati.IsSample = true;
        await w.Db.SaveChangesAsync();

        var (real, _) = await Accounts(w).CreateAsync(Talati(w));
        var decision = await w.Routing().RouteAsync(w.WaterNoSupply.Id, w.Village.Id);

        Assert.Equal(real.Id, decision.OfficerId);
    }

    // ---------------------------------------------------------------- first sign-in

    private static async Task<bool> Allowed(ClaimsPrincipal user, string? policy)
    {
        var services = new ServiceCollection().AddLogging().AddAuthorization(AuthPolicies.Configure).BuildServiceProvider();
        var auth = services.GetRequiredService<IAuthorizationService>();
        var options = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AuthorizationOptions>>().Value;
        var p = policy is null ? options.DefaultPolicy : options.GetPolicy(policy)!;
        return (await auth.AuthorizeAsync(user, null, p)).Succeeded;
    }

    [Fact]
    public async Task A_temporary_password_opens_only_change_password_until_it_is_changed()
    {
        using var w = new TestWorld();
        var (o, temporary) = await Accounts(w).CreateAsync(Talati(w));
        var jwt = new JwtTokenService(new string('k', 40));
        ClaimsPrincipal User(Officer x) => new(new ClaimsIdentity(new JwtSecurityTokenHandler().ReadJwtToken(jwt.CreateToken(x).Token).Claims, "Bearer"));

        Assert.False(await Allowed(User(o), null));                                       // the queue, dashboards...
        Assert.True(await Allowed(User(o), JwtTokenService.OfficerAnyStatePolicy));       // /me and change-password

        await Accounts(w).ChangePasswordAsync(o.Id, temporary, "MyOwnPass9");
        Assert.False(o.MustChangePassword);
        Assert.True(await Allowed(User(o), null));
    }

    [Fact]
    public async Task Changing_the_password_needs_the_current_one_and_a_good_new_one()
    {
        using var w = new TestWorld();
        var (o, temporary) = await Accounts(w).CreateAsync(Talati(w));
        var a = Accounts(w);

        await Assert.ThrowsAsync<AccountRejectedException>(() => a.ChangePasswordAsync(o.Id, "wrong", "MyOwnPass9"));
        await Assert.ThrowsAsync<AccountRejectedException>(() => a.ChangePasswordAsync(o.Id, temporary, "short1"));
        await Assert.ThrowsAsync<AccountRejectedException>(() => a.ChangePasswordAsync(o.Id, temporary, "onlyletters"));
        await Assert.ThrowsAsync<AccountRejectedException>(() => a.ChangePasswordAsync(o.Id, temporary, temporary));
        Assert.True(o.MustChangePassword);
    }

    // ---------------------------------------------------------------- lockout, reset, disable

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_for_15_minutes()
    {
        using var w = new TestWorld();
        var (o, temporary) = await Accounts(w).CreateAsync(Talati(w));
        var auth = Auth(w);

        for (var i = 0; i < 5; i++)
            Assert.Equal(401, Status((await auth.Login(new LoginRequest(o.Email!, "Wrong1234"), default)).Result));

        // Locked: even the right password is refused now.
        Assert.Equal(423, Status((await auth.Login(new LoginRequest(o.Email!, temporary), default)).Result));

        w.Clock.Advance(TimeSpan.FromMinutes(16));
        var ok = Body(await auth.Login(new LoginRequest(o.Email!.ToUpperInvariant(), temporary), default));
        Assert.True(ok.Officer.MustChangePassword);
        Assert.Equal(0, (await w.Db.Officers.SingleAsync(x => x.Id == o.Id)).FailedLogins);

        // Every step is in the audit log: 5 failures, the lock, the refused try, the sign-in.
        var actions = await w.Db.AuditLogs.Where(x => x.ActorOfficerId == o.Id).OrderBy(x => x.CreatedAt).Select(x => x.Action).ToListAsync();
        Assert.Equal(5, actions.Count(a => a == AuditActions.LoginFailed));
        Assert.Contains(AuditActions.AccountLocked, actions);
        Assert.Contains(AuditActions.LoginLocked, actions);
        Assert.Equal(AuditActions.LoginOk, actions.Last());
    }

    [Fact]
    public async Task The_DDO_can_unlock_reset_and_disable()
    {
        using var w = new TestWorld();
        var a = Accounts(w);
        var (o, _) = await a.CreateAsync(Talati(w));
        o.LockedUntil = w.Clock.GetUtcNow().AddMinutes(10);
        await w.Db.SaveChangesAsync();

        await a.UnlockAsync(o.Id);
        Assert.Null(o.LockedUntil);

        var fresh = await a.ResetPasswordAsync(o.Id);
        Assert.True(Hasher.Verify(fresh, o.PasswordHash));
        Assert.True(o.MustChangePassword);

        await a.SetActiveAsync(o.Id, false);
        Assert.Equal(401, Status((await Auth(w).Login(new LoginRequest(o.Email!, fresh), default)).Result));
    }

    [Fact]
    public async Task Sample_officers_still_sign_in_with_their_code()
    {
        using var w = new TestWorld();
        w.Talati.PasswordHash = Hasher.Hash("demo1234");
        await w.Db.SaveChangesAsync();

        var ok = Body(await Auth(w).Login(new LoginRequest(w.Talati.Code.ToLowerInvariant(), "demo1234"), default));
        Assert.False(ok.Officer.MustChangePassword);
    }
}
