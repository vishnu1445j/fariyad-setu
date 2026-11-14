using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace FariyadSetu.Api.Services;

/// <summary>
/// Who may call what. In one place so a test can check it (CitizenTests).
/// </summary>
public static class AuthPolicies
{
    public static void Configure(AuthorizationOptions options)
    {
        // A plain [Authorize] means "an officer". Citizens sign in too (Step 7), with a token
        // that has no officer_id - so it is turned away from every officer endpoint by
        // default, and nobody has to remember to add a role check to each one.
        //
        // An officer still holding a temporary password (created or reset by the DDO) is also
        // turned away everywhere, except the endpoints marked OfficerAnyStatePolicy: who am I,
        // and change my password.
        options.DefaultPolicy = new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireClaim(JwtTokenService.ClaimOfficerId)
            .RequireAssertion(c => !c.User.HasClaim(JwtTokenService.ClaimMustChangePassword, "true"))
            .Build();

        options.AddPolicy(JwtTokenService.OfficerAnyStatePolicy, p => p
            .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireClaim(JwtTokenService.ClaimOfficerId));

        options.AddPolicy(JwtTokenService.CitizenPolicy, p => p
            .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireClaim(JwtTokenService.ClaimCitizenId));

        // Speech-to-text is used by both the operator console and the citizen app.
        options.AddPolicy(JwtTokenService.AnyUserPolicy, p => p
            .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(c => c.User.HasClaim(x =>
                x.Type is JwtTokenService.ClaimOfficerId or JwtTokenService.ClaimCitizenId)));
    }
}
