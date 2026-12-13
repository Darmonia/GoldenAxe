// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
//
// If you modify the code, please retain this copyright header,
// and consider contributing back to the repository or letting us know
// about your modifications. Your contributions are valued!
//
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.

using System;
using System.IO;

namespace GoldenAxe;

/// <summary>
/// Local, size-bounded diagnostics for input routing: which gamepads SDL sees, every Start press, and what the
/// game did with it. Nothing leaves the machine and nothing personal is recorded (no user name, no paths, no serial numbers).
/// </summary>
/// <remarks>
/// On by default, written to %LOCALAPPDATA%\GoldenAxe\logs\input.log (the file is rotated at <see cref="MaxBytes"/>,
/// keeping one previous file, so it never exceeds about 1.5 MB in total).
/// Set GOLDENAXE_INPUT_LOG to another file path to redirect it, or to "off" to disable it.
/// </remarks>
internal static class InputTrace
{
    internal const long MaxBytes = 512 * 1024;
    private static readonly object s_lock = new();
    private static string s_path = Resolve(Environment.GetEnvironmentVariable("GOLDENAXE_INPUT_LOG"));
    private static bool s_started;

    /// <summary>Where the log goes, or null when logging is off. Tests point this at a temporary file.</summary>
    internal static string Path
    {
        get => s_path;
        set
        {
            lock (s_lock)
            {
                s_path = value;
                s_started = false;
            }
        }
    }

    internal static bool Enabled => !string.IsNullOrEmpty(s_path);

    internal static string Resolve(string setting)
    {
        if (string.IsNullOrWhiteSpace(setting))
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return string.IsNullOrEmpty(root) ? null : System.IO.Path.Combine(root, "GoldenAxe", "logs", "input.log");
        }
        return setting.Trim().ToLowerInvariant() is "off" or "0" or "false" or "none" ? null : setting.Trim();
    }

    internal static void Write(string message)
    {
        if (!Enabled)
            return;
        try
        {
            lock (s_lock)
            {
                var path = s_path;
                if (path == null)
                    return;
                var folder = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder))
                    Directory.CreateDirectory(folder);
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    File.Move(path, path + ".1", overwrite: true);
                if (!s_started)
                {
                    s_started = true;
                    File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} ---- session start pid={Environment.ProcessId} {BuildInfo.Describe()}{Environment.NewLine}");
                }
                File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // Diagnostics must never disturb the game.
        }
    }
}

/// <summary>Which build is running, without paths: the assembly version and a hash of GoldenAxe.dll.</summary>
internal static class BuildInfo
{
    private static string s_text;

    internal static string Describe() => s_text ??= Compute();

    private static string Compute()
    {
        var version = typeof(BuildInfo).Assembly.GetName().Version;
        var hash = "unknown";
        try
        {
            var location = typeof(BuildInfo).Assembly.Location;
            if (!string.IsNullOrEmpty(location) && File.Exists(location))
            {
                using var stream = File.OpenRead(location);
                hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        return $"version={version} dll-sha256={hash} os={Environment.OSVersion.Version}";
    }
}
