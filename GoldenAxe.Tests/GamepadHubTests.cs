// Code authored by Dean Edis (DeanTheCoder).
// Anyone is free to copy, modify, use, compile, or distribute this software,
// either in source code form or as a compiled binary, for any purpose.
//
// If you modify the code, please retain this copyright header,
// and consider contributing back to the repository or letting us know
// about your modifications. Your contributions are valued!
//
// THE SOFTWARE IS PROVIDED AS IS, WITHOUT WARRANTY OF ANY KIND.
using System.Collections.Generic;
using Avalonia.Input;
using NUnit.Framework;
using SDL;
using static SDL.SDL_GamepadButton;

namespace GoldenAxe.Tests;

/// <summary>
/// Each gamepad is mapped on its own, so two pads can never press each other's buttons.
/// </summary>
[TestFixture]
public class GamepadHubTests
{
    private static List<(Key Key, bool Down)> Update(GamepadMapper mapper, bool active = true, int x = 0, int y = 0, params SDL_GamepadButton[] pressed)
    {
        var events = new List<(Key, bool)>();
        mapper.Update(button => System.Array.IndexOf(pressed, button) >= 0, x, y, active, (key, down) => events.Add((key, down)));
        return events;
    }

    [Test]
    public void TwoPadsKeepSeparateState()
    {
        var (a, b) = (new GamepadMapper(), new GamepadMapper());
        Assert.That(Update(a, pressed: SDL_GAMEPAD_BUTTON_DPAD_LEFT), Is.EqualTo(new[] { (Key.Left, true) }));
        Assert.That(Update(b), Is.Empty, "Pad B saw nothing.");
        Assert.That(Update(b, pressed: SDL_GAMEPAD_BUTTON_DPAD_LEFT), Is.EqualTo(new[] { (Key.Left, true) }));
        Assert.That(Update(a, pressed: SDL_GAMEPAD_BUTTON_DPAD_LEFT), Is.Empty, "A held key reports once.");
        Assert.That(Update(a), Is.EqualTo(new[] { (Key.Left, false) }));
        Assert.That(Update(b, pressed: SDL_GAMEPAD_BUTTON_DPAD_LEFT), Is.Empty, "Pad B still holds left.");
    }

    [TestCase(-20000, 0, Key.Left)]
    [TestCase(20000, 0, Key.Right)]
    [TestCase(0, -20000, Key.Up)]
    [TestCase(0, 20000, Key.Down)]
    public void StickPastTheDeadZonePressesADirection(int x, int y, Key expected) =>
        Assert.That(Update(new GamepadMapper(), x: x, y: y), Is.EqualTo(new[] { (expected, true) }));

    [Test]
    public void StickInsideTheDeadZoneIsIgnored() =>
        Assert.That(Update(new GamepadMapper(), x: GamepadMapper.DeadZone, y: -GamepadMapper.DeadZone), Is.Empty);

    [Test]
    public void ActionButtonsMapToTheKeyboardKeys()
    {
        Assert.That(Update(new GamepadMapper(), pressed: SDL_GAMEPAD_BUTTON_WEST), Is.EqualTo(new[] { (Key.LeftCtrl, true) }));
        Assert.That(Update(new GamepadMapper(), pressed: SDL_GAMEPAD_BUTTON_SOUTH), Is.EqualTo(new[] { (Key.Space, true) }));
        Assert.That(Update(new GamepadMapper(), pressed: SDL_GAMEPAD_BUTTON_EAST), Is.EqualTo(new[] { (Key.Tab, true) }));
        Assert.That(Update(new GamepadMapper(), pressed: SDL_GAMEPAD_BUTTON_START), Is.EqualTo(new[] { (Key.P, true) }));
        Assert.That(Update(new GamepadMapper(), pressed: SDL_GAMEPAD_BUTTON_BACK), Is.EqualTo(new[] { (Key.Escape, true) }));
    }

    [Test]
    public void TheRightBumperInsertsACoin() =>
        Assert.That(Update(new GamepadMapper(), pressed: SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER), Is.EqualTo(new[] { (Campaign.CreditKey, true) }));

    [Test]
    public void JumpIsOnTheBottomFaceButtonAndTheTopOneDoesNothing()
    {
        Assert.That(Update(new GamepadMapper(), pressed: SDL_GAMEPAD_BUTTON_SOUTH), Is.EqualTo(new[] { (Key.Space, true) }));
        Assert.That(Update(new GamepadMapper(), pressed: SDL_GAMEPAD_BUTTON_NORTH), Is.Empty);
    }

    [Test]
    public void DismountModifierArrivesBeforeJump() =>
        Assert.That(Update(new GamepadMapper(), pressed: [SDL_GAMEPAD_BUTTON_SOUTH, SDL_GAMEPAD_BUTTON_LEFT_SHOULDER]),
            Is.EqualTo(new[] { (Key.LeftShift, true), (Key.Space, true) }));

    [Test]
    public void ReleaseAllLiftsOnlyTheKeysThatAreHeld()
    {
        var mapper = new GamepadMapper();
        Update(mapper, x: 20000, pressed: SDL_GAMEPAD_BUTTON_WEST);
        var released = new List<(Key, bool)>();
        mapper.ReleaseAll((key, down) => released.Add((key, down)));
        Assert.That(released, Is.EquivalentTo(new[] { (Key.Right, false), (Key.LeftCtrl, false) }));
        released.Clear();
        mapper.ReleaseAll((key, down) => released.Add((key, down)));
        Assert.That(released, Is.Empty);
        Assert.That(Update(mapper), Is.Empty, "Nothing is held once released.");
    }

    [Test]
    public void InactiveWindowTracksStateWithoutReportingKeys()
    {
        var mapper = new GamepadMapper();
        Assert.That(Update(mapper, active: false, pressed: SDL_GAMEPAD_BUTTON_WEST), Is.Empty);
        Assert.That(Update(mapper, active: true, pressed: SDL_GAMEPAD_BUTTON_WEST), Is.Empty, "The held state was already recorded.");
        Assert.That(Update(mapper, active: true), Is.EqualTo(new[] { (Key.LeftCtrl, false) }));
    }
}
