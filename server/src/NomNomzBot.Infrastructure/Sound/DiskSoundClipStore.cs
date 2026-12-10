// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Sound;

/// <summary>
/// Self-host implementation of <see cref="ISoundClipStore"/>. Clips are persisted under
/// <c>NOMNOMZ_DATA_DIR/sound-clips/{broadcasterId}/</c>. The storage key is the relative path
/// <c>{broadcasterId}/{uniqueFileName}</c>, which doubles as the path fragment for the playback URL. Platform
/// audio files (<see cref="PutPlatformAssetAsync"/>) live beside them under <c>platform/</c>.
/// </summary>
internal sealed class DiskSoundClipStore : ISoundClipStore
{
    /// <summary>The folder for audio the platform owns. A channel folder is a 32-char hex id, so it never collides.</summary>
    private const string PlatformArea = "platform";

    private readonly string _root = SelfHostDataPaths.SoundClipsDirectory;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IConfiguration _configuration;

    public DiskSoundClipStore(
        IHttpContextAccessor httpContextAccessor,
        IConfiguration configuration
    )
    {
        _httpContextAccessor = httpContextAccessor;
        _configuration = configuration;
    }

    public Task<Result<string>> PutAsync(
        Guid broadcasterId,
        string fileName,
        System.IO.Stream content,
        string mimeType,
        CancellationToken ct = default
    ) => WriteAsync(broadcasterId.ToString("N"), fileName, content, ct);

    public Task<Result<string>> PutPlatformAssetAsync(
        string fileName,
        System.IO.Stream content,
        string mimeType,
        CancellationToken ct = default
    ) => WriteAsync(PlatformArea, fileName, content, ct);

    /// <summary>Writes the stream under <c>{area}/{unique}{ext}</c> and returns that relative path as the key.</summary>
    private async Task<Result<string>> WriteAsync(
        string area,
        string fileName,
        System.IO.Stream content,
        CancellationToken ct
    )
    {
        string areaDir = Path.Combine(_root, area);
        Directory.CreateDirectory(areaDir);

        string uniqueName = $"{Guid.NewGuid():N}{Path.GetExtension(fileName)}";
        string fullPath = Path.Combine(areaDir, uniqueName);

        await using FileStream fs = File.Create(fullPath);
        await content.CopyToAsync(fs, ct);

        return Result<string>.Success($"{area}/{uniqueName}");
    }

    public Task<Result<System.IO.Stream>> OpenAsync(
        string storageKey,
        CancellationToken ct = default
    )
    {
        string fullPath = Path.Combine(_root, storageKey.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(fullPath))
            return Task.FromResult(Result<System.IO.Stream>.Failure("Clip file not found."));

        System.IO.Stream stream = File.OpenRead(fullPath);
        return Task.FromResult(Result<System.IO.Stream>.Success(stream));
    }

    public Task<Result> DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        string fullPath = Path.Combine(_root, storageKey.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.FromResult(Result.Success());
    }

    public Task<Result<string>> GetPlaybackUrlAsync(
        string storageKey,
        CancellationToken ct = default
    )
    {
        // Build an absolute URL to the sound-clips serve endpoint. Prefer the configured public base URL
        // (App:BaseUrl — the same setting the Twitch OAuth redirect URIs are computed from) over the current
        // request's scheme/host: behind the Cloudflare tunnel/reverse proxy this request always arrives at
        // Kestrel as plain http, so trusting ctx.Request.Scheme silently produced http:// playback URLs even
        // though the site is served over https — the overlay page's CSP (media-src 'self' https: ...) then
        // silently blocked every TTS/sound-clip playback in the browser. Only overlay/OBS pushes are affected
        // (channels/{id}/sound-clips endpoints return relative previewUrl, unaffected); this widened fallback
        // to the request scheme covers local dev where App:BaseUrl may be unset.
        string? configuredBaseUrl = _configuration["App:BaseUrl"]?.TrimEnd('/');
        HttpContext? ctx = _httpContextAccessor.HttpContext;
        string baseUrl =
            !string.IsNullOrWhiteSpace(configuredBaseUrl) ? configuredBaseUrl
            : ctx is not null ? ForwardedOrigin(ctx.Request)
            : "http://localhost:5080";

        // Escape per segment: the stream route is a catch-all and never decodes %2F back into a path separator.
        string escapedKey = string.Join('/', storageKey.Split('/').Select(Uri.EscapeDataString));
        string url = $"{baseUrl}/api/v1/sound-clips/stream/{escapedKey}";
        return Task.FromResult(Result<string>.Success(url));
    }

    /// <summary>
    /// The origin the BROWSER used, honouring the reverse proxy's <c>X-Forwarded-Proto</c>/<c>-Host</c>.
    /// Falling back to the raw request scheme yields <c>http://</c> behind a TLS-terminating proxy, and the
    /// overlay's CSP (<c>media-src 'self' https:</c>) then blocks every clip.
    /// </summary>
    private static string ForwardedOrigin(HttpRequest request)
    {
        string forwardedHost = request.Headers["X-Forwarded-Host"].ToString();
        string forwardedProto = request.Headers["X-Forwarded-Proto"].ToString();
        string host = !string.IsNullOrWhiteSpace(forwardedHost) switch
        {
            true => forwardedHost.Split(',')[0].Trim(),
            false => request.Host.ToString(),
        };
        string scheme = !string.IsNullOrWhiteSpace(forwardedProto) switch
        {
            true => forwardedProto.Split(',')[0].Trim(),
            false => request.Scheme,
        };
        return $"{scheme}://{host}";
    }
}
