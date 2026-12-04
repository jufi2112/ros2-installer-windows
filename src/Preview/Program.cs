using System.Windows;
using Ros2Setup;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = new Application();
        app.Run(new SetupWindow(options => new Simulation(options), preview: true));
    }

    private sealed class Simulation(Options options) : IInstallation
    {
        public IReadOnlyList<Step> Steps { get; } = Plan(options);
        public IReadOnlyList<string> Reused => [];
        public string Launcher => System.IO.Path.Combine(options.Destination, "ros-humble.cmd");
        public string Uninstaller => System.IO.Path.Combine(options.Destination, UninstallLayout.LauncherName);
        public string? ReceiverCompletionMessage => options.WalkableOrReceiver
            ? ReceiverLayout.CompletionMessage(ReceiverLayout.ConfigPath(options.Destination), options.WalkableOrProject is not null)
            : null;
        public string? LogPath => null;

        public async Task ExecuteAsync(int index, IProgress<StepProgress>? progress = null)
        {
            if (index == 0)
            {
                for (var part = 1; part <= 8; part++)
                {
                    await Task.Delay(200);
                    progress?.Report(new StepProgress(part / 8d, part == 8
                        ? "Verified 400 MiB."
                        : $"{part * 50} of 400 MiB   •   About {Math.Ceiling((8 - part) / 5d)}s remaining"));
                }
            }
            else await Task.Delay(350);
            if (options.Destination.Equals("fail", StringComparison.OrdinalIgnoreCase) && index == 1)
                throw new InvalidOperationException("Simulated failure while setting up prerequisites.");
        }

        private static List<Step> Plan(Options options)
        {
            var steps = new List<Step>
            {
                new("Download and verify ROS 2 Humble", "Fetch the pinned Windows archive from GitHub."),
                new("Set up prerequisites", "Install the required Python and Visual C++ runtimes.", true),
                new("Extract ROS 2 Humble", options.Destination),
                new("Create the ROS 2 uninstaller", "Add the clickable uninstaller to the installation folder."),
                new("Configure ROS command prompt", $"RMW_IMPLEMENTATION={options.Rmw}")
            };
            if (options.Development || options.WalkableOrReceiver)
                steps.Add(new("Install C++ development tools", "Set up the Visual Studio 2019 C++ workload.", true));
            if (options.Visualization || options.Graphviz) steps.Add(new("Configure visualization", "Set up Qt and the selected visualization tools."));
            if (options.OpenCv) steps.Add(new("Configure OpenCV examples", "Install OpenCV runtime dependencies."));
            if (options.StartMenu) steps.Add(new("Create Start menu shortcut", "Add a shortcut for the current user."));
            if (options.Desktop) steps.Add(new("Create desktop shortcut", "Add a shortcut for the current user."));
            steps.Add(new("Verify ROS 2 command prompt", "Load the selected middleware and check the ROS CLI."));
            if (options.WalkableOrReceiver)
            {
                var commit = options.WalkableOrMessagesCommit ?? SetupConfiguration.DefaultMessageCommit;
                var endpoint = options.WalkableOrEndpointCommit ?? SetupConfiguration.DefaultEndpointCommit;
                steps.Add(new("Prepare WalkableOR endpoint sources",
                    $"Prepare ROS TCP Endpoint at {endpoint}, walkable_or_msgs at {commit}, " +
                    $"and point_cloud_interfaces at {SetupConfiguration.PointCloudInterfacesCommit}."));
                steps.Add(new("Build the WalkableOR receiver", "Build the endpoint and generate the ROS interfaces with colcon and CMake."));
                steps.Add(new("Verify the WalkableOR receiver", "Check the endpoint and generated type support for walkable_or_msgs and CompressedPointCloud2."));
                if (options.WalkableOrProject is { } project)
                    steps.Add(new("Copy the WalkableOR configuration",
                        $"Source: {ReceiverLayout.ConfigPath(project)}\nDestination: {ReceiverLayout.ConfigPath(options.Destination)}"));
                steps.Add(new("Configure the WalkableOR launcher", ReceiverLayout.ConfigPath(options.Destination)));
                steps.Add(new("Create Start Point Cloud Receiver shortcut", "Add the receiver shortcut to the desktop."));
            }
            return steps;
        }
    }
}
