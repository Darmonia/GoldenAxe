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
using Avalonia.Input;
using DTC.Core;

namespace GoldenAxe;

internal sealed class Campaign : IDisposable
{
    private const int TitleIdleSeconds = 15;
    private const int EndFadeTicks = 45;
    private const int StageEndTicks = 180;
    internal const int IntroFadeTicks = 20;
    internal const int IntroDurationTicks = 120 + IntroFadeTicks * 2;
    private readonly ArcadeData[] m_areas = new ArcadeData[ArcadeData.AreaCount];
    private ArcadeData m_data;
    private Game m_game;
    private ArcadeAudio m_audio;
    private ArcadeRenderer m_renderer;
    private CodedController m_controller;
    private readonly KeyboardController m_keyboard = new();
    private readonly KeyboardController m_partnerKeyboard = new();
    // Keys held by each input device. The keyboard is device 0; gamepads use their SDL joystick id.
    private readonly Dictionary<int, HashSet<Key>> m_deviceKeys = [];
    // Which device drives each player in a co-op game. A null slot is waiting for a controller.
    private readonly int?[] m_slotDevice = new int?[Player.MaxPlayers];
    private int? m_starterDevice;
    private bool m_coop;
    private int m_selectingSlot;
    private int m_firstHero = -1;
    private bool m_autoPaused;
    // A second player joining a solo game in progress: the game stands still while they choose a hero.
    private HeroSelection m_joinSelection;
    private int m_joinDevice;
    private double m_joinAccumulator;
    // A hero chosen during a camp; the second player enters with the next area.
    private int? m_pendingPartner;
    private string m_notice;
    private double m_noticeSeconds;
    private bool m_padStatusShown;
    internal const int KeyboardDevice = 0;
    /// <summary>Inserts a coin: the keyboard's 5 key, as in MAME, or a gamepad's right bumper.</summary>
    internal const Key CreditKey = Key.D5;
    internal const int MaxCredits = 9;
    private const int ContinueTicks = 10 * 60;
    private int m_credits;
    private int m_continueTicks;
    private const int UnnumberedGamepad = -1;
    private readonly PixelScreenData m_pixels;
    private double m_accumulator;
    private int m_endTicks;
    private Rgb[][] m_fadePalettes;
    private ArcadeTitleCard m_intro;
    private int m_introTicks;
    private ArcadeTitleCard m_title;
    private AnimatedTitle m_animatedTitle;
    private double? m_titleSeconds;
    private HeroSelection m_selection;
    private Difficulty m_difficulty = Difficulty.Arcade;
    private bool m_fadeInTitle;
    private IArcadeMap m_map;
    private double m_mapSeconds;
    private VictoryAlbum m_album;
    private double m_albumFadeAt = double.PositiveInfinity;
    private bool ShowingAlbum => m_map != null && m_game.RescuingCaptives;
    private double AlbumBrightness => Math.Clamp(1 - (m_mapSeconds - m_albumFadeAt) / 0.8, 0, 1);
    private PauseScreen m_pause = new();
    private readonly SaveGameStore m_saveGame;
    private AreaCheckpoint m_checkpoint;
    private double m_savedSeconds;
    private bool CanPause => m_introTicks == 0 && !m_titleSeconds.HasValue && m_selection == null;

    internal static int EndDelayTicks(Game game) => game.RescuingCaptives
        ? CastleRescue.Duration : game.IsCamp && game.Complete ? EndFadeTicks : StageEndTicks;

    internal static int FadeLevel(Game game, int endTicks)
    {
        var fadeTicks = EndDelayTicks(game) - endTicks;
        var duration = game.RescuingCaptives ? CastleRescue.FadeTicks : EndFadeTicks;
        return fadeTicks < duration ? Math.Clamp(fadeTicks * 30 / duration, 0, 30) : Math.Min(30, game.TickCount);
    }
    private bool IsInteractive => m_controller == null;
    private bool CanSave => IsInteractive && CanPause && m_map == null && !m_game.Complete && !m_game.GameOver;

    public void SetKey(Key key, bool down) => SetDeviceKey(KeyboardDevice, key, down);

    public void SetGamepadKey(Key key, bool down) => SetDeviceKey(UnnumberedGamepad, key, down);

    public void SetGamepadKey(int pad, Key key, bool down) => SetDeviceKey(pad, key, down);

