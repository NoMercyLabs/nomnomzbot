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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Commands;

public class PipelineService : IPipelineService
{
    private readonly IApplicationDbContext _db;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IEventBus _eventBus;
    private readonly ICommandConfigValidator _validator;
    private readonly IChannelRegistry _registry;
    private readonly IOverlayPresenceRegistry _presence;

    public PipelineService(
        IApplicationDbContext db,
        IUnitOfWork unitOfWork,
        IEventBus eventBus,
        ICommandConfigValidator validator,
        IChannelRegistry registry,
        IOverlayPresenceRegistry presence
    )
    {
        _db = db;
        _unitOfWork = unitOfWork;
        _eventBus = eventBus;
        _validator = validator;
        _registry = registry;
        _presence = presence;
    }

    public async Task<Result<PagedList<PipelineListItemDto>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure<PagedList<PipelineListItemDto>>(
                $"Invalid channel ID '{broadcasterId}'.",
                "VALIDATION_FAILED"
            );

        IQueryable<PipelineEntity> query = _db.Pipelines.Where(p => p.BroadcasterId == broadcaster);
        int total = await query.CountAsync(ct);

        // ParameterNamesJson parsing (PipelineParameterNames.Parse) is plain C#, not SQL-translatable, so the
        // page of entities is materialized first and mapped to DTOs afterward rather than inside the
        // IQueryable.Select.
        List<PipelineEntity> pageRows = await query
            .OrderBy(p => p.Name)
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        List<PipelineListItemDto> items = pageRows
            .Select(p => new PipelineListItemDto(
                p.Id,
                p.Name,
                p.Description,
                p.IsEnabled,
                p.TriggerCount,
                p.LastTriggeredAt,
                p.UpdatedAt,
                PipelineParameterNames.Parse(p.ParameterNamesJson)
            )
            {
                HasPlatformDefault = p.PlatformSourceDefinitionId != null,
                Inputs = PipelineInputs.Parse(p.ParameterNamesJson),
            })
            .ToList();

