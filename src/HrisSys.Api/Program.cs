using HrisSys.Api.Integrations;
using Identity.Application.Interfaces;
using Organization.Infrastructure;
using Organization.Presentation.Controllers;
using System.Text;
using System.Threading.RateLimiting;
using HrisSys.Api;
using HrisSys.Api.Authorization;
using Identity.Application.Services;
using Identity.Infrastructure;
using Identity.Infrastructure.Security;
using Identity.Presentation.Controllers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var services = builder.Services;
services.AddHttpContextAccessor();
services.AddOrganizationInfrastructure(config);
services.AddScoped<IEmployeeDirectory, EmployeeDirectory>();
services.AddIdentityInfrastructure(config);
services.AddControllers().AddApplicationPart(typeof(UsersController).Assembly)
    .AddApplicationPart(typeof(EmployeesController).Assembly);
services.AddProblemDetails();
services.AddExceptionHandler<ApiExceptionHandler>();
services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(config["Cors:Origin"]!).AllowAnyHeader().AllowAnyMethod()));
services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var secret = config["Jwt:SecretKey"];
var minutes = config.GetValue("Jwt:AccessTokenMinutes", 15);
if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32 || minutes is < 1 or > 60 ||
    string.IsNullOrWhiteSpace(config["Jwt:Issuer"]) || string.IsNullOrWhiteSpace(config["Jwt:Audience"]))
    throw new InvalidOperationException("Configure JWT issuer, audience, secret (32+ bytes) and lifetime (1–60 minutes).");
var jwt = new JwtSettings(config["Jwt:Issuer"]!, config["Jwt:Audience"]!,
    new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)), minutes);
services.AddSingleton(jwt);
services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.IncludeErrorDetails = false;
    options.TokenValidationParameters = new()
    {
        ValidateIssuerSigningKey = true, IssuerSigningKey = jwt.Key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ValidateIssuer = true, ValidIssuer = jwt.Issuer,
        ValidateAudience = true, ValidAudience = jwt.Audience,
        ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
        NameClaimType = "name", RoleClaimType = "role"
    };
    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var principal = context.Principal!;
            var accounts = context.HttpContext.RequestServices.GetRequiredService<AccountService>();
            if (!Guid.TryParse(principal.FindFirst("sub")?.Value, out var id) ||
                !Guid.TryParse(principal.FindFirst("jti")?.Value, out var tokenId) ||
                await accounts.ValidateAsync(id, tokenId, principal.FindFirst("sstamp")?.Value,
                    context.HttpContext.RequestAborted) is not { } profile)
            {
                context.Fail("Session invalid.");
                return;
            }

            // Materialize current grants only after validating the account and session.
            var identity = (System.Security.Claims.ClaimsIdentity)principal.Identity!;
            if (profile.MustChangePassword) identity.AddClaim(new("mustChange", "true"));
            if (profile.EmployeeId.HasValue) identity.AddClaim(new("employeeId", profile.EmployeeId.Value.ToString()));
            if (profile.DepartmentId.HasValue) identity.AddClaim(new("departmentId", profile.DepartmentId.Value.ToString()));
            foreach (var role in profile.Roles) identity.AddClaim(new("role", role));
            foreach (var permission in profile.Permissions) identity.AddClaim(new("permission", permission));
        }
    };
});
services.AddAuthorization(o => o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
services.AddEndpointsApiExplorer();
services.AddSwaggerGen(o =>
{
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer" });
    o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = [] });
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapControllers();
app.Run();

public partial class Program;
