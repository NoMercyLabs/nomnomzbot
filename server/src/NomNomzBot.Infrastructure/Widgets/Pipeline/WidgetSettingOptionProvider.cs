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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Widgets.Pipeline;

/// <summary>
/// Supplies the settings of the overlay in the step's <c>widget_id</c> for the <c>widget_setting</c> picker kind.
/// Only settings that hold one value are offered. The saved value is the setting's key; the secondary text is the
/// kind of value it takes.
/// </summary>
internal sealed class WidgetSettingOptionProvider(IWidgetService widgets) : IPipelineOptionProvider
{
    private const string WidgetField = "widget_id";

    public PipelineActionFieldKind Kind => PipelineActionFieldKind.WidgetSetting;

    public async Task<Result<PipelineOptionListResult>> GetOptionsAsync(
        Guid broadcasterId,
        PipelineOptionQuery request,
        CancellationToken ct = default
    )
    {
        if (!OwnedIdCodec.TryDecode(request.ContextValue(WidgetField), out Guid widgetId))
            return PipelineOptionPage.Unavailable("Choose an overlay first.");

        Result<WidgetSettingsSchema> form = await widgets.GetSettingsSchemaAsync(
            broadcasterId.ToString(),
            widgetId.ToString(),
            ct
        );
        if (form.IsFailure)
            return PipelineOptionPage.Unavailable(form.ErrorMessage!);

        return PipelineOptionPage.Of(
            form.Value.Fields.Where(WidgetSettingValue.IsSingle)
                .Select(field =>
                    PipelineOptionPage.Option(
                        field.Key,
                        WidgetSettingValue.NameOf(field, request.Language),
                        field.Type
                    )
                ),
            request
        );
    }
}
