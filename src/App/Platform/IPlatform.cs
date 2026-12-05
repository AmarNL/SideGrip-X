using SideGripX.Core;

namespace SideGripX.App.Platform;

/// <summary>Details of the connected mouse, for the Diagnostics page.</summary>
public sealed record MouseInfo(string Product, string Connection, int ProductId, int Version);

/// <summary>A program that is running, for choosing apps.</summary>
public sealed record RunningApp(string Id, string Name);

/// <summary>Everything that differs between Windows and Linux.</summary>
public interface IPlatform : IDisposable
{
    /// <summary>Starts reading the mouse, or keeps going if already started. False if it can't yet.</summary>
    bool Start(Engine engine);
    MouseInfo? Mouse { get; }
    /// <summary>Allowed to read the mouse and make clicks and key presses.</summary>
    bool Allowed { get; }
    /// <summary>Explains what is missing when <see cref="Allowed"/> is false.</summary>
    string AllowText { get; }
    /// <summary>Asks for what's needed. Returns a message for the person, or null when done.</summary>
    Task<string?> AllowAsync();
    bool Receiving { get; }
    bool CanIdentify { get; }
    string CanIdentifyText { get; }
    /// <summary>How often the system stopped waiting for the app.</summary>
    int Timeouts { get; }
    /// <summary>The program in front: its .exe name on Windows, its window class on Linux.</summary>
    string? FrontApp();
    IReadOnlyList<RunningApp> RunningApps();
    string AppName(string id);
    bool OpenAtLogin { get; set; }
    /// <summary>A line about the system for the report.</summary>
    string SystemText { get; }
}