    /// <summary>A pad that is unplugged gives up its player, who waits for any device to take over.</summary>
    public void GamepadConnectionChanged(int pad, bool connected)
    {
        InputTrace.Write($"pad {pad} {(connected ? "connected" : "disconnected")}");
        if (connected)
            return;
        if (m_joinSelection != null && m_joinDevice == pad)
            CancelLateJoin("pad disconnected");
        m_deviceKeys.Remove(pad);
        for (var slot = 0; slot < m_slotDevice.Length; slot++)
        {
            if (m_slotDevice[slot] != pad)
                continue;
            m_slotDevice[slot] = null;
            KeyboardFor(slot).Clear();
        }
        if (m_starterDevice == pad)
            m_starterDevice = null;
    }

    // Both players' pending taps and held keys; the physical key bookkeeping per device is left alone.
    private void ClearControllers()
    {
        m_keyboard.Clear();
        m_partnerKeyboard.Clear();
    }

    private KeyboardController KeyboardFor(int slot) => slot == 0 ? m_keyboard : m_partnerKeyboard;

    // Until two players have joined, every device plays player one, as in a solo game.
    private int? SlotOf(int device)
    {
        if (!m_coop)
            return 0;
        for (var slot = 0; slot < m_slotDevice.Length; slot++)
            if (m_slotDevice[slot] == device)
                return slot;
        return null;
    }

    private bool HeldByAnotherDevice(int slot, int device, Key key) =>
        m_deviceKeys.Any(d => d.Key != device && d.Value.Contains(key) && SlotOf(d.Key) == slot);

    private bool WaitingForController => m_coop && m_slotDevice.Any(d => d == null);

    private void SetDeviceKey(int device, Key key, bool down)
    {
        if (!m_deviceKeys.TryGetValue(device, out var keys))
            m_deviceKeys[device] = keys = [];
        if (!down)
        {
            if (m_joinSelection != null)
            {
                // Only the joining player's pad steers the hero screen; player one's releases must not leak anywhere.
                keys.Remove(key);
                if (device == m_joinDevice)
                    m_partnerKeyboard.SetKey(key, false);
                else
                    m_keyboard.SetKey(key, false);
                return;
            }
            if (keys.Remove(key) && SlotOf(device) is { } owner && !HeldByAnotherDevice(owner, device, key))
                KeyboardFor(owner).SetKey(key, false);
            return;
        }
        // A press with no release in between means a release was lost. Joining must still work then.
        var repeated = !keys.Add(key);
        // Gameplay keys are not logged (they would flood the file); menus, Start, Escape and the function keys are.
        if (InputTrace.Enabled && (key is Key.P or Key.Escape or Key.F3 or Key.F5 or Key.F9 || m_selection != null || m_joinSelection != null || m_pause.Paused))
            InputTrace.Write($"down device={device} key={key} repeated={repeated} coop={m_coop} selecting={m_selection != null} interactive={IsInteractive} paused={m_pause.Paused} soloPlay={InSoloPlay} starter={m_starterDevice?.ToString() ?? "none"}");
        // F3 shows what the game sees of the gamepads. It never reaches the game itself.
        if (key == Key.F3)
        {
            if (!repeated)
                m_padStatusShown = !m_padStatusShown;
            return;
        }
        if (key == CreditKey)
        {
            if (!repeated)
                AddCredit();
            return;
        }
        if (m_joinSelection != null)
        {
            HandleJoinSelectionKey(device, key);
            return;
        }
        if (TryContinue(device, key))
            return;
        if (TryLateJoin(device, key))
            return;
        // On the hero screen the first device to touch the game is the solo player; any other device's Start joins.
        // This must not depend on what other devices are holding: players often press Start together.
        if (!m_coop && IsInteractive && m_selection != null)
        {
            m_starterDevice ??= device;
            if (key == Key.P && m_starterDevice is { } first && first != device)
            {
                Join(first, device);
                return;
            }
        }
        if (repeated)
            return;
        var slot = SlotOf(device);
        if (slot is { } held && HeldByAnotherDevice(held, device, key))
            return;
        // These must come first: any other key starts the title, leaves the demo or fades the album.
        if (key == Key.F5)
        {
            if (CanSave)
                m_savedSeconds = m_saveGame.Save(m_checkpoint) ? 1.5 : 0;
            return;
        }
        if (key == Key.F9)
        {
            LoadCheckpoint(device);
            return;
        }
        if (ShowingAlbum)
        {
            m_albumFadeAt = Math.Min(m_albumFadeAt, m_mapSeconds);
            return;
        }
        // A device that is not playing can take over a player whose controller went missing.
        if (slot == null)
        {
            Adopt(device);
            return;
        }
        if (key == Key.P && CanPause)
            KeyboardFor(slot.Value).SetKey(key, true);
        else if (m_pause.Paused)
            return;
        else if (!IsInteractive || key == Key.Escape && m_selection != null)
            StartCycle();
        else if (m_introTicks == 0 && m_titleSeconds.HasValue)
        {
            m_starterDevice = device;
            StartSelection(demo: false);
        }
        else
        {
            if (m_selection != null)
                m_starterDevice ??= device;
            KeyboardFor(slot.Value).SetKey(key, true);
        }
    }

