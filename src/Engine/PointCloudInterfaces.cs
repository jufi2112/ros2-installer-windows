using System.IO.Compression;

namespace Ros2Setup;

internal static class PointCloudInterfaces
{
    public const string PackageName = "point_cloud_interfaces";
    private const string MessageFile = "msg/CompressedPointCloud2.msg";
    public static string Commit => SetupConfiguration.PointCloudInterfacesCommit;
    public static Payload Asset => Payloads.All.Single(asset => asset.Group == PackageName);
    private static string ArchiveRoot => $"point_cloud_transport_plugins-{Commit}/";
    private static string PackagePrefix => ArchiveRoot + PackageName + "/";

    public static async Task VerifyAsync(string path)
    {
        await Payloads.VerifyAsync(path, Asset.Sha256);
        using var archive = ZipFile.OpenRead(path);
        Validate(archive);
    }

    public static void Extract(string path, string destination)
    {
        using var archive = ZipFile.OpenRead(path);
        var entries = Validate(archive);
        Directory.CreateDirectory(destination);
        foreach (var entry in entries.Where(entry => entry.Name.Length != 0))
        {
            var file = Path.Combine(destination, entry.FullName[PackagePrefix.Length..]);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            entry.ExtractToFile(file);
        }
        archive.GetEntry(ArchiveRoot + "LICENSE")!.ExtractToFile(Path.Combine(destination, "LICENSE"));
    }

    private static ZipArchiveEntry[] Validate(ZipArchive archive)
    {
        var prefix = PackagePrefix;
        var entries = archive.Entries.Where(entry => entry.FullName.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        RosSourceArchive.Validate(entries, prefix, PackageName, "CMakeLists.txt", "ament_cmake");
        if (!entries.Any(entry => entry.FullName == prefix + MessageFile) ||
            archive.GetEntry(ArchiveRoot + "LICENSE") is null)
            throw new InvalidDataException("The point_cloud_interfaces archive is missing the message definition or its license.");
        return entries;
    }
}
