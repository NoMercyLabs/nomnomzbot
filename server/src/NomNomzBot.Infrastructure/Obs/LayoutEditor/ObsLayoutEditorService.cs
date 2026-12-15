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

using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Infrastructure.Obs.LayoutEditor;

/// <summary>
/// The visual editor's OBS surface, behind the <see cref="ClientVisibleFlags.VisualEditor"/> platform flag. An edit
/// run reads the layout once, checks every edit against it, works out each edit's reach, and only then writes:
/// consecutive OBS edits in one batch that halts at the first refusal, a widget through the overlay install service
/// (the only place its tokened address is built). It never switches the Program or the Preview scene.
/// </summary>
public sealed class ObsLayoutEditorService(
    IObsControlService obs,
    IObsOverlayInstallService installer,
    IWidgetService widgets,
    IFeatureFlagService flags
) : IObsLayoutEditorService
{
    private const string FeatureName = "visual editor";

    // What Studio Mode shows: the Program scene always, the Preview scene only while Studio Mode is on.
    private sealed record LiveScenes(string? Program, string? Preview);

    private sealed record EditStatus(ObsLayoutEditStatus Status, string? Error = null)
    {
        public static readonly EditStatus Skipped = new(ObsLayoutEditStatus.Skipped);
        public static readonly EditStatus Applied = new(ObsLayoutEditStatus.Applied);
        public static readonly EditStatus Valid = new(ObsLayoutEditStatus.Valid);
    }

    // A run of consecutive OBS edits [Start, End), or one widget placement.
    private sealed record Segment(int Start, int End, bool IsWidget);

    public async Task<Result<ObsSceneLayoutDto>> GetSceneLayoutAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result gate = await GateAsync(broadcasterId, ct);
        if (gate.IsFailure)
            return gate.ToTyped<ObsSceneLayoutDto>();
        return await obs.GetSceneLayoutAsync(broadcasterId, ct);
    }

    public async Task<Result<IReadOnlyList<ObsInputKindDto>>> GetInputKindsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        Result gate = await GateAsync(broadcasterId, ct);
        if (gate.IsFailure)
            return gate.ToTyped<IReadOnlyList<ObsInputKindDto>>();
        return await obs.GetInputKindsAsync(broadcasterId, ct);
    }

    public async Task<Result<ObsLayoutEditsResult>> ApplyEditsAsync(
        Guid broadcasterId,
        ObsLayoutEditsRequest request,
        string overlayOrigin,
        CancellationToken ct = default
    )
    {
        Result gate = await GateAsync(broadcasterId, ct);
        if (gate.IsFailure)
            return gate.ToTyped<ObsLayoutEditsResult>();
        // A JSON body may still carry "edits": null, so the pattern also refuses a missing list.
        if (request.Edits is not { Count: > 0 and <= ObsLayoutEditsRequest.MaxEdits } edits)
            return Errors
                .ValidationFailed($"Send between 1 and {ObsLayoutEditsRequest.MaxEdits} edits.")
                .ToTyped<ObsLayoutEditsResult>();

        Result<ObsSceneLayoutDto> layout = await obs.GetSceneLayoutAsync(broadcasterId, ct);
        if (layout.IsFailure)
            return layout.ToTyped<ObsLayoutEditsResult>();
        ObsLayoutMap map = new(layout.Value);

        Result checks = await ValidateAsync(broadcasterId, edits, map, ct);
        if (checks.IsFailure)
            return checks.ToTyped<ObsLayoutEditsResult>();

        Result<LiveScenes> live = await ReadLiveScenesAsync(
            broadcasterId,
            layout.Value.CurrentProgramScene,
            ct
        );
        if (live.IsFailure)
            return live.ToTyped<ObsLayoutEditsResult>();

        if (request.DryRun)
            return Result.Success(
                new ObsLayoutEditsResult(
                    Outcomes(edits, [.. edits.Select(_ => EditStatus.Valid)], map, live.Value),
                    null
                )
            );

        Result<EditStatus[]> run = await RunAsync(broadcasterId, edits, overlayOrigin, ct);
        if (run.IsFailure)
            return run.ToTyped<ObsLayoutEditsResult>();

        Result<ObsSceneLayoutDto> after = await obs.GetSceneLayoutAsync(broadcasterId, ct);
        return Result.Success(
            new ObsLayoutEditsResult(
                Outcomes(edits, run.Value, map, live.Value),
                after.IsSuccess switch
                {
                    true => after.Value,
                    false => null,
                }
            )
        );
    }

    private async Task<Result> GateAsync(Guid broadcasterId, CancellationToken ct) =>
        await flags.IsEnabledForAsync(ClientVisibleFlags.VisualEditor, broadcasterId, ct) switch
        {
            true => Result.Success(),
            false => Errors.FeatureNotEnabled(FeatureName),
        };

    // Every edit is checked before anything is written, so one bad edit sends nothing at all.
    private async Task<Result> ValidateAsync(
        Guid broadcasterId,
        IReadOnlyList<ObsLayoutEdit> edits,
        ObsLayoutMap map,
        CancellationToken ct
    )
    {
        Dictionary<string, string[]> errors = [];
        for (int i = 0; i < edits.Count; i++)
        {
            string? error =
                ObsLayoutEditValidator.Check(edits[i], map)
                ?? await CheckWidgetAsync(broadcasterId, edits[i], ct);
            if (error is not null)
                errors[$"edits[{i}]"] = [error];
        }
        return errors.Count switch
        {
            0 => Result.Success(),
            _ => Errors.ValidationFailed(errors),
        };
    }

    // The widget lookup is scoped to the channel, so another channel's widget is simply not found. The name the
    // widget would get must not belong to a source that is not the streamer's own overlay (the same check the
    // install runs before it writes), so a refused name stops the whole batch before OBS is touched.
    private async Task<string?> CheckWidgetAsync(
        Guid broadcasterId,
        ObsLayoutEdit edit,
        CancellationToken ct
    )
    {
        if (edit is not { Type: ObsLayoutEditType.AddWidget, WidgetId: { } widgetId })
            return null;
        Result<WidgetDetail> widget = await widgets.GetAsync(
            broadcasterId.ToString(),
            widgetId.ToString(),
            ct
        );
        if (widget.IsFailure)
            return "This widget is not one of this channel's widgets.";

        return await ObsWidgetSourceGuard.RefusalAsync(
            request => obs.RequestAsync(broadcasterId, request, ct),
            ObsWidgetSourceGuard.NameFor(edit.SourceName, widget.Value.Name)
        );
    }

    private async Task<Result<LiveScenes>> ReadLiveScenesAsync(
        Guid broadcasterId,
        string? program,
        CancellationToken ct
    )
    {
        Result<ObsStudioModeStatusDto> studio = await obs.GetStudioModeEnabledAsync(
            broadcasterId,
            ct
        );
        if (studio.IsFailure)
            return studio.ToTyped<LiveScenes>();
        if (!studio.Value.Enabled)
            return Result.Success(new LiveScenes(program, null));

        Result<ObsResponse> preview = await obs.RequestAsync(
            broadcasterId,
            new ObsRequest("GetCurrentPreviewScene", null),
            ct
        );
        if (preview.IsFailure)
            return preview.ToTyped<LiveScenes>();
        if (!preview.Value.Ok)
            return Result.Failure<LiveScenes>("OBS did not report its preview scene.", "OBS_ERROR");
        return Result.Success(
            new LiveScenes(
                program,
                preview.Value.ResponseData?.GetValueOrDefault("currentPreviewSceneName") as string
            )
        );
    }

    private static List<ObsLayoutEditOutcome> Outcomes(
        IReadOnlyList<ObsLayoutEdit> edits,
        IReadOnlyList<EditStatus> statuses,
        ObsLayoutMap map,
        LiveScenes live
    ) =>
        [
            .. edits.Select(
                (edit, i) =>
                {
                    IReadOnlyList<string> reached = ObsLayoutReach.Of(edit, map);
                    return new ObsLayoutEditOutcome(
                        i,
                        edit.Type,
                        statuses[i].Status,
                        statuses[i].Error,
                        reached,
                        live.Program is { } program && reached.Contains(program),
                        live.Preview is { } preview && reached.Contains(preview)
                    );
                }
            ),
        ];

    // Runs the segments in order. The first failure ends the run and every edit after it stays Skipped. A transport
    // failure before anything was written is the answer itself; after that, it is the failing edit's error.
    private async Task<Result<EditStatus[]>> RunAsync(
        Guid broadcasterId,
        IReadOnlyList<ObsLayoutEdit> edits,
        string overlayOrigin,
        CancellationToken ct
    )
    {
        EditStatus[] statuses = [.. edits.Select(_ => EditStatus.Skipped)];
        foreach (Segment segment in Segments(edits))
        {
            Result<bool> completed = segment.IsWidget switch
            {
                true => await PlaceWidgetAsync(
                    broadcasterId,
                    edits,
                    segment.Start,
                    overlayOrigin,
                    statuses,
                    ct
                ),
                false => await RunBatchAsync(broadcasterId, edits, segment, statuses, ct),
            };
            if (completed.IsFailure && segment.Start == 0)
                return completed.ToTyped<EditStatus[]>();
            if (completed.IsFailure)
                statuses[segment.Start] = new(ObsLayoutEditStatus.Failed, completed.ErrorMessage);
            if (completed.IsFailure || !completed.Value)
                break;
        }
        return Result.Success(statuses);
    }

    private static List<Segment> Segments(IReadOnlyList<ObsLayoutEdit> edits)
    {
        List<Segment> segments = [];
        int start = 0;
        while (start < edits.Count)
        {
            if (edits[start].Type == ObsLayoutEditType.AddWidget)
            {
                segments.Add(new(start, start + 1, true));
                start++;
                continue;
            }
            int end = start;
            while (end < edits.Count && edits[end].Type != ObsLayoutEditType.AddWidget)
                end++;
            segments.Add(new(start, end, false));
            start = end;
        }
        return segments;
    }

    // One halting batch: OBS stops at the first refusal, so the answers end there and the rest stay Skipped.
    private async Task<Result<bool>> RunBatchAsync(
        Guid broadcasterId,
        IReadOnlyList<ObsLayoutEdit> edits,
        Segment segment,
        EditStatus[] statuses,
        CancellationToken ct
    )
    {
        List<ObsRequest> requests =
        [
            .. edits
                .Skip(segment.Start)
                .Take(segment.End - segment.Start)
                .Select(ObsLayoutEditRequests.For),
        ];
        Result<IReadOnlyList<ObsResponse>> sent = await obs.RequestBatchAsync(
            broadcasterId,
            new ObsRequestBatch(requests, HaltOnFailure: true),
            ct
        );
        if (sent.IsFailure)
            return sent.ToTyped<bool>();

        for (int k = 0; k < sent.Value.Count; k++)
            statuses[segment.Start + k] = sent.Value[k].Ok switch
            {
                true => EditStatus.Applied,
                false => new(
                    ObsLayoutEditStatus.Failed,
                    sent.Value[k].Error ?? "OBS refused the edit."
                ),
            };
        return Result.Success(
            sent.Value.Count == requests.Count && sent.Value.All(response => response.Ok)
        );
    }

    // The install service builds the widget's address with its token and sends it to OBS only; its entry carries
    // no address.
    private async Task<Result<bool>> PlaceWidgetAsync(
        Guid broadcasterId,
        IReadOnlyList<ObsLayoutEdit> edits,
        int index,
        string overlayOrigin,
        EditStatus[] statuses,
        CancellationToken ct
    )
    {
        ObsLayoutEdit edit = edits[index];
        Result<ObsOverlayInstallResult> placed = await installer.PlaceAsync(
            broadcasterId,
            [
                new ObsOverlayPlacement(
                    edit.WidgetId!.Value.ToString(),
                    edit.SceneName!,
                    edit.SourceName
                ),
            ],
            overlayOrigin,
            ct
        );
        if (placed.IsFailure)
            return placed.ToTyped<bool>();

        ObsOverlayInstallEntry entry = placed.Value.Overlays.Single();
        bool applied = entry.Outcome != ObsOverlayInstallOutcome.Failed;
        statuses[index] = applied switch
        {
            true => EditStatus.Applied,
            false => new(ObsLayoutEditStatus.Failed, entry.Error),
        };
        return Result.Success(applied);
    }
}
