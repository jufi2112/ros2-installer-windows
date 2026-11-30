using System.Text.Json;

namespace Ros2Setup;

public static class SetupConfiguration
{
    public static string DefaultMessageCommit { get; } = ReadMessageCommit();

    public static string NormalizeMessageCommit(string commit)
    {
        commit = commit.Trim();
        if (commit.Length != 40 || !commit.All(Uri.IsHexDigit))
            throw new ArgumentException("Enter a full 40-character commit SHA from the walkable_or_msgs main branch.");
        return commit.ToLowerInvariant();
    }

    private static string ReadMessageCommit()
    {
        using var stream = typeof(SetupConfiguration).Assembly.GetManifestResourceStream("config.json")!;
        using var json = JsonDocument.Parse(stream);
        return NormalizeMessageCommit(json.RootElement.GetProperty("walkable_or_msgs_commit").GetString()!);
    }
}
