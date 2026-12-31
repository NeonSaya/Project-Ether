# Project Ether (VR osu! Player)

![Unity](https://img.shields.io/badge/Made%20with-Unity%202022.3%20LTS-black?style=flat&logo=unity)
![C#](https://img.shields.io/badge/Language-C%23-blue)
![Platform](https://img.shields.io/badge/Platform-PC%20VR%20%2F%20Standalone%20VR%20(OpenXR)-green)
![Status](https://img.shields.io/badge/Status-v0.8.5-brightgreen)

[中文](README.md) | **English**

[Download the latest release](https://github.com/NeonSaya/Project-Ether/releases/latest) · [Discussions](https://github.com/NeonSaya/Project-Ether/discussions) · [Report an issue](https://github.com/NeonSaya/Project-Ether/issues/new/choose)

## 📖 Overview

**Project Ether** is a VR beatmap player built with Unity. Import your favourite `osu!` Standard maps and aim with either controller to hit the notes. If you’d rather watch the Storyboard, turn on AutoPlay and let it play the map for you.

We wanted to bring the feel of hitting notes in Beat Saber together with the stage lighting of an MMD show in VRChat. Even on a map without a video or Storyboard, the lights move with the music.

> 🟢 **Project version v0.8.5**
>
> Open “Statistics” on the main menu to see your manual plays, time played and most played songs. Use “Backups” to take your scores, playlists and settings with you. On stage, 14 new light fins above the arcs and along the sides light up in time with the music.

> Play circles, sliders and spinners on a single map, or add your favourite difficulties to a playlist and let AutoPlay run through it. Brightness and opacity settings apply to the combined background, video and Storyboard.
>
> **Platforms**: Windows PC VR and standalone Android headsets. We’re still checking controller input, video decoding and performance on each target device: Pico Neo 3, Pico 4, Pico 4 Ultra, Quest 2, Quest 3 and Quest 3S.

---

### 🎮 Core Concept

* **Relax**: Aim at notes without squeezing the trigger for each hit or swinging your arms in wide arcs.
* **Precision**: We use `osu! Lazer` as a reference for timing windows and combo weighting. Sliders, spinners and speed Mods still follow Ether’s own scoring rules as we compare them with the original.
* **Flow**: Most lights and particles stay to the sides of the stage, leaving the centre clear for notes and sliders.

---

## 💻 Tech Stack

* **Engine and rendering**: Unity 2022.3.22f1 LTS with Universal Render Pipeline (URP 14.0.10).
* **VR input**: XR Interaction Toolkit (XRI 3.3.1) handles headset tracking, 6DoF controllers and ray interaction. The project includes OpenXR 1.10.0 and Oculus XR Plugin 4.2.0.
* **Text and effects**: TextMeshPro (TMP 3.0.6) renders text. The project includes Visual Effect Graph (VFX 14.0.10) and uses Effekseer in the lobby and on stage.
* **Audio analysis**: The stage uses the FFT kernel from Keijiro’s `Lasp`. PC system audio capture is separate: `#if LASP` guards the code, and capture requires both the Standalone define and an analyser in the scene. Ether reads DFT bands from `AudioLink` through reflection across platforms. `AudioVisualizationManager` sets global shader parameters for three frequency bands.
* **Jobs**: Unity Jobs and Burst handle parts of the Storyboard timeline, matrix calculations and particle colour updates in parallel. The main thread manages objects, prepares notes and submits draw calls.
* **Code**: C# scripts separate beatmap data from its presentation in the scene. MonoBehaviours schedule the work.

---

## ✨ Features

* **Beatmaps and timing**: `OsuParser` reads `.osu` files directly in C#. Judgements take `osu! Lazer` as a reference. Slider ticks, repeats and spinner speed contribute to the score. Hover hits can register up to 13 ms early.
* **Storyboards** — Ether supports Sprite, Animation, Loop and Trigger in standalone `.osb` files and Storyboards embedded in `.osu` files. The timeline draws on osu!lazer and storybrew. On maps with many sprites, Ether evaluates only active sprites and uses GPU instancing to draw them in their original layer order. For maps with large texture sets, it loads and releases full-resolution images and animation frames as the song plays.
* **Parallel processing**: `IJobParallelFor` and `[BurstCompile]` batch Storyboard matrix calculations and particle colour updates. The main thread still calculates note positions at spawn time. The cost varies by map and device.
* **Compositing** — The Storyboard (SB) Background layer can replace the beatmap background. Brightness and opacity apply to the combined background, video and SB. Turn off “Background Screen” or set “Screen Opacity” to zero to pause SB rendering. When you bring the screen back, the visuals pick up at the current point in the song.
* **VR interaction** — All six scenes share a 6DoF origin through `StageTrackingSpace`. Controller haptics (`HapticProfile`) respond to map volume and judgements. Some panels use `CurvedUIEffect` to adjust their curvature, and `HUDFollower` lets the score display turn smoothly with your head.
* **Mods and languages**: Ether supports AutoPlay, HR and FL. `LocalizationManager` handles the multilingual interface. Hit sounds and haptics use `TimingPoint × SampleVolume × Settings`.
* **Stage lighting**: `AudioLink` and `Lasp` supply spectrum and song data. A 128-point spectrum runs along the floor rails and twin overhead arcs. Eleven layers of particles respond to the beat and Kiai sections. Each play starts with a fresh palette for the stars and lights. Hits light up the corresponding side. `CodeOnlyVFX` provides fallback effects on lower-end devices.
* **Platforms and quality**: PC VR uses Windows OpenXR. Standalone Pico and Quest builds use Android, Vulkan, IL2CPP and ARM64. Dummy materials keep the required custom shaders in the build. Both platforms have four quality presets. On standalone headsets, all four presets request the highest refresh rate the headset reports. Actual frame rates depend on the hardware, scene complexity and thermal limits. On standalone headsets, realtime spotlights start at Medium, with Effekseer sparks and embers on High and Ultra.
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

Before contributing, check the [contribution guide](CONTRIBUTING_EN.md) for the base branch and Unity version. Script paths below are relative to `ProjectEther/Assets/Scripts/`.

### 1. How Does a Song Run on Screen? (Core Data Flow)

* **Parsing**: When you select a difficulty in `SongSelectScene`, `GameContext` stores the beatmap path. In `GameScene`, `OsuParser` reads the `.osu` file into a `Beatmap`.
* **Mapping**: `CoordinateMapper` maps note positions from the 512×384 osu! playfield to a vertical plane about 1.5 m wide and 1.1 m high, roughly 2 m in front of the player at eye level.
* **Spawning**: `RhythmGameManager` follows the audio clock (DSP time), uses Approach Rate (AR) to determine how early each note appears and gets the note from the `NotePoolManager` pool.
* **Judgement**: Each object controller submits judgements based on ray position and timing. `ScoreManager` tracks score and combo. `JudgementVisualizer` draws the judgement text and effects at the hit location.

### 2. I Want to Change Something — Which File Should I Open?
* **Adding a Mod** — Use the existing Hidden Mod as a reference.
   1. Add an entry to the `ModType` enum in `System/ModSystem.cs`.
   2. Check the button logic in `UI/ModSelectionUI.cs` and add the control to the selection screen.
   3. Implement the effect in `System/ModEffectsApplier.cs` and apply it when the note spawns, for example by fading out its MeshRenderer.
* **Checking judgements and scoring**: `Core/Judgement/JudgementConfig.cs` defines timing windows based on OD. `Rulesets/ScoreManager.cs` handles score tiers and combo multipliers. Each object controller decides when to submit a judgement.
* **Changing hit feedback**: Start with the text and mesh effects in `Visuals/JudgementVisualizer.cs`. When adjusting particles, check frame times and make sure notes stay visible in the centre.

### 3. Project Development Iron Rules (Untouchable Red Lines)

1. **Keep scene references out of data models.** Don’t add `GameObject` or `Transform` references to models such as `Beatmap` and `HitObject` in `Data/`.
2. **Limit allocations during playback.** Avoid repeated calls to `Instantiate` and `Destroy` in `Update`. Reuse notes through `NotePoolManager`. Some sounds are pooled too. Check GC Alloc in the Profiler after making changes. Zero allocations remain a goal.
3. **Check panels in VR.** Choose whether to use `CurvedUIEffect` based on distance and viewing angle. Check that text near the edges is readable and the controls are comfortable to use in a headset.

---

## 🚀 Getting Started

**You don’t need Unity to play.** Open the [latest release](https://github.com/NeonSaya/Project-Ether/releases/latest) and choose a file under Assets based on how you use your headset:

| Setup | Download and launch |
| --- | --- |
| Windows PC VR, including streaming | Extract all of `ProjectEther_PC.zip`. Connect the headset and start your OpenXR runtime, then launch the game. |
| Standalone Pico | Install `ProjectEther_Pico.apk` on the headset. |
| Standalone Quest | Install `ProjectEther_Quest.apk` on the headset. |

Once installed, go straight to step 3, “Prepare Beatmap Resources”. The other steps are for running the project from source.

### 1. Hardware & Software Requirements
* **PC VR**: Windows 10/11 and an OpenXR headset such as Valve Index, Meta Quest via Link or Pico 4 via Streaming Assistant.
* **From source**: This branch uses **Unity 2022.3.22f1 LTS**. Without a headset, you can use `XR Device Simulator` in the editor to simulate the headset and controllers with a keyboard and mouse.

### 2. Step-by-Step Project Setup
1. **Clone the Source Code**:
   Run this in a terminal:
   ```bash
   git clone https://github.com/NeonSaya/Project-Ether.git
   ```
2. **Open the project in Unity Hub**: Click `Add` and select the `Project-Ether/ProjectEther` subdirectory. On first launch, wait for Unity to download the URP and XR packages and compile shaders.
3. **Prepare Beatmap Resources**:

    > Your library lives in the `Songs` folder in your user data directory. Open it or import maps from the game settings. `Assets/Songs` is an optional local test folder and isn’t included in a clone.

    * Choose an osu! Standard map. You can download an `.osz` file from the `osu!` website or copy an extracted beatmap folder from your existing `Songs` directory.
    * **Standalone**: Choose “Import Beatmap” in settings and select one or more `.osz` files in the system file picker.
    * **PC**: Open the Songs folder from settings and copy in the `.osz` file or the entire beatmap folder. For manual copies, the paths are:
     - **PC**: `C:/Users/<YourUsername>/AppData/LocalLow/Nyaon/ProjectEther/Songs/`
     - **Android**: `Internal Storage/Android/data/com.Nyaon.ProjectEther/files/Songs/`
    * After copying the files, go to song selection. Ether extracts `.osz` files and scans your library in the background. You can follow the progress there. After a batch import, you’ll see the number of imports, duplicates and failures. If the library fails to load, select “Retry”.

    > **Import tips** — When copying an extracted map, keep the `.osu` files, audio and images in their original folders. If you move the map folder out of `Songs`, you can import the original `.osz` again. If a new archive has the same name as an existing folder but different contents, Ether keeps both. Rename the new archive and import it again.

4. **Launch from the editor**: Double-click `Assets/Scenes/MainMenuScene.unity` in the Project panel. Wake your headset or set up the simulator, then press **Play (▶)** in Unity. Select `Play` in the main menu to find the map you imported.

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

* **Circle**: Aim either ray at the note as the approach circle shrinks to meet its edge.
* **Slider** — Aim at the head, follow the ball and change direction at each repeat. A soft ring in the current combo colour lights up around the ball while you’re in range. For a perfect slider, catch the head, every light purple tick, each repeat and the tail. Hard Rock (HR) flips the entire slider path with the map.
* **Spinner**: Move the ray in circles around the centre, as if you were stirring a cup of coffee. Keep it inside the spinner.

---

## ❓ FAQ

**Q1: Why is the screen blank when I press Play in Unity?**
A: If you started `GameScene` directly in the editor, `GameContext` may not have a map to load. Start from `MainMenuScene` and select a difficulty first.

**Q2: I imported a map and can hear the music. Why can’t I see any notes?**
A: Check whether you’re hearing the song preview or playing the map, and make sure you selected an osu! Standard difficulty. In the Unity editor, press `Ctrl+Shift+C` to look for map or audio loading errors. Include the map link, difficulty and timestamp in your report.

**Q3: How do I get the hit sounds in sync with the beat?**
A: Streaming and audio output can introduce latency when using Quest Link, Air Link or Virtual Desktop. Pick a song with a clear beat and adjust `Audio Offset` in `Settings` in small steps. Compare the same passage each time.

**Q4: Can I contribute code even without a VR device?**
A: Yes. Use `XR Device Simulator` with a keyboard and mouse. In your PR, describe what you simulated and what still needs testing on a headset. You can also help with translations and documentation.

**Q5: Which devices does the standalone headset version support?**
A: Standalone Android builds have been available since v0.7.1. Target headsets include Pico Neo 3, Pico 4, Pico 4 Ultra, Quest 2, Quest 3 and Quest 3S. Players have reported that gameplay and Storyboards work on Pico Neo 3, Pico 4 Ultra and Quest 3. Those reports didn’t specify a game version. We’re still checking controller input, video decoding and performance during long sessions on each device. The game starts on Medium, with four quality presets available in Settings.

**Q6: Why doesn't the Storyboard effect look exactly the same as in osu!?**
A: Ether’s Storyboard engine draws on osu!lazer and storybrew. Differences in floating-point precision, blending and texture sampling between Unity and osu! can affect the result. If an animation looks off or plays at the wrong time, include a timestamp and tell us whether you compared it with osu!stable or osu!lazer so we can reproduce it.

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

[NeonSaya](https://github.com/NeonSaya) created and maintains Project Ether. [Report a bug, share beatmap or headset feedback, or suggest a feature](https://github.com/NeonSaya/Project-Ether/issues/new/choose). If a problem happens on just one map, a beatmap link, difficulty and timestamp help us find the same moment.

For code, translations or documentation, start with the [contribution guide](CONTRIBUTING_EN.md). Target `dev` for most PRs and `unity6-beta` for Unity 6 fixes only. Discuss new features and changes to gameplay or visual design with the maintainer in an issue before you start.

[Code of conduct](CODE_OF_CONDUCT.md#english) · [Report a security issue privately](SECURITY.md#english)

---

## 💖 Credits

Thank you to the developers and artists whose work we use in Ether or drew on when building it.

* **[osu!](https://osu.ppy.sh/) (by peppy)**: Ether’s gameplay and map support build on the rhythm mechanics and .osu file format of osu!.
* **[osu!lazer](https://github.com/ppy/osu)**: Our main reference for Storyboard timeline state, loop iteration and property precedence.
* **[storybrew](https://github.com/Damnae/storybrew)**: We used storybrew to check Storyboard timelines, easing functions, loops, triggers and sprite compositing.
* **[osu-droid](https://github.com/osudroid/osu-droid)**: We consulted osu-droid’s beatmap parsing code when writing Ether’s C# parser (`OsuParser`).
* **[OsuParsers](https://github.com/mrflashstudio/OsuParsers)**: This C# library helped us compare beatmap data structures and parsing behaviour.
* **[StbImageSharp](https://github.com/StbSharp/StbImageSharp)** 2.30.16 (StbImageSharpTeam) — Decodes Storyboard images and animation frames in C# (Unlicense OR MIT; used here under Unlicense). [License & source](ProjectEther/Assets/Plugins/StbImageSharp/NOTICE.md)
* **[Lasp](https://github.com/keijiro/Lasp)** 2.1.8 (Keijiro Takahashi) — The stage uses its FFT code to analyse song pitch classes, and system audio capture is built on the same Lasp version. [Unlicense](ProjectEther/Assets/Scripts/Visuals/Stage/Music/Lasp/LICENSE.txt)
* **[AudioLink](https://github.com/llealloo/audiolink)** 3.1.2 (llealloo and contributors) — The live spectrum drives the lights along the floor rails and twin arcs. [MIT code licence and upstream asset notices](ProjectEther/Assets/Resources/ThirdPartyLicenses/AudioLink.txt)
* **[KlakMath](https://github.com/keijiro/KlakMath)** (Keijiro Takahashi) — The spotlights use `CdsTween` to change direction smoothly as the beams converge and fan out. [Unlicense](ProjectEther/Assets/Plugins/KlakMath/LICENSE.txt)
* **[VideoAreaLight](https://github.com/towneh/VideoAreaLight)** (Matt Town) — The specular lighting code from `RectAreaLight.hlsl` brings the screen’s colours onto the reflective floor. [MIT](ProjectEther/Assets/Shader/Stage/Upstream/LICENSE.txt)
* **[X-PostProcessing-Library](https://github.com/QianMo/X-PostProcessing-Library)** (QianMo, MIT) — A source of inspiration for post-processing effects and parameters, kept here as a reference. In fond remembrance of QianMo.
* **[Effekseer](https://effekseer.github.io/)** — Powers stage motes, hit sparks, hall particles and Kiai bursts. [Unity plug-in licence (MIT)](ProjectEther/Assets/Resources/ThirdPartyLicenses/EffekseerForUnity.txt)
* **[Graphy](https://github.com/Tayx94/graphy)** (Tayx94 / Martín Pane) — FPS, memory and audio stats and graphs for the floor performance monitor, using v4.0.0 pinned to commit [`1068f3de2bc9f1e4a905150abd59f31e6dead679`](https://github.com/Tayx94/graphy/commit/1068f3de2bc9f1e4a905150abd59f31e6dead679). Licensed under [MIT](ProjectEther/Assets/Resources/ThirdPartyLicenses/Graphy.txt) (`Copyright (c) 2018 Martín Pane`). The full license ships with the game and is shown on the in-game Credits page.
* **[Unity](https://unity.com/)**: Ether uses XR Interaction Toolkit, OpenXR / Oculus XR Plugin, Universal Render Pipeline and VFX Graph. The packages use the Unity Companion License. The XR runtime binaries also carry the Unity Package Distribution License.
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

Third-party components shipped with the game keep their own licences. Ether uses Lasp, KlakMath and StbImageSharp under the [Unlicense](ProjectEther/Assets/Scripts/Visuals/Stage/Music/Lasp/LICENSE.txt) (StbImageSharp also offers MIT; see [NOTICE.md](ProjectEther/Assets/Plugins/StbImageSharp/NOTICE.md)). The MIT licence covers the code for VideoAreaLight, pychorus, the Effekseer Unity plug-in and AudioLink. Source Han Sans, Liberation Sans and Oxanium use the SIL OFL 1.1. Other fonts and media bundled with plug-ins are subject to their own terms.
