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

using Microsoft.Data.Sqlite;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>
/// The single on-disk home for a self-host install's runtime data — the SQLite database, the rolling logs, and
/// the OS-vault key files — so everything lives in one discoverable, backup-able folder instead of scattered
/// relative to whatever directory the executable happened to be launched from. Defaults to the current user's
/// per-platform profile data directory — <c>%LOCALAPPDATA%\NomNomzBot</c> (Windows), <c>~/.local/share/NomNomzBot</c>
/// (Linux, XDG), <c>~/Library/Application Support/NomNomzBot</c> (macOS) — so a self-host install keeps its data
/// with the user that runs it. A container or operator overrides it with the <c>NOMNOMZ_DATA_DIR</c> environment
/// variable (the Docker image points it at a mounted volume).
/// </summary>
public static class SelfHostDataPaths
{
    /// <summary>The resolved base data directory (created on first access).</summary>
    public static string BaseDirectory { get; } = ResolveBaseDirectory();

    public static string DatabaseFile => Path.Combine(BaseDirectory, "nomnomz.db");

    // Pooling off: Microsoft.Data.Sqlite's pool can hand one native handle to two connections when several
    // threads open at once (ReclaimLeakedConnections vs Activate; dotnet/efcore#36591, #37668), which fails as
    // SQLite Error 5 on close.
    public static string SqliteConnectionString =>
        new SqliteConnectionStringBuilder
        {
            DataSource = DatabaseFile,
            Pooling = false,
        }.ConnectionString;

    public static string LogsDirectory => Ensure(Path.Combine(BaseDirectory, "logs"));

    public static string KeysDirectory => Ensure(Path.Combine(BaseDirectory, "keys"));

    /// <summary>The ASP.NET Core Data Protection key ring, shared by every process on this data directory.</summary>
    public static string DataProtectionKeysDirectory =>
        Ensure(Path.Combine(BaseDirectory, "dataprotection-keys"));

    /// <summary>Durable storage for broadcaster-uploaded sound clips (spec P.18).</summary>
    public static string SoundClipsDirectory => Ensure(Path.Combine(BaseDirectory, "sound-clips"));

    /// <summary>The pre-made introduction clip of each TTS voice, so a voice preview plays without a provider call.</summary>
    public static string TtsSamplesDirectory => Ensure(Path.Combine(BaseDirectory, "tts-samples"));

    /// <summary>The converted WebP copies of remote overlay images; size-capped, safe to delete at any time.</summary>
    public static string OverlayImageCacheDirectory =>
        Ensure(Path.Combine(BaseDirectory, "overlay-image-cache"));

    /// <summary>Durable storage for broadcaster-uploaded media assets (the widget/overlay asset library).</summary>
    public static string AssetsDirectory => Ensure(Path.Combine(BaseDirectory, "assets"));

    /// <summary>
    /// The file that records the TCP port this install has committed to (deployment-distribution §6). Written the
    /// first time the bot binds a self-host loopback port; read on every later boot so the port — and therefore the
    /// OAuth redirect URLs registered against it — stays stable. Delete it to let the bot re-pick its port.
    /// </summary>
    public static string ListenPortFile => Path.Combine(BaseDirectory, "listen-port");

    private static string ResolveBaseDirectory()
    {
        string? overrideDir = Environment.GetEnvironmentVariable("NOMNOMZ_DATA_DIR");
        string baseDir = !string.IsNullOrWhiteSpace(overrideDir) switch
        {
            true => overrideDir,
            false => Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.Create
                ),
                "NomNomzBot"
            ),
        };
        return Ensure(baseDir);
    }

    private static string Ensure(string directory)
    {
        Directory.CreateDirectory(directory);
        return directory;
    }
}
