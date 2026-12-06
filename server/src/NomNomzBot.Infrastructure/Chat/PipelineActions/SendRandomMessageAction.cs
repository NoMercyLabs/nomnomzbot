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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Picking;
using NomNomzBot.Domain.Chat.Interfaces;

namespace NomNomzBot.Infrastructure.Chat.PipelineActions;

/// <summary>
/// Sends one line picked at random from an inline list, never the line sent last time. It gives every responder
/// (timer, chat trigger, reward, event response) the random reply a command has. The send itself is
/// <see cref="SendMessageAction"/>'s, so the sender, the reply target and the overlay HTML behave the same.
/// </summary>
public sealed class SendRandomMessageAction : ICommandAction
{
    private readonly SendMessageAction _send;

    public string ActionType => "send_random_message";

    public LocalizedText Category => new("pipeline.category.chat");

    public LocalizedText Description => new("pipeline.send_random_message.description");
    public bool ResolvesOwnTemplates => true;

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new PipelineActionFieldDescriptor(
                "messages",
                PipelineActionFieldKind.TextList,
                Required: true,
                Templated: true,
                Description: new("pipeline.send_random_message.messages.help")
            ),
            .. SendMessageAction.DeliveryFields,
        ];

    public SendRandomMessageAction(
        IChatProvider chat,
        ITemplateResolver resolver,
        IReplyDispatcher replies
    )
    {
        _send = new(chat, resolver, replies);
    }

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        IReadOnlyList<string> messages = action.GetStringList("messages");
        if (messages.Count == 0)
            return ActionResult.Failure(
                "send_random_message requires at least one line in 'messages'"
            );

        // The pool's own text scopes the no-repeat memory: two steps with different lists never share it.
        string line = NoImmediateRepeatPicker.Pick(
            messages,
            $"{ctx.BroadcasterId}:send_random_message:{string.Join('\n', messages).GetHashCode()}"
        );
        return await _send.SendTemplateAsync(ctx, action, line);
    }
}
