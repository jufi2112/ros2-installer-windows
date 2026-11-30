using System.Windows;
using Ros2Setup;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = new Application();
        var directory = AppContext.BaseDirectory;
        app.Run(new SetupWindow(options => new Installation(options, directory),
            offline: Installation.HasOfflineBundle(directory)));
    }
}