        return Result.Success(
            new PagedList<PipelineListItemDto>(items, pagination.Page, pagination.PageSize, total)
        );
    }

    public async Task<Result<PipelineDto>> GetAsync(
        string broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure<PipelineDto>(
                $"Invalid channel ID '{broadcasterId}'.",
                "VALIDATION_FAILED"
            );

        PipelineEntity? entity = await _db.Pipelines.FirstOrDefaultAsync(
            p => p.BroadcasterId == broadcaster && p.Id == id,
            ct
        );

        if (entity is null)
            return Errors.NotFound<PipelineDto>("Pipeline", id.ToString());

        // GraphJsonCache is only a performance cache — the normalized PipelineStep/PipelineStepCondition
        // rows are the execution truth PipelineEngine actually runs (LoadFromDbAsync, "DB steps take
        // priority over graph JSON cache"). A pipeline imported directly into those tables (e.g. an
        // old-bot migration) never gets a cache row written, so GraphJsonCache stays null while the
        // pipeline still executes — without this, the editor's GET returns nothing to render even
        // though the pipeline has real steps. Load and reconstruct from the rows whenever the cache is
        // absent so the editor always shows exactly what the engine would run.
        if (entity.GraphJsonCache is null)
        {
            List<PipelineStep> steps = await _db
                .PipelineSteps.Where(s => s.PipelineId == entity.Id)
                .Include(s => s.Conditions)
                .OrderBy(s => s.Order)
                .ToListAsync(ct);

            if (steps.Count > 0)
                return Result.Success(ToDto(entity, steps));
        }

        return Result.Success(ToDto(entity));
    }

    public async Task<Result<PipelineDto>> CreateAsync(
        string broadcasterId,
        CreatePipelineDto request,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure<PipelineDto>(
                $"Invalid channel ID '{broadcasterId}'.",
                "VALIDATION_FAILED"
            );

        Result<string?> graphValidation = await ValidateAndSerializeGraphAsync(
            request.GraphJsonCache,
            ct
        );
        if (!graphValidation.IsSuccess)
            return Result.Failure<PipelineDto>(
                graphValidation.ErrorMessage,
                graphValidation.ErrorCode
            );

        IReadOnlyList<PipelineInputDefinition> inputs = request.Inputs ?? [];
        Result inputsValid = PipelineInputs.ValidateDeclaration(inputs);
        if (inputsValid.IsFailure)
            return Result.Failure<PipelineDto>(inputsValid.ErrorMessage!, inputsValid.ErrorCode!);

        PipelineEntity entity = new()
        {
            BroadcasterId = broadcaster,
            Name = request.Name,
            Description = request.Description,
            IsEnabled = request.IsEnabled,
            TriggerKind = request.TriggerKind,
            GraphJsonCache = graphValidation.Value,
            ParameterNamesJson = inputs.Count == 0 ? null : JsonSerializer.Serialize(inputs),
        };

        await _unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                _db.Pipelines.Add(entity);
                await _db.SaveChangesAsync(token);
                await SyncStepRowsFromGraphAsync(
                    broadcaster,
                    entity.Id,
                    graphValidation.Value,
                    token
                );
                await _db.SaveChangesAsync(token);
            },
            ct
        );

        await PublishConfigChangedAsync(broadcaster, entity.Id, "created", ct);
        await InvalidateBoundCachesAsync(broadcaster, ct);

        return Result.Success(ToDto(entity) with { MissingSources = MissingSourcesFor(entity) });
    }

    public async Task<Result<PipelineDto>> UpdateAsync(
        string broadcasterId,
        Guid id,
        UpdatePipelineDto request,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure<PipelineDto>(
                $"Invalid channel ID '{broadcasterId}'.",
                "VALIDATION_FAILED"
            );

        PipelineEntity? entity = await _db.Pipelines.FirstOrDefaultAsync(
            p => p.BroadcasterId == broadcaster && p.Id == id,
            ct
        );

        if (entity is null)
            return Errors.NotFound<PipelineDto>("Pipeline", id.ToString());

        if (SavedAfter(entity, request.ExpectedUpdatedAt))
            return Result.Failure<PipelineDto>(
                "Someone else saved this pipeline after you opened it.",
                "CONCURRENCY_CONFLICT"
            );

        if (request.Inputs is not null)
        {
            Result inputsValid = PipelineInputs.ValidateDeclaration(request.Inputs);
            if (inputsValid.IsFailure)
                return Result.Failure<PipelineDto>(
                    inputsValid.ErrorMessage!,
                    inputsValid.ErrorCode!
                );
        }

        if (request.Name is not null)
        {
            Result<string> renamed = NameRules.Normalize(request.Name, 200);
            if (renamed.IsFailure)
                return renamed.ToTyped<PipelineDto>();
            entity.Name = renamed.Value;
        }
        if (request.Description is not null)
            entity.Description = request.Description;
        if (request.IsEnabled.HasValue)
            entity.IsEnabled = request.IsEnabled.Value;
        if (request.TriggerKind is not null)
            entity.TriggerKind = request.TriggerKind;
        bool graphChanged = false;
        if (request.GraphJsonCache is not null)
        {
            Result<string?> graphValidation = await ValidateAndSerializeGraphAsync(
                request.GraphJsonCache,
                ct
            );
            if (!graphValidation.IsSuccess)
                return Result.Failure<PipelineDto>(
                    graphValidation.ErrorMessage,
                    graphValidation.ErrorCode
                );

            entity.GraphJsonCache = graphValidation.Value;
            graphChanged = true;
        }
        if (request.Inputs is not null)
            entity.ParameterNamesJson =
                request.Inputs.Count == 0 ? null : JsonSerializer.Serialize(request.Inputs);

        await _unitOfWork.ExecuteInTransactionAsync(
            async token =>
            {
                await _db.SaveChangesAsync(token);
                if (graphChanged)
                {
                    await SyncStepRowsFromGraphAsync(
                        broadcaster,
                        entity.Id,
                        entity.GraphJsonCache,
                        token
                    );
                    await _db.SaveChangesAsync(token);
                }
            },
            ct
        );

        await PublishConfigChangedAsync(broadcaster, entity.Id, "updated", ct);
        await InvalidateBoundCachesAsync(broadcaster, ct);

        return Result.Success(ToDto(entity) with { MissingSources = MissingSourcesFor(entity) });
    }

    /// <summary>
    /// Whether the pipeline was saved after the version a save was built on. The browser reads the stamp to the
    /// millisecond, so both sides are compared at that precision. No version named: an older client, never refused.
    /// </summary>
    private static bool SavedAfter(PipelineEntity entity, DateTime? expectedUpdatedAt) =>
        expectedUpdatedAt is { } expected
        && ToMilliseconds(entity.UpdatedAt) != ToMilliseconds(expected);

    // A stored stamp is UTC even when the provider reads it back without a kind; only a local time is converted.
    private static long ToMilliseconds(DateTime stamp) =>
        stamp.Kind switch
        {
            DateTimeKind.Local => stamp.ToUniversalTime().Ticks,
            _ => stamp.Ticks,
        } / TimeSpan.TicksPerMillisecond;

    /// <summary>
    /// The browser sources the saved graph needs that are not open for the channel now. It only informs the
    /// dashboard: the save already succeeded, and a step that finds its source missing is skipped when it runs.
    /// </summary>
    private IReadOnlyList<MissingSourceDto> MissingSourcesFor(PipelineEntity entity)
    {
        if (entity.GraphJsonCache is null)
            return [];

        PipelineDefinition? definition = JsonSerializer.Deserialize<PipelineDefinition>(
            entity.GraphJsonCache
        );

        return OverlayOutputActions.MissingFor(
            (definition?.Steps ?? []).Select(step => step.Action.Type),
            _presence,
            entity.BroadcasterId
        );
    }

    /// <summary>
    /// S-PIPE-WRITE-SYMMETRY: the engine (<see cref="Platform.Pipeline.PipelineEngine"/>,
    /// "Step source priority") executes a bound pipeline from its normalized
    /// <see cref="PipelineStep"/>/<see cref="PipelineStepCondition"/> rows FIRST, falling back to
    /// <c>GraphJsonCache</c> only when no rows exist — the rows, not the cache, are execution truth.
    /// <see cref="CreateAsync"/>/<see cref="UpdateAsync"/> used to write only the cache, leaving those
    /// rows permanently empty for every dashboard-authored pipeline; that asymmetry is what turned a
    /// wire-binding bug into unrecoverable data loss (both representations landed empty at once — see
    /// <c>PipelineServiceLegacyStepsTests</c>). This replaces the pipeline's full row set from the
    /// validated graph on every create/update so the two representations can never diverge — a
    /// hard-delete-and-reinsert rather than a diff, since a saved pipeline's step count/order is fully
    /// re-derived from the incoming graph each time (no orphan rows survive a removal or reorder).
    /// <see cref="PipelineStep"/>/<see cref="PipelineStepCondition"/> are plain <c>BaseEntity</c> rows
    /// (not soft-deletable), so a hard delete here is the correct lifecycle, matching how the engine's
    /// own <c>LoadFromDbAsync</c> reads them back.
    /// </summary>
    private async Task SyncStepRowsFromGraphAsync(
        Guid broadcasterId,
        Guid pipelineId,
        string? graphJson,
        CancellationToken ct
    )
    {
        List<PipelineStep> existingSteps = await _db
            .PipelineSteps.Where(s => s.PipelineId == pipelineId)
            .Include(s => s.Conditions)
            .ToListAsync(ct);

        foreach (PipelineStep existingStep in existingSteps)
        {
            if (existingStep.Conditions.Count > 0)
                _db.PipelineStepConditions.RemoveRange(existingStep.Conditions);
        }

        if (existingSteps.Count > 0)
            _db.PipelineSteps.RemoveRange(existingSteps);

        if (graphJson is null)
            return;

        PipelineDefinition? definition = JsonSerializer.Deserialize<PipelineDefinition>(graphJson);
        if (definition is null)
            return;

        // This is a hard-delete-and-reinsert (see the class summary above), so every row gets a
        // fresh id on every save. A nested pipeline's parent_step_id references point at another
        // step's incoming wire id (from a prior GET), not a DB id — resolve those references against
        // the fresh ids assigned in this pass so parent/child links survive the round trip even
        // though the underlying rows are brand new each time. A flat pipeline never sets id/
        // parent_step_id, so this map stays empty and every step's ParentStepId resolves to null —
        // unchanged from today's behavior.
        Dictionary<string, Guid> idMap = new(StringComparer.Ordinal);
        Guid[] freshIds = new Guid[definition.Steps.Count];
        for (int i = 0; i < definition.Steps.Count; i++)
        {
            freshIds[i] = Guid.NewGuid();
            if (!string.IsNullOrEmpty(definition.Steps[i].Id))
                idMap[definition.Steps[i].Id!] = freshIds[i];
        }

        for (int i = 0; i < definition.Steps.Count; i++)
        {
            PipelineStepDefinition stepDef = definition.Steps[i];
            Guid? parentStepId = null;
            if (
                !string.IsNullOrEmpty(stepDef.ParentStepId)
                && idMap.TryGetValue(stepDef.ParentStepId!, out Guid mappedParentId)
            )
                parentStepId = mappedParentId;

            // Resource-id fields (run_code's code_script_id, send_webhook's endpoint, ...) arrive here in
            // whatever form the dashboard's picker sent — typically the 26-char ULID the API just served it
            // as — but every ICommandAction reading such a field back at execution time expects a raw Guid
            // (S045). ValidatePipelineAsync/ValidateAction already rejected anything that isn't a decodable
            // ULID-or-Guid, so this normalizes the accepted value into the canonical form before it is
            // persisted, rather than storing the wire form and leaving every future run to fail closed.
            ActionDefinition normalizedAction = _validator.NormalizeResourceIdFields(
                stepDef.Action
            );

            PipelineStep step = new()
            {
                Id = freshIds[i],
                PipelineId = pipelineId,
                BroadcasterId = broadcasterId,
                ParentStepId = parentStepId,
                Branch = stepDef.Branch,
                BlockKind = stepDef.BlockKind,
                BlockConfigJson = stepDef.BlockConfig?.GetRawText(),
                Order = stepDef.Order ?? i,
                ContinueOnError = stepDef.ContinueOnError,
                StopOnMatch = stepDef is { StopOnMatch: true, Condition: not null },
                ActionType = stepDef.Action.Type,
                ConfigJson = JsonSerializer.Serialize(normalizedAction),
                IsEnabled = true,
            };
            _db.PipelineSteps.Add(step);

            if (stepDef.Condition is not null)
            {
                _db.PipelineStepConditions.Add(
                    PipelineConditionRows.ToRow(stepDef.Condition, step.Id, broadcasterId)
                );
            }
        }
    }

    public async Task<Result> DeleteAsync(
        string broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result.Failure($"Invalid channel ID '{broadcasterId}'.", "VALIDATION_FAILED");

        PipelineEntity? entity = await _db.Pipelines.FirstOrDefaultAsync(
            p => p.BroadcasterId == broadcaster && p.Id == id,
            ct
        );

        if (entity is null)
            return Result.Failure($"Pipeline '{id}' was not found.", "NOT_FOUND");

        Guid pipelineId = entity.Id;

        // Deletes are soft (DeletedAt, not a real row removal — see the interceptor behind
        // _db.Pipelines.Remove), so the DB's own ON DELETE SET NULL on Commands/EventResponses/Timers
        // never fires: a hard delete would have cleared these automatically, a soft delete does not.
        // Left unbound, a referencing Command/ChatTrigger/Timer/EventResponse silently stops doing
        // anything the next time it fires — the caller loads a pipeline the query filter now hides and
        // gets nothing back — instead of surfacing as broken. Clear every reference explicitly so the
        // blast radius GetBlastRadiusAsync warns about is the blast radius that actually happens.
        await _db
            .Commands.Where(c => c.BroadcasterId == broadcaster && c.PipelineId == pipelineId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.PipelineId, (Guid?)null), ct);
        await _db
            .ChatTriggers.Where(t => t.BroadcasterId == broadcaster && t.PipelineId == pipelineId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.PipelineId, (Guid?)null), ct);
        await _db
            .Timers.Where(t => t.BroadcasterId == broadcaster && t.PipelineId == pipelineId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.PipelineId, (Guid?)null), ct);
        await _db
            .EventResponses.Where(r => r.BroadcasterId == broadcaster && r.PipelineId == pipelineId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.PipelineId, (Guid?)null), ct);

        _db.Pipelines.Remove(entity);
        await _db.SaveChangesAsync(ct);
        await PublishConfigChangedAsync(broadcaster, pipelineId, "deleted", ct);
        await InvalidateBoundCachesAsync(broadcaster, ct);

        return Result.Success();
    }

    public async Task<Result<PipelineBlastRadiusDto>> GetBlastRadiusAsync(
        string broadcasterId,
        Guid id,
        CancellationToken ct = default
    )
    {
        if (!Guid.TryParse(broadcasterId, out Guid broadcaster))
            return Result<PipelineBlastRadiusDto>.Failure(
                $"Invalid channel ID '{broadcasterId}'.",
                "VALIDATION_FAILED"
            );

        bool exists = await _db.Pipelines.AnyAsync(
            p => p.BroadcasterId == broadcaster && p.Id == id,
            ct
        );
        if (!exists)
            return Result<PipelineBlastRadiusDto>.Failure(
                $"Pipeline '{id}' was not found.",
                "NOT_FOUND"
            );

        List<string> commandNames = await _db
            .Commands.Where(c => c.BroadcasterId == broadcaster && c.PipelineId == id)
            .Select(c => c.Name)
            .ToListAsync(ct);

        List<string> chatTriggerPatterns = await _db
            .ChatTriggers.Where(t => t.BroadcasterId == broadcaster && t.PipelineId == id)
            .Select(t => t.Pattern)
            .ToListAsync(ct);

        List<string> timerNames = await _db
            .Timers.Where(t => t.BroadcasterId == broadcaster && t.PipelineId == id)
            .Select(t => t.Name)
            .ToListAsync(ct);

        List<string> eventResponseEventTypes = await _db
            .EventResponses.Where(r => r.BroadcasterId == broadcaster && r.PipelineId == id)
            .Select(r => r.EventType)
            .ToListAsync(ct);

        return Result<PipelineBlastRadiusDto>.Success(
            new PipelineBlastRadiusDto(
                commandNames.Count,
                commandNames,
                chatTriggerPatterns.Count,
                chatTriggerPatterns,
                timerNames.Count,
                timerNames,
                eventResponseEventTypes.Count,
                eventResponseEventTypes
            )
        );
    }

    /// <summary>
    /// A pipeline's steps are only ever reached through a bound <c>Command</c> or <c>ChatTrigger</c>, and both
    /// resolve the pipeline's <c>GraphJsonCache</c> once, at cache-load time, into <see cref="Domain.Platform.Interfaces.CachedCommand.PipelineGraphJson"/>
    /// / <see cref="Domain.Platform.Interfaces.CachedChatTrigger.PipelineGraphJson"/> — so a create, edit or
    /// delete here has to force BOTH hot-path caches to reload, or a bound command/trigger keeps running the old
    /// graph (edit) or a graph that no longer exists (delete) until the process restarts. Scoped to this one
    /// broadcaster's <see cref="ChannelContext"/> only — <see cref="IChannelRegistry"/>'s invalidation methods
    /// are a no-op for any channel that isn't currently registered, and never touch another tenant's entry.
    /// </summary>
    private async Task InvalidateBoundCachesAsync(Guid broadcasterId, CancellationToken ct)
    {
        await _registry.InvalidateCommandsAsync(broadcasterId, ct);
        await _registry.InvalidateChatTriggersAsync(broadcasterId, ct);
    }

    /// <summary>E5 dashboard live-sync: fired after every successful write so other open dashboards refetch.</summary>
    private Task PublishConfigChangedAsync(
        Guid broadcasterId,
        Guid pipelineId,
        string action,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcasterId,
                Domain = "pipelines",
                EntityId = pipelineId.ToString(),
                Action = action,
            },
            ct
        );

    public Task<Result<string?>> ValidateGraphAsync(
        object? graph,
        CancellationToken ct = default
    ) => ValidateAndSerializeGraphAsync(graph, ct);

    /// <summary>
    /// Save-time gate (S007): re-serializes the incoming graph to its exact wire JSON, deserializes it as
    /// the same <see cref="PipelineDefinition"/> shape <see cref="Platform.Pipeline.PipelineEngine"/> reads
    /// at execution time, and runs it through the existing <see cref="ICommandConfigValidator"/> — the same
    /// rules the optional "validate" editor endpoint enforces. Any client that skips that endpoint (import,
    /// automation, direct API) is now blocked here instead of failing live in front of viewers.
    /// Returns the exact JSON to persist on success, or a typed failure that leaves the caller's existing
    /// stored graph untouched.
    /// </summary>
    private async Task<Result<string?>> ValidateAndSerializeGraphAsync(
        object? graphJsonCache,
        CancellationToken ct
    )
    {
        if (graphJsonCache is null)
            return Result.Success<string?>(null);

        string rawJson = JsonSerializer.Serialize(graphJsonCache);

        PipelineDefinition? definition;
        try
        {
            definition = JsonSerializer.Deserialize<PipelineDefinition>(rawJson);
        }
        catch (JsonException ex)
        {
            return Result.Failure<string?>(
                $"Pipeline graph is not valid JSON: {ex.Message}",
                "INVALID_GRAPH"
            );
        }

        if (definition?.Steps.Any(HasEmptyCheck) == true)
            return Result.Failure<string?>(
                "A check has no rules yet. Add a rule or remove the check.",
                "EMPTY_CHECK"
            );

        Result<PipelineValidationResult> validation = await _validator.ValidatePipelineAsync(
            ToValidatorInput(definition ?? new PipelineDefinition()),
            ct
        );

        if (!validation.IsSuccess)
            return Result.Failure<string?>(validation.ErrorMessage, validation.ErrorCode);

        if (!validation.Value.IsValid)
            return Result.Failure<string?>(
                validation.Value.ErrorMessage,
                validation.Value.ErrorCode
            );

        return Result.Success<string?>(rawJson);
    }

    /// <summary>Maps the engine's action/condition graph shape onto the validator's input contract.
    /// A block-kind step (if/switch/loop/random_branch/try) carries a placeholder <see cref="ActionDefinition"/>
    /// with no registered <see cref="ICommandAction"/> behind it — the engine dispatches those on
    /// <see cref="PipelineStepDefinition.BlockKind"/> instead (PipelineEngine.cs:1312), never on
    /// <c>Action.Type</c> — so it is excluded here rather than fed to the known-action-type check, which
    /// would otherwise reject every nested-block save with "Unknown action type 'block'" (S-PIPE-TREE).</summary>
    // Only the editor's group shape can be empty; an old If with no check at all still saves and goes Yes.
    private static bool HasEmptyCheck(PipelineStepDefinition step) =>
        step.Condition is not null && PipelineCheckGroup.IsEmpty(step.Condition);

    private static PipelineGraphInput ToValidatorInput(PipelineDefinition definition) =>
        new([
            .. definition
                .Steps.Where(step => string.IsNullOrEmpty(step.BlockKind))
                .Select(step => new PipelineStepInput(
                    step.Action.Type,
                    step.Action.Parameters?.ToDictionary(kv => kv.Key, kv => (object?)kv.Value)
                        ?? new Dictionary<string, object?>(),
                    step.Condition?.Type,
                    step.Condition?.Parameters?.ToDictionary(kv => kv.Key, kv => (object?)kv.Value)
                )),
        ]);

    private static PipelineDto ToDto(PipelineEntity p)
    {
        JsonElement? graph = (p.GraphJsonCache is not null) switch
        {
            true => JsonSerializer.Deserialize<JsonElement>(p.GraphJsonCache),
            false => null,
        };

        return ToDto(p, graph);
    }

    /// <summary>Builds the DTO with its graph reconstructed from normalized <see cref="PipelineStep"/> rows,
    /// in the exact wire shape <see cref="PipelineDefinition"/> reads back (<c>steps[].action</c> /
    /// <c>steps[].condition</c>) — the same shape the editor's builder + <see cref="ValidateAndSerializeGraphAsync"/>
    /// already speak.</summary>
    private static PipelineDto ToDto(PipelineEntity p, List<PipelineStep> steps) =>
        ToDto(p, PipelineGraphBuilder.BuildGraph(steps));

    private static PipelineDto ToDto(PipelineEntity p, JsonElement? graph) =>
        new(
            p.Id,
            p.BroadcasterId.ToString(),
            p.Name,
            p.Description,
            p.IsEnabled,
            p.TriggerKind,
            graph,
            p.TriggerCount,
            p.LastTriggeredAt,
            p.CreatedAt,
            p.UpdatedAt,
            PipelineParameterNames.Parse(p.ParameterNamesJson)
        )
        {
            Inputs = PipelineInputs.Parse(p.ParameterNamesJson),
        };
}
