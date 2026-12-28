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
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.PipelineActions;

namespace NomNomzBot.Infrastructure.Widgets.PipelineActions;

/// <summary>
/// Pipeline action <c>switch_widget</c>: switches one overlay on or off. An overlay that is open in OBS follows at
/// once, and its settings stay as they are.
/// Usage example: { "type": "switch_widget", "widget_id": "&lt;widget id&gt;", "state": "off" }
/// </summary>
public sealed class SwitchWidgetAction(IChannelRegistry channels, IWidgetService widgets)
    : SwitchActionBase(channels)
{
    public override string ActionType => "switch_widget";
    protected override string Noun => "overlay";
    protected override string TargetField => "widget_id";
    protected override PipelineActionFieldKind TargetKind => PipelineActionFieldKind.Widget;

    protected override async Task<Result<SwitchReading>> ReadAsync(
        Guid channel,
        string target,
        CancellationToken ct
    )
    {
        if (!OwnedIdCodec.TryDecode(target, out Guid id))
            return Missing();

        Result<WidgetDetail> widget = await widgets.GetAsync(channel.ToString(), id.ToString(), ct);
        return widget.IsSuccess switch
        {
            true => Result.Success(new SwitchReading(widget.Value.Name, widget.Value.IsEnabled)),
            false => widget.ToTyped<SwitchReading>(),
        };
    }

    protected override async Task<Result> WriteAsync(
        Guid channel,
        string target,
        bool on,
        CancellationToken ct
    ) =>
        await widgets.UpdateAsync(
            channel.ToString(),
            OwnedIdCodec.TryDecode(target, out Guid id) ? id.ToString() : string.Empty,
            new UpdateWidgetRequest { IsEnabled = on },
            ct
        );
}
