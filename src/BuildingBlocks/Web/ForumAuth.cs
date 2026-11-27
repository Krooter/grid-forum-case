using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Forum.Web;

/// <summary>
/// "Logged in" in the prototype: a JWT that users-service signs and every service checks by itself
/// with the shared key <c>Jwt:Secret</c> (spec/features/01-accounts.md §2).
/// </summary>
public static class ForumAuth
{
    public const string Issuer = "forum";
    public const string SupportRole = "support";
    public const string UserRole = "user";
    public const string SupportPolicy = "support";

    public static IServiceCollection AddForumAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false; // keep "sub", "name" and "role" as they are in the token
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = Issuer,
                    ValidAudience = Issuer,
                    IssuerSigningKey = Key(configuration),
                    NameClaimType = "name",
                    RoleClaimType = "role",
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });
        services.AddAuthorizationBuilder().AddPolicy(SupportPolicy, policy => policy.RequireRole(SupportRole));
        return services;
    }

    public static string IssueToken(IConfiguration configuration, Guid userId, string username, string role, TimeSpan lifetime) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Issuer,
            Subject = new ClaimsIdentity([new Claim("sub", userId.ToString()), new Claim("name", username), new Claim("role", role)]),
            Expires = DateTime.UtcNow.Add(lifetime),
            SigningCredentials = new SigningCredentials(Key(configuration), SecurityAlgorithms.HmacSha256),
        });

    public static Guid UserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue("sub")!);

    public static string Username(this ClaimsPrincipal user) => user.FindFirstValue("name") ?? "";

    public static bool IsSupport(this ClaimsPrincipal user) => user.IsInRole(SupportRole);

    private static SymmetricSecurityKey Key(IConfiguration configuration) =>
        new(Encoding.UTF8.GetBytes(configuration["Jwt:Secret"]
            ?? throw new InvalidOperationException("Jwt:Secret isn't configured")));
}
