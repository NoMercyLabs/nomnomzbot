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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Integrations.Dtos;
using NomNomzBot.Domain.Tts.Entities;

namespace NomNomzBot.Infrastructure.Tests.Integrations;

/// <summary>
/// Taking back all access of a linked YouTube channel ends the voice keys saved on that channel, and never those
/// of the main channel. Runs the production registrations.
/// </summary>
public sealed class LinkedChannelVoiceKeysTests
{
    [Fact]
    public async Task Ending_the_linked_channel_removes_its_own_voice_keys_and_leaves_those_of_the_main_channel()
    {
        await using ChannelAccessHarness harness = await ChannelAccessHarness.StartAsync();
        Guid main = await harness.AddChannelAsync("streamer");
        Guid linked = await harness.AddLinkedYouTubeAsync(main);
        await harness.AddTtsKeysAsync(main);
        await harness.InScopeAsync<IApplicationDbContext>(async database =>
        {
            database.TtsConfigs.Add(
                new()
                {
                    BroadcasterId = linked,
                    AzureApiKeyCipher = "older-azure-key",
                    ElevenLabsApiKeyCipher = "older-eleven-key",
                }
            );
            await database.SaveChangesAsync();
        });

        ChannelTokenRevocationDto ended = await harness.TakeBackAllAccessAsync(linked);

        ended
            .Disconnected.Should()
            .Contain(ChannelAccessParts.AzureVoiceKey)
            .And.Contain(ChannelAccessParts.ElevenLabsVoiceKey);
        await harness.InScopeAsync<IApplicationDbContext>(async database =>
        {
            Dictionary<Guid, TtsConfig> speech = await database.TtsConfigs.ToDictionaryAsync(
                config => config.BroadcasterId
            );
            speech[linked].AzureApiKeyCipher.Should().BeNull();
            speech[linked].ElevenLabsApiKeyCipher.Should().BeNull();
            speech[main].AzureApiKeyCipher.Should().NotBeNull();
            speech[main].ElevenLabsApiKeyCipher.Should().NotBeNull();
        });
    }
}
