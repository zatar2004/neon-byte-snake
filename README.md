# NEON BYTE — Eat the Beat

A neon cyberpunk **snake game where the fruit dances to the music**. Built in **Unity 6**, rendered as true pixel art at 480×270, with a CRT glow shader, a rainy night-city backdrop and an original synthwave soundtrack.

![Title screen](docs/images/title.png)

**[⬇ Download for Windows (v1.0)](../../releases/latest)**: unzip the file and run `NeonByte.exe`. No install is needed.

## Screenshots

| | |
|---|---|
| ![Menu](docs/images/menu.png) | ![Countdown](docs/images/countdown.png) |
| ![Level up](docs/images/levelup.png) | ![Game over](docs/images/gameover.png) |

## How to play

Steer the snake and eat fruit. Eat fast and your combo multiplies your score up to **×5**. Every 5 fruit you go up a level, and each level makes the snake faster and the fruit more restless.

| Fruit | Behaviour | Points | From |
|---|---|---|---|
| 🍒 Cherry | Stays put | 10 | Level 1 |
| 🍇 Grapes | Hops on the beat | 20 | Level 2 |
| 🍋 Lemon | Runs away when you get close | 30 | Level 3 |
| 🐉 Dragonfruit | Glitches and teleports | 40 | Level 5 |
| 🫐 Blueberry | Fastest: moves every half-beat | 25 | Level 6 |
| 🍏 Golden Apple | Rare, fast, disappears after a few seconds | 100 | Bonus |
| ⚠️ Virus | **Hazard**: chases you slowly. Costs 30 points, 2 segments and your combo | −30 | Level 4 |

There are three modes: **CHILL**, **NORMAL** and **OVERDRIVE**, and the best score is saved for each one.

### Controls

| Key | Action |
|---|---|
| Arrows / WASD / gamepad | Steer and navigate menus |
| Enter / Space | Select |
| Esc / P | Pause / back |
| F11 | Fullscreen |
| Mouse | Works in all menus |

## Features

- **Beat-synced gameplay.** Fruit movement and the neon light pulses lock to the soundtrack's 135 BPM clock, and the background reacts to live spectrum analysis of the music.
- **One-piece snake.** It is drawn as a smooth tube with rounded corners and sub-tile motion, and a bulge travels down its body each time it eats.
- **Combo colours.** The snake turns pink at ×3 and glowing gold at ×5.
- **Everything is drawn in code.** The city, rain, flying cars, fruit, UI and pixel font are all procedural, and there are no sprite files.
- **Synthesized audio.** The chiptune sound effects are generated at runtime.
- **Settings.** Music and SFX volume, the CRT effect and screen shake can each be adjusted.
- **Performance.** About 4 to 7 ms of CPU per frame, a steady 120 FPS.
- **28 automated EditMode tests.** They cover the game rules, a 15-minute autopilot soak per mode, the full menu → play → pause → death → retry loop, and pixel-exact snake rendering.

## How this game was made

I want to be upfront about this: **NEON BYTE was built with AI.**

All the code, the shaders and the soundtrack were written by an AI coding assistant (**Claude Code**). My part was **prompt engineering and direction**:
- I came up with the concept (a snake game where the fruit moves to the music).
- I set the art direction and the cyberpunk mood.
- I described every feature and how it should feel.
- I playtested it, reported what felt wrong, and iterated until it played the way I wanted.

There are **no third-party art or music assets** in this game:

| Part | Source |
|---|---|
| Graphics, font, UI | Drawn procedurally in C# (`PixelArt.cs`, `PixelFont.cs`, `CityBackground.cs`) |
| Music: *Neon Drive* | Synthesized from code by [`Tools/Music/compose_neon_drive.py`](Tools/Music/compose_neon_drive.py), so you can regenerate it yourself |
| Sound effects | Synthesized at runtime (`SfxSynth.cs`) |
| Engine | Unity 6 (`Assets/Welcome` is the stock Unity 2D template page) |

## Build from source

1. Install **Unity 6000.6.0f1** (Unity 6.6) and open this folder in Unity Hub.
2. Open `Assets/Scenes/NeonByte.unity` and press **Play**.
3. To build: **Neon Byte ▸ Build Windows Player**. The output goes to `Builds/Windows/`.

Other tools in the **Neon Byte** menu:
- **Rebuild Game Scene** recreates the scene if it gets deleted.
- **Capture Offline Snapshots** saves screenshots of every screen to `Snapshots/`.

Tests: **Window ▸ General ▸ Test Runner ▸ EditMode ▸ Run All**.

To regenerate the music (needs Python with numpy and scipy, plus ffmpeg):

```bash
python Tools/Music/compose_neon_drive.py NeonDrive.wav
ffmpeg -i NeonDrive.wav -c:a libvorbis -q:a 6 Assets/NeonByte/Resources/NeonByte/NeonDrive.ogg
```

### Project layout

```
Assets/NeonByte/
  Scripts/            game code (NeonByte.Runtime)
    SnakeGame.cs        rules: movement, fruit, levels, combo
    GameCore.cs         screens, menus, effects, game loop
    SnakeRenderer.cs    one-piece snake rendering
    CityBackground.cs   city, rain and flying cars
    AudioDirector.cs    music, beat clock and spectrum analysis
  Resources/NeonByte/ soundtrack (NeonDrive.ogg) and the NeonCRT shader
  Editor/             scene setup, snapshots, Windows build
  Tests/Editor/       automated tests
Tools/Music/          the script that composes the soundtrack
```

---

## بالعربي

**NEON BYTE** لعبة ثعبان بأسلوب بيكسل آرت، في أجواء مدينة سايبربانك ليلية. الفواكه فيها **تتحرك على إيقاع الموسيقى**، وهاد اللي بيعطيها التحدي.

- **التحميل:** من صفحة [Releases](../../releases/latest). فك الضغط وشغّل `NeonByte.exe`.
- **كيف انعملت:** انعملت بالذكاء الاصطناعي (Claude Code). دوري كان **هندسة البرومبت** والإخراج: الفكرة، والستايل، ووصف كل ميزة، والتجربة والتعديل لحد ما صارت مثل ما بدي.
- **الرسومات والموسيقى:** كلها مولّدة بالكود، وما في أي أصول جاهزة من النت. الموسيقى *Neon Drive* أصلية ومولّدة بسكربت موجود بالمشروع.
