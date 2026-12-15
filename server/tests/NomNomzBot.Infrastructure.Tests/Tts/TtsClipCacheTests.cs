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

using NomNomzBot.Infrastructure.Tts;

namespace NomNomzBot.Infrastructure.Tests.Tts;

public class TtsClipCacheTests
{
    [Fact]
    public void Overflow_DropsLeastRecentlyUsed_AndKeepsTouchedKey()
    {
        TtsClipCache cache = new(200);
        for (int i = 0; i < 200; i++)
            cache.Set($"k{i}", [(byte)i]);

        // Touch the oldest, so k1 becomes the true least-recent.
        Assert.True(cache.TryGet("k0", out byte[]? touched));
        Assert.Equal(new byte[] { 0 }, touched);

        cache.Set("k200", [200]);

        Assert.Equal(200, cache.Count);
        Assert.True(cache.Contains("k0"));
        Assert.False(cache.Contains("k1"));
        Assert.True(cache.Contains("k200"));
    }

    [Fact]
    public void Set_ExistingKey_ReplacesAudioWithoutGrowing()
    {
        TtsClipCache cache = new(2);
        cache.Set("a", [1]);
        cache.Set("a", [2]);

        Assert.Equal(1, cache.Count);
        Assert.True(cache.TryGet("a", out byte[]? audio));
        Assert.Equal(new byte[] { 2 }, audio);
    }
}
