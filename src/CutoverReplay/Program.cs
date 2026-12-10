// Copyright (c) 2026 Pouria Jamali. SPDX-License-Identifier: MIT
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CutoverReplay;

internal static class Program
{
    public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

    internal static int Run(string[] args, TextWriter output, TextWriter errors)
    {
        try
        {
            if (args is not ["replay", _, _] and not ["render", _, _, _])
                throw new ArgumentException("Usage: replay <fixture.json> <expected.json> | render <fixture.json> <expected.json> <output.html>");

            var fixture = JsonSerializer.Deserialize<Fixture>(File.ReadAllText(args[1]), Replay.Json)
                ?? throw new ArgumentException("Fixture must be a JSON object.");
            var expected = JsonNode.Parse(File.ReadAllText(args[2])) as JsonObject
                ?? throw new ArgumentException("Expected evidence must be a JSON object.");
            var version = typeof(Program).Assembly.GetName().Version!.ToString(3);
            var report = Replay.Compare(fixture, expected, version);
            var json = JsonSerializer.Serialize(report, Replay.Json);

            if (args[0] == "replay")
                output.WriteLine(json);
            else
                Render(args[3], json);

            return report.Passed ? 0 : 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            errors.WriteLine(error.Message);
            return 2;
        }
    }

    private static void Render(string path, string json)
    {
        if (!string.Equals(Path.GetExtension(path), ".html", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Output must use the .html extension.");

        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("Timeline.html")
            ?? throw new InvalidOperationException("Embedded timeline template is missing.");
        using var reader = new StreamReader(resource);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        // The default JSON encoder escapes HTML-significant characters in fixture strings.
        File.WriteAllText(fullPath, reader.ReadToEnd().Replace("{{REPLAY_JSON}}", json, StringComparison.Ordinal));
    }
}
