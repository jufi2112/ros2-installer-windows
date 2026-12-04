using System.Text.Json;

namespace Ros2Setup;

public static class SetupConfiguration
{
    public static string DefaultEndpointCommit { get; } = ReadCommit("ros_tcp_endpoint_commit");
    public static string DefaultMessageCommit { get; } = ReadCommit("walkable_or_msgs_commit");
    public static string PointCloudInterfacesCommit { get; } = ReadCommit("point_cloud_interfaces_commit");

    public static string NormalizeCommit(string commit)
    {
        commit = commit.Trim();
        if (commit.Length != 40 || !commit.All(Uri.IsHexDigit))
            throw new ArgumentException("Enter a full 40-character commit SHA.");
        return commit.ToLowerInvariant();
    }

    private static string ReadCommit(string key)
    {
        using var stream = typeof(SetupConfiguration).Assembly.GetManifestResourceStream("config.json")!;
        using var json = JsonDocument.Parse(stream);
        return NormalizeCommit(json.RootElement.GetProperty(key).GetString()!);
    }
}
