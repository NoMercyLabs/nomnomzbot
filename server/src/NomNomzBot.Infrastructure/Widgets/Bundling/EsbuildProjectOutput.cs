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

using System.Text.Json;

namespace NomNomzBot.Infrastructure.Widgets.Bundling;

/// <summary>
/// What esbuild made of an untrusted project, with the list of files it read. esbuild follows <c>../config.json</c>
/// and <c>/etc/app.json</c> to the server's own disk and leaves an <c>https://</c> import for the browser, so a build
/// only counts when everything it used is a file of the project.
/// </summary>
internal sealed record EsbuildProjectOutput(string Code, string? Css, string? OutsideImport)
{
    // In the project root, so the paths in a source map stay relative to the project.
    private const string CodeFile = "__nnz_bundle__.js";
    private const string CssFile = "__nnz_bundle__.css";
    private const string ReportFile = "__nnz_bundle__.json";

    private static readonly HashSet<string> CodeImports = new(StringComparer.Ordinal)
    {
        "import-statement",
        "dynamic-import",
        "require-call",
        "require-resolve",
    };

    public static readonly IReadOnlyList<string> Arguments =
    [
        "--outfile=" + CodeFile,
        "--metafile=" + ReportFile,
    ];

    public static string OutsideMessage(string import) =>
        $"'{import}' cannot be used: only the project's own files can be imported.";

    /// <summary>True for a file esbuild names outside the project folder it ran in.</summary>
    public static bool IsOutside(string? file) =>
        file is not null
        && (
            file.StartsWith("..", StringComparison.Ordinal)
            || file.StartsWith('/')
            || file.Contains(':')
        );

    /// <summary>Reads a finished build. <paramref name="standardOutput"/> is used when no file was written.</summary>
    public static EsbuildProjectOutput Read(
        string workDir,
        string standardOutput,
        params string[] allowedPackages
    )
    {
        string code = Path.Combine(workDir, CodeFile);
        if (!File.Exists(code))
            return new(standardOutput, null, null);

        string css = Path.Combine(workDir, CssFile);
        return new(
            File.ReadAllText(code),
            File.Exists(css) ? File.ReadAllText(css) : null,
            FindOutsideImport(File.ReadAllText(Path.Combine(workDir, ReportFile)), allowedPackages)
        );
    }

    private static string? FindOutsideImport(string report, string[] allowedPackages)
    {
        using JsonDocument document = JsonDocument.Parse(report);
        foreach (JsonProperty input in document.RootElement.GetProperty("inputs").EnumerateObject())
        {
            foreach (JsonElement import in input.Value.GetProperty("imports").EnumerateArray())
            {
                string path = import.GetProperty("path").GetString() ?? string.Empty;
                bool external =
                    import.TryGetProperty("external", out JsonElement flag) && flag.GetBoolean();
                bool refused = external switch
                {
                    true => CodeImports.Contains(
                        import.GetProperty("kind").GetString() ?? string.Empty
                    ) && !allowedPackages.Contains(path),
                    false => IsOutside(path),
                };
                if (!refused)
                    continue;

                // What the author wrote; the resolved path would tell where the server keeps its files.
                return import.TryGetProperty("original", out JsonElement original) switch
                {
                    true => original.GetString(),
                    false => path,
                };
            }
        }
        return null;
    }
}
