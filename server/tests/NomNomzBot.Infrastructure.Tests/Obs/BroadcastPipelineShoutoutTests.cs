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

using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// A shoutout can run a pipeline too. A helper without the broadcast right cannot make it end the stream, and
/// keeps every other freedom over the shoutout message.
/// </summary>
public sealed class BroadcastPipelineShoutoutTests : IDisposable
{
    private readonly BroadcastGuardRig _rig = new();
    private readonly BindingTarget _endStream;

    public BroadcastPipelineShoutoutTests() =>
        _endStream = BroadcastGuardRig.Pipeline(
            _rig.AddPipeline("End stream", BroadcastGuardRig.EndStream)
        );

    public void Dispose() => _rig.Dispose();

    private static Task<Result> SaveAsync(
        IServiceProvider services,
        string? template,
        BindingTarget? target
    ) =>
        services
            .GetRequiredService<IShoutoutMessageService>()
            .SaveTemplateAsync(BroadcastGuardRig.Channel, template, target);

    private string Stored(string column) => _rig.Column(typeof(Channel), column);

    private string StoredPipeline() => Stored("ShoutoutPipelineId");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_a_person_with_the_right_makes_a_shoutout_end_the_stream(
        bool mayBroadcast
    )
    {
        _rig.MayBroadcast = mayBroadcast;

        Result result = await _rig.RunAsHelperAsync(services =>
            SaveAsync(services, "Go follow!", _endStream)
        );

        result.IsSuccess.Should().Be(mayBroadcast, result.ErrorMessage);
        if (mayBroadcast)
        {
            StoredPipeline().Should().ContainEquivalentOf(_endStream.Id);
            return;
        }
        result.ErrorCode.Should().Be("FORBIDDEN");
        result.ErrorMessage.Should().Contain("End stream").And.Contain("obs:control:broadcast");
        StoredPipeline().Should().BeEmpty();
        Stored("ShoutoutTemplate").Should().BeEmpty();
    }

    [Fact]
    public async Task A_helper_changes_the_message_and_takes_the_pipeline_away()
    {
        (await _rig.RunAsync(services => SaveAsync(services, "Old", _endStream)))
            .IsSuccess.Should()
            .BeTrue("the bot itself saves it");

        // The form sends the stored target back.
        Result message = await _rig.RunAsHelperAsync(services =>
            SaveAsync(services, " New ", _endStream)
        );
        message.IsSuccess.Should().BeTrue(message.ErrorMessage);
        Stored("ShoutoutTemplate").Should().Be("New");
        StoredPipeline().Should().ContainEquivalentOf(_endStream.Id);

        Result removed = await _rig.RunAsHelperAsync(services =>
            SaveAsync(services, "New", new(BindingTargetKind.Pipeline))
        );
        removed.IsSuccess.Should().BeTrue(removed.ErrorMessage);
        StoredPipeline().Should().BeEmpty();
    }

    [Fact]
    public async Task A_message_over_450_characters_is_a_validation_error_and_is_not_saved()
    {
        Result tooLong = await _rig.RunAsync(services =>
            SaveAsync(services, new string('a', 451), target: null)
        );

        tooLong.ErrorCode.Should().Be("VALIDATION_FAILED");
        Stored("ShoutoutTemplate").Should().BeEmpty();

        Result longest = await _rig.RunAsync(services =>
            SaveAsync(services, new string('a', 450), target: null)
        );

        longest.IsSuccess.Should().BeTrue(longest.ErrorMessage);
    }

    [Fact]
    public async Task A_message_with_an_unknown_placeholder_or_channel_is_not_saved()
    {
        Result placeholder = await _rig.RunAsync(services =>
            SaveAsync(services, "{{no_such_helper user}}", target: null)
        );
        Result channel = await _rig.RunAsync(services =>
            services
                .GetRequiredService<IShoutoutMessageService>()
                .SaveTemplateAsync(Guid.CreateVersion7(), "Hi", target: null)
        );

        placeholder.IsFailure.Should().BeTrue();
        channel.ErrorCode.Should().Be("NOT_FOUND");
        Stored("ShoutoutTemplate").Should().BeEmpty();
    }
}
