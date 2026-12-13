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
using Avalonia.Input;
using NUnit.Framework;

namespace GoldenAxe.Tests;

/// <summary>The local input log and pad status that explain a Start button that does nothing.</summary>
[TestFixture]
[NonParallelizable]
public class DiagnosticsTests
{
    private string m_saved;
    private string m_folder;

    [SetUp]
    public void SetUp()
    {
        m_saved = InputTrace.Path;
        m_folder = Path.Combine(Path.GetTempPath(), "GoldenAxeDiag-" + Guid.NewGuid().ToString("N"));
        PadMonitor.Reset();
    }

    [TearDown]
    public void TearDown()
    {
        InputTrace.Path = m_saved;
        PadMonitor.Reset();
        if (Directory.Exists(m_folder))
            Directory.Delete(m_folder, recursive: true);
    }

    [Test]
    public void LoggingIsOnByDefaultInTheLocalAppDataFolderAndCanBeSwitchedOff()
    {
        var path = InputTrace.Resolve(null);
        Assert.That(path, Is.Not.Null);
        StringAssert.EndsWith(Path.Combine("GoldenAxe", "logs", "input.log"), path);
        Assert.That(InputTrace.Resolve(""), Is.EqualTo(path));
        Assert.That(InputTrace.Resolve("off"), Is.Null);
        Assert.That(InputTrace.Resolve("OFF"), Is.Null);
        Assert.That(InputTrace.Resolve("0"), Is.Null);
        Assert.That(InputTrace.Resolve(@"C:\x\custom.log"), Is.EqualTo(@"C:\x\custom.log"));
    }

    [Test]
    public void TheLogHasASessionHeaderWithTheBuildHashButNoPathOrUserName()
    {
        var file = Path.Combine(m_folder, "input.log");
        InputTrace.Path = file;
        InputTrace.Write("hello");
        var text = File.ReadAllText(file);
        StringAssert.Contains("session start pid=", text);
        StringAssert.Contains("dll-sha256=", text);
        StringAssert.Contains("hello", text);
        StringAssert.DoesNotContain(Environment.UserName, text.Replace("hello", ""), "No user name in the log.");
        StringAssert.DoesNotContain(m_folder, text, "No folder paths in the log.");
    }

    [Test]
    public void TheLogIsBoundedByRotation()
    {
        var file = Path.Combine(m_folder, "input.log");
        InputTrace.Path = file;
        var line = new string('x', 200);
        for (var i = 0; i < 12000; i++)
            InputTrace.Write(line);
        var total = new FileInfo(file).Length + (File.Exists(file + ".1") ? new FileInfo(file + ".1").Length : 0);
        Assert.That(File.Exists(file + ".1"), Is.True, "Rotated once the limit was passed.");
        Assert.That(new FileInfo(file).Length, Is.LessThanOrEqualTo(InputTrace.MaxBytes + 1024));
        Assert.That(total, Is.LessThan(InputTrace.MaxBytes * 3));
        Assert.That(Directory.GetFiles(m_folder), Has.Length.EqualTo(2));
    }

    [Test]
    public void AFailingLogLocationNeverBreaksTheGame()
    {
        InputTrace.Path = Path.Combine(m_folder, "a\0b", "input.log");
        Assert.DoesNotThrow(() => InputTrace.Write("still fine"));
    }

    [Test]
    public void TheF3StatusAndStartEventsAreDrawnAndNeverReachTheGame()
    {
        var campaign = new Campaign(sound: false, new SaveGameStore(Path.Combine(m_folder, "save.json")));
        try
        {
            for (var i = 0; i <= Campaign.IntroDurationTicks / 6; i++)
                campaign.Update(0.1);
            var plain = new int[ArcadeData.Width * ArcadeData.Height];
            campaign.CopyFrame(plain);
            PadMonitor.Connected(5, "Xbox Series X Controller");
            PadMonitor.Start(5, true);
            Assert.That(PadMonitor.Pads.Single().StartPresses, Is.EqualTo(1));
            campaign.SetKey(Key.F3, true);
            campaign.SetKey(Key.F3, false);
            campaign.Update(1.0 / 60);
            var shown = new int[plain.Length];
            campaign.CopyFrame(shown);
            Assert.That(shown, Is.Not.EqualTo(plain), "Pad status appears on screen.");
            // The title is still waiting: F3 is not a game key.
            Assert.That(typeof(Campaign).GetField("m_titleSeconds", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(campaign), Is.Not.Null);
        }
        finally
        {
            campaign.Dispose();
        }
    }
}
