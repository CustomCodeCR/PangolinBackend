using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CastroFallas.MiniQuote.Api.Data;
using CastroFallas.MiniQuote.Api.Services;
using CastroFallas.MiniQuote.Api.Services.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

const string scheme = "fixture-only";
var cs = Environment.GetEnvironmentVariable("PANGOLIN_SCOPE_TEST_POSTGRES") ??
    throw new InvalidOperationException("Disposable CI PostgreSQL required.");
var dbConfig = new NpgsqlConnectionStringBuilder(cs);
if (Environment.GetEnvironmentVariable("CI") != "true" ||
    dbConfig.Host != "127.0.0.1" || dbConfig.Database != "pangolin_scope_ci" ||
    dbConfig.Username != "pangolin_ci" || dbConfig.Port != 5432)
    throw new InvalidOperationException("Refusing non-fixture database.");
var schema = await File.ReadAllTextAsync("backend/Database/AuthSchema.sql");
await using var connection = new NpgsqlConnection(cs);
await connection.OpenAsync();
async Task Exec(string sql)
{
    await using var command = new NpgsqlCommand(sql, connection);
    await command.ExecuteNonQueryAsync();
}
await Exec(schema);
await Exec(await File.ReadAllTextAsync("backend/Database/SeedLocal.sql"));
async Task<Guid> Actor(string type)
{
    await using var q = new NpgsqlCommand("SELECT uuid FROM usuarios WHERE tipo_acceso = @type", connection);
    q.Parameters.AddWithValue("type", type);
    return (Guid)(await q.ExecuteScalarAsync() ?? throw new Exception("Fixture actor missing"));
}
var admin = await Actor("usuario");
var customer = await Actor("cliente");
var builder = WebApplication.CreateBuilder();
builder.WebHost.UseTestServer();
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(cs));
builder.Services.AddSingleton(new FixtureActors(admin, customer));
builder.Services.AddAuthentication(scheme).AddScheme<AuthenticationSchemeOptions, FixtureAuth>(scheme, _ => {});
builder.Services.AddAuthorization(o => o.AddPolicy("admin", p => p.RequireRole("admin")));
await using var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
foreach (var scope in PangolinScopeAuthorization.Catalog)
    app.MapGet("/fixture/" + scope, () => Results.Ok())
        .RequireAuthorization("admin").RequirePangolinScope(scope);
app.MapGet("/fixture/purge-alias", () => Results.Ok())
    .RequireAuthorization("admin")
    .RequirePangolinScope("pangolin.quotes.purge-archived")
    .RequirePangolinScope("pangolin.quotes.purge");
app.MapGet("/fixture/upload-alias", () => Results.Ok()).RequireAuthorization("admin")
    .RequirePangolinScope("pangolin.media.upload").RequirePangolinScope("pangolin.media.create");
app.MapGet("/fixture/social-publish", () => Results.Ok()).RequireAuthorization("admin")
    .RequirePangolinScope("pangolin.social.facebook.edit")
    .RequirePangolinScope("pangolin.site.edit-draft").RequirePangolinScope("pangolin.site.publish");
app.MapPost("/fixture/backfill", async (bool apply, AppDbContext db, HttpContext http, CancellationToken ct) =>
    apply && !await PangolinScopeAuthorization.IsAllowedAsync(db, http, "pangolin.media.webp-backfill-apply", ct)
        ? Results.Forbid() : Results.Ok()).RequireAuthorization("admin")
    .RequirePangolinScope("pangolin.media.webp-backfill");
await app.StartAsync();
using var client = app.GetTestClient();
async Task Expect(string scope, string? actor, HttpStatusCode expected)
{
    using var req = new HttpRequestMessage(HttpMethod.Get, "/fixture/" + scope);
    if (actor != null) req.Headers.Add("X-Fixture-Actor", actor);
    using var response = await client.SendAsync(req);
    if (response.StatusCode != expected)
        throw new Exception($"{scope}/{actor}: expected {expected}, actual {response.StatusCode}");
}
if (PangolinScopeAuthorization.Catalog.Count != 45 ||
    PangolinScopeAuthorization.Catalog.Distinct(StringComparer.Ordinal).Count() != 45)
    throw new Exception("Expected 45 distinct scope codes.");
