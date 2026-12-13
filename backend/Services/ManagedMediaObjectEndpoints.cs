using Amazon.S3;
using CastroFallas.MiniQuote.Api.Data;
using CastroFallas.MiniQuote.Api.Models;
using CastroFallas.MiniQuote.Api.Services.Realtime;
using Microsoft.EntityFrameworkCore;

namespace CastroFallas.MiniQuote.Api.Services;

// Subida binaria privada al almacenamiento de objetos. Compatible con MinIO/S3.
// Los registros previos con SRC Base64 o HTTPS no se alteran.
public static class ManagedMediaObjectEndpoints
{
    private const long MaxImage = 5 * 1024 * 1024;
    private const long MaxDocument = 10 * 1024 * 1024;
    private const long MaxVideo = 20 * 1024 * 1024;

    public static void MapManagedMediaObjects(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/content/media/upload", async Task<IResult> (
            HttpRequest request, AppDbContext db, ObjectStorageService storage, ContentUpdatesPublisher updates,
            IConfiguration configuration, ILoggerFactory loggerFactory, CancellationToken ct) =>
        {
            if (!storage.Enabled)
                return Results.Json(new { error = "El almacenamiento S3 no está habilitado." }, statusCode: 503);
            if (!request.HasFormContentType)
                return Results.BadRequest(new { error = "Se requiere multipart/form-data." });
            if (request.ContentLength is > MaxVideo + 1024 * 1024)
                return Results.BadRequest(new { error = "La solicitud excede el tamaño permitido." });

            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file");
            if (file is null)
                return Results.BadRequest(new { error = "Seleccioná un archivo." });
            if (!TryDetectFile(file, out var kind, out var mime, out var error))
                return Results.BadRequest(new { error });
            var requestedKind = form["kind"].ToString();
            if (!string.IsNullOrWhiteSpace(requestedKind) && requestedKind != kind)
                return Results.BadRequest(new { error = "El tipo seleccionado no coincide con el archivo." });

            var name = form["name"].ToString().Trim();
            if (string.IsNullOrWhiteSpace(name))
                name = Path.GetFileName(file.FileName);
            if (name.Length is < 1 or > 200)
                return Results.BadRequest(new { error = "El nombre debe tener entre 1 y 200 caracteres." });

            var media = new ManagedMedia { Name = name, Kind = kind, MimeType = mime, SizeBytes = file.Length };
            var suffix = Path.GetExtension(file.FileName).ToLowerInvariant();
            var key = $"media/{media.Id:N}{suffix}";
            media.ObjectKey = key;
            media.Src = $"/api/content/media/{media.Id}/file";

            await using var body = file.OpenReadStream();
            try
            {
                await storage.UploadAsync(key, body, file.Length, mime, ct);
            }
            catch (AmazonS3Exception)
            {
                return Results.Json(new { error = "No se pudo guardar el archivo en MinIO. Revisá bucket y permisos." }, statusCode: 503);
            }

            try
            {
                db.ManagedMedia.Add(media);
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                try { await storage.DeleteAsync(key, CancellationToken.None); }
                catch { /* La reconciliación de objetos huérfanos debe registrarse en operaciones. */ }
                throw;
            }
            // Feature-gated, upload-time generation only. The original file and
            // DB record remain valid when native encoding or a derivative PUT fails.
            if (kind == "Imagen" && configuration.GetValue<bool>("CmsMedia:ResponsiveWebpEnabled"))
            {
                var logger = loggerFactory.CreateLogger("CmsResponsiveWebp");
                try
                {
                    var variants = await CmsImageVariants.EncodeAsync(file, mime, logger, ct);
                    foreach (var (width, bytes) in variants)
                    {
                        ct.ThrowIfCancellationRequested();
                        using var variantStream = new MemoryStream(bytes, writable: false);
                        try
                        {
                            await storage.UploadAsync(
                                CmsImageVariants.ObjectKey(key, width), variantStream,
                                bytes.Length, "image/webp", ct);
                        }
                        catch (AmazonS3Exception ex)
                        {
                            logger.LogWarning(ex, "CMS WebP upload failed for width {Width}; original preserved", width);
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "CMS WebP generation unavailable; original preserved");
                }
            }

            await updates.AdminsAsync("media");
            return Results.Created($"/api/admin/content/media/{media.Id}", new {
                media.Id, media.Name, media.Kind, media.Src,
                media.ObjectKey, media.MimeType, media.SizeBytes
            });
        }).RequireAuthorization("admin").RequirePangolinScope("pangolin.media.upload").RequirePangolinScope("pangolin.media.create");