    private void Join(int first, int second)
    {
        InputTrace.Write($"join first={first} second={second}");
        m_coop = true;
        m_selectingSlot = 0;
        m_slotDevice[0] = first;
        m_slotDevice[1] = second;
        m_keyboard.Clear();
        m_partnerKeyboard.Clear();
    }

    private void Adopt(int device)
    {
        for (var slot = 0; slot < m_slotDevice.Length; slot++)
        {
            if (m_slotDevice[slot] != null)
                continue;
            m_slotDevice[slot] = device;
            KeyboardFor(slot).Clear();
            return;
        }
    }

    // ---- A second player joining a solo game that is already running ----------------------------------------------
    // Start on a gamepad other than player one's asks to join. The game stands still while that player picks a hero
    // (Back cancels), then the hero walks in like a respawn and everything player one carries is left as it was.
    // Not allowed (with an on-screen reason) while paused, in the opening, during magic, while player one is down,
    // at a stage end or while the boss makes his entrance or falls. In a camp the choice is made at once, and
    // the second player enters with the next stage. The keyboard never joins as player two.

    internal bool JoinSelecting => m_joinSelection != null;

    // ---- Credits ------------------------------------------------------------------------------------------------
    // A coin (CreditKey) can be inserted at any time. Start from a player who is out of lives spends one credit to
    // bring them back with full health and lives; after a game over the screen waits ten seconds for that.
    // With no credits the game behaves exactly as before.

    internal int Credits => m_credits;

    internal void AddCredit()
    {
        if (m_credits >= MaxCredits)
        {
            ShowNotice($"CREDITS {m_credits} (MAX)");
            return;
        }
        m_credits++;
        InputTrace.Write($"credit added: {m_credits}");
        m_game?.PlaySound?.Invoke(ArcadeSound.Pickup, 0.5f);
        ShowNotice($"CREDITS {m_credits}");
    }

    // Who is out of lives, so a spent credit could bring them back. Null while a credit has no use.
    private Player OutPlayer(int? device = null)
    {
        if (m_game == null || m_controller != null || m_map != null || m_selection != null || !CanPause && !m_game.GameOver || m_pause.Paused)
            return null;
        foreach (var player in m_game.Players)
        {
            var owner = m_coop ? m_slotDevice[player.Index] : (int?)null;
            if (m_game.CanContinue(player) && (device == null || !m_coop || owner == device))
                return player;
        }
        return null;
    }

    private bool TryContinue(int device, Key key)
    {
        if (key != Key.P || m_credits <= 0 || OutPlayer(device) is not { } player)
            return false;
        // In co-op only the player's own pad counts; a pad nobody uses cannot spend credits.
        if (m_coop && SlotOf(device) != player.Index)
            return false;
        m_credits--;
        m_game.Continue(player);
        m_endTicks = 0;
        m_continueTicks = 0;
        ClearControllers();
        InputTrace.Write($"continue: player {player.Index + 1} by device={device}, credits left {m_credits}");
        ShowNotice($"PLAYER {player.Index + 1} CONTINUES");
        return true;
    }

    private string ContinuePrompt()
    {
        if (m_credits <= 0 || OutPlayer() is not { } player)
            return null;
        return m_game.GameOver
            ? $"CONTINUE {Math.Max(0, (ContinueTicks - m_continueTicks + 59) / 60)}   PRESS START"
            : $"PLAYER {player.Index + 1}: PRESS START TO CONTINUE";
    }

    internal string Notice => m_noticeSeconds > 0 ? m_notice : null;

