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
using System.Linq;
using System.Reflection;
using Avalonia.Input;
using NUnit.Framework;
using SDL;
using static SDL.SDL3;

namespace GoldenAxe.Tests;

/// <summary>
/// Drives the real GamepadHub through real SDL (virtual gamepads) into a real Campaign, the way
/// GameWindow does every frame, so that joining is proven through SDL rather than simulated key calls.
/// </summary>
[TestFixture]
[NonParallelizable]
public unsafe class RealSdlJoinTests
{
    private string m_folder;
    private Campaign m_campaign;
    private GamepadHub m_hub;
    private SDL_JoystickID m_idA, m_idB;
    private IntPtr m_padA, m_padB;
    private bool m_sdlReady;

    [SetUp]
    public void SetUp()
    {
        m_folder = Path.Combine(Path.GetTempPath(), "GoldenAxeRealSdl-" + Guid.NewGuid().ToString("N"));
        m_campaign = new Campaign(sound: false, new SaveGameStore(Path.Combine(m_folder, "save.json")));
        for (var i = 0; i <= Campaign.IntroDurationTicks / 6; i++)
            m_campaign.Update(0.1);
        SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1");
        m_hub = GamepadHub.TryOpen(m_campaign.SetGamepadKey, m_campaign.GamepadConnectionChanged);
        Assume.That(m_hub, Is.Not.Null, "SDL gamepad subsystem unavailable");
        (m_idA, m_padA) = Attach();
        (m_idB, m_padB) = Attach();
        m_sdlReady = true;
        // Let the hub notice both pads (it scans twice a second).
        for (var i = 0; i < 80 && !(m_hub.ConnectedPads.Contains((int)(uint)m_idA) && m_hub.ConnectedPads.Contains((int)(uint)m_idB)); i++)
            Frame();
        Assert.That(m_hub.ConnectedPads, Does.Contain((int)(uint)m_idA).And.Contain((int)(uint)m_idB), "Both virtual pads must be detected by the hub.");
    }

    [TearDown]
    public void TearDown()
    {
        if (m_sdlReady)
        {
            SDL_DetachVirtualJoystick(m_idA);
            SDL_DetachVirtualJoystick(m_idB);
        }
        m_hub?.Dispose();
        m_campaign.Dispose();
        if (Directory.Exists(m_folder))
            Directory.Delete(m_folder, recursive: true);
    }

    private static (SDL_JoystickID, IntPtr) Attach()
    {
        var desc = new SDL_VirtualJoystickDesc
        {
            version = (uint)sizeof(SDL_VirtualJoystickDesc),
            type = (ushort)SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD,
            naxes = 6,
            nbuttons = 15,
            nhats = 0
        };
        var id = SDL_AttachVirtualJoystick(&desc);
        Assert.That((uint)id, Is.Not.Zero, SDL_GetError());
        var joystick = SDL_OpenJoystick(id);
        Assert.That(joystick != null, Is.True, SDL_GetError());
        return (id, (IntPtr)joystick);
    }

    // One GameWindow.UpdateFrame: poll SDL, then advance the campaign.
    private void Frame(bool active = true)
    {
        m_hub.Poll(active);
        m_campaign.Update(1.0 / 60);
    }

    private void Press(IntPtr pad, SDL_GamepadButton button, int frames = 6)
    {
        SDL_SetJoystickVirtualButton((SDL_Joystick*)pad, (int)button, true);
        for (var i = 0; i < frames; i++)
            Frame();
        SDL_SetJoystickVirtualButton((SDL_Joystick*)pad, (int)button, false);
        for (var i = 0; i < frames; i++)
            Frame();
    }

    private T Field<T>(string name) => (T)typeof(Campaign).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(m_campaign);
    private bool Coop => Field<bool>("m_coop");
    private HeroSelection Selection => Field<HeroSelection>("m_selection");

