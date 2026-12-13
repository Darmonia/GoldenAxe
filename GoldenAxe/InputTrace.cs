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
/// Optional diagnostics for input routing. Set the GOLDENAXE_INPUT_LOG environment variable to a file path
/// to record which device pressed what and how the game reacted. Off (and free) by default.
/// </summary>
internal static class InputTrace
{
    private static readonly string s_path = Environment.GetEnvironmentVariable("GOLDENAXE_INPUT_LOG");
    private static readonly object s_lock = new();

    internal static bool Enabled => !string.IsNullOrEmpty(s_path);

    internal static void Write(string message)
    {
        if (!Enabled)
            return;
        try
        {
            lock (s_lock)
                File.AppendAllText(s_path, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Diagnostics must never disturb the game.
        }
    }
}
