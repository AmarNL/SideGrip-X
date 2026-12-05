using SideGripX.Core;

namespace SideGripX.App.Platform;

/// <summary>For systems SideGrip-X doesn't change the mouse on, and for tests: shows the window but does nothing.</summary>
public sealed class NullPlatform : IPlatform, IOutput
{
    public MouseInfo? Mouse { get; set; }
    public bool Allowed { get; set; } = true;
    public List<string> Sent { get; } = [];
    public bool Start(Engine engine) => true;
    public string AllowText => "Allow SideGrip-X to use the mouse so it can change what the buttons do.";
    public Task<string?> AllowAsync() => Task.FromResult<string?>(null);
    public bool Receiving => Allowed;
    public bool CanIdentify => true;
    public string CanIdentifyText => "Supported: only the Evoluent mouse is changed";
    public int Timeouts => 0;
    public string? FrontApp() => null;
    public IReadOnlyList<RunningApp> RunningApps() => [new("firefox", "Firefox"), new("code", "Visual Studio Code")];
    public string AppName(string id) => RunningApps().FirstOrDefault(a => a.Id == id)?.Name ?? id;
    public bool OpenAtLogin { get; set; }
    public string SystemText => Environment.OSVersion.ToString();
    public void Button(int button, bool down) => Sent.Add($"button {button} {down}");
    public void Key(Key key, bool down) => Sent.Add($"{key} {down}");
    public void Wheel(int vertical, int horizontal) => Sent.Add($"wheel {vertical} {horizontal}");
    public void Open(string path) => Sent.Add($"open {path}");
    public void RunCommand(string command) => Sent.Add($"run {command}");
    public void TypeText(string text) => Sent.Add($"type {text}");
    public void Dispose() { }

    public static IPlatform ForThisSystem() =>
        OperatingSystem.IsWindows() ? new Windows.WindowsPlatform() : OperatingSystem.IsLinux() ? new Linux.LinuxPlatform() : new NullPlatform();
}
