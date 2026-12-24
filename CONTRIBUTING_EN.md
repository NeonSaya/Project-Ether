# Contributing to Project Ether

[中文](CONTRIBUTING.md) · **English** · [Back to the README](README_EN.md)

[NeonSaya](https://github.com/NeonSaya) created and maintains Project Ether, a VR player for osu! beatmaps. You can help by checking a map, sharing a headset test, correcting the docs or contributing code. Feel free to write issues and PRs in English or Chinese. Please follow the [code of conduct](CODE_OF_CONDUCT.md#english).

## Share feedback

[Search existing issues](https://github.com/NeonSaya/Project-Ether/issues?q=is%3Aissue), including closed ones. If you find a match, add your version, device and observations to that thread. Otherwise, open one issue per topic:

| What you found | What helps |
| --- | --- |
| [Game bug](https://github.com/NeonSaya/Project-Ether/issues/new?template=bug_report.yml) | Steps, expected and actual results, and how often it happens |
| [Beatmap compatibility](https://github.com/NeonSaya/Project-Ether/issues/new?template=beatmap_issue.yml) | Map link or ID, difficulty, timestamp and Mods. For example: “With DT on, skip the intro. The subtitles disappear early at map time 01:24.500.” |
| [Headset feedback](https://github.com/NeonSaya/Project-Ether/issues/new?template=device_feedback.yml) | Headset, standalone or PC streaming, and what you tried. Reports of things working are welcome too |
| [Feature request](https://github.com/NeonSaya/Project-Ether/issues/new?template=feature_request.yml) | What you want to do, what gets in the way and how you’d like it to work |

Issues are public. Share only relevant log excerpts. Remove usernames, personal paths and device serial numbers. Link to the map instead of uploading a map pack, song or media you can’t redistribute. For vulnerabilities or exposed credentials, follow the [private reporting instructions](SECURITY.md#english).

## When to discuss a change first

**Open a PR directly** for typos, translation or documentation fixes, and small reproducible bugs that leave the existing design intact. If you pick up a `good first issue` or `help wanted` task, leave a comment so others know you’re working on it.

**Agree on the scope with the maintainer in an issue before you start any of the following:**

- Adding a feature, game mechanic or Mod, or changing judgements, scoring, AutoPlay or Storyboard behaviour.
- Redesigning the UI or stage. A sketch or a before-and-after mock-up is enough to start the discussion.
- Supporting a new platform, adding a dependency, upgrading the engine, changing save or library formats, undertaking a major refactor or optimising performance.

If there’s already a discussion, reply in that thread.

If you’re unsure, describe what a player would notice. A fix for dropdown options staying in the previous language can go straight to a PR. Redesigning the quality presets and their effects needs discussion first.

The maintainer decides what to merge based on project direction, compatibility and ongoing maintenance. They may ask you to narrow the scope or close a proposal. Agreement on a direction doesn’t guarantee a merge or a release date. You’re welcome to explore other designs in your own fork under the [licence](LICENSE).

## Choose a base branch

| Change | Branch to start from and target | Unity editor |
| --- | --- | --- |
| General fixes, features, translations and docs | `dev` | `2022.3.22f1` |
| Unity 6 issues and adaptations only | `unity6-beta` | `6000.0.67f1` |

The maintainer merges stable releases into `main`. For shared changes, open just one PR against `dev` and mention any Unity 6 implications. The maintainer handles the port. You don’t need both editors, and docs alone don’t require Unity.

1. [Fork the repository](https://github.com/NeonSaya/Project-Ether/fork) and replace `YOUR-USERNAME` with your GitHub username. This example starts a preview fix from upstream `dev` even if your fork only has `main`:

   ```bash
   git clone https://github.com/YOUR-USERNAME/Project-Ether.git
   cd Project-Ether
   git remote add upstream https://github.com/NeonSaya/Project-Ether.git
   git fetch upstream
   git switch --no-track -c fix/song-preview upstream/dev
   ```

2. Open the `ProjectEther/` subdirectory in Unity Hub. Use the version in `ProjectEther/ProjectSettings/ProjectVersion.txt` on the **target branch**. Don’t open `dev` in Unity 6 and save the upgrade.
3. Enter Play Mode from `Assets/Scenes/MainMenuScene.unity`. Follow the [README](README_EN.md) to load an osu! Standard map you have permission to use. Check the original behaviour first. If you don’t have a headset, use XR Device Simulator and say what you simulated.
4. Keep each PR to one problem. Use branch names like `fix/…`, `feat/…` or `docs/…` and short English Conventional Commit titles, for example `fix: stop stale previews after changing songs`.
5. Run `git status --short` and stage only relevant files. Review `git diff --cached` and `git diff --cached --check` before committing. Push to your fork with `git push -u origin fix/song-preview`. Check the PR **base** manually instead of accepting the default `main`.

## Design and engineering conventions

- **Respect the map.** Leave players’ source files and media untouched. Preserve Storyboard layer order, triggers and deliberate blackouts. For parity fixes, specify osu!stable or osu!lazer and note any intentional differences in Ether.
- **Keep notes comfortable to read.** Manual play and AutoPlay share a stage. Keep the viewpoint stable and both eyes consistent. Avoid flicker and occlusion. Let lights follow the music and keep the centre clear. Preserve the full show on PC and the four quality tiers on standalone headsets. Get approval before trading visual quality for performance.
- **Follow local conventions.** Use English identifiers and Simplified Chinese comments in project code. Follow [.editorconfig](.editorconfig) and run `csharpier check` only on the first-party C# files you changed. Route UI text through `LocalizationManager` and update Chinese, English and Japanese. Reuse objects during playback, check GC Alloc and release native buffers and rendering resources.
- **Preserve Unity references.** Include `.meta` files when adding or moving assets. Keep GUIDs intact on moves. Avoid unrelated directory changes, mass formatting and removal of archived or reference material.
- **Discuss configuration changes first.** This includes `ProjectSettings/`, package manifests and lockfiles, XR, input, render pipelines, version numbers and third-party plug-ins. Exclude unrelated scene rewrites, TMP atlas changes and AudioLink material edits.
- **Keep local files local.** Never commit `Library/`, `Temp/`, `Logs/`, `obj/`, `UserSettings/`, personal tool settings, song libraries, saves, builds, signing files, passwords or tokens. Check `ProjectSettings.asset` for changes Unity made automatically.

## Show how you checked your work

Explain why you made the change, link any related issue and list the steps, results and gaps in testing. Use the rows that apply. The maintainer’s local test suite isn’t in the repository, so include steps someone else can repeat.

| Change | Evidence to include |
| --- | --- |
| Docs | Link checks and matching updates to the other language where applicable |
| UI or translation | Runtime screenshots and checks for missing glyphs, clipping and interaction after switching languages |
| Gameplay, maps or scoring | Before and after results, difficulty, Mods and timestamp where relevant, plus a nearby boundary or normal case |
| Stage or VFX | Before and after captures at the same map time and viewpoint, with quality and media settings |
| Performance | Measurements before and after on the same hardware, scene and settings, including the method, e.g. frame time and GC Alloc |
| VR input or platform support | Device, runtime, controls and results. Distinguish editor simulation, a player build and a headset test |

Check the Unity Console after runtime changes. If you can’t complete a key check, open a draft PR and explain what blocked you and what help you need. Don’t count skipped tests or timeouts as passes. Report editor simulations separately from headset tests.

## Credit, licensing and AI assistance

You keep copyright in your original contributions. Make sure you can contribute your code under [GPL-3.0](LICENSE). For third-party code and assets, include the source, version, licence and basis for redistribution. Keep existing copyright notices. A downloadable model, skin, font or track isn’t necessarily licensed for redistribution.

AI assistance is welcome for development and translation. If AI generated substantial code or assets, say which parts and what you checked yourself. You’re responsible for explaining the implementation, checking sources and verifying the results. Don’t submit batches of unreviewed changes or invent test data or references.
