# Project Ether (VR osu! Player)

![Unity](https://img.shields.io/badge/Made%20with-Unity%206.0%20LTS-black?style=flat&logo=unity)
![C#](https://img.shields.io/badge/Language-C%23-blue)
![Platform](https://img.shields.io/badge/Platform-PC%20VR%20%2F%20Standalone%20VR%20(OpenXR)-green)
![Status](https://img.shields.io/badge/Status-unity6--beta-orange)

[中文](README.md) | **English**

## 📖 Overview

VR already has plenty of excellent rhythm games, yet nearly all of them run into the same problem: **high-quality community-made beatmaps are scarce**. Meanwhile, `osu!`, the classic PC rhythm game, has spent more than a decade building a beatmap library that is huge, gorgeous and endlessly challenging.

**Project Ether** was born to bridge these two worlds. Our ultimate goal is to build an **immersive VR osu! beatmap player** powered by the Unity engine.

What we want is to **fuse the exhilarating hit feedback of Beat Saber with the top-tier audiovisual spectacle of MMD stages in VRChat.**

With virtual ray pointers resting in your hands, every high-quality osu! beatmap becomes an audiovisual feast of pure sound waves and dazzling light.

> 🟠 **Unity 6 beta · v0.8.5**
>
> Open “Statistics” on the main menu to see your manual plays, time played and most played songs. Use “Backups” to take your scores, playlists and settings with you. On stage, 14 new light fins above the arcs and along the sides light up in time with the music.

> This branch brings the same gameplay to Unity 6 for testing. Play circles, sliders and spinners yourself, or let AutoPlay run through a playlist. The hall and stage share a star field. A preview lights up both sides of the hall, and the lights change colour with your grade on the results screen.
>
> **Target platforms** — Windows PC VR and standalone Android headsets, including Pico Neo 3, Pico 4, Pico 4 Ultra, Quest 2, Quest 3 and Quest 3S. The Unity 6 branch still needs testing on each device.

---

### 🎮 Core Concept

* **Relax**: No button mashing, no mouse clicks, no full-body swinging. A 3D spatial ray hover mechanism gives a smooth "point and hit" experience that stays comfortable after hours of play.
* **Precision**: Casual on the surface, rigorous underneath. We follow `osu! Lazer` for millisecond-level timing windows and combo weight multipliers, preserving as much of that top-tier rhythm-game feel as we can; sliders, spinners and speed Mods settle according to this project's own implementation, growing ever closer to upstream with each release.
* **Flow**: The UI and environment blend minimalism with cyberpunk aesthetics. Every flashy, distracting element is stripped away, letting your consciousness dissolve entirely into pure music and rhythm.

---

## 💻 Tech Stack

The `unity6-beta` branch brings the Project Ether player to Unity 6. For the Unity 2022 project, check out `main` in a separate directory.

* **Game Engine** — Unity 6.0 LTS (6000.0.67f1).
* **Rendering** — Universal Render Pipeline (URP 17.0.4) with Render Graph enabled.
* **VR Interaction Layer**: XR Interaction Toolkit (XRI 3.3.1), the official XR toolkit that handles headset tracking, controller 6DoF movement and ray interaction logic.
* **XR plug-ins** — OpenXR 1.16.1 and Oculus XR Plugin 4.5.2.
* **Visuals and text** — TextMeshPro ships with Unity UI 2.0.0. The project also includes Visual Effect Graph 17.0.4.
* **Audio Visualization Stack**: `Lasp` (Keijiro) provides PC-side system-level low-latency FFT audio capture (guarded by the `#if LASP` macro, defined only for Standalone; it also needs an analyser component in the scene before it does anything), `AudioLink` provides DFT fine-grained frequency data through reflective integration (cross-platform compatible), and `AudioVisualizationManager` unifies three-band global Shader parameter injection and the spectrum analysis pipeline.
* **Multithreading Architecture**: Unity Jobs System + Burst Compiler, with Storyboard timeline evaluation, matrix maths and ambient particle colour updates offloaded to worker threads; object management, draw submission and note spawn preparation stay on the main thread.
* **Architecture**: C# object-oriented design, with data and view kept in separate modules, which makes forking and large-scale customization straightforward.

---

## ✨ Features

* **Native Parsing & Precision Judgement**: Built-in pure C# high-performance beatmap parser (`OsuParser`), directly reading `.osu` files without conversion; judgement follows `osu! Lazer`, with Slider Ticks, Repeat points and Spinner RPM all taking part in scoring. Hover hits can register 13ms early, shortening the gap between input and feedback.
* **Storyboards** — Ether supports Sprite, Animation, Loop and Trigger in standalone `.osb` files and Storyboards embedded in `.osu` files. The timeline draws on osu!lazer and storybrew. On maps with many sprites, Ether evaluates only active sprites and uses GPU instancing to draw them in their original layer order. For maps with large texture sets, it loads and releases full-resolution images and animation frames as the song plays.
* **Multithreading Architecture (Unity Jobs + Burst)**: Storyboard matrix computation and particle colour updates are offloaded to Worker Threads, with `IJobParallelFor` + `[BurstCompile]` handling the batch maths; note coordinates are still produced on the main thread at spawn time. Gains scale with beatmap and hardware.
* **Compositing** — The Storyboard (SB) Background layer can replace the beatmap background. Brightness and opacity apply to the combined background, video and SB. Turn off “Background Screen” or set “Screen Opacity” to zero to pause SB rendering. When you bring the screen back, the visuals pick up at the current point in the song.
* **VR interaction** — All six scenes share a 6DoF origin through `StageTrackingSpace`. Controller haptics (`HapticProfile`) respond to map volume and judgements. Some panels use `CurvedUIEffect` to adjust their curvature, and `HUDFollower` lets the score display turn smoothly with your head.
* **Complete Game System**: AutoPlay / HR / FL and other classic Mods are built in, the localization system (`LocalizationManager`) handles multilingual Unicode rendering, and sound effects and haptics follow a full `TimingPoint × SampleVolume × Settings` chain.
* **Data-Driven Audiovisual Performance**: Integrates `AudioLink` and `Lasp` for an audio data closed loop, 128-point spectrum lighting and 11-layer environment particles responding in real-time to BPM beats and Kiai sections; pure code particle engine (`CodeOnlyVFX`) provides smooth fallback for low-end devices.
* **Cross-Platform Build**: Supports PC VR (Windows OpenXR) and Standalone VR (Android / Pico / Quest) dual platforms. Vulkan Graphics API + IL2CPP + ARM64, Dummy Material anti-culling mechanism ensures Shaders are not stripped. PC and standalone headsets each have four quality presets. On standalone headsets, all four presets request the highest refresh rate the headset reports. Actual frame rates depend on the hardware, scene complexity and thermal limits.
* **Floor Performance Monitor**: Uses Graphy to provide FPS, memory, and audio monitoring with charts and an optional toggle.
* **Unified Interface & Original Spinner**: Main menu, song select, settings, credits, pause and result share one deep-purple canvas with open hairlines and cyan-rose accents, and menu actions carry a light set of sounds; the controller appearance page presents three shells on a live 3D stand. The spinner uses original dial, rotor and two-way motion cues, with the outer ring closing in as time runs out.

---

## 📂 Project Structure

The main scenes, assets and scripts live under `ProjectEther/Assets/`. For the current settings UI, start with `Scripts/UI/SimpleVRSettingsMenu.cs` and `Scripts/UI/Pages/`. The old VRSettingsMenu is kept for reference.

```text
Assets/
├── Scenes/         # Core game scenes (MainMenuScene, SongSelectScene, GameScene, ResultScene)
├── Prefab/         # XR Origin (XR Rig), circles, sliders, spinners and slider nodes
├── Prefabs/        # UI prefabs, Mod buttons and song list items
├── Shader/         # Custom URP shaders (SBInstanced GPU instancing, HolographicScreen, SBOverlay, FlashlightMask, etc.)
├── Materials/      # Static material library (glowing objects, skybox, base UI backgrounds)
├── Texture/        # 2D image assets and Sprite atlases
├── Effekseer/      # Third-party open-source particle effect resource library
├── Resources/      # Menu assets, fonts and third-party licences loaded at runtime
├── Editor/         # Shader stripping tools (ShaderStrippingProtector, ShaderStripGuard)
└── Scripts/        # Main runtime scripts
    ├── Core/           # Game loop (RhythmGameManager), note controllers and pooling. See Judgement/JudgementConfig.cs for timing windows
    ├── Data/           # Pure data model layer (OsuParser text parsing, Beatmap / HitObject entity classes, BeatmapImporter .osz import)
    ├── Storyboard/     # Parsing, timeline, textures and drawing (StoryboardParser, Engine/, SBTextureStream, StoryboardRenderer)
    ├── Interaction/    # Player physical interaction layer (RayController ray logic, HapticManager haptic dispatch, AudioManager sound management, AutoPlayManager AI auto-play)
    ├── System/         # StageTrackingSpace, SettingsManager, LocalizationManager and ModEffectsApplier
    ├── UI/             # SimpleMainMenu, SimpleSongSelection, SimpleVRSettingsMenu, Pages/ and VRPauseMenu
    ├── Visuals/        # Visual magicians (CodeOnlyVFX pure code hit effects, JudgementVisualizer, EtherealEnvironment 128-point spectrum, CodeDrivenAmbientParticles Burst particles)
    ├── Context/        # Cross-scene data courier (GameContext safely passes song selection data to gameplay scene, ResultData for results)
    └── Rulesets/       # ScoreManager tracks score, accuracy and combo
```

---

## 💡 Developer Onboarding

Want to fork our project for deep customization or personal modifications? You're more than welcome! To prevent you from getting lost in the vast codebase, here's a "wayfinding guide":

### 1. How Does a Song Run on Screen? (Core Data Flow)
Start with the data flow; it explains how the rest of the project fits together:
* **Parsing Stage**: When a player selects a song in the song selection screen (`SongSelectScene`), the cross-scene singleton `GameContext` silently records its path. After scene transition to `GameScene`, `OsuParser` instantly steps in, parsing the complex `.osu` text line by line and accurately translating it into a structured `Beatmap` data model in memory.
* **Mapping Stage**: Next, `CoordinateMapper` gets to work. It extracts each note's 2D coordinates and linearly maps the osu! 512×384 playfield onto a 1.5m × 1.1m vertical striking plane positioned about 2 meters in front of the player at eye level, faithfully recreating the classic flat osu! playfield experience.
* **Spawning Stage**: The engine conductor `RhythmGameManager` starts monitoring the extremely low-level hardware audio time (DSP Time). Based on the beatmap's approach rate (AR), it pre-calculates the advance amount and calls the logistics chief `NotePoolManager` to awaken sleeping notes one by one from the object pool (Spawn) in front of the player.
* **Judgement** — Each object controller submits judgements based on ray position and timing. `ScoreManager` tracks score and combo. `JudgementVisualizer` draws the judgement text and effects at the hit location.

### 2. I Want to Change Something — Which File Should I Open?
* **Adding a Mod** — Use the existing Hidden Mod as a reference.
  1. First, go to `System/ModSystem.cs` and add a name to the `ModType` enum.
  2. Then go to `UI/ModSelectionUI.cs` and add your UI toggle switch.
  3. Finally, write your specific penalty/reward logic in `System/ModEffectsApplier.cs`, and read it during corresponding note generation (e.g., controlling MeshRenderer fade-out).
* **I think the current judgement is too strict**:
  Timing windows (scaled by OD) live in `Core/Judgement/JudgementConfig.cs`, while score tiers and Combo multipliers live in `Rulesets/ScoreManager.cs`; each note controller decides when to submit a judgement.
* **I want the hit effects to be insanely flashy**:
  Take a look at `Visuals/JudgementVisualizer.cs`. To protect frame rate, all hit effects are generated as pure code meshes. For screen-filling sparks, call pre-made VFX Graph instances from here through the event system.

### 3. Project Development Iron Rules (Untouchable Red Lines)
1. **Absolute Data Layer Purity**: All classes under the `Data/` directory, such as `Beatmap` and `HitObject`, are merely containers for holding parameters. It is **absolutely forbidden** to introduce Unity `GameObject` or `Transform` references within them, ensuring purity for future logic extraction.
2. **The Zero Garbage Collection (0 GC) Goal**: In the `Update` loop during music playback, never reach for `Instantiate` and `Destroy` on a whim! Whether it's flying notes or dissipating particles, go through `NotePoolManager` and reuse pooled objects, otherwise a momentary GC hitch will wreck the whole run. Existing pools cover notes and some sound effects, and coverage keeps growing, so keep an eye on GC Alloc in the Profiler when you add code.
3. **VR UI Ergonomics**: When you add an interactive panel, decide whether to mount the custom `CurvedUIEffect` script and give it concave physical curvature based on its distance from the player and its viewing angle. A flat panel parked at the edge of the VR field of view causes obvious distortion and eye fatigue.

---

## 🚀 Getting Started

### 1. Hardware & Software Requirements
* **Operating System**: Windows 10/11.
* **Development environment** — Open this branch with **Unity 6000.0.67f1**.
* **Hardware**: PC VR headsets supporting the OpenXR standard (e.g., Valve Index, Meta Quest via Link, Pico 4 via Streaming Assistant). If you don't have a headset on hand, you can also enable Unity's built-in `XR Device Simulator` in the project to simulate controllers with keyboard and mouse.

### 2. Step-by-Step Project Setup
1. **Clone the Source Code**:
   Find a suitable location and open your terminal to execute:
   ```bash
   git clone --branch unity6-beta https://github.com/NeonSaya/Project-Ether.git
   ```
2. **Import into Unity Hub**: Open Unity Hub, click the `Add` button, and select the just-cloned `Project-Ether/ProjectEther` subdirectory. When first opening the project, Unity will frantically download URP and XR related dependency packages and compile all project Shaders — grab a coffee and patiently wait a few minutes.
3. **Prepare Beatmap Resources**:

   > Your library lives in the `Songs` folder in your user data directory. Open it or import maps from the game settings. `Assets/Songs` is an optional local test folder and isn’t included in a clone.

   * Download an osu! Standard `.osz` file from the `osu!` website or copy an extracted beatmap folder from your existing `Songs` library.
   * On a standalone headset, choose “Import Beatmap” in Settings and select one or more `.osz` files in the system file picker. For manual copies, use the paths below.
     - **PC**: `C:/Users/<YourUsername>/AppData/LocalLow/Nyaon/ProjectEther/Songs/`
     - **Android**: `Internal Storage/Android/data/com.Nyaon.ProjectEther/files/Songs/`
   * After copying the files, go to song selection. Ether extracts `.osz` files and scans your library in the background. You can follow the progress there. After a batch import, you’ll see the number of imports, duplicates and failures. If the library fails to load, select “Retry”.

   > **Import tips** — When copying an extracted map, keep the `.osu` files, audio and images in their original folders. If you move the map folder out of `Songs`, you can import the original `.osz` again. If a new archive has the same name as an existing folder but different contents, Ether keeps both. Rename the new archive and import it again.

4. **Launch the Game**:
   * You must double-click to enter `Assets/Scenes/MainMenuScene.unity` from the Project panel.
   * Put on and wake up your VR headset.
   * Click the **Play (▶)** button centered at the top of the Unity editor!
   * In VR, click `Play` at the main interface, scroll through the list to select your imported masterpiece, and begin your fantastical journey!

---

Android builds are configured for custom signing. The keystore file and its password stay on your machine, and the repository holds only its name and alias; the file itself lives in Unity's user-level directory (choose the Dedicated location in Publishing Settings). For a release of your own, swap in your own keystore and alias. Updates to an installed release must use its original signing key.

## 🕹️ How to Play

Start at the main menu. In the editor, run `MainMenuScene` first so the game can initialise settings and the song library.

**Positioning the stage** — When you start the game, look straight ahead where you want the stage to appear. Once tracking is ready, you can lean in to read a title or step to one side. To change direction, use your headset’s recenter control.

1. `MainMenuScene` (Main menu) — Choose your language or open Settings to adjust screen brightness and audio offset. You can edit your nickname on the Game tab. With haptics on, adjust the intensity and release the trigger to feel a short pulse in that controller.
2. `SongSelectScene` (Song selection) — Search osu! Standard difficulties, filter by Storyboard or Video, or pick a song from Favorites, Recent or a playlist. Pick a difficulty and open Mods to turn on AutoPlay or choose other Mods. BPM and duration reflect the selected speed. Both turn red for DT and green for HT.
3. `GameScene` (Gameplay Core): Need a break? Press `X` on the left controller or `A` on the right to open the pause panel. Press again to resume after a three-second countdown. You can also use `Menu` or `Options` where supported, or `Esc` on the keyboard. When Storyboard events or beatmap sounds still play out after the last note, a “Skip Outro” prompt appears at the bottom right. Selecting it goes straight to the results screen while the music keeps playing.
4. `ResultScene` (Results) — Check your grade, score, accuracy, max combo and judgement counts. When you play the map yourself, you can see how your score compares with your previous best. Retry, return to song selection or choose “Next Song” in a playlist. AutoPlay continues after a five-second countdown unless you cancel it.

**My scores** — Select a difficulty and open “My scores” to see the local ranking. Select a score to view the results and Mods for that play. Past scores keep the nickname you used at the time. AutoPlay and unfinished plays don’t count towards the ranking.

**Preventing accidental deletions (v0.8.5)** — If your ray is already on the confirmation button when it appears, move that controller away, aim back at the button and press again. This applies when deleting scores or playlists, clearing all scores or removing a song from a playlist. Moving the other controller does not count.

**Statistics (v0.8.5)** — Open “Statistics” on the main menu to see your completed manual plays, full combos, grades and five most played songs on this device. Earlier scores count towards your plays. Play time is recorded from v0.8.5 onwards and excludes pauses and countdowns.

**Backups (v0.8.5)** — Open “Backups” on the main menu and select “Create Backup”. The ZIP contains scores, favourites, recent plays, playlists, your nickname and settings. Keep a separate copy of your songs and beatmap files.

* On Windows, select “Open backup folder” and copy the ZIP somewhere safe. To restore it, put the ZIP in `PlayerBackups` next to `Songs`, then select “Refresh” in the game.
* On Android, use “Save Copy” to save the ZIP outside the app folder before uninstalling. After reinstalling or changing devices, choose “Import” and select the ZIP.
* Close any other copies of Ether, including older versions. Use “Preview Restore” to compare the two saves. Once you confirm, Ether backs up the current save and replaces it with the selected backup. When you switch platforms, the destination device keeps its graphics settings and its preference for showing the FPS counter.

**Playing a map** — Use the trigger to select menu items. During a song, aim with your rays to hit notes. You don’t need to press a button for each hit.

* **Circle** — Aim either ray at the note as the approach circle shrinks to meet its edge.
* **Slider** — Aim at the head, follow the ball and change direction at each repeat. A soft ring in the current combo colour lights up around the ball while you’re in range. For a perfect slider, catch the head, every light purple tick, each repeat and the tail. Hard Rock (HR) flips the entire slider path with the map.
* **Handling Spinners**: When a large spinner appears, frantically draw circles within the spinner area with your ray like stirring coffee to rack up points!

---

## ❓ FAQ

**Q1: Why did I fall into the void with no UI after clicking Play?**
A: Please confirm whether you directly opened the gameplay scene (`GameScene`). If you skipped the main menu, the game's core data manager `GameContext` won't know which song to load, causing it to crash. Always enter from `MainMenuScene`!

**Q2: The beatmap is clearly imported, background music is playing, but there's not a single note flying out?**
A: Press `Ctrl+Shift+C` to check the console. If there are red error messages, it's possible the audio filename with special characters wasn't successfully read.

**Q3: Why do I feel like I'm hitting accurately, but there's always a maddening delay in the sound?**
A: This blame usually falls on the VR streaming software. Whether it's Quest Link, Air Link, or Virtual Desktop, wireless network transmission inevitably introduces 20ms to 60ms of audio latency. Please go to `Settings` in the main menu and repeatedly adjust the `Audio Offset` based on your feel until the hit feedback perfectly aligns with the beat.

**Q4: Can I contribute code even without a VR device?**
A: Absolutely! Unity officially provides the `XR Device Simulator` plugin. After enabling it, you can simulate headset rotation and hand movement space on your computer screen using WASD and mouse — every contribution is welcome. Of course, if you want to debug millisecond-level feel, it's ultimately recommended to borrow a headset for real device testing.

**Q5: Which devices does the standalone headset version support?**
A: Standalone Android builds have been available since v0.7.1. Target headsets include Pico Neo 3, Pico 4, Pico 4 Ultra, Quest 2, Quest 3 and Quest 3S. The Unity 6 branch still needs build and headset testing. The game starts on Medium, with four quality presets available in Settings.

**Q6: Why doesn't the Storyboard effect look exactly the same as in osu!?**
A: Our SB engine references osu!lazer and storybrew's open-source implementations, striving to restore the original visual style and compositing logic as faithfully as possible. Due to architectural differences between Unity engine and osu!'s native rendering (such as floating-point precision, blending modes, texture sampling, etc.), subtle visual differences may appear in rare cases. We continue to optimize with each release, steadily narrowing the gap with the original.

---

## 🚀 To-Do List

Whether you play each note or turn on AutoPlay, the stage should feel like it belongs to the song from intro to outro.

> Only released features get a check mark. “Awaiting release” means the code has been merged but hasn’t shipped yet.

### Phase 1: Visual Effects and Hit Feedback
- [x] **Visuals and judgements** — URP bloom and vignette, note fades, hit particles and distinct animations for all four judgement results.
- [x] **Spinner countdown and haptics** — A translucent disc shrinks behind the cursor rings and progress indicator. Each hand feels sustained feedback as it contributes to the spin.

### Phase 2: Data-Driven Audio Visualization Stage (Audio $\rightarrow$ Visual)
- [x] **Gameplay stage** — A 128-point spectrum runs along the floor lights and twin arcs. Higher graphics presets add realtime lighting and Effekseer particles that respond to the beat, hits and Kiai.
- [x] **Circular hall** — The menus and results share a star field and a dark reflective floor. Previews light up both sides of the hall, and the colours change with your grade.
- [x] **Dynamic stage** — Manual play and AutoPlay share the same stage. Timbre and harmony shape the palette. Distant lights spread out in layers from the opening trend and the song’s bass and treble balance, while the floor rails, near arcs, far arcs and side wings take turns leading. Beams fan out as a melody returns. In v0.8.5, 14 new light fins above the arcs and along the sides light up in sequence with the music, even with the screen off. Reflections use only the final composite of the video and Storyboard.
- [ ] **Storyboard transitions** — As the results screen comes in, the side lights fade from the far end of the stage towards you. We’re considering a few particles along the outer arc, away from the notes.
- [x] **Stage alternatives** — Compared songs from fixed viewpoints for visuals, occlusion and frame time. Adopted Sonosthesia-style multi-band shaping and StageLightManeuver-style group handoffs in our own code and kept our local volumetric beams; Unity Splines is deferred, and neither the URP Volumetric Light package nor UnitySSGIURP is integrated.

### Phase 3: Classic osu! Features in VR
- [x] **Storyboard and video** — Read `.osb` files and animations embedded in `.osu` files. Adjust brightness and opacity after combining the background, video and Storyboard.
- [x] **Skippable outros** — Storyboard visuals and timed sounds can play past the last note. Once the music and timed sounds end, animations that have fully faded out and won’t reappear no longer delay results or the next song. A video alone won’t delay results. Select “Skip Outro” to see your score while the music keeps playing.
- [x] **Beatmap sounds** — Play timed Storyboard `Sample` events and custom hit sounds for individual objects. Missing hit sound files fall back to the skin’s sounds.
- [x] **Local audio compatibility** — Support `+` in paths and keep empty WAV samples silent. If an MP3’s Xing header reports zero frames, verify the audio frames and correct only a temporary copy.

### Phase 4: Platform Support (PC / Quest / Pico)
- [x] **PC and standalone builds** — Import `.osz` files from the Songs folder on Windows PC VR or through the system file picker on standalone Android headsets.
- [ ] **Headset testing** — Check controller input, haptics, video decoding, audio sync and frame times over extended play sessions on each device.

### Phase 5: Multithreading and Performance
- [x] **Rendering and particles** — Jobs and Burst process the Storyboard timeline, matrices and ambient particle colours in parallel. GPU instancing draws sprites in batches that preserve draw order.
- [x] **Notes and rays** — Store note times in `NativeArray` buffers, find the spawn range by binary search and reuse hit buffers for both controller rays.

### Phase 6: Song Library and Immersive Playback
- [x] **Song selection and previews** — Search, sort, filter, browse Favorites or Recent, or pick a random song. The library remembers your position when you return.
- [x] **Media filters** — Find beatmap sets with a Storyboard or video. Selecting both includes sets with either.
- [x] **Custom playlists** — Add and sort individual difficulties. Only playlists offer Next Song and carry Mods over. AutoPlay continues after a five-second countdown on the results screen. You can cancel it, and playback stops at the last song.
- [x] **Large libraries** — Imports, scans and media checks run in the background. Pages overlap by one row in long lists. “Random song” picks each song once per round. Sorting keeps your place. If filters change which songs appear, the round starts over.
- [x] **Local scores** — Each difficulty has one ranking across all Mods, highest score first and newest first on ties. Scores live in `LocalScores` alongside the `Songs` folder. Resetting settings keeps your scores, favourites and playlists.

### Phase ???: Beyond the Stars — 🔭 Unity 6

- [ ] **Engine migration (in testing)** — [`unity6-beta`](https://github.com/NeonSaya/Project-Ether/tree/unity6-beta) is playable in the Unity 6 editor with Render Graph enabled for URP and Effekseer. The public release still uses Unity 2022 LTS.
- [ ] **Rendering** — Measure the benefits of moving Storyboard compositing into Render Graph and assess GPU Resident Drawer and STP for VR.
- [ ] **Cross-platform testing** — Play the same beatmaps in Unity 2022 and Unity 6 on PC VR and standalone headsets to compare judgements, media playback, stage effects and frame times.

---

## 🤝 Contributing

We warmly welcome both veterans and newcomers to help build Project Ether!

If you have skills (whether in coding, effects, or UI), here's how to get involved:
1. Visit the Github repository's `Issues` section and look for tasks labeled `help wanted` or `good first issue`.
2. Fork this promising repository to your own account.
3. Create a catchy new branch (e.g., `feature/AddAwesomeLaserVFX`).
4. After pouring your sweat into the code, commit your changes and submit a Pull Request to this project.
5. We'll review your code as quickly as possible and merge your brilliant ideas!

---

## 💖 Credits

This project's transformation from cocoon to butterfly would not be possible without the selfless contributions of the following outstanding open-source projects and community developers. Standing on the shoulders of giants, we can gaze at the stars:

* **[osu!](https://osu.ppy.sh/) (by peppy)**: The absolute soul of all gameplay in this project. Its completely open-source beatmap ecosystem (.osu) and exquisitely designed rhythm mechanics are where all dreams begin.
* **[osu!lazer](https://github.com/ppy/osu)**: Core reference for Storyboard command evaluation logic. Its timeline state machine, Loop dynamic iteration, and property priority designs provide the most authoritative implementation basis for this project's SB engine.
* **[storybrew](https://github.com/Damnae/storybrew)**: Reference benchmark for Storyboard editor and rendering simulation. Its command timeline system, easing function implementation, Loop/Trigger runtime parsing, and Sprite compositing logic helped us calibrate every detail of the rendering pipeline.
* **[osu-droid](https://github.com/osudroid/osu-droid)**: Its battle-tested C# open-source parsing code provided critical and irreplaceable reference for our independently written zero-error top-tier beatmap parser (`OsuParser`).
* **[OsuParsers](https://github.com/mrflashstudio/OsuParsers)**: Lightweight .osu/.osb file format parsing library. Its clear decoder architecture and data model design provided important cross-reference for our beatmap parser completion and validation.
* **[StbImageSharp](https://github.com/StbSharp/StbImageSharp)** 2.30.16 (StbImageSharpTeam) — Decodes Storyboard images and animation frames in C# (Unlicense OR MIT; used here under Unlicense). [License & source](ProjectEther/Assets/Plugins/StbImageSharp/NOTICE.md)
* **[Lasp](https://github.com/keijiro/Lasp)** 2.1.8 (Keijiro Takahashi) — The stage uses its FFT code to analyse song pitch classes, and system audio capture is built on the same Lasp version. [Unlicense](ProjectEther/Assets/Scripts/Visuals/Stage/Music/Lasp/LICENSE.txt)
* **[AudioLink](https://github.com/llealloo/audiolink)** 3.1.2 (llealloo and contributors, MIT) — The live spectrum drives the lights along the floor rails and twin arcs.
* **[KlakMath](https://github.com/keijiro/KlakMath)** (Keijiro Takahashi) — The spotlights use `CdsTween` to change direction smoothly as the beams converge and fan out. [Unlicense](ProjectEther/Assets/Plugins/KlakMath/LICENSE.txt)
* **[VideoAreaLight](https://github.com/towneh/VideoAreaLight)** (Matt Town) — The specular lighting code from `RectAreaLight.hlsl` brings the screen’s colours onto the reflective floor. [MIT](ProjectEther/Assets/Shader/Stage/Upstream/LICENSE.txt)
* **[X-PostProcessing-Library](https://github.com/QianMo/X-PostProcessing-Library)** (QianMo, MIT) — A source of inspiration for post-processing effects and parameters, kept here as a reference. In fond remembrance of QianMo.
* **[Effekseer](https://effekseer.github.io/)** (MIT) — Powers stage motes, hit sparks, hall particles and Kiai bursts.
* **[Graphy](https://github.com/Tayx94/graphy)** (Tayx94 / Martín Pane) — FPS, memory and audio stats and graphs for the floor performance monitor, using v4.0.0 pinned to commit [`1068f3de2bc9f1e4a905150abd59f31e6dead679`](https://github.com/Tayx94/graphy/commit/1068f3de2bc9f1e4a905150abd59f31e6dead679). Licensed under [MIT](ProjectEther/Assets/Resources/ThirdPartyLicenses/Graphy.txt) (`Copyright (c) 2018 Martín Pane`). The full license ships with the game and is shown on the in-game Credits page.
* **[Unity](https://unity.com/)**: Thanks to the official **XR Interaction Toolkit**, **OpenXR / Oculus XR Plugin**, **Universal Render Pipeline** and **VFX Graph**, enabling every ordinary indie developer to single-handedly create 3D immersive worlds with exceptional fluidity and visual fidelity. Packages fall under the Unity Companion License, with XR runtime binaries also under the Unity Package Distribution License.
* **Source Han Sans (Adobe & Google, SIL OFL 1.1)** — CJK UI typeface for Chinese and Japanese (`SourceHanSansSC` and `SourceHanSans` SDF fonts). [Bundled license](<ProjectEther/Assets/TextMesh Pro/Resources/Fonts & Materials/SourceHanSans - OFL.txt>)
* **Liberation Sans (Google / Red Hat, SIL OFL 1.1)** — Latin UI and judgement fallback font. [Bundled license](<ProjectEther/Assets/TextMesh Pro/Fonts/LiberationSans - OFL.txt>)
* **Oxanium SemiBold (Severin Meyer, SIL OFL 1.1)** is used for the game title, gameplay HUD, pause and result display text. [Font project](https://github.com/sevmeyer/oxanium) · [Bundled license](ProjectEther/Assets/Resources/MainMenu/Oxanium-OFL.txt)

**Stage design references**

* **[pychorus](https://github.com/vivjay30/pychorus)** (vivjay30, MIT) — Its approach to chroma and time-lag similarity informed our C# implementation for detecting repeated phrases. [MIT](ProjectEther/Assets/Scripts/Visuals/Stage/Music/pychorus-LICENSE.txt)
* **[Sonosthesia](https://github.com/jbat100/sonosthesia-unity-packages)** (jbat100) — Multi-band signal shaping ideas for the movement of our distant light layers.
* **[Unity StageLightManeuver](https://github.com/murasaqi/Unity_StageLightManeuver)** (murasaqi, MIT) — Inspired light group handoffs and pauses between leading groups.
* **[Unity URP Volumetric Light](https://github.com/CristianQiu/Unity-URP-Volumetric-Light)** (CristianQiu, MIT) — Compared for local volumetric lighting; we kept our own light cones.
* **[Volumetric Lines](https://github.com/johannesugb/VolumetricLinesUnity)** (johannesugb, MIT) — A reference for drawing slender beams with simple geometry.

---

## 📄 License
This project proudly embraces the open-source spirit, released under the **GNU General Public License v3.0 (GPL-3.0)**. The GPL-3.0 **permits commercial use**: you are free to use, modify and redistribute this project, but copying, modification and distribution come with licence obligations — distributing a derivative work requires keeping the appropriate notices and providing the corresponding source under GPL-3.0, among other conditions. See the [LICENSE](LICENSE) file in the repository root directory for details; third-party assets may carry their own licences that need separate review.

Other third-party components shipped with the game keep their own licences: Lasp, KlakMath and StbImageSharp under the [Unlicense](ProjectEther/Assets/Scripts/Visuals/Stage/Music/Lasp/LICENSE.txt) (StbImageSharp also offers MIT and is used under Unlicense here; see [NOTICE.md](ProjectEther/Assets/Plugins/StbImageSharp/NOTICE.md)), VideoAreaLight, pychorus, Effekseer and AudioLink under MIT, and the three fonts under SIL OFL 1.1.