    [Test]
    public void StartOnTheSecondRealPadJoinsAfterStartOnTheFirst()
    {
        Press(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(Selection, Is.Not.Null, "Start on pad one leaves the title.");
        Press(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(Coop, Is.True, "Start on pad two must bring in the second player.");
    }

    [Test]
    public void StartOnTheSecondRealPadJoinsAfterAnActionButtonOnTheFirst()
    {
        Press(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST);
        Assert.That(Selection, Is.Not.Null);
        Press(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(Coop, Is.True);
    }

    [Test]
    public void KeyboardPJoinsAfterStartOnARealPad()
    {
        Press(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(Selection, Is.Not.Null);
        m_campaign.SetKey(Key.P, true);
        Frame();
        m_campaign.SetKey(Key.P, false);
        Frame();
        Assert.That(Coop, Is.True, "Keyboard P must bring in the second player.");
    }

    [Test]
    public void SecondPadStartStillJoinsWhenItWasAlsoPressedOnTheTitle()
    {
        // A second player impatiently pressing Start on the title screen must not spoil joining later.
        Press(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(Selection, Is.Not.Null);
        Press(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(Coop, Is.True);
    }

    private void Hold(IntPtr pad, SDL_GamepadButton button, bool down) =>
        SDL_SetJoystickVirtualButton((SDL_Joystick*)pad, (int)button, down);

    [Test]
    public void StartPressedWhileTheFirstPlayerIsStillHoldingStartJoins()
    {
        // Both players hit Start at about the same time; the first one has not let go yet.
        Hold(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, true);
        for (var i = 0; i < 20; i++)
            Frame();
        Assert.That(Selection, Is.Not.Null);
        Press(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(Coop, Is.True, "Start held on pad one must not block Start on pad two.");
        Hold(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, false);
        Frame();
    }

    [Test]
    public void KeyboardPJoinsWhileThePadStartIsStillHeld()
    {
        Hold(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, true);
        for (var i = 0; i < 20; i++)
            Frame();
        Assert.That(Selection, Is.Not.Null);
        m_campaign.SetKey(Key.P, true);
        Frame();
        m_campaign.SetKey(Key.P, false);
        Assert.That(Coop, Is.True);
        Hold(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, false);
        Frame();
    }

    [Test]
    public void BothPadsPressingStartInTheSameFrameStillEndsUpWithTwoPlayers()
    {
        Hold(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, true);
        Hold(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, true);
        for (var i = 0; i < 8; i++)
            Frame();
        Hold(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, false);
        Hold(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, false);
        for (var i = 0; i < 8; i++)
            Frame();
        Press(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(Coop, Is.True);
    }

    private Game CurrentGame => Field<Game>("m_game");

    // Pad A starts and plays a solo game through real SDL, up to the end of the forest opening.
    private void StartSoloThroughSdl()
    {
        Press(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST);
        Assert.That(Selection, Is.Not.Null);
        Press(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST);
        for (var i = 0; i < 400 && Selection != null; i++)
            m_campaign.Update(0.1);
        Assert.That(Selection, Is.Null);
        for (var i = 0; i < 30 && CurrentGame.Opening != null; i++)
        {
            Press(m_padA, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST);
            for (var j = 0; j < 20; j++)
                m_campaign.Update(0.1);
        }
        Assert.That(CurrentGame.Opening, Is.Null);
        Assert.That(Coop, Is.False);
    }

    [Test]
    public void StartOnTheSecondRealPadJoinsASoloGameAlreadyInProgress()
    {
        StartSoloThroughSdl();
        var game = CurrentGame;
        var body = game.Hero;
        var health = body.Health;
        Press(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        Assert.That(m_campaign.JoinSelecting, Is.True, "Start on the second real pad opens the hero screen mid-game.");
        Press(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST);
        for (var i = 0; i < 400 && m_campaign.JoinSelecting; i++)
            m_campaign.Update(0.1);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        Assert.That(CurrentGame, Is.SameAs(game));
        Assert.That(game.IsCoop, Is.True);
        Assert.That(game.Hero, Is.SameAs(body));
        Assert.That(body.Health, Is.EqualTo(health));
        Assert.That(game.Players[1].Character, Is.Not.EqualTo(game.Players[0].Character));
    }

    [Test]
    public void EveryStartPressIsLoggedFromSdlAndAPressWhileUnfocusedIsLoggedAsIgnored()
    {
        StartSoloThroughSdl();
        // Window not focused: SDL still sees the press, the game must not act on it, and the log must say why.
        SDL_SetJoystickVirtualButton((SDL_Joystick*)m_padB, (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, true);
        for (var i = 0; i < 6; i++)
            Frame(active: false);
        SDL_SetJoystickVirtualButton((SDL_Joystick*)m_padB, (int)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START, false);
        for (var i = 0; i < 6; i++)
            Frame(active: false);
        Assert.That(m_campaign.JoinSelecting, Is.False);
        var log = File.ReadAllText(TraceSetup.LogFile);
        StringAssert.Contains($"raw START pad={(uint)m_idB} down=True windowActive=False (IGNORED: window not active)", log);
        StringAssert.Contains("window active=False", log);
        StringAssert.Contains($"opened name=", log);
        StringAssert.Contains("sdl joysticks count=", log);

        Press(m_padB, SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START);
        log = File.ReadAllText(TraceSetup.LogFile);
        StringAssert.Contains($"raw START pad={(uint)m_idB} down=True windowActive=True", log);
        StringAssert.Contains($"down device={(uint)m_idB} key=P", log);
        StringAssert.Contains("late join: hero screen opened", log);
        var status = PadMonitor.Pads.Single(p => p.Id == (int)(uint)m_idB);
        Assert.That(status.StartPresses, Is.EqualTo(2));
    }

    [Test]
    public void ALostReleaseDoesNotPreventJoiningForever()
    {
        // A Start press during the studio intro whose release is never reported (focus change, driver hiccup).
        using var campaign = new Campaign(sound: false, new SaveGameStore(Path.Combine(m_folder, "lost.json")));
        const int padA = 21, padB = 22;
        campaign.SetGamepadKey(padB, Key.P, true);
        for (var i = 0; i <= Campaign.IntroDurationTicks / 6; i++)
            campaign.Update(0.1);
        campaign.SetGamepadKey(padA, Key.LeftCtrl, true);
        campaign.SetGamepadKey(padA, Key.LeftCtrl, false);
        campaign.Update(1.0 / 60);
        campaign.SetGamepadKey(padB, Key.P, true);
        campaign.Update(1.0 / 60);
        Assert.That((bool)typeof(Campaign).GetField("m_coop", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(campaign), Is.True);
    }
}
