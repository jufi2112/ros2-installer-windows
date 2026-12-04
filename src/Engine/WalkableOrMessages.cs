using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;

namespace Ros2Setup;

internal sealed record OfflineManifest(
    [property: JsonPropertyName("release")] string Release,
    [property: JsonPropertyName("ros_tcp_endpoint_commit")] string? EndpointCommit,
    [property: JsonPropertyName("ros_tcp_endpoint_sha256")] string? EndpointSha256,
    [property: JsonPropertyName("walkable_or_msgs_commit")] string? MessagesCommit,
    [property: JsonPropertyName("walkable_or_msgs_sha256")] string? MessagesSha256,
    [property: JsonPropertyName("point_cloud_interfaces_commit")] string? PointCloudInterfacesCommit,
    [property: JsonPropertyName("point_cloud_interfaces_sha256")] string? PointCloudInterfacesSha256)
{
    public const string FileName = "offline.json";

    public static OfflineManifest Read(string path)
    {
        if (File.Exists(path))
        {
            using var stream = File.OpenRead(path);
            if (JsonSerializer.Deserialize<OfflineManifest>(stream) is { } manifest) return manifest;
        }
        throw new InvalidDataException($"The offline manifest is missing or invalid at {path}.");
    }
}

internal static class WalkableOrMessages
{
    public const string PackageName = "walkable_or_msgs";
    private const string Repository = "jufi2112/" + PackageName;

    public static string ArchiveName(string commit) => $"{PackageName}-{commit}.zip";
    public static string ArchiveUrl(string commit) => $"https://codeload.github.com/{Repository}/zip/{commit}";
    public static string SourceFolder(string commit) => $"{PackageName}-{commit}";

    public static async Task<string> DownloadAsync(string commit, string output, IProgress<StepProgress>? progress = null)
    {
        progress?.Report(new StepProgress(null, "Checking the selected commit against the main branch…"));
        var url = $"https://api.github.com/repos/{Repository}/compare/{commit}...main?per_page=1";
        using var response = await RosSourceArchive.Http.GetAsync(url);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidDataException($"Commit {commit} could not be found in {PackageName} on GitHub.");
        response.EnsureSuccessStatusCode();
        using var comparison = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        var result = comparison.RootElement;
        if (result.GetProperty("status").GetString() is not ("ahead" or "identical") ||
            result.GetProperty("merge_base_commit").GetProperty("sha").GetString() != commit)
            throw new InvalidDataException($"Commit {commit} is not in the history of the {PackageName} main branch.");

        progress?.Report(new StepProgress(null, $"Downloading {PackageName} at {commit}…"));
        var bytes = await RosSourceArchive.Http.GetByteArrayAsync(ArchiveUrl(commit));
        using var archive = new ZipArchive(new MemoryStream(bytes, writable: false));
        ValidateArchive(archive, commit);
        await File.WriteAllBytesAsync(output, bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        progress?.Report(new StepProgress(1, $"Verified the {PackageName} source archive."));
        return hash;
    }

    public static async Task VerifyOfflineAsync(string path, string commit, string sha256)
    {
        await Payloads.VerifyAsync(path, sha256);
        using var archive = ZipFile.OpenRead(path);
        ValidateArchive(archive, commit);
    }

    public static string Extract(string path, string commit, string staging)
    {
        using var archive = ZipFile.OpenRead(path);
        ValidateArchive(archive, commit);
        archive.ExtractToDirectory(staging);
        return Path.Combine(staging, SourceFolder(commit));
    }

    private static void ValidateArchive(ZipArchive archive, string commit) =>
        RosSourceArchive.Validate(archive, SourceFolder(commit) + "/", PackageName, "CMakeLists.txt", "ament_cmake");
}

internal static class RosSourceArchive
{
    private const long MaxExtractedBytes = 64 * 1024 * 1024;
    public static HttpClient Http { get; } = new()
    {
        Timeout = TimeSpan.FromMinutes(2),
        MaxResponseContentBufferSize = 16 * 1024 * 1024,
        DefaultRequestHeaders = { { "User-Agent", "ROS2-Humble-Setup/1.0" } }
    };

    public static void Validate(ZipArchive archive, string prefix, string packageName, string buildFile, string buildType) =>
        Validate(archive.Entries, prefix, packageName, buildFile, buildType);

    public static void Validate(IEnumerable<ZipArchiveEntry> entries, string prefix, string packageName, string buildFile, string buildType)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        ZipArchiveEntry? package = null;
        var hasBuildFile = false;
        foreach (var entry in entries)
        {
            if (entry.FullName == prefix) continue;
            if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException($"Unexpected archive entry {entry.FullName} for {packageName}.");

            var name = entry.FullName[prefix.Length..].TrimEnd('/');
            if (!names.Add(name) || (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 ||
                name.Split('/').Any(part => part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') ||
                    part.IndexOfAny(invalidCharacters) >= 0))
                throw new InvalidDataException($"Invalid archive entry {entry.FullName} for {packageName}.");
            if (entry.Length > MaxExtractedBytes - total)
                throw new InvalidDataException($"The {packageName} archive is too large.");
            total += entry.Length;
            if (entry.FullName == prefix + "package.xml") package = entry;
            if (entry.FullName == prefix + buildFile) hasBuildFile = true;
        }

        if (package is null || !hasBuildFile)
            throw new InvalidDataException($"The archive does not contain the ROS 2 package {packageName}.");
        using var manifest = package.Open();
        ValidatePackage(manifest, packageName, buildType);
    }

    public static void ValidatePackage(Stream manifest, string packageName, string buildType)
    {
        var package = XDocument.Load(manifest).Root;
        if (package?.Element("name")?.Value.Trim() != packageName ||
            package.Element("export")?.Element("build_type")?.Value.Trim() != buildType)
            throw new InvalidDataException($"Expected ROS 2 package {packageName} with build type {buildType}.");
    }
}
