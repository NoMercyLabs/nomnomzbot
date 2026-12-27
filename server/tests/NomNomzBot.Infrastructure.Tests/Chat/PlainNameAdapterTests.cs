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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.Adapters;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Stoney, 2026-12-27: "colors need to apply with and without the @". A name typed without the @ becomes a mention in
/// the color of that person, also right after a restart, and nothing else in the line changes.
/// </summary>
public sealed class PlainNameAdapterTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid Channel = Guid.Parse("0197b2c0-0000-7000-8000-0000000000ef");

    private readonly ChatColorTestDbContext _db = ChatColorTestDbContext.New();
    private readonly ServiceProvider _provider;
    private readonly ChatterNameMemory _memory;

    public PlainNameAdapterTests()
    {
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(_db);
        _provider = services.BuildServiceProvider();
        _memory = new(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            new FakeTimeProvider(Now)
        );
    }

    public void Dispose() => _provider.Dispose();

    private async Task StoreLineAsync(string login, string displayName, string? color, double hours)
    {
        _db.ChatMessages.Add(
            new()
            {
                Id = Guid.NewGuid().ToString(),
                BroadcasterId = Channel,
                UserId = $"id-{login}",
                Username = login,
                DisplayName = displayName,
                UserType = "viewer",
                ColorHex = color,
                Message = "hi",
                CreatedAt = Now.UtcDateTime.AddHours(-hours),
            }
        );
        await _db.SaveChangesAsync();
    }

    private async Task<List<ChatMessageFragment>> DecorateAsync(string text, bool html = false)
    {
        ChatDecorationContext context = new()
        {
            BroadcasterId = Channel,
            Fragments = [new() { Type = "text", Text = text }],
            SenderMayRenderHtml = html,
        };
        await new ExplodeTextAdapter().DecorateAsync(context);
        PlainNameAdapter adapter = new(_memory);
        if (adapter.AppliesTo(context))
            await adapter.DecorateAsync(context);
        await new ImplodeTextAdapter().DecorateAsync(context);
        string.Concat(context.Fragments.Select(fragment => fragment.Text)).Should().Be(text);
        return context.Fragments;
    }

    [Theory]
    [InlineData("hi mapleleaf", "mapleleaf")]
    [InlineData("hi MapleLeaf!", "MapleLeaf")]
    [InlineData("(mapleleaf), hi", "mapleleaf")]
    [InlineData("that is mapleleaf's cat", "mapleleaf")]
    [InlineData("hi @mapleleaf", "@mapleleaf")]
    public async Task A_name_of_a_recent_chatter_gets_their_color(string text, string name)
    {
        await StoreLineAsync("mapleleaf", "MapleLeaf", "#00FF7F", hours: 2);

        List<ChatMessageFragment> fragments = await DecorateAsync(text);

        ChatMessageFragment mention = fragments.Single(fragment => fragment.Type == "mention");
        mention.Text.Should().Be(name);
        mention.MentionUserId.Should().Be("id-mapleleaf");
        mention.MentionColorHex.Should().Be("#00FF7F");
    }

    [Theory]
    [InlineData("see mapleleaf.example.com")]
    [InlineData("!mapleleaf")]
    [InlineData("mapleleafs are red")]
    [InlineData("hello there")]
    public async Task A_word_that_only_holds_a_name_stays_text(string text)
    {
        await StoreLineAsync("mapleleaf", "MapleLeaf", "#00FF7F", hours: 2);

        (await DecorateAsync(text)).Should().OnlyContain(fragment => fragment.Type == "text");
    }

    [Fact]
    public async Task Someone_who_chatted_yesterday_is_not_a_recent_chatter()
    {
        await StoreLineAsync("mapleleaf", "MapleLeaf", "#00FF7F", hours: 30);

        (await DecorateAsync("hi mapleleaf"))
            .Should()
            .OnlyContain(fragment => fragment.Type == "text");
    }

    [Fact]
    public async Task A_new_line_brings_a_new_chatter_and_a_new_color()
    {
        await StoreLineAsync("mapleleaf", "MapleLeaf", "#00FF7F", hours: 2);
        await DecorateAsync("hi mapleleaf");

        _memory.Remember(Channel, new("id-mapleleaf", "mapleleaf", "MapleLeaf", "#FF69B4"));
        _memory.Remember(Channel, new("id-oakey", "oakey", "Oakey", null));

        List<ChatMessageFragment> fragments = await DecorateAsync("mapleleaf and oakey");
        fragments
            .Where(fragment => fragment.Type == "mention")
            .Select(fragment => (fragment.Text, fragment.MentionColorHex))
            .Should()
            .Equal(("mapleleaf", "#FF69B4"), ("oakey", null));
    }

    [Fact]
    public async Task A_name_inside_posted_html_is_left_alone()
    {
        await StoreLineAsync("mapleleaf", "MapleLeaf", "#00FF7F", hours: 2);

        (await DecorateAsync("<b title=\" mapleleaf \">x</b>", html: true))
            .Should()
            .OnlyContain(fragment => fragment.Type == "text");
    }
}
