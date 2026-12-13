using CastroFallas.MiniQuote.Api.Data;
using CastroFallas.MiniQuote.Api.Services.Auth;
using Microsoft.EntityFrameworkCore;

namespace CastroFallas.MiniQuote.Api.Services;

public static class PangolinScopeAuthorization
{
    public static IReadOnlyList<string> Catalog { get; } = Array.AsReadOnly(new[]
    {
        "pangolin.site.view",
        "pangolin.site.edit-draft",
        "pangolin.site.publish",
        "pangolin.site.restore",
        "pangolin.itineraries.create",
        "pangolin.itineraries.edit",
        "pangolin.itineraries.delete",
        "pangolin.comments.view",
        "pangolin.comments.create",
        "pangolin.comments.edit",
        "pangolin.comments.delete",
        "pangolin.news.view",
        "pangolin.news.create",
        "pangolin.news.edit",
        "pangolin.news.delete",
        "pangolin.media.view-storage-status",
        "pangolin.media.view",
        "pangolin.media.create",
        "pangolin.media.edit",
        "pangolin.media.delete",
    });

    public static async Task<bool> IsAllowedAsync(AppDbContext db, AuthIdentity identity,
        string scope, CancellationToken ct)
    {
        if (identity.Role != "admin" || !Catalog.Contains(scope, StringComparer.Ordinal))
            return false;
        return await db.Database.SqlQuery<bool>($"""
            SELECT COALESCE(
                (SELECT enabled FROM pangolin_user_scope_overrides
                 WHERE usuario_id = {identity.UsuarioId} AND scope_code = {scope}),
                (SELECT enabled FROM pangolin_role_scope_grants
                 WHERE role_code = {identity.Role} AND scope_code = {scope}),
                FALSE) AS "Value"
            """).SingleAsync(ct);
    }

    public static RouteHandlerBuilder RequirePangolinScope(this RouteHandlerBuilder endpoint, string scope)
    {
        if (!Catalog.Contains(scope, StringComparer.Ordinal))
            throw new ArgumentException("Unknown Pangolin scope.", nameof(scope));
        return endpoint.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            if (http.User.Identity?.IsAuthenticated != true ||
                http.Items["auth.identity"] is not AuthIdentity identity)
                return Results.Unauthorized();
            var db = http.RequestServices.GetRequiredService<AppDbContext>();
            if (!await IsAllowedAsync(db, identity, scope, http.RequestAborted))
                return Results.Problem(statusCode: StatusCodes.Status403Forbidden,
                    title: "Pangolin scope required");
            return await next(context);
        });
    }
}
