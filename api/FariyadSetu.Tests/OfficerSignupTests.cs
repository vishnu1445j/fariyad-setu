using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace FariyadSetu.Tests;

/// <summary>
/// Officer sign-up with email + password (2026-11-14): the officer picks role, jurisdiction and
/// branch, with no approval step, and the choice must be one that exists.
/// </summary>
public class OfficerSignupTests
{
    private static OfficerSignupService Service(TestWorld w) => new(w.Db, new Pbkdf2PasswordHasher(), w.Protector);

    private static OfficerSignupRequest Talati(TestWorld w, string email = "new.talati@example.org") =>
        new("નવા તલાટી", "New Talati", email, "Strong123", "98765 43210", "talati", w.GramPanchayat.Code, null);

    [Fact]
    public async Task A_talati_signs_up_and_can_sign_in_with_email_and_password()
    {
        using var w = new TestWorld();
        var o = await Service(w).SignUpAsync(Talati(w, " New.Talati@Example.org "));

        Assert.Equal(OfficerRole.Talati, o.Role);
        Assert.Equal("new.talati@example.org", o.Email);          // stored lower-cased and trimmed
        Assert.Equal(w.GramPanchayat.Id, o.JurisdictionId);
        Assert.Equal(w.PanchayatBranch.Id, o.BranchId);            // like the seeded talatis
        Assert.False(o.IsSample);
        Assert.StartsWith("TAL-", o.Code);
        Assert.Equal("3210", o.MobileLast4);
        Assert.NotEqual("Strong123", o.PasswordHash);
        Assert.True(new Pbkdf2PasswordHasher().Verify("Strong123", o.PasswordHash));
    }

    [Fact]
    public async Task The_same_email_cannot_sign_up_twice_whatever_its_case()
    {
        using var w = new TestWorld();
        await Service(w).SignUpAsync(Talati(w, "a@b.in"));

        var e = await Assert.ThrowsAsync<SignupRejectedException>(() => Service(w).SignUpAsync(Talati(w, "A@B.IN")));
        Assert.True(e.Conflict);
    }

    [Theory]
    [InlineData("short1")]          // too short
    [InlineData("onlyletters")]     // no number
    [InlineData("12345678")]        // no letter
    public async Task Weak_passwords_are_refused(string password)
    {
        using var w = new TestWorld();
        await Assert.ThrowsAsync<SignupRejectedException>(() =>
            Service(w).SignUpAsync(Talati(w) with { Password = password }));
    }

    [Theory]
    [InlineData("tdo", "GP")]                // a TDO holds a taluka, not a Gram Panchayat
    [InlineData("ddo", "T")]                 // a DDO holds the district
    [InlineData("talati", "D")]              // a talati holds a Gram Panchayat
    [InlineData("admin", "D")]               // admin cannot be self-created
    [InlineData("external_contact", "D")]
    public async Task A_role_must_match_its_level(string role, string level)
    {
        using var w = new TestWorld();
        var code = level switch { "GP" => w.GramPanchayat.Code, "T" => w.Taluka.Code, _ => w.District.Code };
        await Assert.ThrowsAsync<SignupRejectedException>(() =>
            Service(w).SignUpAsync(Talati(w) with { Role = role, JurisdictionCode = code }));
    }

    [Fact]
    public async Task A_branch_officer_needs_a_branch_that_works_at_that_level()
    {
        using var w = new TestWorld();
        var s = Service(w);
        var bo = Talati(w) with { Role = "branch_officer", JurisdictionCode = w.Taluka.Code };

        await Assert.ThrowsAsync<SignupRejectedException>(() => s.SignUpAsync(bo with { BranchCode = null }));
        // Social Justice works at district level only.
        await Assert.ThrowsAsync<SignupRejectedException>(() => s.SignUpAsync(bo with { BranchCode = w.SocialJusticeBranch.Code }));
        // The electricity company is an outside organisation.
        await Assert.ThrowsAsync<SignupRejectedException>(() => s.SignUpAsync(bo with { BranchCode = w.ElectricityExternal.Code }));

        var ok = await s.SignUpAsync(bo with { BranchCode = w.ConstructionBranch.Code });
        Assert.Equal(w.ConstructionBranch.Id, ok.BranchId);
        Assert.Equal(OfficerRole.BranchOfficer, ok.Role);
    }

    [Fact]
    public async Task A_TDO_has_no_branch()
    {
        using var w = new TestWorld();
        var o = await Service(w).SignUpAsync(Talati(w) with { Role = "tdo", JurisdictionCode = w.Taluka.Code, BranchCode = w.WaterBranch.Code });
        Assert.Null(o.BranchId);
        Assert.StartsWith("TDO-", o.Code);
    }

    [Fact]
    public async Task A_real_officer_takes_over_the_desk_from_the_sample_one()
    {
        using var w = new TestWorld();
        w.Talati.IsSample = true;
        await w.Db.SaveChangesAsync();

        var real = await Service(w).SignUpAsync(Talati(w));
        var decision = await w.Routing().RouteAsync(w.WaterNoSupply.Id, w.Village.Id);

        Assert.Equal(real.Id, decision.OfficerId);
    }

    [Fact]
    public async Task A_bad_mobile_is_refused_but_no_mobile_is_fine()
    {
        using var w = new TestWorld();
        await Assert.ThrowsAsync<SignupRejectedException>(() => Service(w).SignUpAsync(Talati(w) with { Mobile = "12345" }));

        var o = await Service(w).SignUpAsync(Talati(w) with { Mobile = null });
        Assert.Null(o.MobileEnc);
        Assert.Equal(1, await w.Db.Officers.CountAsync(x => x.Email == "new.talati@example.org"));
    }
}
