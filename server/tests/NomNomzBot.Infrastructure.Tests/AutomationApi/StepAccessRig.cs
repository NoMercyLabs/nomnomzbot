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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Infrastructure.AutomationApi;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.AutomationApi;

/// <summary>
/// The real <see cref="AutomationStepAccess"/> over three real step names. Everyone holds every right until a
/// test takes one away with <see cref="Take"/>.
/// </summary>
internal sealed class StepAccessRig
{
    public const string Chat = "send_message";
    public const string Music = "music_play";
    public const string Stream = "obs_streaming";

    private readonly HashSet<(Guid Person, string Right)> _taken = [];

    public StepAccessRig()
    {
        ServiceCollection services = new();
        foreach (string step in new[] { Chat, Music, Stream })
        {
            ICommandAction action = Substitute.For<ICommandAction>();
            action.ActionType.Returns(step);
            services.AddSingleton(action);
        }

        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(!_taken.Contains((call.ArgAt<Guid>(0), call.ArgAt<string>(2))))
            );

        Access = new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            authorization
        );
    }

    public AutomationStepAccess Access { get; }

    /// <summary>From now on this person holds none of the rights of <paramref name="step"/>.</summary>
    public void Take(Guid person, string step)
    {
        foreach (string right in StepRights.Of(step))
            _taken.Add((person, right));
    }
}