foreach (var scope in PangolinScopeAuthorization.Catalog)
{
    await Expect(scope, "admin", HttpStatusCode.OK);
    await Expect(scope, "client", HttpStatusCode.Forbidden);
    await Expect(scope, null, HttpStatusCode.Unauthorized);
}
async Task Override(Guid user, string scope, bool enabled)
{
    await using var command = new NpgsqlCommand("""
        INSERT INTO pangolin_user_scope_overrides(usuario_id, scope_code, enabled)
        VALUES (@id, @scope, @enabled)
        ON CONFLICT(usuario_id, scope_code) DO UPDATE SET enabled = EXCLUDED.enabled
        """, connection);
    command.Parameters.AddWithValue("id", user);
    command.Parameters.AddWithValue("scope", scope);
    command.Parameters.AddWithValue("enabled", enabled);
    await command.ExecuteNonQueryAsync();
}
await Override(admin, "pangolin.quotes.purge", false);
await Expect("pangolin.quotes.purge", "admin", HttpStatusCode.Forbidden);
await Expect("pangolin.quotes.purge-archived", "admin", HttpStatusCode.OK);
await Expect("purge-alias", "admin", HttpStatusCode.Forbidden);
await Override(admin, "pangolin.quotes.purge", true);
await Expect("purge-alias", "admin", HttpStatusCode.OK);
await Override(admin, "pangolin.quotes.purge-archived", false);
await Expect("purge-alias", "admin", HttpStatusCode.Forbidden);
await Override(admin, "pangolin.quotes.purge-archived", true);
await Override(admin, "pangolin.users.edit", false);
await Expect("pangolin.users.edit", "admin", HttpStatusCode.Forbidden);
await Expect("pangolin.users.create", "admin", HttpStatusCode.OK);
await Expect("pangolin.users.delete", "admin", HttpStatusCode.OK);
await Override(admin, "pangolin.users.edit", true);
await Override(admin, "pangolin.media.create", false);
await Expect("upload-alias", "admin", HttpStatusCode.Forbidden);
await Expect("pangolin.media.upload", "admin", HttpStatusCode.OK);
await Override(admin, "pangolin.media.create", true);
await Expect("upload-alias", "admin", HttpStatusCode.OK);
await Override(admin, "pangolin.media.webp-backfill-apply", false);
foreach (var apply in new[] { false, true })
{
    using var request = new HttpRequestMessage(HttpMethod.Post, "/fixture/backfill?apply=" + apply.ToString().ToLowerInvariant());
    request.Headers.Add("X-Fixture-Actor", "admin");
    using var response = await client.SendAsync(request);
    if (response.StatusCode != (apply ? HttpStatusCode.Forbidden : HttpStatusCode.OK))
        throw new Exception("Dry-run/apply authorization mismatch.");
}
await Override(admin, "pangolin.media.webp-backfill-apply", true);
await Override(admin, "pangolin.news.publish", false);
await Expect("pangolin.news.publish", "admin", HttpStatusCode.Forbidden);
await Expect("pangolin.news.edit", "admin", HttpStatusCode.OK);
await Override(admin, "pangolin.news.publish", true);
await Override(admin, "pangolin.site.publish", false);
await Expect("social-publish", "admin", HttpStatusCode.Forbidden);
await Expect("pangolin.site.publish", "admin", HttpStatusCode.Forbidden);
await Expect("pangolin.site.edit-draft", "admin", HttpStatusCode.OK);
await Expect("pangolin.site.restore", "admin", HttpStatusCode.OK);
await Override(customer, "pangolin.site.publish", true);
await Expect("pangolin.site.publish", "client", HttpStatusCode.Forbidden);
await Exec("UPDATE pangolin_role_scope_grants SET enabled=false WHERE role_code='admin' AND scope_code='pangolin.itineraries.delete'");
await Expect("pangolin.itineraries.delete", "admin", HttpStatusCode.Forbidden);
await Expect("pangolin.itineraries.create", "admin", HttpStatusCode.OK);
// Reapplying the migration cannot reactivate an explicitly revoked grant.
await Exec(schema);
await Expect("pangolin.itineraries.delete", "admin", HttpStatusCode.Forbidden);
await Expect("pangolin.site.publish", "admin", HttpStatusCode.Forbidden);
await Override(admin, "pangolin.itineraries.delete", true);
await Expect("pangolin.itineraries.delete", "admin", HttpStatusCode.OK);
await using (var serviceScope = app.Services.CreateAsyncScope())
{
    var db = serviceScope.ServiceProvider.GetRequiredService<AppDbContext>();
    var identity = new AuthIdentity(admin, Guid.Empty, "fixture", "fixture@example.test", "usuario", "admin", null);
    var grants = await PangolinScopeAuthorization.GetAllowedScopesAsync(db, identity, default);
    if (grants.Contains("pangolin.site.publish") || !grants.Contains("pangolin.site.edit-draft") || !grants.Contains("pangolin.itineraries.delete"))
        throw new Exception("Effective self capability list mismatch.");
    if (await PangolinScopeAuthorization.CanManageAdministratorAsync(db, identity, null, default))
        throw new Exception("Restricted actor must not create an unrestricted administrator.");
    await Override(admin, "pangolin.site.publish", true);
    if (!await PangolinScopeAuthorization.CanManageAdministratorAsync(db, identity, null, default))
        throw new Exception("Full administrator must retain delegation.");
    if (await PangolinScopeAuthorization.IsAllowedAsync(db, identity, "pangolin.unknown", default))
        throw new Exception("Unknown capability must fail closed.");
}
Console.WriteLine("PASS: 45 distinct capabilities, admin compatibility, anonymous/client denial, independent revocation, migration idempotency.");

internal sealed record FixtureActors(Guid Admin, Guid Client);
internal sealed class FixtureAuth(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, FixtureActors actors)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var actor = Request.Headers["X-Fixture-Actor"].ToString();
        if (actor is not ("admin" or "client"))
            return Task.FromResult(AuthenticateResult.NoResult());
        var id = actor == "admin" ? actors.Admin : actors.Client;
        Context.Items["auth.identity"] = new AuthIdentity(id, Guid.Empty, "fixture",
            "fixture@example.test", actor == "admin" ? "usuario" : "cliente", actor, null);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, id.ToString()),
            new Claim(ClaimTypes.Role, actor)
        }, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}
