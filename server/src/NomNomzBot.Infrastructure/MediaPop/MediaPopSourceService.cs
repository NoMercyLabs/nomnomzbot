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

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Assets.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.MediaPop;

/// <summary><see cref="IMediaPopSourceService"/>: asset ids, trusted file links and Klipy pages.</summary>
internal sealed class MediaPopSourceService : IMediaPopSourceService
{
    internal const string HttpClientName = "media-pop-page";

    // A chat app's link-preview crawler: a share page lets it in where it turns a plain script away.
    private const string PreviewCrawlerAgent =
        "Mozilla/5.0 (compatible; Discordbot/2.0; +https://discordapp.com)";
    private const int MaxPageBytes = 1024 * 1024;
    private static readonly TimeSpan PageCacheTime = TimeSpan.FromHours(12);

    private readonly IChannelAssetService _assets;
    private readonly IHttpClientFactory _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<MediaPopSourceService> _logger;

    public MediaPopSourceService(
        IChannelAssetService assets,
        IHttpClientFactory http,
        IMemoryCache cache,
        ILogger<MediaPopSourceService> logger
    )
    {
        _assets = assets;
        _http = http;
        _cache = cache;
        _logger = logger;
    }

    public async Task<Result<MediaPopSource>> ResolveAsync(
        Guid broadcasterId,
        string reference,
        CancellationToken ct = default
    )
    {
        string trimmed = reference.Trim();
        bool looksLikeLink = trimmed.Contains('/') || trimmed.Contains(':');
        if (!looksLikeLink && OwnedIdCodec.TryDecode(trimmed, out Guid assetId))
            return await ResolveAssetAsync(broadcasterId, assetId, ct);

        return MediaPopSourcePolicy.Classify(trimmed) switch
        {
            MediaPopLinkKind.DirectFile => Result.Success(FileSource(trimmed)),
            MediaPopLinkKind.KlipyPage => await ResolveKlipyPageAsync(trimmed, ct),
            _ => Result.Failure<MediaPopSource>(
                "show_media: that link is not allowed. Use an uploaded file, a Klipy page link, or a direct file link from Klipy, Tenor or Giphy.",
                "MEDIA_POP_LINK_REFUSED"
            ),
        };
    }

    private async Task<Result<MediaPopSource>> ResolveAssetAsync(
        Guid broadcasterId,
        Guid assetId,
        CancellationToken ct
    )
    {
        Result<ChannelAssetDto> asset = await _assets.GetAsync(broadcasterId, assetId, ct);
        if (!asset.IsSuccess)
            return Result.Failure<MediaPopSource>(
                "show_media: that uploaded file was not found in this channel.",
                "MEDIA_POP_ASSET_NOT_FOUND"
            );

        return asset.Value.Kind switch
        {
            "image" or "video" => Result.Success(
                new MediaPopSource(asset.Value.Url, asset.Value.Kind)
            ),
            _ => Result.Failure<MediaPopSource>(
                $"show_media: '{asset.Value.DisplayName}' is a {asset.Value.Kind} file. Pick a picture or a video.",
                "MEDIA_POP_ASSET_KIND"
            ),
        };
    }

    private async Task<Result<MediaPopSource>> ResolveKlipyPageAsync(
        string pageLink,
        CancellationToken ct
    )
    {
        if (_cache.TryGetValue(pageLink, out MediaPopSource? cached) && cached is not null)
            return Result.Success(cached);

        string? html = await ReadPageAsync(pageLink, ct);
        string? fileLink = html is null ? null : OpenGraphPageReader.FileLinkOf(html);
        if (MediaPopSourcePolicy.Classify(fileLink) != MediaPopLinkKind.DirectFile)
            return Result.Failure<MediaPopSource>(
                "show_media: the Klipy page could not be read. Paste the direct file link or upload the clip.",
                "MEDIA_POP_PAGE_UNREADABLE"
            );

        MediaPopSource source = FileSource(fileLink!);
        _cache.Set(pageLink, source, PageCacheTime);
        return Result.Success(source);
    }

    private async Task<string?> ReadPageAsync(string pageLink, CancellationToken ct)
    {
        try
        {
            using HttpClient client = _http.CreateClient(HttpClientName);
            using HttpRequestMessage request = new(HttpMethod.Get, pageLink);
            request.Headers.UserAgent.ParseAdd(PreviewCrawlerAgent);
            using HttpResponseMessage response = await client.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                ct
            );
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Media pop page {Page} answered {Status}",
                    pageLink,
                    (int)response.StatusCode
                );
                return null;
            }

            await using System.IO.Stream body = await response.Content.ReadAsStreamAsync(ct);
            byte[] buffer = new byte[MaxPageBytes];
            int read = await body.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
            return System.Text.Encoding.UTF8.GetString(buffer, 0, read);
        }
        catch (HttpRequestException error)
        {
            _logger.LogWarning(error, "Media pop page {Page} could not be fetched", pageLink);
            return null;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Media pop page {Page} timed out", pageLink);
            return null;
        }
    }

    private static MediaPopSource FileSource(string link) =>
        new(link, MediaPopSourcePolicy.KindOfFile(new Uri(link))!);
}
