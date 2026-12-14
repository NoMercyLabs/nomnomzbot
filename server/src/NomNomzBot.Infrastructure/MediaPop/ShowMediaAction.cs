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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Widgets;

namespace NomNomzBot.Infrastructure.MediaPop;

/// <summary>
/// Pipeline action <c>show_media</c>: shows one picture or clip on the channel's Media Pop widget. The sources are an
/// uploaded asset and/or a list of links; one of them is picked at random each run. Where the pop lands is set per
/// step (x, y, width, height in pixels of the browser source), so one widget serves every reward, each with its own
/// file and place. Fails closed like <c>stage_effect</c>: a typed failure and no event when the widget is off or not
/// open in a browser source, or when the source is refused.
/// </summary>
public sealed class ShowMediaAction : ICommandAction
{
    private const int DefaultDurationMs = 5_000;
    private const int MinDurationMs = 500;
    private const int MaxDurationMs = 60_000;
    private const int MaxPixels = 7_680;
    private const int MinSize = 16;
    private static readonly string[] Fits = ["contain", "cover", "fill"];
    private static readonly string[] Animations = ["pop", "fade", "slide_up", "none"];

    private readonly IWidgetService _widgets;
    private readonly IWidgetEventNotifier _overlay;
    private readonly IMediaPopSourceService _sources;

    public ShowMediaAction(
        IWidgetService widgets,
        IWidgetEventNotifier overlay,
        IMediaPopSourceService sources
    )
    {
        _widgets = widgets;
        _overlay = overlay;
        _sources = sources;
    }

    public string ActionType => MediaPopSurface.ActionType;

    public LocalizedText Category => new("pipeline.category.widgets");

    public LocalizedText Description => new("pipeline.show_media.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "asset",
                PipelineActionFieldKind.Asset,
                Description: new("pipeline.show_media.asset.help")
            ),
            new(
                "urls",
                PipelineActionFieldKind.TextList,
                Templated: true,
                Description: new("pipeline.show_media.urls.help")
            ),
            Placed("x", "pipeline.show_media.centered"),
            Placed("y", "pipeline.show_media.centered"),
            Placed("width", "pipeline.show_media.widget_default"),
            Placed("height", "pipeline.show_media.widget_default"),
            new(
                "fit",
                PipelineActionFieldKind.Enum,
                Options: Fits,
                Description: new("pipeline.show_media.fit.help"),
                Group: PipelineFieldGroups.More,
                Placeholder: new("pipeline.show_media.widget_default")
            ),
            new(
                "animation",
                PipelineActionFieldKind.Enum,
                Options: Animations,
                Description: new("pipeline.show_media.animation.help"),
                Group: PipelineFieldGroups.More,
                Placeholder: new("pipeline.show_media.widget_default")
            ),
            new(
                "duration_ms",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.show_media.duration_ms.help"),
                Group: PipelineFieldGroups.More,
                Placeholder: new("pipeline.show_media.duration_ms.placeholder")
            ),
            new(
                "volume",
                PipelineActionFieldKind.Number,
                Description: new("pipeline.show_media.volume.help"),
                Group: PipelineFieldGroups.More,
                Placeholder: new("pipeline.show_media.volume.placeholder")
            ),
        ];

    private static PipelineActionFieldDescriptor Placed(string name, string emptyKey) =>
        new(
            name,
            PipelineActionFieldKind.Number,
            Description: new($"pipeline.show_media.{name}.help"),
            Group: PipelineFieldGroups.Placement,
            Placeholder: new(emptyKey)
        );

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        List<string> references = ReferencesOf(action);
        if (references.Count == 0)
            return ActionResult.Failure(
                "show_media: pick an uploaded file or add a link.",
                "MEDIA_POP_NO_SOURCE"
            );

        Result<MediaPopSource> source = await _sources.ResolveAsync(
            ctx.BroadcasterId,
            references[Random.Shared.Next(references.Count)],
            ctx.CancellationToken
        );
        if (!source.IsSuccess)
            return ActionResult.Failure(
                source.ErrorMessage ?? "show_media: the source could not be read.",
                source.ErrorCode
            );

        OverlayWidgetCheck check = await CheckSurfaceAsync(ctx);
        string? refusal = check.Status switch
        {
            OverlayWidgetStatus.Disabled => "show_media: the Media Pop widget is disabled.",
            OverlayWidgetStatus.NotAttached =>
                "show_media: no browser source has the Media Pop widget open, so nobody would see it. Add the Media Pop browser source in OBS.",
            OverlayWidgetStatus.NotInstalled => "show_media: this channel has no Media Pop widget.",
            _ => null,
        };
        if (refusal is not null)
            return ActionResult.Failure(
                refusal,
                $"MEDIA_POP_WIDGET_{check.Status}".ToUpperInvariant()
            );

        await _overlay.SendWidgetEventAsync(
            ctx.BroadcasterId,
            check.Widget!.Id,
            MediaPopSurface.EventType,
            BuildPayload(source.Value, action),
            ctx.CancellationToken
        );

        return ActionResult.Success($"show_media:{source.Value.Kind}");
    }

    // The channel gets the widget the first time a step needs it, the same get-or-create the alerts use.
    private async Task<OverlayWidgetCheck> CheckSurfaceAsync(PipelineExecutionContext ctx)
    {
        OverlayWidgetCheck check = await _widgets.CheckOverlayAsync(
            ctx.BroadcasterId,
            MediaPopSurface.WidgetKey,
            ctx.CancellationToken
        );
        if (check.Status != OverlayWidgetStatus.NotInstalled)
            return check;

        Result<Application.Widgets.Dtos.WidgetDetail> created =
            await _widgets.EnsureSystemWidgetAsync(
                ctx.BroadcasterId.ToString(),
                MediaPopSurface.WidgetKey,
                ctx.CancellationToken
            );
        return created.IsSuccess switch
        {
            true => await _widgets.CheckOverlayAsync(
                ctx.BroadcasterId,
                MediaPopSurface.WidgetKey,
                ctx.CancellationToken
            ),
            false => check,
        };
    }

    private static List<string> ReferencesOf(ActionDefinition action)
    {
        List<string> references = [.. action.GetStringList("urls").Select(u => u.Trim())];
        string? asset = action.GetString("asset")?.Trim();
        if (!string.IsNullOrEmpty(asset))
            references.Add(asset);
        return [.. references.Where(r => r.Length > 0)];
    }

    private static MediaPopPayload BuildPayload(MediaPopSource source, ActionDefinition action)
    {
        int duration = action.GetInt("duration_ms");
        string? fit = action.GetString("fit")?.Trim();
        string? animation = action.GetString("animation")?.Trim();

        return new(
            source.Url,
            source.Kind,
            duration > 0 ? Math.Clamp(duration, MinDurationMs, MaxDurationMs) : DefaultDurationMs,
            Pixels(action.GetDouble("x"), 0),
            Pixels(action.GetDouble("y"), 0),
            Pixels(action.GetDouble("width"), MinSize),
            Pixels(action.GetDouble("height"), MinSize),
            Fits.Contains(fit) ? fit : null,
            Animations.Contains(animation) ? animation : null,
            Math.Clamp(action.GetInt("volume"), 0, 100)
        );
    }

    /// <summary>The step's number as whole pixels within bounds, or null when the step left it blank (the widget's own setting decides).</summary>
    private static int? Pixels(double? value, int lowest) =>
        value is null ? null : Math.Clamp((int)Math.Round(value.Value), lowest, MaxPixels);
}
