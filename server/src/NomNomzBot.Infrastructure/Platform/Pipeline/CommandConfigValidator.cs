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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>
/// Save-time, fail-closed validator. Enforces the capability-broker invariant:
/// no action config may carry raw url, secret, credential, or tenant data.
/// Unknown action types are rejected at save (consistency with fail-closed engine).
/// Also the S042b save-time guard for pipeline action fields: every field an action declares
/// <see cref="PipelineActionFieldDescriptor.Templated"/> is checked against
/// <see cref="TemplateHelperRegistry"/> for <see cref="TemplateHelperContext.Pipeline"/> — a numeric or
/// picker field is never touched, since only fields the action itself marks as templated are checked
/// (S042b requirement 4).
/// </summary>
public sealed class CommandConfigValidator : ICommandConfigValidator
{
    private static readonly HashSet<string> BannedConfigKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "url",
        "secret",
        "webhook_url",
        "api_key",
        "token",
        "password",
        "credential",
        "authorization",
        "bearer",
    };

    // Field kinds that reference one of the tenant's OWN owned-Guid entities — as opposed to
    // PipelineActionFieldKind.DiscordChannel/DiscordRole/TwitchUser/Reward, which are native ids from an
    // external platform and never carry our ULID wire form. The dashboard's picker for any of these returns
    // the id in whatever form the API last served it (a 26-char ULID), so all four decode the same way.
    private static readonly HashSet<PipelineActionFieldKind> OwnedIdFieldKinds = new()
    {
        PipelineActionFieldKind.ResourceId,
        PipelineActionFieldKind.Widget,
        PipelineActionFieldKind.Script,
        PipelineActionFieldKind.SoundClip,
        PipelineActionFieldKind.Asset,
        PipelineActionFieldKind.Pipeline,
        PipelineActionFieldKind.SavingsJar,
        PipelineActionFieldKind.Giveaway,
        PipelineActionFieldKind.WebhookEndpoint,
        PipelineActionFieldKind.Timer,
        PipelineActionFieldKind.ChatTrigger,
        PipelineActionFieldKind.VoiceTrigger,
        PipelineActionFieldKind.StoreItem,
    };

    // Patterns that indicate a value looks like a URL or credential (heuristic).
    private const string HttpScheme = "http";
    private const string BearerPrefix = "Bearer ";

    private readonly HashSet<string> _knownActionTypes;
    private readonly Dictionary<string, ICommandAction> _actionsByType;
    private readonly ITemplateHelperValidator _templateHelperValidator;

    public CommandConfigValidator(
        IEnumerable<ICommandAction> actions,
        ITemplateHelperValidator templateHelperValidator
    )
    {
        List<ICommandAction> materialized = [.. actions];
        _knownActionTypes = new(
            materialized.Select(a => a.ActionType),
            StringComparer.OrdinalIgnoreCase
        );
        _actionsByType = new(StringComparer.OrdinalIgnoreCase);
        foreach (ICommandAction action in materialized)
            _actionsByType[action.ActionType] = action;
        _templateHelperValidator = templateHelperValidator;
    }

    /// <summary>S042b: validates every field an action declares as templated against the pipeline
    /// helper registry, given the raw config for that step/action.</summary>
    private Result<PipelineValidationResult> ValidateTemplatedFields(
        string actionType,
        IReadOnlyDictionary<string, object?> config,
        IReadOnlyCollection<string> declaredVariables
    )
    {
        if (!_actionsByType.TryGetValue(actionType, out ICommandAction? action))
            return Result.Success(PipelineValidationResult.Valid());

        foreach (PipelineActionFieldDescriptor field in action.Fields.Where(f => f.Templated))
        {
            if (!config.TryGetValue(field.Name, out object? rawValue) || rawValue is null)
                continue;

            foreach (string template in ExtractTemplateStrings(rawValue))
            {
                Result validation = _templateHelperValidator.Validate(
                    template,
                    TemplateHelperContext.Pipeline,
                    declaredVariables
                );
                if (validation.IsFailure)
                    return Result.Success(
                        PipelineValidationResult.Invalid(
                            $"Field '{field.Name}': {validation.ErrorMessage}",
                            "UNKNOWN_TEMPLATE_HELPER"
                        )
                    );
            }
        }

        return Result.Success(PipelineValidationResult.Valid());
    }

    /// <summary>Every variable name a step of the pipeline writes for later steps — the fixed
    /// <see cref="ICommandAction.OutputVariables"/> of its action, and the value of each field an action marks
    /// <see cref="PipelineActionFieldDescriptor.DeclaresVariable"/>, or that field's
    /// <see cref="PipelineActionFieldDescriptor.DeclaredVariableDefault"/> when left empty. Nested block
    /// children arrive in the same flat step list, so one pass covers them.</summary>
    private HashSet<string> CollectDeclaredVariables(IReadOnlyList<PipelineStepInput> steps)
    {
        HashSet<string> names = new(PipelineEngineVariables.All, StringComparer.OrdinalIgnoreCase);
        foreach (PipelineStepInput step in steps)
        {
            if (!_actionsByType.TryGetValue(step.ActionType, out ICommandAction? action))
                continue;

            names.UnionWith(action.OutputVariables);
            foreach (
                PipelineActionFieldDescriptor field in action.Fields.Where(f => f.DeclaresVariable)
            )
            {
                string? name =
                    step.Config.TryGetValue(field.Name, out object? raw)
                    && ExtractTemplateStrings(raw ?? string.Empty).FirstOrDefault() is { } given
                    && !string.IsNullOrWhiteSpace(given)
                        ? given.Trim()
                        : field.DeclaredVariableDefault;
                if (name is not null)
                    names.Add(name);
            }
        }

        return names;
    }

    /// <summary>Validates every field an action declares <see cref="PipelineActionFieldKind.ResourceId"/> —
    /// a reference to one of the tenant's own entities (a code script, a webhook endpoint, a widget, ...).
    /// The dashboard's picker for such a field returns the id in whatever form the API last served it
    /// (a 26-char ULID), so a value that decodes as neither a ULID nor a raw Guid is a malformed reference
    /// that would otherwise only surface as a silent runtime failure the first time the step ran.</summary>
    private Result<PipelineValidationResult> ValidateResourceIdFields(
        string actionType,
        IReadOnlyDictionary<string, object?> config
    )
    {
        if (!_actionsByType.TryGetValue(actionType, out ICommandAction? action))
            return Result.Success(PipelineValidationResult.Valid());

        foreach (
            PipelineActionFieldDescriptor field in action.Fields.Where(f =>
                OwnedIdFieldKinds.Contains(f.Kind)
            )
        )
        {
            if (
                !config.TryGetValue(field.Name, out object? rawValue)
                || rawValue is not JsonElement { ValueKind: JsonValueKind.String } element
            )
                continue;

            string? value = element.GetString();
            if (string.IsNullOrEmpty(value))
                continue;

            if (!OwnedIdCodec.TryDecode(value, out _))
                return Result.Success(
                    PipelineValidationResult.Invalid(
                        $"Field '{field.Name}' is not a valid resource reference.",
                        "INVALID_RESOURCE_ID"
                    )
                );
        }

        return Result.Success(PipelineValidationResult.Valid());
    }

    /// <summary>A templated field's stored value is either a single string or, when
    /// <see cref="PipelineActionFieldDescriptor.Repeatable"/>, a JSON array of strings — both shapes
    /// arrive here as a boxed <see cref="JsonElement"/> (the engine's raw wire representation).</summary>
    private static IEnumerable<string> ExtractTemplateStrings(object rawValue)
    {
        if (rawValue is not JsonElement element)
        {
            if (rawValue is string s)
                yield return s;
            yield break;
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                yield return element.GetString() ?? string.Empty;
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                    if (item.ValueKind == JsonValueKind.String)
                        yield return item.GetString() ?? string.Empty;
                break;
        }
    }

    public Task<Result<PipelineValidationResult>> ValidatePipelineAsync(
        PipelineGraphInput graph,
        CancellationToken ct = default
    )
    {
        // A newly created pipeline always starts as an empty graph — the dashboard creates it with zero
        // steps, then the tree editor is where actions get added (PipelinesControllerTest's
        // "create_posts_an_empty_starter_graph..." pins this). A zero-step pipeline is a legitimate, if
        // inert, entity: ChatMessageHandler already tolerates and logs a pipeline command whose graph is
        // empty rather than treating it as an error. Rejecting it here would make every "New Pipeline"
        // and create-and-bind action in the app fail on its first save.

        if (graph.Steps.Count > 100)
            return Task.FromResult(
                Result.Success(
                    PipelineValidationResult.Invalid(
                        $"Pipeline exceeds maximum step count (100); has {graph.Steps.Count}.",
                        "STEP_COUNT_EXCEEDED"
                    )
                )
            );

        HashSet<string> declaredVariables = CollectDeclaredVariables(graph.Steps);

        foreach (PipelineStepInput step in graph.Steps)
        {
            // Check action type registration and key-level invariants from raw config.
            if (string.IsNullOrWhiteSpace(step.ActionType))
                return Task.FromResult(
                    Result.Success(
                        PipelineValidationResult.Invalid(
                            "A step has an empty action type.",
                            "MISSING_ACTION_TYPE"
                        )
                    )
                );

            if (!_knownActionTypes.Contains(step.ActionType))
                return Task.FromResult(
                    Result.Success(
                        PipelineValidationResult.Invalid(
                            $"Unknown action type '{step.ActionType}'.",
                            "UNKNOWN_ACTION_TYPE"
                        )
                    )
                );

            foreach (string key in step.Config.Keys)
            {
                if (BannedConfigKeys.Contains(key))
                    return Task.FromResult(
                        Result.Success(
                            PipelineValidationResult.Invalid(
                                $"Config key '{key}' is not allowed (broker-pattern invariant).",
                                "BANNED_CONFIG_KEY"
                            )
                        )
                    );
            }

            if (IsEmptyCheck(step))
                return Task.FromResult(
                    Result.Success(
                        PipelineValidationResult.Invalid(
                            "A check has no rules yet. Add a rule or remove the check.",
                            "EMPTY_CHECK"
                        )
                    )
                );

            Result<PipelineValidationResult> templateValidation = ValidateTemplatedFields(
                step.ActionType,
                step.Config,
                declaredVariables
            );
            if (!templateValidation.Value.IsValid)
                return Task.FromResult(templateValidation);

            Result<PipelineValidationResult> resourceIdValidation = ValidateResourceIdFields(
                step.ActionType,
                step.Config
            );
            if (!resourceIdValidation.Value.IsValid)
                return Task.FromResult(resourceIdValidation);
        }

        return Task.FromResult(Result.Success(PipelineValidationResult.Valid()));
    }

    // The same rule the save applies (PipelineService): only the editor's group shape can be empty.
    private static bool IsEmptyCheck(PipelineStepInput step)
    {
        if (step.ConditionType is null)
            return false;

        Dictionary<string, JsonElement> parameters = [];
        foreach (KeyValuePair<string, object?> entry in step.ConditionParams ?? [])
            if (entry.Value is JsonElement element)
                parameters[entry.Key] = element;

        return PipelineCheckGroup.IsEmpty(
            new ConditionDefinition { Type = step.ConditionType, Parameters = parameters }
        );
    }

    public Result<PipelineValidationResult> ValidateAction(ActionDefinition action)
    {
        if (string.IsNullOrWhiteSpace(action.Type))
            return Result.Success(
                PipelineValidationResult.Invalid(
                    "Action type must not be empty.",
                    "MISSING_ACTION_TYPE"
                )
            );

        if (!_knownActionTypes.Contains(action.Type))
            return Result.Success(
                PipelineValidationResult.Invalid(
                    $"Unknown action type '{action.Type}'. Register it as ICommandAction before using it in a pipeline.",
                    "UNKNOWN_ACTION_TYPE"
                )
            );

        if (action.Parameters is not null)
        {
            foreach (KeyValuePair<string, JsonElement> kv in action.Parameters)
            {
                if (BannedConfigKeys.Contains(kv.Key))
                    return Result.Success(
                        PipelineValidationResult.Invalid(
                            $"Config key '{kv.Key}' is not allowed in action configs (broker-pattern invariant).",
                            "BANNED_CONFIG_KEY"
                        )
                    );

                if (kv.Value.ValueKind == JsonValueKind.String)
                {
                    string strVal = kv.Value.GetString() ?? string.Empty;
                    if (
                        strVal.StartsWith(HttpScheme, StringComparison.OrdinalIgnoreCase)
                        && strVal.Contains("://")
                    )
                        return Result.Success(
                            PipelineValidationResult.Invalid(
                                $"Action config value for '{kv.Key}' appears to be a URL, which is not allowed (broker-pattern invariant).",
                                "URL_IN_CONFIG"
                            )
                        );

                    if (strVal.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
                        return Result.Success(
                            PipelineValidationResult.Invalid(
                                $"Action config value for '{kv.Key}' appears to be a credential, which is not allowed (broker-pattern invariant).",
                                "CREDENTIAL_IN_CONFIG"
                            )
                        );
                }
            }

            Dictionary<string, object?> paramsAsObjects = action.Parameters.ToDictionary(
                kv => kv.Key,
                kv => (object?)kv.Value
            );

            Result<PipelineValidationResult> templateValidation = ValidateTemplatedFields(
                action.Type,
                paramsAsObjects,
                []
            );
            if (!templateValidation.Value.IsValid)
                return templateValidation;

            Result<PipelineValidationResult> resourceIdValidation = ValidateResourceIdFields(
                action.Type,
                paramsAsObjects
            );
            if (!resourceIdValidation.Value.IsValid)
                return resourceIdValidation;
        }

        return Result.Success(PipelineValidationResult.Valid());
    }

    public ActionDefinition NormalizeResourceIdFields(ActionDefinition action)
    {
        if (
            action.Parameters is null
            || action.Parameters.Count == 0
            || !_actionsByType.TryGetValue(action.Type, out ICommandAction? handler)
        )
            return action;

        List<PipelineActionFieldDescriptor> resourceIdFields =
        [
            .. handler.Fields.Where(f => OwnedIdFieldKinds.Contains(f.Kind)),
        ];
        if (resourceIdFields.Count == 0)
            return action;

        Dictionary<string, JsonElement>? normalized = null;
        foreach (PipelineActionFieldDescriptor field in resourceIdFields)
        {
            if (
                !action.Parameters.TryGetValue(field.Name, out JsonElement raw)
                || raw.ValueKind != JsonValueKind.String
            )
                continue;

            string? value = raw.GetString();
            if (
                string.IsNullOrEmpty(value)
                || !OwnedIdCodec.TryDecode(value, out Guid decoded)
                || value == decoded.ToString()
            )
                continue;

            normalized ??= new Dictionary<string, JsonElement>(action.Parameters);
            normalized[field.Name] = JsonSerializer.SerializeToElement(decoded.ToString());
        }

        return (normalized is null) switch
        {
            true => action,
            false => new ActionDefinition { Type = action.Type, Parameters = normalized },
        };
    }
}
