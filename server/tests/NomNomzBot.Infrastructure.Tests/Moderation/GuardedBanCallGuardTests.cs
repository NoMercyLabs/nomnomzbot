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

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Source-scan guard: a Twitch ban starts at <c>GuardedBan</c>, so a new caller cannot ban the streamer or the
/// bot by accident. Only the callers that already check the target may call the transport directly.
/// </summary>
public sealed class GuardedBanCallGuardTests
{
    /// <summary>The guard itself, the moderation service (checks above its call) and the router-guarded provider.</summary>
    private static readonly string[] Allowed =
    [
        "GuardedBan.cs",
        "ModerationService.cs",
        "HelixChatProvider.cs",
    ];

    private static readonly Regex TransportName = new(
        @"\bITwitchModerationApi\s+(\w+)",
        RegexOptions.Compiled
    );

    private static readonly Regex BlockComment = new(
        @"/\*.*?\*/",
        RegexOptions.Compiled | RegexOptions.Singleline
    );

    private static readonly Regex LineComment = new(@"(?m)//.*$", RegexOptions.Compiled);

    [Fact]
    public void No_new_caller_bans_on_the_twitch_transport_without_the_guard()
    {
        List<string> offenders =
        [
            .. Directory
                .EnumerateFiles(ServerSourceRoot(), "*.cs", SearchOption.AllDirectories)
                .Where(file => !Allowed.Contains(Path.GetFileName(file)))
                .Where(file => IsOffence(File.ReadAllText(file)))
                .Select(file => Path.GetFileName(file))
                .Order(StringComparer.Ordinal),
        ];

        offenders.Should().BeEmpty("a Twitch ban goes through GuardedBan");
    }

    [Fact]
    public void The_scan_detects_a_direct_ban_and_accepts_a_guarded_one()
    {
        IsOffence("ITwitchModerationApi api; await api.BanUserAsync(id, user, null, ct);")
            .Should()
            .BeTrue();
        IsOffence("ITwitchModerationApi _api; await _api\n    .BanAsOperatorAsync(op, id, user);")
            .Should()
            .BeTrue();
        IsOffence("ITwitchModerationApi api; await api.BanUnlessProtectedAsync(db, id, user);")
            .Should()
            .BeFalse();
        IsOffence("ITwitchModerationApi Moderation { get; }\n/// helix.Moderation.BanUserAsync(x)")
            .Should()
            .BeFalse();
    }

    private static bool IsOffence(string source)
    {
        string code = LineComment.Replace(BlockComment.Replace(source, string.Empty), string.Empty);

        return TransportName
            .Matches(code)
            .Any(match =>
                Regex.IsMatch(
                    code,
                    $@"\b{match.Groups[1].Value}\s*\.\s*(BanUserAsync|BanAsOperatorAsync)\s*\("
                )
            );
    }

    private static string ServerSourceRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src")))
            directory = directory.Parent;

        directory.Should().NotBeNull("the test scans the server source tree");

        return Path.Combine(directory.FullName, "src");
    }
}
