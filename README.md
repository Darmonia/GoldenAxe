[![Twitter URL](https://img.shields.io/twitter/url/https/twitter.com/deanthecoder.svg?style=social&label=Follow%20%40deanthecoder)](https://twitter.com/deanthecoder) [![GitHub Repo stars](https://img.shields.io/github/stars/deanthecoder/GoldenAxe?style=social&label=Star)](https://github.com/deanthecoder/GoldenAxe/stargazers)

# Golden Axe

**Ride a dragon, steal back your potions and take on Death Adder.** Play the 1989 arcade campaign as Ax Battler, Tyris Flare or Gilius Thunderhead in a native C# recreation for Windows and macOS. The original pixel art, music and sound effects are here, with post-processing effects not possible in the original.

As a kid I loved this game, literally spending hours watching people play at the arcade whilst I rationed out my limited money so I could play it myself. Even watching the auto-play was exciting.

My aim was to keep the graphics and behaviour authentic, but with extra touches to complement the game. There's no 'upscaled' sprites, but there are many visual tweaks and improvements made throughout.

![Tyris rides a red dragon and fires at an enemy in the forest](img/dragon-ride.webp)

## What I added

- **Firelight and lightning.** The ground glows red beneath Tyris’s dragon and slowly cools after the flame passes. Gilius’s lightning cages light up each enemy they catch.
- **Moving shadows.** Fighters cast long shadows across the scenery. Circle the campfire and your shadow swings around with you, darkest at your feet.
- **Transparency and softer sprite edges.** You can see the scenery through a sword swipe. A little of the background shows through the black outlines of the fighters, while the detail inside each sprite stays crisp.
- **Particle effects.** Blue sparks drift up from potions, and smoke curls up behind dragon fire. Skeletons break through the earth in a plume of dust that drifts with the wind. When Death Adder’s axe lands, the blood spatters and stays on the stone.
- **Smoother palette transitions.** Green creeps into the trees as you cross the first forest. Later, the sky over the eagle’s back fades from blue to peach.
- **Full-campaign autoplay.** Leave the title running and watch the hero break out of a crowd, pick a moment to spend potions and take on Death Adder.
- **A little company at camp.** While the thieves make off with your potions, a frog goes hopping past the sleeping party.
- **A gentler camera** follows the action over ledges and bridges.
- **A glint on the water** catches the swell beneath Turtle Village.

## In motion

![Tyris calls down a dragon that breathes fire across the battlefield](img/tyris-dragon.webp)

![Projected fighter shadows on the arcade scenery](img/shadows.gif)

![Highlights travelling across the water beneath Turtle Village](img/turtle-surf.gif)

## Meanwhile, at camp…

I found this little chap’s hopping animation in the original Golden Axe ROM. As far as I can tell, the arcade game never used it. I thought camp would be more fun with a frog, so here he is.

![A frog hops behind the sleeping dwarf as thieves arrive at camp](img/golden-axe-camp-frog.gif)

## Play Golden Axe

Download the installer for Windows x64, the disk image for Apple Silicon or Intel Mac, or the archive for Linux x64. On Linux, extract the archive and run `./GoldenAxe` inside the extracted folder. [Download Golden Axe](https://github.com/deanthecoder/GoldenAxe/releases/latest)

### If macOS blocks Golden Axe on first launch

Only use these steps for a copy you downloaded directly from [this project's GitHub Releases](https://github.com/deanthecoder/GoldenAxe/releases/latest), and only if you trust the download.

1. Open the Mac disk image (`.dmg`), drag Golden Axe to **Applications**, and try opening it from there.
2. If macOS says it can't verify the developer or check the app for malicious software, dismiss the alert. Open **System Settings → Privacy & Security**, scroll to **Security**, and click **Open Anyway** for Golden Axe.
3. Confirm the prompt and authenticate if asked. This allows this copy of the app without turning off Gatekeeper. If **Open Anyway** isn't shown, try opening the app again and return to Settings; the button is only available for about an hour after an attempt.

If macOS says the app **will damage your computer** or that it **is damaged**, don't override the warning. See [Apple's guide to opening apps safely](https://support.apple.com/en-gb/102445).

Press a key or the left face button on a connected gamepad to start. At the skull, move left or right to rotate the heroes and up or down to choose Easy, Arcade, or Hard, then press Attack to confirm both. Arcade is the default. Easy gives four health bars, reduces enemy health by 25%, and prevents camp thieves from stealing your potions. Arcade and Hard give three health bars. Hard increases enemy health by 25%. Difficulty is included in saved games.

| Action | Keyboard | Gamepad |
| --- | --- | --- |
| Move | Arrow keys | D-pad or left stick |
| Run | Double-tap Left or Right | Double-tap left or right on the D-pad or stick |
| Attack, choose a hero, advance dialogue or skip the map | Ctrl or S | Left face button (Xbox X / PlayStation □) |
| Jump | Space or D | Bottom face button (A / ✕) |
| Cast magic | Tab or A | Right face button (B / ○) |
| Dismount | Shift + Space or Shift + D | Left shoulder + Jump |
| Toggle between CRT and Original | F2 (Fn + F2 on some Macs) | — |
| Toggle fullscreen | Alt + Enter (Windows/Linux), Command + Return (Mac) | — |
| Pause or resume | P | Start / Options |
| Insert a coin (credit, up to 9) | 5 | Right shoulder (RB / R1) |
| Continue after running out of lives | P, with a credit inserted | Start / Options |
| Save the start of the current area | F5 | — |
| Load the saved area | F9 | — |
| Return from hero selection to the title | Esc | Back / View / Create |

CRT is on by default. Where the graphics card allows, it is a shadow-mask television: scanlines that swell with brightness, a phosphor triad mask, a soft glow around bright areas, slight screen curvature and vignetting. Without a GPU it falls back to a lighter filter that softens horizontal pixel transitions and adds scanlines and subtle RGB phosphor stripes. Original shows the unfiltered pixels. The effect fades out at small window sizes to avoid banding. If the shader cannot run, the reason is written to the input log.

**Credits.** Press the coin key or the right shoulder button to insert a credit (the counter shows on the title and hero screens, and a short notice appears in play). With no credits the game plays exactly as before. With a credit in the machine, a game over waits ten seconds on \"CONTINUE\": press Start to spend the credit and carry on with full health and lives. In co-op, a player who has run out of lives can return the same way, using their own Start button, while the other keeps playing. An unused credit stays for the next game.

Leave the title screen idle for 15 seconds to watch a hero play. Press Attack during autoplay to return to the title. Launch with `--mute` for quiet play.

There is one save slot. F5 works during play or while paused and keeps the health, lives and potions you had when you entered the area. **SAVED** briefly appears when the save succeeds. Saving in camp records the start of the area you just finished. F9 works on any screen and replaces the current game without asking.

## Two-player co-op

Two people can play together on one screen, each with their own hero, health, lives and magic potions.

1. Player 1 starts the game from the title screen with a key or a gamepad button, as usual. That device is now player 1.
2. While the skull is showing, player 2 presses **P** (keyboard) or **Start / Options** (gamepad) on a *different* device. The top of the screen changes to "PLAYER 1".
3. Player 1 chooses a hero with Attack. The skull turns again for player 2, who picks one of the other two heroes. Player 1 also sets the difficulty (up/down) for both players; player 2's screen shows it but cannot change it.

Any mix works: two gamepads, or one keyboard and one gamepad. Each device only controls its own hero, with the same controls as in the table above. A single keyboard cannot be shared by two players. Joining works even if player 1 is still holding Start.

### Joining a game already in progress

Player 2 does not have to be there at the start. During a solo game, **Start** on a gamepad *other than player 1's* stops the action and shows the hero screen for player 2 (player 1's own pad keeps pausing as before). Pick a hero other than player 1's with Attack; **Back / Esc** on player 2's pad cancels. The hero then walks in from the left, briefly invulnerable, with full health, all lives and one potion. Player 1's hero, health, lives, potions and position are untouched, and the save point now keeps both players.

A join is refused, with a short on-screen reason, while the game is paused, during the opening scene, during a spell, while player 1 is down, at the end of a stage, and while the final boss makes his entrance or falls. Joining in the middle of the boss fight is allowed. In camp the hero is chosen at once and player 2 enters with the next stage. The keyboard never joins as player 2 once a gamepad has started the game.

### Diagnosing a gamepad that does nothing

The game keeps a small local log (nothing is sent anywhere, no user name or path is recorded) at `%LOCALAPPDATA%\GoldenAxe\logs\input.log` (rotated at 512 KB, one backup). It records the build (assembly version and DLL SHA-256), the joysticks SDL sees (and whether SDL treats each as a gamepad), every pad connection, every raw **Start** press as SDL reports it (and whether the window had focus), and what the game decided with each key. Set `GOLDENAXE_INPUT_LOG` to another file path to redirect it, or to `off` to disable it.

Press **F3** at any time to show on screen which pads the game sees, which player each is, and the state and count of their Start button. The same panel appears briefly on the title, hero and pause screens when a pad connects or presses Start.

What changes when two people play:

- Both heroes share one screen. The view scrolls when the hero furthest ahead passes the middle, and the other hero cannot fall off the left edge.
- Enemies go for whichever living hero is nearest. Each hero has their own health, lives and potions, and picks up the potions and food they walk over.
- Magic works as in the arcade: the screen freezes while one hero casts, using only that hero's potions.
- A hero who runs out of lives stays out, and the other keeps playing. The game ends when both are out.
- In camp, both heroes sleep by the fire.
- If a gamepad is unplugged, the game pauses and shows which player is missing. Plug the pad back in, or press a button on any other device that is not already playing, to carry on.
- F5 / F9 save and load both players, and the difficulty. A two-player save is a new format that earlier versions of the game ignore; one-player saves are unchanged.

Solo play is unchanged: with only one player, every keyboard and gamepad still controls the same hero.

## A couple of my other projects

I first built Golden Axe as a playable screensaver for [G33kShell](https://github.com/deanthecoder/G33kShell).

I also rebuilt Wolfenstein 3D in C# as [Wolfenshine](https://github.com/deanthecoder/Wolfenshine), with many post-processing effects.

[![The same Wolfenshine corridor split diagonally between enhanced lighting and the original-style renderer](img/wolfenshine-comparison.png)](https://github.com/deanthecoder/Wolfenshine)

## Credits

Thank you to **atomic14** for documenting the System 16B arcade data. The campaign targets the US set 6 release. Golden Axe, its artwork, music and sound effects belong to Sega. The code license below applies to the source.

[atomic14’s Golden Axe project](https://github.com/atomic14/golden-axe)

I built this recreation with some help from OpenAI Codex.

## License

Licensed under the MIT License. See [LICENSE](LICENSE) for details.
