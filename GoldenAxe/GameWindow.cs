using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace GoldenAxe;

internal sealed class GameWindow : Window
{
    private readonly Stopwatch m_clock = new();
    private readonly DispatcherTimer m_timer = new() { Interval = TimeSpan.FromSeconds(1.0 / 60) };
    private readonly int[] m_frame = new int[ArcadeData.Width * ArcadeData.Height];
    private readonly WriteableBitmap m_bitmap = new(new PixelSize(ArcadeData.Width, ArcadeData.Height),
        new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
    private readonly Image m_image;
    private readonly GameBackdrop m_backdrop = new();
    private readonly Cursor m_hiddenCursor = new(StandardCursorType.None);
    private WindowState m_windowedState;
    private bool m_fullscreenKeyHeld;
    private readonly Campaign m_campaign;
    private GamepadHub m_gamepad;

    public GameWindow(bool sound)
    {
        Title = "Golden Axe";
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://GoldenAxe/Assets/GoldenAxe.ico")));
        Width = 960;
        Height = 672;
        MinWidth = ArcadeData.Width;
        MinHeight = ArcadeData.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.Black;
        m_image = new Image { Source = m_bitmap, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapInterpolationMode(m_image, BitmapInterpolationMode.None);
        Content = new Grid { ClipToBounds = true, Children = { m_backdrop, m_image } };
        PropertyChanged += (_, change) =>
        {
            if (change.Property == WindowStateProperty)
                Cursor = WindowState == WindowState.FullScreen ? m_hiddenCursor : null;
        };
        m_campaign = new Campaign(sound);
        m_timer.Tick += (_, _) => UpdateFrame();
        Opened += (_, _) =>
        {
            m_gamepad = GamepadHub.TryOpen(m_campaign.SetGamepadKey, m_campaign.GamepadConnectionChanged);
            m_clock.Start();
            m_timer.Start();
        };
        Deactivated += (_, _) =>
        {
            m_fullscreenKeyHeld = false;
            m_campaign.ClearInput();
        };
        Closed += (_, _) =>
        {
            m_timer.Stop();
            m_gamepad?.Dispose();
            m_campaign.Dispose();
            m_bitmap.Dispose();
            m_backdrop.Dispose();
            m_hiddenCursor.Dispose();
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var modifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Alt;
        if (e.Key == Key.Enter && (m_fullscreenKeyHeld || e.KeyModifiers == modifier))
        {
            if (!m_fullscreenKeyHeld)
            {
                m_fullscreenKeyHeld = true;
                if (WindowState == WindowState.FullScreen)
                    WindowState = m_windowedState;
                else
                {
                    m_windowedState = WindowState;
                    WindowState = WindowState.FullScreen;
                }
            }
        }
        else if (!IsDisplayModifier(e.Key))
            m_campaign.SetKey(e.Key, true);
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && m_fullscreenKeyHeld)
            m_fullscreenKeyHeld = false;
        else if (!IsDisplayModifier(e.Key))
            m_campaign.SetKey(e.Key, false);
        e.Handled = true;
    }

    // A display shortcut must also leave an idle title screen or demo playing.
    private static bool IsDisplayModifier(Key key) => OperatingSystem.IsMacOS()
        ? key is Key.LWin or Key.RWin
        : key is Key.LeftAlt or Key.RightAlt;

    private void UpdateFrame()
    {
        var elapsed = m_clock.Elapsed.TotalSeconds;
        m_clock.Restart();
        m_gamepad?.Poll(IsActive);
        m_campaign.Update(elapsed);
        m_campaign.CopyFrame(m_frame);
        using (var surface = m_bitmap.Lock())
        {
            if (surface.RowBytes == ArcadeData.Width * sizeof(int))
                Marshal.Copy(m_frame, 0, surface.Address, m_frame.Length);
            else
                for (var y = 0; y < ArcadeData.Height; y++)
                    Marshal.Copy(m_frame, y * ArcadeData.Width, surface.Address + y * surface.RowBytes, ArcadeData.Width);
        }
        m_backdrop.Update(m_frame, ClientSize);
        m_image.InvalidateVisual();
    }
}
