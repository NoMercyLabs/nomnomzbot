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

using System.Text.RegularExpressions;
using FluentAssertions;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Source-scan guard: a chat line from the music folder goes out through <c>MusicChat</c>, which tags it as a
/// fun reply. A file that reaches a chat sender itself would send a line with no kind, and the dashboard would
/// show it although the streamer switched fun and music replies off.
/// </summary>
public sealed class MusicChatGuardTests
{
    private const string Helper = "MusicChat.cs";

    private static readonly Regex ChatSender = new(
        @"\b(IChatProvider|IReplyDispatcher|IOperatorChatSender|IInboundOriginChatSender)\b|\.(SendMessageAsync|SendReplyAsync|SendMessageAsBroadcasterAsync)\s*\(",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(5)
    );

    private static readonly Regex Comment = new(
        @"/\*[\s\S]*?\*/|//[^\r\n]*",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(5)
    );

    [Fact]
    public void Only_the_music_chat_helper_reaches_a_chat_sender()
    {
        string musicRoot = Path.Combine(
            ServerSourceTree.Root(),
            "NomNomzBot.Infrastructure",
            "Music"
        );

        List<string> offenders =
        [
            .. Directory
                .EnumerateFiles(musicRoot, "*.cs", SearchOption.AllDirectories)
                .Where(file => Path.GetFileName(file) != Helper)
                .Where(file => IsOffence(File.ReadAllText(file)))
                .Select(file => Path.GetRelativePath(musicRoot, file).Replace('\\', '/'))
                .OrderBy(path => path, StringComparer.Ordinal),
        ];

        offenders.Should().BeEmpty("every music line is sent through MusicChat, so it has a kind");
    }

    [Fact]
    public void The_scan_sees_a_sender_and_ignores_a_comment()
    {
        IsOffence("await chat.SendMessageAsync(id, text, ct);").Should().BeTrue();
        IsOffence("private readonly IChatProvider _chat;").Should().BeTrue();
        IsOffence("// IChatProvider is only named here").Should().BeFalse();
        IsOffence("await _chat.SendAsync(ctx, text);").Should().BeFalse();
    }

    private static bool IsOffence(string source) =>
        ChatSender.IsMatch(Comment.Replace(source, string.Empty));
}
