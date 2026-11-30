using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ros2Setup;

internal static class ReceiverSources
{
    public const string PackageName = "ros_tcp_endpoint";
    private sealed record Manifest(string Revision, Dictionary<string, string> Files);
    private static readonly Manifest Source = ReadManifest();

    public static string ArchiveName(string commit) => $"walkableor-endpoint-{commit}.zip";
    public static string ArchiveUrl(string commit) => $"https://codeload.github.com/jufi2112/ROS-TCP-Endpoint/zip/{commit}";

    public static async Task<string> PrepareAsync(string commit, string scratch, string output, IProgress<StepProgress>? progress = null)
    {
        Directory.CreateDirectory(scratch);
        var archiveFolder = $"ROS-TCP-Endpoint-{commit}";
        var download = Path.Combine(scratch, archiveFolder + ".zip");
        try
        {
            if (commit == Source.Revision)
                await WindowsOperations.DownloadAsync(Payloads.All.Single(asset => asset.Group == "receiver"), download, progress);
            else
            {
                progress?.Report(new StepProgress(null, $"Downloading ROS TCP Endpoint at {commit}…"));
                var bytes = await RosSourceArchive.Http.GetByteArrayAsync(ArchiveUrl(commit));
                await File.WriteAllBytesAsync(download, bytes);
            }
            progress?.Report(new StepProgress(null, "Checking the endpoint source files…"));
            FilterArchive(download, archiveFolder + "/", output, commit);
            using var file = File.OpenRead(output);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(file));
            progress?.Report(new StepProgress(1, "Verified the endpoint source archive."));
            return hash;
        }
        finally
        {
            File.Delete(download);
        }
    }

    private static void FilterArchive(string download, string prefix, string output, string commit)
    {
        using var archive = ZipFile.OpenRead(download);
        RosSourceArchive.Validate(archive, prefix, PackageName, "setup.py", "ament_python");
        var pinned = commit == Source.Revision;
        var names = pinned ? Source.Files.Keys.AsEnumerable() : archive.Entries
            .Where(entry => entry.Name.Length != 0 && !IsReceiverConfig(entry.Name))
            .Select(entry => entry.FullName[prefix.Length..]);
        using var filtered = ZipFile.Open(output, ZipArchiveMode.Create);
        foreach (var name in names)
        {
            var entry = archive.GetEntry(prefix + name)
                ?? throw new InvalidDataException($"The endpoint source is missing {name}.");
            if (pinned) VerifyEntry(entry, Source.Files[name]);
            using var input = entry.Open();
            using var target = filtered.CreateEntry(name).Open();
            input.CopyTo(target);
        }
    }

    public static async Task VerifyOfflineAsync(string path, string commit, string sha256)
    {
        await Payloads.VerifyAsync(path, sha256);
        using var archive = ZipFile.OpenRead(path);
        ValidateEntries(archive, commit);
    }

    public static void Extract(string path, string destination, string commit)
    {
        using var archive = ZipFile.OpenRead(path);
        ValidateEntries(archive, commit);
        archive.ExtractToDirectory(destination);
    }

    public static void VerifyDirectory(string path, string commit)
    {
        if (commit != Source.Revision)
        {
            using var manifest = File.OpenRead(Path.Combine(path, "package.xml"));
            RosSourceArchive.ValidatePackage(manifest, PackageName, "ament_python");
            return;
        }

        foreach (var (name, expected) in Source.Files)
        {
            using var input = File.OpenRead(Path.Combine(path, name));
            VerifyHash(input, expected, name);
        }
    }

    private static bool IsReceiverConfig(string name) =>
        name.Equals("walkableOR.yaml", StringComparison.OrdinalIgnoreCase);

    private static void ValidateEntries(ZipArchive archive, string commit)
    {
        RosSourceArchive.Validate(archive, "", PackageName, "setup.py", "ament_python");
        if (archive.Entries.Any(entry => IsReceiverConfig(entry.Name)))
            throw new InvalidDataException("The endpoint source archive must not contain walkableOR.yaml.");
        if (commit != Source.Revision) return;

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            if (!Source.Files.TryGetValue(entry.FullName, out var hash) || !names.Add(entry.FullName))
                throw new InvalidDataException($"Unexpected file in the WalkableOR payload: {entry.FullName}.");
            VerifyEntry(entry, hash);
        }
        if (names.Count != Source.Files.Count)
            throw new InvalidDataException("The WalkableOR payload is missing endpoint source files.");
    }

    private static void VerifyEntry(ZipArchiveEntry entry, string hash)
    {
        using var input = entry.Open();
        VerifyHash(input, hash, entry.FullName);
    }

    private static void VerifyHash(Stream input, string expected, string name)
    {
        var actual = Convert.ToHexString(SHA256.HashData(input));
        if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"SHA-256 verification failed for WalkableOR source file {name}.");
    }

    private static Manifest ReadManifest()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("receiver-source.json")!;
        return JsonSerializer.Deserialize<Manifest>(stream)!;
    }
}
