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
        "pangolin.users.view",
        "pangolin.users.create",
        "pangolin.users.edit",
        "pangolin.users.delete",
        "pangolin.quotes.view-permissions",
        "pangolin.quotes.view",
        "pangolin.quotes.view-detail",
        "pangolin.quotes.archive",
        "pangolin.quotes.edit",
        "pangolin.quotes.authorize",
        "pangolin.quotes.view-archived",
        "pangolin.quotes.purge-archived",
        "pangolin.quotes.purge",
        "pangolin.media.upload",
        "pangolin.media.view-file",
        "pangolin.media.view-inventory",
        "pangolin.media.webp-backfill",
        "pangolin.social.facebook.edit",
        "pangolin.social.instagram.edit",
        "pangolin.integrations.view-location-preview",
        "pangolin.integrations.view-equipment-preview",
        "pangolin.integrations.view-lookup-catalog",
        "pangolin.media.webp-backfill-apply",
        "pangolin.news.publish",
        "pangolin.comments.publish",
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

    public static async Task<string[]> GetAllowedScopesAsync(AppDbContext db, AuthIdentity identity, CancellationToken ct)
    {
        if (identity.Role != "admin") return [];
        var granted = await db.Database.SqlQuery<string>($"""
            SELECT COALESCE(g.scope_code, u.scope_code) AS "Value"
            FROM (SELECT scope_code, enabled FROM pangolin_role_scope_grants
                  WHERE role_code = {identity.Role}) g
            FULL OUTER JOIN (SELECT scope_code, enabled FROM pangolin_user_scope_overrides
                             WHERE usuario_id = {identity.UsuarioId}) u USING (scope_code)
            WHERE COALESCE(u.enabled, g.enabled, FALSE)
            """).ToListAsync(ct);
        return granted.Where(s => Catalog.Contains(s, StringComparer.Ordinal))
            .OrderBy(s => s, StringComparer.Ordinal).ToArray();
    }

    public static Task<bool> IsAllowedAsync(AppDbContext db, HttpContext http,
        string scope, CancellationToken ct) =>
        http.User.Identity?.IsAuthenticated == true &&
        http.Items["auth.identity"] is AuthIdentity identity
            ? IsAllowedAsync(db, identity, scope, ct)
            : Task.FromResult(false);

    // Admin account creation/promotion would inherit role grants. Restricted
    // administrators must never be able to delegate a broader administrator role.
    public static async Task<bool> CanManageAdministratorAsync(AppDbContext db,
        AuthIdentity actor, Guid? target, CancellationToken ct)
    {
        foreach (var scope in Catalog)
            if (!await IsAllowedAsync(db, actor, scope, ct))
                return false;
        // Preserve the separate, historical Dhole approval entitlement.
        if (target.HasValue && await db.OfficialQuotePermissions.AsNoTracking()
            .AnyAsync(x => x.UserId == target.Value && x.CanAuthorize, ct))
            return await db.OfficialQuotePermissions.AsNoTracking()
                .AnyAsync(x => x.UserId == actor.UsuarioId && x.CanAuthorize, ct);
        return true;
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
