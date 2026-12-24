using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Identity.Application.DTOs;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Identity.Infrastructure;

public static class SsoDependencyInjection
{
    public static IServiceCollection AddIdentitySso(this IServiceCollection services, IConfiguration configuration)
    {
        var providers = new SsoProviders();
        services.AddSingleton(providers);
        services.AddSingleton<SsoTickets>();
        services.AddScoped<ISsoRepository, SsoRepository>();
        services.AddScoped<ISsoBrowser, SsoBrowser>();
        services.AddScoped<SsoService>();
        if (!configuration.GetValue<bool>("Sso:Enabled")) return services;

        var origin = configuration["Cors:Origin"];
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var ui) || ui.Scheme != Uri.UriSchemeHttps ||
            ui.UserInfo.Length != 0 || origin != ui.GetLeftPart(UriPartial.Authority))
            throw new InvalidOperationException("SSO requires an exact HTTPS Cors:Origin.");

        // Protocol errors can include values supplied by an upstream server. Only audit fixed event names.
        services.AddLogging(b => b.AddFilter(typeof(OpenIdConnectHandler).FullName, LogLevel.None));
        var authentication = services.AddAuthentication().AddCookie(SsoBrowser.CookieScheme, options =>
        {
            options.Cookie.Name = "__Host-HrisSso";
            options.Cookie.Path = "/";
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.HttpOnly = true;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(2);
            options.SlidingExpiration = false;
        });

        foreach (var section in configuration.GetSection("Sso:Providers").GetChildren())
        {
            if (!section.GetValue<bool>("Enabled")) continue;
            var key = section.Key;
            var registration = new SsoRegistration(section["Name"] ?? "", section["Authority"] ?? "",
                section["ClientId"] ?? "", section["SecretReference"] ?? "");
            if (!Regex.IsMatch(key, @"\A[a-z][a-z0-9_-]{0,47}\z") ||
                registration.Name.Length is 0 or > 100 || string.IsNullOrWhiteSpace(registration.Name) ||
                registration.ClientId.Length is 0 or > 256 || string.IsNullOrWhiteSpace(registration.ClientId) ||
                !Regex.IsMatch(registration.SecretReference, @"\A[A-Za-z0-9_-]{1,128}\z") ||
                !ValidAuthority(registration.Authority))
                throw new InvalidOperationException("Invalid SSO provider registration.");

            var secret = configuration[$"SsoSecrets:{registration.SecretReference}"];
            if (string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException("Supply the referenced SSO client secret.");

            providers.Add(key, registration);
            authentication.AddOpenIdConnect(SsoBrowser.Scheme(key), options =>
            {
                options.SignInScheme = SsoBrowser.CookieScheme;
                options.Authority = registration.Authority;
                options.RequireHttpsMetadata = true;
                options.ClientId = registration.ClientId;
                options.ClientSecret = secret;
                options.CallbackPath = $"/api/sso/callback/{key}";
                options.RemoteSignOutPath = PathString.Empty;
                options.SignedOutCallbackPath = PathString.Empty;
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.ResponseMode = OpenIdConnectResponseMode.FormPost;
                options.UsePkce = true;
                options.MapInboundClaims = false;
                options.SaveTokens = false;
                options.GetClaimsFromUserInfoEndpoint = false;
                options.Scope.Clear();
                options.Scope.Add("openid");
                options.RemoteAuthenticationTimeout = TimeSpan.FromMinutes(5);
                options.TokenValidationParameters.ValidateIssuer = true;
                options.TokenValidationParameters.ValidateAudience = true;
                options.TokenValidationParameters.ValidateLifetime = true;
                options.TokenValidationParameters.RequireSignedTokens = true;
                options.TokenValidationParameters.IncludeTokenOnFailedValidation = false;
                options.Events = Events(key, registration.Authority, origin);
            });
        }
        if (providers.Count == 0) throw new InvalidOperationException("Enable at least one SSO provider.");
        return services;
    }

    private static bool ValidAuthority(string value) =>
        value.Length <= 512 && value == value.Trim() &&
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    private static OpenIdConnectEvents Events(string key, string issuer, string origin) => new()
    {
        OnRedirectToIdentityProvider = context =>
        {
            if (context.Properties.Items.ContainsKey(SsoBrowser.SessionKey))
                context.ProtocolMessage.Prompt = "login";
            return Task.CompletedTask;
        },
        OnMessageReceived = context =>
        {
            if (!HttpMethods.IsPost(context.Request.Method) || context.Request.QueryString.HasValue)
                context.Fail("Expected an OIDC form post.");
            return Task.CompletedTask;
        },
        OnTokenValidated = context =>
        {
            var subjects = context.Principal?.FindAll("sub").ToArray();
            if (context.SecurityToken.Issuer != issuer || subjects is not [{ Value: { Length: > 0 and <= 255 } }])
                context.Fail("Invalid external identity.");
            else
                context.Properties!.Items["validated-subject"] = subjects[0].Value;
            return Task.CompletedTask;
        },
        OnTicketReceived = async context =>
        {
            var services = context.HttpContext.RequestServices;
            var store = services.GetRequiredService<ISsoRepository>();
            var properties = context.Properties!;
            if (properties.Items["validated-subject"] is not { } subject ||
                !await store.IsEnabledAsync(key, context.HttpContext.RequestAborted))
            {
                context.Fail("External authentication unavailable.");
                return;
            }

            var session = properties.Items.TryGetValue(SsoBrowser.SessionKey, out var json)
                ? JsonSerializer.Deserialize<SsoSession>(json!) : null;
            var handle = services.GetRequiredService<SsoTickets>().Issue(new(key, issuer, subject, session));
            properties.Items.Clear();
            context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(SsoBrowser.HandleClaim, handle)], SsoBrowser.CookieScheme));
            context.ReturnUri = origin + (session is null ? "/sso/complete" : "/sso/link/complete");
        },
        OnRemoteFailure = async context =>
        {
            context.HandleResponse();
            var identity = context.HttpContext.RequestServices.GetRequiredService<IIdentityRepository>();
            identity.Audit("SsoCallbackFailed", null);
            await identity.SaveAsync(context.HttpContext.RequestAborted);
            await Results.Problem(statusCode: 401, title: "External authentication failed.")
                .ExecuteAsync(context.HttpContext);
        }
    };
}