    private bool InSoloPlay => !m_coop && m_controller == null && m_game != null && CanPause && m_map == null && m_selection == null;

    private bool TryLateJoin(int device, Key key)
    {
        if (key != Key.P || device == KeyboardDevice || !InSoloPlay)
            return false;
        if (m_starterDevice == null)
        {
            // Player one's pad went away; whoever presses next is player one.
            m_starterDevice = device;
            InputTrace.Write($"solo owner is now device={device}");
            return false;
        }
        if (m_starterDevice == device)
            return false;
        InputTrace.Write($"late join requested by device={device}; player one is device={m_starterDevice}");
        if (m_pause.Paused)
            return RejectLateJoin("PAUSED");
        if (m_game.JoinBlocker is { } blocker)
            return RejectLateJoin(blocker);
        var first = Array.IndexOf(HeroDefinition.All, m_game.Character);
        var selection = HeroSelection.Load(m_data, (first + 1) % 3, demo: false, m_game.PlaySound, m_game.Difficulty,
            (sound, pan) => m_audio?.Play(sound, pan, 0.5f), excluded: first);
        if (selection == null)
            return RejectLateJoin("NO HERO SCREEN");
        m_joinSelection = selection;
        m_joinDevice = device;
        m_joinAccumulator = 0;
        ClearControllers();
        InputTrace.Write($"late join: hero screen opened for device={device}");
        return true;
    }

    private bool RejectLateJoin(string reason)
    {
        InputTrace.Write($"late join rejected: {reason}");
        ShowNotice($"PLAYER 2: NOT NOW ({reason})");
        return true;
    }

    private void ShowNotice(string text)
    {
        m_notice = text;
        m_noticeSeconds = 2.5;
    }

    private void HandleJoinSelectionKey(int device, Key key)
    {
        // Everyone but the joining player is ignored, so player one cannot end the game or the pause from here.
        if (device != m_joinDevice)
            return;
        if (key == Key.Escape)
            CancelLateJoin("cancelled by player 2");
        else
            m_partnerKeyboard.SetKey(key, true);
    }

    private void CancelLateJoin(string why)
    {
        InputTrace.Write($"late join cancelled: {why}");
        m_joinSelection = null;
        ClearControllers();
        m_accumulator = 0;
    }

    private void FinishLateJoin(int hero)
    {
        var device = m_joinDevice;
        m_joinSelection = null;
        var blocker = m_game.IsCamp ? null : m_game.JoinBlocker;
        if (blocker != null)
        {
            InputTrace.Write($"late join dropped: {blocker}");
            ShowNotice($"PLAYER 2: NOT NOW ({blocker})");
            ClearControllers();
            m_accumulator = 0;
            return;
        }
        m_coop = true;
        m_selectingSlot = 0;
        m_slotDevice[0] = m_starterDevice;
        m_slotDevice[1] = device;
        if (m_game.IsCamp)
            m_pendingPartner = hero;
        else
            m_game.AddPartner(hero);
        // A save or retry from now on keeps both players.
        m_checkpoint = m_checkpoint with { Partner = Game.NewPartnerCheckpoint(hero, m_game.Difficulty) };
        ClearControllers();
        m_accumulator = 0;
        ShowNotice(m_game.IsCamp ? "PLAYER 2 JOINS NEXT STAGE" : "PLAYER 2 JOINED");
        InputTrace.Write($"late join complete: hero={hero} device={device} camp={m_game.IsCamp}");
    }

    private void UpdateJoinSelection(double elapsed)
    {
        m_joinAccumulator += Math.Clamp(elapsed, 0, 0.1);
        while (m_joinSelection != null && m_joinAccumulator >= 1.0 / 60)
        {
            m_joinAccumulator -= 1.0 / 60;
            if (m_joinSelection.Tick(m_partnerKeyboard.Read()))
                FinishLateJoin(m_joinSelection.Hero);
        }
        if (m_joinSelection == null)
        {
            Draw(FadeLevel(m_game, m_endTicks));
            return;
        }
        m_joinSelection.Draw(m_pixels, m_joinSelection.Palette);
        m_renderer.DrawCaption(m_pixels, "PLAYER 2", 8, PlayerInk(1));
        m_audio?.Update(0xc5, elapsed, m_joinSelection.Brightness);
    }

