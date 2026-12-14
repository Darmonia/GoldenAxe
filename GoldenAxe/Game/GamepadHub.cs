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
using System.Diagnostics;
using System.Linq;
using Avalonia.Input;
using SDL;
using static SDL.SDL3;
using static SDL.SDL_GamepadAxis;
using static SDL.SDL_GamepadButton;

namespace GoldenAxe;

/// <summary>
/// Turns the state of one gamepad into key presses, independently of any other pad.
/// </summary>
/// <remarks>
/// Kept free of SDL calls so that it can be unit tested.
/// </remarks>
internal sealed class GamepadMapper
{
    internal const int DeadZone = 12000;

    // Process the dismount modifier before jump if both arrive in the same sample.
    private static readonly (SDL_GamepadButton Button, Key Key)[] Bindings =
    [
        (SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, Key.LeftShift), (SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER, Campaign.CreditKey),
        (SDL_GAMEPAD_BUTTON_DPAD_LEFT, Key.Left), (SDL_GAMEPAD_BUTTON_DPAD_RIGHT, Key.Right),
        (SDL_GAMEPAD_BUTTON_DPAD_UP, Key.Up), (SDL_GAMEPAD_BUTTON_DPAD_DOWN, Key.Down),
        (SDL_GAMEPAD_BUTTON_WEST, Key.LeftCtrl), (SDL_GAMEPAD_BUTTON_SOUTH, Key.Space),
        (SDL_GAMEPAD_BUTTON_EAST, Key.Tab), (SDL_GAMEPAD_BUTTON_START, Key.P),
        (SDL_GAMEPAD_BUTTON_BACK, Key.Escape)
    ];

    private readonly bool[] m_held = new bool[Bindings.Length];

    /// <summary>
    /// Reports every key whose state changed. While inactive the state is still tracked, but nothing is reported.
    /// </summary>
    public void Update(Func<SDL_GamepadButton, bool> isDown, int axisX, int axisY, bool active, Action<Key, bool> setKey)
    {
        for (var i = 0; i < Bindings.Length; i++)
        {
            var (button, key) = Bindings[i];
            var down = isDown(button) || key switch
            {
                Key.Left => axisX < -DeadZone,
                Key.Right => axisX > DeadZone,
                Key.Up => axisY < -DeadZone,
                Key.Down => axisY > DeadZone,
                _ => false
            };
            if (down == m_held[i])
                continue;
            m_held[i] = down;
            if (active)
                setKey(key, down);
        }
    }

    /// <summary>Lifts every key this pad is holding, for example because it was unplugged.</summary>
    public void ReleaseAll(Action<Key, bool> setKey)
    {
        for (var i = 0; i < Bindings.Length; i++)
        {
            if (!m_held[i])
                continue;
            m_held[i] = false;
            setKey(Bindings[i].Key, false);
        }
    }
}

/// <summary>
/// Opens every connected SDL gamepad, up to <see cref="MaxPads"/>, and reports each pad's keys separately.
/// </summary>
internal sealed unsafe class GamepadHub : IDisposable
{
    internal const int MaxPads = 4;

    private sealed class Pad(int id, SDL_Gamepad* handle)
    {
        public int Id { get; } = id;
        public SDL_Gamepad* Handle { get; } = handle;
        public GamepadMapper Mapper { get; } = new();
        // Start as SDL reports it, before any mapping or focus rule, so the log can tell "pad silent" from "game ignored it".
        public bool RawStart { get; set; }
    }

    private readonly Action<int, Key, bool> m_setKey;
    private readonly Action<int, bool> m_connectionChanged;
    private readonly List<Pad> m_pads = [];
    private long m_nextScan;
    private long m_nextHeartbeat;
    private bool? m_lastActive;
    private string m_lastJoystickSignature;

    private GamepadHub(Action<int, Key, bool> setKey, Action<int, bool> connectionChanged)
    {
        m_setKey = setKey;
        m_connectionChanged = connectionChanged;
    }

    /// <summary>Ids of the pads that are currently open, in the order they were connected.</summary>
    public IReadOnlyList<int> ConnectedPads => m_pads.Select(p => p.Id).ToArray();

