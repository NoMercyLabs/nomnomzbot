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
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Widgets.PipelineActions;

/// <summary>
/// Pipeline action <c>set_widget_setting</c>: changes one setting of one overlay and keeps the others. An overlay
/// that is open in OBS follows at once. A value that does not fit the setting is refused, and nothing changes.
/// Usage example: { "type": "set_widget_setting", "widget_id": "&lt;widget id&gt;", "setting": "accent", "value": "#ff8800" }
/// </summary>
public sealed class SetWidgetSettingAction(IChannelRegistry channels, IWidgetService widgets)
    : ICommandAction
{
    public string ActionType => "set_widget_setting";

    public LocalizedText Category => new("pipeline.category.widgets");

    public LocalizedText Description => new("pipeline.set_widget_setting.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "widget_id",
                PipelineActionFieldKind.Widget,
                Required: true,
                Description: new("pipeline.set_widget_setting.widget_id.help")
            ),
            new(
                "setting",
                PipelineActionFieldKind.WidgetSetting,
                Required: true,
                Description: new("pipeline.set_widget_setting.setting.help")
            ),
            new(
                "value",
                PipelineActionFieldKind.Text,
                Templated: true,
                Description: new("pipeline.set_widget_setting.value.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        if (!OwnedIdCodec.TryDecode(action.GetString("widget_id"), out Guid widgetId))
            return Failed(Result.Failure("This step has no overlay yet.", "VALIDATION_FAILED"));

        string channel = PipelineConfigChannel.Of(channels, ctx).ToString();
        Result<WidgetSettingsSchema> form = await widgets.GetSettingsSchemaAsync(
            channel,
            widgetId.ToString(),
            ctx.CancellationToken
        );
        if (form.IsFailure)
            return Failed(form);

        string key = action.GetText("setting");
        WidgetSettingsField? field = form.Value.Fields.FirstOrDefault(known => known.Key == key);
        if (field is null)
            return Failed(
                Result.Failure(
                    $"The overlay has no setting '{key}'. Choose another one in the step.",
                    "VALIDATION_FAILED"
                )
            );

        string typed = action.GetText("value");
        // Words nobody typed after the command stay as written; a text setting would show them on stream.
        if (typed.Contains("{args"))
            return Failed(
                Result.Failure("No value was typed after the command.", "VALIDATION_FAILED")
            );

        Result<object?> value = WidgetSettingValue.Read(field, typed);
        if (value.IsFailure)
            return Failed(value);

        Result<WidgetDetail> saved = await SaveAsync(
            channel,
            widgetId.ToString(),
            key,
            value.Value,
            ctx.CancellationToken
        );
        return saved.IsSuccess switch
        {
            true => ActionResult.Success(
                $"'{WidgetSettingValue.NameOf(field)}' of overlay '{saved.Value.Name}' is changed"
            ),
            false => Failed(saved),
        };
    }

    // A save replaces every setting, so the ones that stay go along.
    private async Task<Result<WidgetDetail>> SaveAsync(
        string channel,
        string widgetId,
        string key,
        object? value,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> widget = await widgets.GetAsync(channel, widgetId, ct);
        if (widget.IsFailure)
            return widget;

        Dictionary<string, object?> settings = new(widget.Value.Settings) { [key] = value };
        return await widgets.UpdateAsync(
            channel,
            widgetId,
            new UpdateWidgetRequest { Settings = settings },
            ct
        );
    }

    private static ActionResult Failed(Result refused) =>
        refused.ErrorCode switch
        {
            "NOT_FOUND" => ActionResult.Failure(
                "The overlay of this step no longer exists. Choose another one in the step.",
                refused.ErrorCode
            ),
            _ => ActionResult.Failure(
                refused.ErrorMessage ?? "The setting could not be changed.",
                refused.ErrorCode
            ),
        };
}