    private void DrawOverlays(double elapsed)
    {
        if (m_game != null && m_introTicks == 0 && ContinuePrompt() is { } prompt)
            m_renderer.DrawCaption(m_pixels, prompt, 124, PlayerInk(m_game.GameOver ? 0 : OutPlayer().Index));
        // The coin counter shows wherever a coin could be used to start a game.
        if (m_credits > 0 && m_introTicks == 0 && (m_titleSeconds.HasValue || m_selection != null))
            m_renderer.DrawCaption(m_pixels, $"CREDITS {m_credits}", 212, Rgb.White);
        if (m_noticeSeconds > 0)
        {
            m_noticeSeconds = Math.Max(0, m_noticeSeconds - Math.Max(0, elapsed));
            // The title and hero screens are artwork; they show the coin counter at the bottom instead.
            if (!m_titleSeconds.HasValue && m_selection == null)
                m_renderer.DrawCaption(m_pixels, m_notice, 112, PlayerInk(1));
        }
        var flash = Environment.TickCount64 - PadMonitor.LastEventTick < PadMonitor.FlashMilliseconds &&
            (m_titleSeconds.HasValue || m_selection != null || m_joinSelection != null || m_pause.Paused);
        if (m_padStatusShown || flash)
            DrawPadStatus();
    }

