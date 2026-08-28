using MediatR;
using Microsoft.AspNetCore.Mvc;
using Mondabet.Identity.Application.Commands.BiometricChallenge;
using Mondabet.Identity.Application.Commands.BiometricVerify;
using Mondabet.Identity.Application.Commands.Login;
using Mondabet.Identity.Application.Commands.Logout;
using Mondabet.Identity.Application.Commands.MfaVerify;
using Mondabet.Identity.Application.Commands.NafathInitiate;
using Mondabet.Identity.Application.Commands.NafathVerify;
using Mondabet.Identity.Application.Commands.Refresh;
using Mondabet.Shared.Api;
using System.Security.Claims;

namespace Mondabet.Identity.Api.Endpoints;

public static class AuthEndpoints
{
    // SECURITY IMPROVEMENT: the refresh token used to live only in the JSON response
    // body, which every web client (both portals) then stored in localStorage — readable
    // by any injected script (XSS). It's now ALSO set as an HttpOnly cookie scoped to
    // /api/v1/auth; the portals no longer need to read or store it themselves (see
    // login.component.ts / shell.component.ts), which shrinks the XSS blast radius down
    // to just the short-lived access token. The token still comes back in the JSON body
    // too, unchanged, so the mobile app (which has no concept of cookies and already
    // stores tokens in flutter_secure_storage) keeps working exactly as before.
    private const string RefreshCookieName = "mondabet_rt";
    private const string RefreshCookiePath = "/api/v1/auth";

    private static void SetRefreshCookie(HttpContext ctx, string refreshToken)
    {
        ctx.Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = ctx.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = RefreshCookiePath,
            Expires = DateTimeOffset.UtcNow.AddDays(30),
        });
    }

    private static void ClearRefreshCookie(HttpContext ctx)
    {
        ctx.Response.Cookies.Delete(RefreshCookieName, new CookieOptions { Path = RefreshCookiePath });
    }

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").WithTags("Auth");

        group.MapPost("/login", async (
            [FromBody] LoginRequest body,
            IMediator mediator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new LoginCommand(body.Identifier, body.Password, body.TenantCode), ct);
            return result.ToApiResult(ctx);
        });

        group.MapPost("/mfa/verify", async (
            [FromBody] MfaVerifyRequest body,
            IMediator mediator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new MfaVerifyCommand(body.SessionToken, body.Otp), ct);
            if (result.IsSuccess) SetRefreshCookie(ctx, result.Value!.RefreshToken);
            return result.ToApiResult(ctx);
        });

        group.MapPost("/biometric/challenge", async (
            [FromBody] BiometricChallengeRequest body,
            IMediator mediator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new BiometricChallengeCommand(body.DeviceId), ct);
            return result.ToApiResult(ctx);
        });

        group.MapPost("/biometric/verify", async (
            [FromBody] BiometricVerifyRequest body,
            IMediator mediator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new BiometricVerifyCommand(body.DeviceId, body.SignedChallenge), ct);
            return result.ToApiResult(ctx);
        });

        group.MapPost("/nafath/initiate", async (
            [FromBody] NafathInitiateRequest body,
            IMediator mediator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new NafathInitiateCommand(body.IqamaNumber), ct);
            return result.ToApiResult(ctx);
        });

        group.MapPost("/nafath/verify", async (
            [FromBody] NafathVerifyRequest body,
            IMediator mediator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new NafathVerifyCommand(body.TransactionId, body.IqamaNumber), ct);
            return result.ToApiResult(ctx);
        });

        group.MapPost("/refresh", async (
            [FromBody] RefreshRequest? body,
            IMediator mediator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            // Prefer an explicitly supplied token (mobile), fall back to the HttpOnly
            // cookie (web portals no longer send one in the body at all).
            var token = body?.RefreshToken ?? ctx.Request.Cookies[RefreshCookieName];
            if (string.IsNullOrEmpty(token)) return Results.Unauthorized();

            var result = await mediator.Send(new RefreshTokenCommand(token), ct);
            if (result.IsSuccess) SetRefreshCookie(ctx, result.Value!.RefreshToken);
            return result.ToApiResult(ctx);
        });

        group.MapPost("/logout", async (
            [FromBody] LogoutRequest? body,
            IMediator mediator,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            var sub = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? ctx.User.FindFirstValue("sub");

            if (!Guid.TryParse(sub, out var userId))
                return Results.Unauthorized();

            // BUG FIX: this used to read the Authorization header and strip "Bearer ",
            // which yields the ACCESS token, not the refresh token — LogoutCommandHandler
            // was looking it up in the refresh-token store and never finding it, so the
            // refresh token stayed valid (and usable) after "logout". The refresh token
            // is now read from the body (mobile) or the HttpOnly cookie (web), the same
            // way /refresh resolves it.
            var token = body?.RefreshToken ?? ctx.Request.Cookies[RefreshCookieName];
            await mediator.Send(new LogoutCommand(userId, token), ct);
            ClearRefreshCookie(ctx);
            return Results.NoContent();
        }).RequireAuthorization();
    }
}

// Request records
public record LoginRequest(string Identifier, string Password, string TenantCode);
public record MfaVerifyRequest(string SessionToken, string Otp);
public record BiometricChallengeRequest(string DeviceId);
public record BiometricVerifyRequest(string DeviceId, string SignedChallenge);
public record NafathInitiateRequest(string IqamaNumber);
public record NafathVerifyRequest(string TransactionId, string IqamaNumber);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string? RefreshToken);
