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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Obs.Recovery;

namespace NomNomzBot.Infrastructure.Obs;

public sealed class ObsOverlayInstallService(IObsControlService obs, IWidgetService widgets)
    : IObsOverlayInstallService
{
    private const string SourcePrefix = "NomNomzBot - ";
    private const string BrowserSourceKind = "browser_source";

    public async Task<Result<ObsOverlayInstallResult>> InstallAsync(
        Guid broadcasterId,
        string sceneName,
        IReadOnlyList<string> overlayKeys,
        string overlayOrigin,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<ObsSceneDto>> scenes = await obs.GetScenesAsync(broadcasterId, ct);
        if (scenes.IsFailure)
            return Result.Failure<ObsOverlayInstallResult>(scenes.ErrorMessage!, scenes.ErrorCode!);
        if (!scenes.Value.Any(s => s.Name == sceneName))
            return Result.Failure<ObsOverlayInstallResult>(
                $"OBS has no scene named \"{sceneName}\".",
                "NOT_FOUND"
            );

        ObsCanvas? canvas = await ObsCanvas.ReadAsync(obs, broadcasterId, ct);
        if (!scenes.Value.Any(s => s.Name == IObsOverlayInstallService.NestedSceneName))
        {
            Result created = await obs.CreateSceneAsync(
                broadcasterId,
                IObsOverlayInstallService.NestedSceneName,
                ct
            );
            if (created.IsFailure)
                return Result.Failure<ObsOverlayInstallResult>(
                    created.ErrorMessage!,
                    created.ErrorCode!
                );
        }

        List<ObsOverlayInstallEntry> entries = [];
        foreach (string key in overlayKeys.Distinct())
            entries.Add(
                await InstallOneAsync(
                    broadcasterId,
                    key,
                    IObsOverlayInstallService.NestedSceneName,
                    name => SourcePrefix + name,
                    overlayOrigin,
                    canvas,
                    ct
                )
            );

        Result<bool> added = await EnsureSourceInAsync(
            broadcasterId,
            sceneName,
            IObsOverlayInstallService.NestedSceneName,
            ct
        );
        if (added.IsFailure)
            return Result.Failure<ObsOverlayInstallResult>(added.ErrorMessage!, added.ErrorCode!);

        ObsSourceStreamState? state = await CheckOnStreamAsync(
            broadcasterId,
            [IObsOverlayInstallService.NestedSceneName],
            ct
        );
        return Result.Success(
            new ObsOverlayInstallResult(
                IObsOverlayInstallService.NestedSceneName,
                added.Value,
                entries,
                state,
                ObsOverlayInstallResult.WarningFor(state)
            )
        );
    }

    public async Task<Result<ObsOverlayInstallResult>> PlaceAsync(
        Guid broadcasterId,
        IReadOnlyList<ObsOverlayPlacement> placements,
        string overlayOrigin,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<ObsSceneDto>> scenes = await obs.GetScenesAsync(broadcasterId, ct);
        if (scenes.IsFailure)
            return Result.Failure<ObsOverlayInstallResult>(scenes.ErrorMessage!, scenes.ErrorCode!);

        HashSet<string> known = scenes.Value.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        ObsCanvas? canvas = await ObsCanvas.ReadAsync(obs, broadcasterId, ct);
        List<ObsOverlayInstallEntry> entries = [];
        foreach (ObsOverlayPlacement placement in placements.DistinctBy(p => p.Key))
            entries.Add(
                known.Contains(placement.SceneName) switch
                {
                    true => await PlaceOneAsync(
                        broadcasterId,
                        placement,
                        overlayOrigin,
                        canvas,
                        ct
                    ),
                    false => Failed(
                        placement.Key,
                        placement.SourceName ?? placement.Key,
                        $"OBS has no scene named \"{placement.SceneName}\"."
                    ),
                }
            );

        ObsSourceStreamState? state = await CheckOnStreamAsync(
            broadcasterId,
            entries
                .Where(e => e.Outcome != ObsOverlayInstallOutcome.Failed)
                .Select(e => e.SourceName)
                .Distinct(),
            ct
        );
        return Result.Success(
            new ObsOverlayInstallResult(
                null,
                false,
                entries,
                state,
                ObsOverlayInstallResult.WarningFor(state)
            )
        );
    }

    // Adding a source to a scene does not put it on stream (Studio Mode keeps it in the preview until the
    // transition runs, and a scene that is not live shows nothing). The worst answer wins; a check OBS cannot
    // answer is unknown, never a warning. The bot never runs the transition itself.
    private async Task<ObsSourceStreamState?> CheckOnStreamAsync(
        Guid broadcasterId,
        IEnumerable<string> sourceNames,
        CancellationToken ct
    )
    {
        ObsSourceStreamState? worst = null;
        foreach (string name in sourceNames)
        {
            Result<ObsSourceStreamState> state = await obs.IsSourceOnStreamAsync(
                broadcasterId,
                name,
                ct
            );
            if (state.IsFailure)
                continue;
            if (
                worst is null
                || state.Value == ObsSourceStreamState.PreviewOnly
                || (
                    worst == ObsSourceStreamState.OnStream
                    && state.Value == ObsSourceStreamState.SceneNotLive
                )
            )
                worst = state.Value;
        }
        return worst;
    }

    // A source that already existed may sit in another scene; the person's pick decides where it shows, so it is
    // added there once.
    private async Task<ObsOverlayInstallEntry> PlaceOneAsync(
        Guid broadcasterId,
        ObsOverlayPlacement placement,
        string overlayOrigin,
        ObsCanvas? canvas,
        CancellationToken ct
    )
    {
        string? chosen = string.IsNullOrWhiteSpace(placement.SourceName) switch
        {
            true => null,
            false => placement.SourceName.Trim(),
        };
        ObsOverlayInstallEntry entry = await InstallOneAsync(
            broadcasterId,
            placement.Key,
            placement.SceneName,
            name => chosen ?? name,
            overlayOrigin,
            canvas,
            ct
        );
        if (entry.Outcome != ObsOverlayInstallOutcome.Updated)
            return entry;

        Result<bool> shown = await EnsureSourceInAsync(
            broadcasterId,
            placement.SceneName,
            entry.SourceName,
            ct
        );
        return shown.IsFailure ? Failed(entry.Key, entry.SourceName, shown.ErrorMessage!) : entry;
    }

    private async Task<ObsOverlayInstallEntry> InstallOneAsync(
        Guid broadcasterId,
        string key,
        string sceneName,
        Func<string, string> nameFor,
        string overlayOrigin,
        ObsCanvas? canvas,
        CancellationToken ct
    )
    {
        Result<WidgetDetail>? widget = await ResolveWidgetAsync(broadcasterId, key, ct);
        if (widget is null)
            return Failed(key, key, "This is not an overlay NomNomzBot can install.");
        if (widget.IsFailure)
            return Failed(key, key, widget.ErrorMessage!);

        string sourceName = nameFor(widget.Value.Name);
        if (!TryBuildUrl(widget.Value.OverlayUrl, overlayOrigin, out string url))
            return Failed(key, sourceName, "The overlay has no address yet.");

        ObsBrowserSource setup = widget.Value.ObsSetup ?? new(1920, 1080, false, false);
        (int width, int height) = (canvas ?? ObsCanvas.Design).SourceSizeFor(
            setup.Width,
            setup.Height
        );
        if (canvas is not null)
            url = ObsWidgetSourceAddress.WithCanvasHeight(url, canvas.Height);

        Result<ObsBrowserSourceOutcome> result = await obs.UpsertBrowserSourceAsync(
            broadcasterId,
            new(
                sceneName,
                sourceName,
                url,
                width,
                height,
                setup.ControlAudioViaObs,
                setup.ShutdownWhenHidden,
                KeepExistingSize: widget.Value.ObsSetup is null
            ),
            ct
        );
        if (result.IsFailure)
            return Failed(key, sourceName, result.ErrorMessage!);
        if (result.Value == ObsBrowserSourceOutcome.Created)
            await ShowUnscaledAsync(broadcasterId, sceneName, sourceName, ct);

        return new(
            key,
            sourceName,
            (result.Value == ObsBrowserSourceOutcome.Created) switch
            {
                true => ObsOverlayInstallOutcome.Created,
                false => ObsOverlayInstallOutcome.Updated,
            },
            null
        );
    }

    // The source is made at the canvas resolution, so it is shown 1:1: scale 1 and no bounding box. OBS would
    // otherwise be free to draw it bigger, and a stretched page is a blurry page. Best effort: a refusal here
    // leaves OBS's own default, which is the same.
    private async Task ShowUnscaledAsync(
        Guid broadcasterId,
        string sceneName,
        string sourceName,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<ObsSceneItemDto>> items = await obs.GetSceneItemListAsync(
            broadcasterId,
            sceneName,
            ct
        );
        if (items.IsFailure)
            return;

        foreach (ObsSceneItemDto item in items.Value.Where(i => i.SourceName == sourceName))
            await obs.RequestAsync(
                broadcasterId,
                new(
                    "SetSceneItemTransform",
                    new Dictionary<string, object?>
                    {
                        ["sceneName"] = sceneName,
                        ["sceneItemId"] = item.SceneItemId,
                        ["sceneItemTransform"] = new Dictionary<string, object?>
                        {
                            ["scaleX"] = 1.0,
                            ["scaleY"] = 1.0,
                            ["boundsType"] = "OBS_BOUNDS_NONE",
                        },
                    }
                ),
                ct
            );
    }

    // A widget id names one of the channel's own widgets; anything else must be a system overlay key.
    private async Task<Result<WidgetDetail>?> ResolveWidgetAsync(
        Guid broadcasterId,
        string key,
        CancellationToken ct
    )
    {
        // The dashboard holds the ULID wire form the JSON API sends; a raw Guid is accepted too.
        if (OwnedIdCodec.TryDecode(key, out Guid widgetId))
            return await widgets.GetAsync(broadcasterId.ToString(), widgetId.ToString(), ct);

        string canonical = WidgetKeyAliases.Canonical(key)!;
        if (!FirstPartyWidgetCatalogue.SystemSurfaceNaturalKeys.Contains(canonical))
            return null;

        return await widgets.EnsureSystemWidgetAsync(broadcasterId.ToString(), canonical, ct);
    }

    // Puts the source into the scene once; a second run finds it there and adds nothing.
    private async Task<Result<bool>> EnsureSourceInAsync(
        Guid broadcasterId,
        string sceneName,
        string sourceName,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<ObsSceneItemDto>> items = await obs.GetSceneItemListAsync(
            broadcasterId,
            sceneName,
            ct
        );
        if (items.IsFailure)
            return Result.Failure<bool>(items.ErrorMessage!, items.ErrorCode!);
        if (items.Value.Any(i => i.SourceName == sourceName))
            return Result.Success(false);

        Result added = await obs.AddSceneItemAsync(broadcasterId, sceneName, sourceName, ct);
        return added.IsFailure switch
        {
            true => Result.Failure<bool>(added.ErrorMessage!, added.ErrorCode!),
            false => Result.Success(true),
        };
    }

    // The widget's own address carries its secret token; only its path and query are kept, on the origin the
    // streamer's OBS can reach. The result goes to OBS and nowhere else.
    private static bool TryBuildUrl(string? widgetUrl, string origin, out string url)
    {
        url = "";
        if (
            string.IsNullOrWhiteSpace(widgetUrl)
            || !Uri.TryCreate(widgetUrl, UriKind.Absolute, out Uri? parsed)
        )
            return false;

        url = origin.TrimEnd('/') + parsed.PathAndQuery;
        return true;
    }

    private static ObsOverlayInstallEntry Failed(string key, string sourceName, string error) =>
        new(key, sourceName, ObsOverlayInstallOutcome.Failed, error);
}