    // What the game sees of the gamepads: enough to tell "pad not detected" from "Start not seen" from "Start ignored".
    private void DrawPadStatus()
    {
        var pads = PadMonitor.Pads;
        var top = 24;
        m_renderer.DrawCaption(m_pixels, $"PADS {pads.Count}  WINDOW {(PadMonitor.WindowActive ? "ACTIVE" : "NO FOCUS")}", top, Rgb.White);
        foreach (var pad in pads.Take(GamepadHub.MaxPads))
        {
            top += 10;
            var slot = m_coop ? Array.IndexOf(m_slotDevice, (int?)pad.Id) : m_starterDevice == pad.Id ? 0 : -1;
            var name = new string(pad.Name.ToUpperInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : ' ').ToArray());
            name = (name.Length > 12 ? name[..12] : name).PadRight(12);
            m_renderer.DrawCaption(m_pixels, $"{pad.Id,2} {name} {(slot >= 0 ? $"P{slot + 1}" : "--")} START {(pad.StartDown ? "DOWN" : "UP  ")} {pad.StartPresses}",
                top, slot >= 0 ? PlayerInk(slot) : Rgb.White);
        }
        var age = (Environment.TickCount64 - PadMonitor.LastStartTick) / 1000.0;
        m_renderer.DrawCaption(m_pixels, PadMonitor.LastStartPad < 0 ? "NO START SEEN YET" : $"LAST START: PAD {PadMonitor.LastStartPad} {Math.Min(age, 99):0.0}S AGO", top + 10, Rgb.White);
    }

    public void ClearInput()
    {
        m_deviceKeys.Clear();
        m_keyboard.Clear();
        m_partnerKeyboard.Clear();
    }

    public void Dispose()
    {
        if (m_game != null)
            m_game.PlaySound = null;
        m_audio?.Dispose();
        m_map?.Dispose();
    }

    public Campaign(bool sound, SaveGameStore saveGame = null)
    {
        m_saveGame = saveGame ?? new SaveGameStore(SaveGameStore.DefaultFile);
        LoadArea(0);
        m_pixels = new PixelScreenData(ArcadeData.Width, ArcadeData.Height, m_data.Palette);
        m_intro = ArcadeTitleCard.Load("intro.png", m_data.Palette.Length);
        m_introTicks = m_intro == null ? 0 : IntroDurationTicks;
        m_title = ArcadeTitleCard.TryLoad(System.IO.Path.Combine(ArcadeData.LocalAssetDirectory, "title.png"), m_data.Palette.Length);
        m_animatedTitle = m_title == null ? AnimatedTitle.Load(m_data) : null;
        if (m_title == null && m_animatedTitle == null)
            m_title = ArcadeTitleCard.Load("title.png", m_data.Palette.Length);
        m_audio = sound ? ArcadeAudio.TryOpen() : null;
        StartCycle();
    }

    public void Update(double elapsed)
    {
        UpdateScene(elapsed);
        DrawOverlays(elapsed);
        if (m_savedSeconds <= 0)
            return;
        m_savedSeconds = Math.Max(0, m_savedSeconds - Math.Max(0, elapsed));
        if (CanSave && m_savedSeconds > 0)
            m_renderer.DrawSavedLabel(m_pixels, (byte)(255 * Math.Min(1, m_savedSeconds / 0.75)));
    }

    private void UpdateScene(double elapsed)
    {
        if (m_joinSelection != null)
        {
            UpdateJoinSelection(elapsed);
            return;
        }
        var pausePressed = m_keyboard.TakePausePress() | (m_coop && m_partnerKeyboard.TakePausePress());
        // A co-op game stops until every player has a controller again.
        var needController = WaitingForController && CanPause && m_map == null && m_game.IsCoop;
        if (needController && !m_pause.Paused)
        {
            m_pause.Toggle(m_game, false);
            m_audio?.SetPaused(true);
            m_autoPaused = true;
        }
        else if (!needController && m_autoPaused)
        {
            m_autoPaused = false;
            if (m_pause.Paused)
            {
                m_pause.Toggle(m_game, m_map != null);
                m_audio?.SetPaused(false);
            }
        }
        else if (pausePressed && CanPause && !needController)
        {
            m_pause.Toggle(m_game, m_map != null);
            m_audio?.SetPaused(m_pause.Paused);
            ReadInputs();
        }
        if (m_pause.Paused)
        {
            ReadInputs();
            Draw(FadeLevel(m_game, m_endTicks));
            m_pause.Draw(m_pixels, m_renderer, m_game, elapsed);
            if (needController)
                m_renderer.DrawCaption(m_pixels, $"PLAYER {(m_slotDevice[0] == null ? 1 : 2)}: PRESS A BUTTON", 136, PlayerInk(m_slotDevice[0] == null ? 0 : 1));
            return;
        }
        if (m_introTicks == 0 && m_titleSeconds is double titleAge)
        {
            m_titleSeconds = titleAge + Math.Max(elapsed, 0);
            if (m_titleSeconds >= TitleIdleSeconds)
                StartSelection(demo: true);
        }
        if (m_map == null)
            m_accumulator += Math.Clamp(elapsed, 0, 0.1);
        else
        {
            m_mapSeconds += Math.Max(0, elapsed);
            if (ShowingAlbum ? AlbumBrightness <= 0 : (IsInteractive && ReadInputs().Any(i => i.AdvanceDialogue)) || !m_map.AdvanceTo(m_mapSeconds))
            {
                m_map.Draw(m_pixels, null, double.PositiveInfinity);
                m_map.Dispose();
                m_map = null;
                ClearControllers();
                FinishMap();
                return;
            }
        }
        while (m_map == null && m_accumulator >= 1.0 / 60)
        {
            m_accumulator -= 1.0 / 60;
            if (m_introTicks > 0)
            {
                if (--m_introTicks == 0)
                    ClearControllers();
                continue;
            }
            if (m_titleSeconds.HasValue)
                continue;

            if (m_selection != null)
            {
                if (m_selection.Tick(IsInteractive ? KeyboardFor(m_selectingSlot).Read() : default))
                {
                    int hero = m_selection.Hero;
                    if (IsInteractive && m_selectingSlot == 0)
                        HeroPreference.Selected = hero;
                    if (m_selectingSlot == 0)
                        m_difficulty = m_selection.Difficulty;
                    if (m_coop && m_selectingSlot == 0)
                    {
                        // Player one has chosen. Turn the skull for player two, who cannot pick the same hero
                        // (or change the difficulty player one picked).
                        m_firstHero = hero;
                        m_selectingSlot = 1;
                        m_selection = HeroSelection.Load(m_data, (hero + 1) % 3, demo: false, m_game.PlaySound, m_difficulty,
                            (sound, pan) => m_audio?.Play(sound, pan, 0.5f), excluded: hero);
                        m_keyboard.Clear();
                        m_partnerKeyboard.Clear();
                        continue;
                    }
                    if (m_coop)
                        StartGame(m_firstHero, hero);
                    else if (m_game.Character != HeroDefinition.All[hero] || m_game.IsCoop || m_game.Difficulty != m_difficulty)
                        StartGame(hero);
                    m_selection = null;
                    m_keyboard.Clear();
                    m_partnerKeyboard.Clear();
                }
                continue;
            }
            m_game.TickPlayers(IsInteractive ? ReadInputs() : [m_controller.Read(m_game)]);
            // With a credit in the machine, a game over waits a few seconds for someone to press Start.
            var waitingToContinue = m_game.GameOver && IsInteractive && m_credits > 0 && m_continueTicks < ContinueTicks;
            if (waitingToContinue)
                m_continueTicks++;
            else if (m_game.GameOver && IsInteractive && m_credits > 0)
                m_endTicks = Math.Max(m_endTicks, EndDelayTicks(m_game) - 1); // nobody continued: on to the title
            if ((m_game.Complete || m_game.GameOver) && !waitingToContinue && ++m_endTicks >= EndDelayTicks(m_game))
            {
                ClearControllers();
                if (m_game.GameOver)
                {
                    StartCycle();
                }
                else if (!m_game.IsCamp && m_game.AreaIndex + 1 < m_areas.Length)
                {
                    m_game.StartCamp();
                    m_fadePalettes = null;
                }
                else
                {
                    m_map = IArcadeMap.Load(m_data);
                    if (m_map == null)
                        FinishMap();
                    else
                    {
                        m_mapSeconds = 0;
                        m_albumFadeAt = 58;
                        m_accumulator = 0;
                    }
                }
                m_endTicks = 0;
            }
        }
        var fade = FadeLevel(m_game, m_endTicks);
        if (m_audio is { } audio)
        {
            var music = m_introTicks > 0 ? 0 : m_titleSeconds.HasValue || m_selection != null ? 0xc5 :
                ShowingAlbum ? 0xca : m_map != null ? 0xc7 : ArcadeMusic.ForGame(m_game);
            var levelVisible = m_map == null && m_introTicks == 0 && !m_titleSeconds.HasValue && m_selection == null;
            audio.Update(music, elapsed, ShowingAlbum ? (float)AlbumBrightness : levelVisible ? fade / 30f : m_selection?.Brightness ?? 1f);
        }
        Draw(fade);
        if (CanPause && m_map == null)
            m_pause.Draw(m_pixels, m_renderer, m_game, elapsed);
    }

    public void CopyFrame(Span<int> destination) => m_pixels.CopyToBgra(destination);

    private void Draw(int fade)
    {
        var pixels = m_pixels;
        if (m_map != null)
        {
            pixels.OutputColorCurve = null;
            m_map.Draw(pixels, null, ShowingAlbum ? Math.Min(6, m_mapSeconds) : m_mapSeconds);
            if (ShowingAlbum) m_album.Draw(pixels, m_mapSeconds, AlbumBrightness);
            return;
        }

        if (m_introTicks > 0)
        {
            var introFade = Math.Min(IntroDurationTicks - m_introTicks, m_introTicks);
            m_intro.Draw(pixels, m_intro.Palette, Math.Min(1.0, introFade / (double)IntroFadeTicks));
            return;
        }

        if (m_titleSeconds is double titleSeconds)
        {
            var tick = (int)(titleSeconds * 60);
            var brightness = m_fadeInTitle ? Math.Min(1, tick / (double)IntroFadeTicks) : 1;
            if (m_animatedTitle != null)
            {
                m_animatedTitle.Draw(pixels, m_animatedTitle.Palette, tick, TitleIdleSeconds * 60, brightness);
            }
            else
                m_title.Draw(pixels, m_title.Palette, brightness);
            return;
        }

        if (m_selection != null)
        {
            m_selection.Draw(pixels, m_selection.Palette);
            DrawSelectionCaption(pixels);
            return;
        }

        pixels.SetPalette(GetFadePalette(fade));
        m_renderer.Draw(pixels, m_game, effectOpacity: (byte)(255 * fade / 30));
        if (fade == 30) m_album.Consider(m_game, pixels, m_renderer);
    }

    private void FinishMap()
    {
        if (m_game.AreaIndex + 1 == m_areas.Length)
        {
            StartCycle();
            return;
        }

        LoadArea(m_game.AreaIndex + 1);
        var partner = m_pendingPartner;
        m_pendingPartner = null;
        BeginArea(m_game.ContinueIn(m_data, partner));
    }

    private static readonly Rgb[] s_playerInk = [new Rgb(255, 220, 0), new Rgb(90, 170, 255)];

    private static Rgb PlayerInk(int slot) => s_playerInk[slot];

    // One input per player. Both streams are read every tick so neither accumulates stale taps.
    private GameInput[] ReadInputs() => m_coop ? [m_keyboard.Read(), m_partnerKeyboard.Read()] : [m_keyboard.Read()];

    private void DrawSelectionCaption(PixelScreenData pixels)
    {
        if (!IsInteractive)
            return;
        if (m_coop)
            m_renderer.DrawCaption(pixels, $"PLAYER {m_selectingSlot + 1}", 8, PlayerInk(m_selectingSlot));
        else
            m_renderer.DrawCaption(pixels, "2ND PLAYER: PRESS START (P)", 8, Rgb.White);
    }

    private void LoadCheckpoint(int device)
    {
        // Read first, so a missing or damaged save leaves the current screen alone.
        if (m_saveGame.Load() is not { } checkpoint)
            return;
        if (m_pause.Paused)
            m_audio?.SetPaused(false);
        ResetScreens();
        m_introTicks = 0;
        m_titleSeconds = null;
        // A co-op save keeps the pairing already made, or waits for the second controller to press a button.
        var previous = m_coop ? m_slotDevice.ToArray() : new int?[Player.MaxPlayers];
        m_coop = checkpoint.Partner != null;
        m_starterDevice = device;
        if (!m_coop)
            m_slotDevice.AsSpan().Clear();
        else
        {
            // Keep whoever is already playing. The loading device fills a free slot if it is not one of them.
            previous.CopyTo(m_slotDevice, 0);
            if (!previous.Contains(device) && Array.IndexOf(previous, null) is var free and >= 0)
                m_slotDevice[free] = device;
        }
        LoadArea(checkpoint.Area);
        m_album = new VictoryAlbum();
        BeginArea(Game.StartFrom(checkpoint, m_data));
    }

    private void ResetScreens()
    {
        m_pause = new PauseScreen();
        m_map?.Dispose();
        m_map = null;
        m_selection = null;
        m_controller = null;
        m_keyboard.Clear();
        m_partnerKeyboard.Clear();
        m_autoPaused = false;
        m_joinSelection = null;
        m_pendingPartner = null;
        m_selectingSlot = 0;
        m_firstHero = -1;
        m_accumulator = 0;
        m_endTicks = 0;
    }

    private void StartCycle()
    {
        ResetScreens();
        m_coop = false;
        m_starterDevice = null;
        m_slotDevice.AsSpan().Clear();
        LoadArea(0);
        StartGame(HeroPreference.Selected);
        m_fadeInTitle = m_introTicks > 0;
        m_titleSeconds = 0;
        if (m_title == null && m_animatedTitle == null)
            StartSelection(demo: false);
    }

    private void StartSelection(bool demo)
    {
        m_titleSeconds = null;
        m_controller = demo ? new CodedController() : null;
        m_selection = HeroSelection.Load(m_data, HeroPreference.Selected, demo, m_game.PlaySound, demo ? Difficulty.Arcade : m_difficulty,
            (sound, pan) => m_audio?.Play(sound, pan, 0.5f));
        ClearControllers();
    }

    private void StartGame(int hero, int? partner = null)
    {
        m_album = new VictoryAlbum();
        BeginArea(new Game(m_data, hero, playOpening: true, partner: partner, difficulty: m_difficulty));
    }

    private void BeginArea(Game game)
    {
        m_savedSeconds = 0;
        m_game = game;
        m_continueTicks = 0;
        m_checkpoint = game.CreateCheckpoint();
        if (m_audio != null)
            m_game.PlaySound = m_audio.Play;
    }

    private void LoadArea(int area)
    {
        m_data = m_areas[area] ??= new ArcadeData(ArcadeData.AssetDirectory, area);
        m_renderer = new ArcadeRenderer(m_data);
        m_fadePalettes = null;
    }

    private Rgb[] GetFadePalette(int level)
    {
        m_fadePalettes ??= CreateFadePalettes(m_data.Palette, m_data.Black);
        return m_fadePalettes[level];
    }

    internal static Rgb[][] CreateFadePalettes(Rgb[] source, byte black)
    {
        var background = source[black];
        var palettes = new Rgb[31][];
        for (var step = 0; step <= 30; step++)
        {
            palettes[step] = source.Select(c => new Rgb(
                (byte)(background.R + (c.R - background.R) * step / 30),
                (byte)(background.G + (c.G - background.G) * step / 30),
                (byte)(background.B + (c.B - background.B) * step / 30))).ToArray();
        }
        return palettes;
    }

}
