# Golden Axe Remastered — personal fork (co-op edition)

This is a personal fork of [deanthecoder/GoldenAxe](https://github.com/deanthecoder/GoldenAxe) (MIT).
It adds, on top of upstream `114cbb1`:

- **Local two-player co-op**: two heroes, two input devices, independent controls. Player 2 can join at the hero screen or later during a solo game with Start on another gamepad.
- **Jump on the gamepad's A button** (bottom face button) instead of Y.
- **GPU "shadow-mask TV" CRT filter** (scanlines that swell with brightness, phosphor mask faded in the darks, halation, light curvature, contrast curve). It falls back to upstream's software CRT when no GPU is available. F2 toggles CRT / original.
- **Credits**: `5` or the gamepad's right bumper inserts a coin (max 9); Start from a player who ran out of lives spends one to continue.
- A small local, size-bounded input log (`%LOCALAPPDATA%\GoldenAxe\logs\input.log`; `GOLDENAXE_INPUT_LOG=off` disables it) and F3 pad status.

The upstream author closed the co-op pull request, so this fork is maintained on its own. Nothing here is endorsed by the upstream project.

## Install on Windows (no tools needed)

1. Open the **Releases** page of this fork and download `GoldenAxeCoop-win-x64.zip`.
2. Unzip it anywhere and run `GoldenAxe.exe`. Nothing is installed; it is self-contained.
3. Plug in two gamepads for co-op (Xbox-style pads tested). See `README.md` ("Two-player co-op") for the controls.

## Build from source

1. Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).
2. `git clone --recurse-submodules https://github.com/Darmonia/GoldenAxe.git` and check out the default branch.
3. `dotnet test GoldenAxe.sln -c Release` (554 tests).
4. `dotnet publish GoldenAxe/GoldenAxe.csproj -c Release -r win-x64 --self-contained true -o out`, then run `out/GoldenAxe.exe`.

The shader needs a GPU-backed Skia canvas (the normal case on Windows). Saves go to `%APPDATA%\DeanTheCoder\GoldenAxe\save.json`.

## Status

Tested with two physical Xbox Series X gamepads on Windows 11. Not tested on macOS or Linux, on other pad models, or with more than two pads.