    public static GamepadHub TryOpen(Action<int, Key, bool> setKey, Action<int, bool> connectionChanged = null)
    {
        try
        {
            // Avalonia owns the only window, so SDL never sees one of its own. Let pads report whatever the focus is;
            // the game decides (the 'active' argument of Poll) whether to act on them.
            SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1");
            if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD))
            {
                Trace.WriteLine($"Gamepad input unavailable: {SDL_GetError()}");
                InputTrace.Write($"sdl gamepad init FAILED: {SDL_GetError()}");
                return null;
            }
            InputTrace.Write($"sdl gamepad subsystem ready, sdl-version={SDL_GetVersion()}");
            // Avalonia owns the window and event loop. Poll SDL on the same UI thread.
            SDL_SetJoystickEventsEnabled(false);
            SDL_SetGamepadEventsEnabled(false);
            return new GamepadHub(setKey, connectionChanged ?? ((_, _) => { }));
        }
        catch (DllNotFoundException e)
        {
            Trace.WriteLine(e.Message);
            InputTrace.Write("sdl library not found; gamepads unavailable");
            return null;
        }
    }

    public void Poll(bool active)
    {
        SDL_UpdateGamepads();
        PadMonitor.WindowActive = active;
        if (m_lastActive != active)
        {
            m_lastActive = active;
            InputTrace.Write($"window active={active}");
        }
        if (Environment.TickCount64 >= m_nextHeartbeat)
        {
            m_nextHeartbeat = Environment.TickCount64 + 15000;
            InputTrace.Write($"heartbeat active={active} pads=[{string.Join(",", m_pads.Select(p => p.Id))}]");
        }
        for (var i = m_pads.Count - 1; i >= 0; i--)
        {
            var pad = m_pads[i];
            if (SDL_GamepadConnected(pad.Handle))
                continue;
            // Release first, so the game never sees a key stuck down from a pad that is gone.
            pad.Mapper.ReleaseAll((key, down) => m_setKey(pad.Id, key, down));
            m_pads.RemoveAt(i);
            SDL_CloseGamepad(pad.Handle);
            PadMonitor.Disconnected(pad.Id);
            m_connectionChanged(pad.Id, false);
        }
        if (m_pads.Count < MaxPads && Environment.TickCount64 >= m_nextScan)
        {
            m_nextScan = Environment.TickCount64 + 500;
            LogJoysticks();
            using var pads = SDL_GetGamepads();
            foreach (var joystick in pads)
            {
                var id = (int)(uint)joystick;
                if (m_pads.Count >= MaxPads)
                    break;
                if (m_pads.Any(p => p.Id == id))
                    continue;
                var handle = SDL_OpenGamepad(joystick);
                if (handle == null)
                {
                    InputTrace.Write($"pad {id} could not be opened: {SDL_GetError()}");
                    continue;
                }
                m_pads.Add(new Pad(id, handle));
                var name = SDL_GetGamepadName(handle);
                PadMonitor.Connected(id, name);
                InputTrace.Write($"pad {id} opened name=\"{name}\" vendor={SDL_GetGamepadVendor(handle):x4} product={SDL_GetGamepadProduct(handle):x4} type={SDL_GetGamepadType(handle)}");
                m_connectionChanged(id, true);
            }
        }
        foreach (var pad in m_pads)
        {
            var handle = pad.Handle;
            bool rawStart = SDL_GetGamepadButton(handle, SDL_GAMEPAD_BUTTON_START);
            if (rawStart != pad.RawStart)
            {
                pad.RawStart = rawStart;
                PadMonitor.Start(pad.Id, rawStart);
                InputTrace.Write($"raw START pad={pad.Id} down={rawStart} windowActive={active}{(active ? "" : " (IGNORED: window not active)")}");
            }
            pad.Mapper.Update(button => SDL_GetGamepadButton(handle, button),
                SDL_GetGamepadAxis(handle, SDL_GAMEPAD_AXIS_LEFTX), SDL_GetGamepadAxis(handle, SDL_GAMEPAD_AXIS_LEFTY),
                active, (key, down) => m_setKey(pad.Id, key, down));
        }
    }

    // Logs the joysticks SDL knows about whenever that list changes, including ones it does not treat as gamepads
    // (those never produce Start and would explain a pad that does nothing).
    private void LogJoysticks()
    {
        using var joysticks = SDL_GetJoysticks();
        var parts = new List<string>();
        foreach (var joystick in joysticks)
            parts.Add($"{(uint)joystick}:{(SDL_IsGamepad(joystick) ? "gamepad" : "joystick-only")}:\"{SDL_GetJoystickNameForID(joystick)}\"");
        var signature = string.Join(" ", parts);
        if (signature == m_lastJoystickSignature)
            return;
        m_lastJoystickSignature = signature;
        InputTrace.Write($"sdl joysticks count={parts.Count} {signature}");
    }

    public void Dispose()
    {
        foreach (var pad in m_pads)
            SDL_CloseGamepad(pad.Handle);
        m_pads.Clear();
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
    }
}
