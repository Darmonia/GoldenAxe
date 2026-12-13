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
        (SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, Key.LeftShift),
        (SDL_GAMEPAD_BUTTON_DPAD_LEFT, Key.Left), (SDL_GAMEPAD_BUTTON_DPAD_RIGHT, Key.Right),
        (SDL_GAMEPAD_BUTTON_DPAD_UP, Key.Up), (SDL_GAMEPAD_BUTTON_DPAD_DOWN, Key.Down),
        (SDL_GAMEPAD_BUTTON_WEST, Key.LeftCtrl), (SDL_GAMEPAD_BUTTON_NORTH, Key.Space),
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
    }

    private readonly Action<int, Key, bool> m_setKey;
    private readonly Action<int, bool> m_connectionChanged;
    private readonly List<Pad> m_pads = [];
    private long m_nextScan;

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
            if (!SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD))
            {
                Trace.WriteLine($"Gamepad input unavailable: {SDL_GetError()}");
                return null;
            }
            // Avalonia owns the window and event loop. Poll SDL on the same UI thread.
            SDL_SetJoystickEventsEnabled(false);
            SDL_SetGamepadEventsEnabled(false);
            return new GamepadHub(setKey, connectionChanged ?? ((_, _) => { }));
        }
        catch (DllNotFoundException e)
        {
            Trace.WriteLine(e.Message);
            return null;
        }
    }

    public void Poll(bool active)
    {
        SDL_UpdateGamepads();
        for (var i = m_pads.Count - 1; i >= 0; i--)
        {
            var pad = m_pads[i];
            if (SDL_GamepadConnected(pad.Handle))
                continue;
            // Release first, so the game never sees a key stuck down from a pad that is gone.
            pad.Mapper.ReleaseAll((key, down) => m_setKey(pad.Id, key, down));
            m_pads.RemoveAt(i);
            SDL_CloseGamepad(pad.Handle);
            m_connectionChanged(pad.Id, false);
        }
        if (m_pads.Count < MaxPads && Environment.TickCount64 >= m_nextScan)
        {
            m_nextScan = Environment.TickCount64 + 500;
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
                    continue;
                m_pads.Add(new Pad(id, handle));
                m_connectionChanged(id, true);
            }
        }
        foreach (var pad in m_pads)
        {
            var handle = pad.Handle;
            pad.Mapper.Update(button => SDL_GetGamepadButton(handle, button),
                SDL_GetGamepadAxis(handle, SDL_GAMEPAD_AXIS_LEFTX), SDL_GetGamepadAxis(handle, SDL_GAMEPAD_AXIS_LEFTY),
                active, (key, down) => m_setKey(pad.Id, key, down));
        }
    }

    public void Dispose()
    {
        foreach (var pad in m_pads)
            SDL_CloseGamepad(pad.Handle);
        m_pads.Clear();
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD);
    }
}