        app.MapGet("/api/admin/content/media/{id:guid}/file", async Task<IResult> (
            Guid id, AppDbContext db, ObjectStorageService storage, HttpContext http, CancellationToken ct) =>
            await ReadObject(id, db, storage, http, onlyPublished: false, ct))
            .RequireAuthorization("admin").RequirePangolinScope("pangolin.media.view-file");

        app.MapGet("/api/content/media/{id:guid}/file", async Task<IResult> (
            Guid id, int? width, AppDbContext db, ObjectStorageService storage,
            IConfiguration configuration, HttpContext http, CancellationToken ct) =>
            await ReadObject(id, db, storage, http, onlyPublished: true, ct,
                requestedWidth: width,
                responsiveEnabled: configuration.GetValue<bool>("CmsMedia:ResponsiveWebpEnabled")));
    }

    private static async Task<IResult> ReadObject(Guid id, AppDbContext db,
        ObjectStorageService storage, HttpContext http, bool onlyPublished, CancellationToken ct,
        int? requestedWidth = null, bool responsiveEnabled = false)
    {
        // Prevent caching any missing, unpublished or administrative response.
        http.Response.Headers.CacheControl = MediaHttpCachePolicy.NoStore;
        var media = await db.ManagedMedia.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (media?.ObjectKey is null || !storage.Enabled)
            return Results.NotFound();

        if (onlyPublished)
        {
            var link = $"/api/content/media/{id}/file";
            var isPublishedInNews = media.Kind == "Imagen" &&
                await db.ManagedNews.AsNoTracking().AnyAsync(n => n.Published &&
                    (n.ExpiresAt == null || n.ExpiresAt > DateTime.UtcNow) && n.Image == link, ct);
            var isPublishedOnSite = (media.Kind == "Imagen" || media.Kind == "Video") &&
                await db.SiteCmsSlots.AsNoTracking().AnyAsync(x => x.PublishedMediaId == id, ct);
            if (!isPublishedInNews && !isPublishedOnSite) return Results.NotFound();
        }

        try
        {
            var objectKey = media.ObjectKey;
            var totalBytes = media.SizeBytes;
            var contentType = media.MimeType ?? "application/octet-stream";
            string? entityTag = onlyPublished ? MediaHttpCachePolicy.EntityTag(id, media.SizeBytes) : null;

            if (onlyPublished && requestedWidth.HasValue)
            {
                // Preserve existing publication checks above even for bad widths,
                // missing variants and conditional responses.
                if (!responsiveEnabled || !CmsImageVariants.IsAllowedWidth(requestedWidth.Value) ||
                    media.Kind != "Imagen" ||
                    media.MimeType is not ("image/jpeg" or "image/png" or "image/webp"))
                    return Results.BadRequest(new { error = "Variante de imagen no disponible." });

                var candidateKey = CmsImageVariants.ObjectKey(objectKey, requestedWidth.Value);
                var candidateBytes = await storage.TryGetSizeAsync(candidateKey, ct);
                if (candidateBytes is > 0)
                {
                    objectKey = candidateKey;
                    totalBytes = candidateBytes;
                    contentType = "image/webp";
                    entityTag = MediaHttpCachePolicy.VariantEntityTag(
                        id, requestedWidth.Value, candidateBytes.Value);
                }
                // Missing variants (old uploads or conversion errors) return the
                // original with its original MIME and ETag, never a broken image.
            }

            long? start = null, end = null;
            var range = http.Request.Headers.Range.ToString();
            // The publication check above is required even for conditional 304s.
            // No shared/public TTL: an unpublish must be visible on the next request.
            if (entityTag is not null &&
                MediaHttpCachePolicy.IsNotModified(http.Request.Headers.IfNoneMatch.ToString(), range, entityTag))
            {
                http.Response.Headers.CacheControl = MediaHttpCachePolicy.PublishedMedia;
                http.Response.Headers.ETag = entityTag;
                return Results.StatusCode(StatusCodes.Status304NotModified);
            }
            if (totalBytes is long total && total > 0)
            {
                http.Response.Headers.AcceptRanges = "bytes";
                if (!string.IsNullOrWhiteSpace(range))
                {
                    var match = System.Text.RegularExpressions.Regex.Match(range, @"^bytes=(\d+)-(\d*)$");
                    if (!match.Success || !long.TryParse(match.Groups[1].Value, out var first) ||
                        first >= total || (match.Groups[2].Success &&
                        match.Groups[2].Length > 0 &&
                        (!long.TryParse(match.Groups[2].Value, out var last) || last < first)))
                    {
                        http.Response.Headers.ContentRange = $"bytes */{total}";
                        return Results.StatusCode(StatusCodes.Status416RangeNotSatisfiable);
                    }
                    start = first;
                    end = match.Groups[2].Length > 0
                        ? Math.Min(long.Parse(match.Groups[2].Value), total - 1) : total - 1;
                }
            }
            var response = await storage.DownloadAsync(objectKey, ct, start, end);
            if (entityTag is not null)
            {
                http.Response.Headers.CacheControl = MediaHttpCachePolicy.PublishedMedia;
                http.Response.Headers.ETag = entityTag;
            }
            if (start is long a && end is long b && totalBytes is long fileSize)
            {
                http.Response.StatusCode = StatusCodes.Status206PartialContent;
                http.Response.Headers.ContentRange = $"bytes {a}-{b}/{fileSize}";
            }
            if (response.ContentLength >= 0)
                http.Response.ContentLength = response.ContentLength;
            // Documentos se descargan, nunca se ejecutan HTML/SVG desde el dominio de la web.
            return Results.Stream(response.ResponseStream,
                contentType: contentType,
                fileDownloadName: media.Kind == "Documento" ? media.Name : null);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return Results.NotFound();
        }
        catch (AmazonS3Exception)
        {
            return Results.Json(new { error = "Almacenamiento de archivos temporalmente no disponible." }, statusCode: 503);
        }
    }

    private static bool TryDetectFile(IFormFile file, out string kind, out string mime, out string error)
    {
        kind = mime = "";
        error = "";
        if (file.Length == 0) { error = "El archivo está vacío."; return false; }
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        (kind, mime, var max) = ext switch
        {
            ".png" => ("Imagen", "image/png", MaxImage),
            ".jpg" or ".jpeg" => ("Imagen", "image/jpeg", MaxImage),
            ".gif" => ("Imagen", "image/gif", MaxImage),
            ".webp" => ("Imagen", "image/webp", MaxImage),
            ".pdf" => ("Documento", "application/pdf", MaxDocument),
            ".mp4" => ("Video", "video/mp4", MaxVideo),
            ".webm" => ("Video", "video/webm", MaxVideo),
            _ => ("", "", 0L)
        };
        if (max == 0) { error = "Solo se aceptan PNG, JPEG, GIF, WebP, PDF, MP4 y WebM."; return false; }
        if (file.Length > max) { error = $"El tamaño máximo para {kind} es {max / (1024 * 1024)} MB."; return false; }

        Span<byte> head = stackalloc byte[16];
        using var stream = file.OpenReadStream();
        var bytes = stream.Read(head);
        var valid = mime switch
        {
            "image/png" => bytes >= 8 && head[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            "image/jpeg" => bytes >= 3 && head[..3].SequenceEqual(new byte[] { 255, 216, 255 }),
            "image/gif" => bytes >= 6 && (head[..6].SequenceEqual("GIF87a"u8) || head[..6].SequenceEqual("GIF89a"u8)),
            "image/webp" => bytes >= 12 && head[..4].SequenceEqual("RIFF"u8) && head.Slice(8, 4).SequenceEqual("WEBP"u8),
            "application/pdf" => bytes >= 5 && head[..5].SequenceEqual("%PDF-"u8),
            "video/mp4" => bytes >= 12 && head.Slice(4, 4).SequenceEqual("ftyp"u8),
            "video/webm" => bytes >= 4 && head[..4].SequenceEqual(new byte[] { 26, 69, 223, 163 }),
            _ => false
        };
        if (!valid) error = "El contenido del archivo no coincide con su extensión.";
        return valid;
    }
}
