using System.IO.Pipes;
using Avalonia;

namespace SideGripX.App;

public static class Program
{
    private static string PipeName => "SideGrip-X-" + Environment.UserName;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--self-test")) return SelfTest.Run();
        // Only one copy runs. Opening it again shows the settings window of the one running.
        if (TellRunningCopy()) return 0;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    private static bool TellRunningCopy()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            pipe.Connect(150);
            pipe.WriteByte(1);
            return true;
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Waits for another copy to ask for the window.</summary>
    public static async Task ListenAsync(Action show)
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                if (pipe.ReadByte() == 1) show();
            }
            catch (IOException) { await Task.Delay(1000); }
        }
    }
}
