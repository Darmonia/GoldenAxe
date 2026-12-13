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
using System.Collections.Generic;
using System.Linq;

namespace GoldenAxe;

/// <summary>
/// What the game knows about the connected gamepads, for the on-screen status (F3) and the diagnostic log.
/// Written by the gamepad poller, read when drawing.
/// </summary>
internal static class PadMonitor
{
    internal sealed class PadInfo
    {
        public int Id { get; init; }
        public string Name { get; init; }
        public bool StartDown { get; set; }
        public int StartPresses { get; set; }
    }

    /// <summary>How long a fresh Start press or a connection keeps the status on screen by itself.</summary>
    internal const long FlashMilliseconds = 4000;

    private static readonly object s_lock = new();
    private static readonly List<PadInfo> s_pads = [];

    internal static bool WindowActive { get; set; } = true;
    internal static long LastEventTick { get; private set; } = long.MinValue / 2;
    internal static int LastStartPad { get; private set; } = -1;
    internal static long LastStartTick { get; private set; } = long.MinValue / 2;

    internal static IReadOnlyList<PadInfo> Pads
    {
        get
        {
            lock (s_lock)
                return s_pads.ToArray();
        }
    }

    internal static void Reset()
    {
        lock (s_lock)
            s_pads.Clear();
        WindowActive = true;
        LastEventTick = LastStartTick = long.MinValue / 2;
        LastStartPad = -1;
    }

    internal static void Connected(int id, string name)
    {
        lock (s_lock)
        {
            s_pads.RemoveAll(p => p.Id == id);
            s_pads.Add(new PadInfo { Id = id, Name = name ?? "PAD" });
        }
        LastEventTick = Environment.TickCount64;
    }

    internal static void Disconnected(int id)
    {
        lock (s_lock)
            s_pads.RemoveAll(p => p.Id == id);
        LastEventTick = Environment.TickCount64;
    }

    internal static void Start(int id, bool down)
    {
        lock (s_lock)
        {
            if (s_pads.FirstOrDefault(p => p.Id == id) is { } pad)
            {
                pad.StartDown = down;
                if (down)
                    pad.StartPresses++;
            }
        }
        if (!down)
            return;
        LastStartPad = id;
        LastStartTick = LastEventTick = Environment.TickCount64;
    }
}
