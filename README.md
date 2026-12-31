# Project Ether (VR osu! Player)

![Unity](https://img.shields.io/badge/Made%20with-Unity%202022.3%20LTS-black?style=flat&logo=unity)
![C#](https://img.shields.io/badge/Language-C%23-blue)
![Platform](https://img.shields.io/badge/Platform-PC%20VR%20%2F%20Standalone%20VR%20(OpenXR)-green)
![Status](https://img.shields.io/badge/Status-v0.8.5-brightgreen)

**中文** | [English](README_EN.md)

[下载最新版本](https://github.com/NeonSaya/Project-Ether/releases/latest) · [社区讨论](https://github.com/NeonSaya/Project-Ether/discussions) · [反馈问题](https://github.com/NeonSaya/Project-Ether/issues/new/choose)

## 📖 项目概述 (Overview)

**Project Ether** 是一款用 Unity 开发的 VR osu! 谱面播放器。导入你喜欢的 `osu!` Standard 谱面，用两只手柄的射线瞄准音符，跟着节奏打歌。想专心看完一段 Storyboard，也可以打开 AutoPlay，把演奏交给它。

做 Ether 时，我们想把《Beat Saber》的打击感和 VRChat 里 MMD 舞台的演出感放在一起。即使一张谱没有视频或 Storyboard，舞台的灯光也会跟着这首歌变化。

> 🟢 **工程版本 v0.8.5**
>
> 主菜单新增「个人统计」和「存档备份」。可以查看手打局数、演奏时长和常玩曲目，也可以把成绩、歌单和设置打包带走。舞台上方和两侧新增 14 枚弧翼，跟着乐句依次亮起。

> 支持单点 (Circle)、滑条 (Slider) 和转盘 (Spinner)。你可以选一张谱直接开打，也可以把喜欢的难度加入歌单，让 AutoPlay 从第一首连播到最后一首。背景图、视频和 Storyboard 合成后，可以在设置里统一调节亮度和透明度。
>
> **平台支持**：Windows PC VR 和 Android 一体机。目标设备包括 Pico Neo 3、Pico 4、Pico 4 Ultra、Quest 2、Quest 3 和 Quest 3S。手柄输入、视频解码和性能仍在逐台验证。

---

### 🎮 核心理念 (Core Concept)

* **Relax（轻松）**：瞄准音符就能击打，不必逐个扣扳机，也不需要大幅挥动手臂。
* **Precision（判定）**：判定窗口和连击权重参考 `osu! Lazer`。滑条、转盘和速度 Mod 按 Ether 的规则结算，仍在逐项对照原版。
* **Flow（沉浸）**：灯光和粒子主要沿舞台两侧展开，中央留给音符和滑条。

---

## 💻 技术栈与底层依赖 (Tech Stack)

* **引擎与渲染**：Unity 2022.3.22f1 LTS，通用渲染管线 (URP 14.0.10)。
* **VR 交互**：XR Interaction Toolkit (XRI 3.3.1) 处理头显定位、手柄 6DoF 移动和射线交互。XR 插件包括 OpenXR 1.10.0 和 Oculus XR Plugin 4.2.0。
* **界面与特效**：TextMeshPro (TMP 3.0.6) 渲染文字。工程包含 Visual Effect Graph (VFX 14.0.10)，大厅和舞台还使用 Effekseer。
* **音频分析**：舞台用 `Lasp` (Keijiro) 的 FFT 内核分析乐曲。PC 系统音频捕获由 `#if LASP` 隔离，仅在 Standalone 定义该宏并配置场景分析组件时启用。`AudioLink` 通过反射提供跨平台的 DFT 频段数据，`AudioVisualizationManager` 管理三频段的全局 Shader 参数。
* **任务调度**：Unity Jobs 和 Burst 并行处理部分 Storyboard 时间轴求值、矩阵计算和环境粒子颜色更新。主线程管理对象、准备音符并提交绘制。
* **代码结构**：C# 脚本将谱面数据与场景表现分开，由 MonoBehaviour 调度。

---

## ✨ 核心游戏特色 (Features)

* **谱面与判定**：`OsuParser` 用 C# 直接读取 `.osu` 文件，无需转换。判定参考 `osu! Lazer`，滑条节点 (Tick)、折返点 (Repeat) 和转盘转速都参与结算。射线悬停命中可提前 13 ms 判定。
* **Storyboard** — 支持独立 `.osb` 文件和 `.osu` 内嵌故事板中的 Sprite、Animation、Loop 和 Trigger。时间轴求值参考 osu!lazer 和 storybrew。遇到精灵数量多的谱面，游戏只计算当前在场的精灵，再按原顺序用 GPU 实例化绘制。图片占用内存较多时，游戏会按播放进度载入和释放原尺寸图片与动画帧。
* **并行计算**：`IJobParallelFor` 和 `[BurstCompile]` 用于批量计算 Storyboard 矩阵和粒子颜色。音符坐标仍由主线程在生成时计算。实际开销取决于谱面复杂度和设备。
* **画面合成** — Storyboard (SB) 的 Background 层可以替代谱面背景图。背景、视频和 SB 合成后统一调节亮度与透明度。关闭「背景板」或将「屏幕不透明度」调到零，游戏就会暂停绘制 SB。恢复显示时，画面会跟上歌曲进度。
* **VR 交互** — 六个场景通过 `StageTrackingSpace` 共用一个 6DoF 定位原点。手柄震动 (`HapticProfile`) 随谱面音量和判定结果变化。部分面板用 `CurvedUIEffect` 调整曲率，`HUDFollower` 让计分栏随头部转向平滑移动。
* **Mod 与语言**：支持 AutoPlay、HR、FL 等 Mod。`LocalizationManager` 管理多语言界面。音效和震动强度按 `TimingPoint × SampleVolume × 设置` 计算。
* **舞台演出**：`AudioLink` 和 `Lasp` 提供频谱与乐曲分析数据。128 点频谱沿脚边直轨和头顶双弧展开，11 层环境粒子随节拍和 Kiai 变化。每次开歌时，星尘与灯带会换一组相近的色调，击打会点亮对应的一侧。低配设备可使用 `CodeOnlyVFX` 的粒子效果。
* **平台与画质**：PC VR 使用 Windows OpenXR，Pico 和 Quest 一体机使用 Android 构建（Vulkan、IL2CPP、ARM64）。工程用 Dummy Material 保留构建所需的自定义 Shader。两个平台各有四档画质。一体机在四档画质下都会尝试使用头显支持的最高刷新率。实际帧率取决于设备、场景负载和温控。中档起启用实时聚光灯，高档和超高档还有 Effekseer 火花和余烬。
* **地面性能监视器**: 使用 Graphy 提供 FPS、内存和音频监控，支持图表显示与开关控制。
* **统一的界面与原创转盘**: 主菜单、选歌、设置、制作人员、暂停与结算共用深紫底、开放细线与青粉点缀，菜单操作配有轻量音效；手柄外观页以实时 3D 展台呈现三款外观。转盘改用原创表盘、转子与双向转动提示，外圈随剩余时间收拢。

---

## 📂 项目目录导览 (Project Structure)

主要场景、资源和脚本都在 `ProjectEther/Assets/` 下。要改设置界面，请从 `Scripts/UI/SimpleVRSettingsMenu.cs` 和 `Scripts/UI/Pages/` 开始。旧版 VRSettingsMenu 仅作保留。

```text
Assets/
├── Scenes/         # 游戏核心场景 (MainMenuScene 主菜单, SongSelectScene 选歌, GameScene 打歌, ResultScene 结算)
├── Prefab/         # XR Origin (XR Rig)、单点、滑条、转盘和各类节点
├── Prefabs/        # 界面预制体、Mod 按钮和曲目列表项
├── Shader/         # 自定义 URP 材质着色器 (SBInstanced GPU实例化, HolographicScreen 幕布, SBOverlay 叠加, FlashlightMask 等)
├── Materials/      # 静态材质球库 (发光物件、天空盒、基础UI底图)
├── Texture/        # 2D 图片素材与 Sprite 精灵图集
├── Effekseer/      # 第三方开源粒子特效资源库
├── Resources/      # 运行时加载的菜单资源、字体与第三方许可
├── Editor/         # 构建时的 Shader 保留工具 (ShaderStrippingProtector、ShaderStripGuard)
└── Scripts/        # 主要运行时脚本
    ├── Core/           # 游戏循环 (RhythmGameManager)、音符控制与对象池，判定窗口见 Judgement/JudgementConfig.cs
    ├── Data/           # 纯净的数据模型层 (OsuParser 文本解析、Beatmap / HitObject 实体类、BeatmapImporter .osz导入)
    ├── Storyboard/     # 解析、时间轴求值、图片加载与绘制 (StoryboardParser、Engine/、SBTextureStream、StoryboardRenderer)
    ├── Interaction/    # 玩家物理交互层 (RayController 射线逻辑、HapticManager 震动分发、AudioManager 音效管理、AutoPlayManager AI自动游玩)
    ├── System/         # 舞台定位 (StageTrackingSpace)、设置 (SettingsManager)、本地化 (LocalizationManager) 与 Mod 效果
    ├── UI/             # SimpleMainMenu、SimpleSongSelection、SimpleVRSettingsMenu、Pages/ 和 VRPauseMenu
    ├── Visuals/        # 视觉魔术师 (CodeOnlyVFX 纯代码打击特效、JudgementVisualizer 判定显示、EtherealEnvironment 128 点频谱环境、CodeDrivenAmbientParticles Burst粒子)
    ├── Context/        # 跨场景数据快递员 (GameContext 负责将选歌数据安全传递到打歌场景、ResultData 结算数据)
    └── Rulesets/       # ScoreManager 计算分数、准确率和连击
```

---

## 💡 开发者快速上手指南 (Developer Onboarding)

准备提交改动前，请先读[贡献指南](CONTRIBUTING.md)，确认目标分支和 Unity 版本。下文的脚本路径相对 `ProjectEther/Assets/Scripts/`。

### 1. 一首歌是怎么在屏幕上跑起来的？(核心数据流向)

* **解析 (Parsing)**：在 `SongSelectScene` 选好难度后，`GameContext` 保存谱面路径。进入 `GameScene` 后，`OsuParser` 读取 `.osu` 文本，生成 `Beatmap` 数据。
* **映射 (Mapping)**：`CoordinateMapper` 将 osu! 512×384 游玩区域里的音符坐标映射到玩家前方约 2 米、接近视线高度的竖直平面上，大小约为 1.5 米 × 1.1 米。
* **生成 (Spawning)**：`RhythmGameManager` 跟踪音频时钟 (DSP Time)，根据 AR 计算音符提前出现的时间，再通过 `NotePoolManager` 从对象池取出音符。
* **判定 (Judgement)**：各物件控制器根据射线位置和时机提交判定。`ScoreManager` 计算分数和连击，`JudgementVisualizer` 在命中位置显示判定文字和光效。

### 2. 我想改点东西，该去哪个文件开刀？
* **添加 Mod** — 可以参考已有的 Hidden。
   1. 在 `System/ModSystem.cs` 的 `ModType` 枚举中加入新选项。
   2. 查看 `UI/ModSelectionUI.cs` 中的按钮逻辑，接入选择界面。
   3. 在 `System/ModEffectsApplier.cs` 中实现效果，并在生成音符时应用，例如让 MeshRenderer 淡出。
* **查看判定和计分**：判定窗口按 OD 换算，见 `Core/Judgement/JudgementConfig.cs`。`Rulesets/ScoreManager.cs` 负责分数档位和 Combo 折算，各物件控制器决定何时提交判定。
* **调整击打反馈**：从 `Visuals/JudgementVisualizer.cs` 查看判定文字和网格 (Mesh) 效果。调整粒子时，请检查帧时间以及中央读谱区是否被遮挡。

### 3. 项目开发铁律 (不可触碰的红线)

1. **数据与场景分离**：不要在 `Data/` 下的 `Beatmap`、`HitObject` 等数据模型中引入 `GameObject` 或 `Transform` 引用。
2. **减少播放时的内存分配**：不要在 `Update` 中反复调用 `Instantiate` 和 `Destroy`。通过 `NotePoolManager` 复用音符，部分音效也使用对象池。改动后用 Profiler 检查 GC Alloc，零分配仍是目标。
3. **VR 界面**：按面板距离和视角决定是否使用 `CurvedUIEffect`。在头显里检查面板边缘的文字是否清楚、操作是否舒适。

---

## 🚀 安装与游玩指南 (Getting Started)

**只想玩游戏，无需安装 Unity。** 打开[最新版本](https://github.com/NeonSaya/Project-Ether/releases/latest)，在 Assets 里按运行方式选一个包：

| 运行方式 | 下载与启动 |
| --- | --- |
| Windows PC VR（含头显串流） | 下载 `ProjectEther_PC.zip`，完整解压。连接头显并启动 OpenXR 运行时，再运行游戏。 |
| Pico 一体机独立运行 | 将 `ProjectEther_Pico.apk` 安装到头显。 |
| Quest 一体机独立运行 | 将 `ProjectEther_Quest.apk` 安装到头显。 |

安装后直接看下方第 3 步「准备谱面资源」。其余步骤供从源码运行的开发者使用。

### 1. 硬件与软件环境要求
* **PC 端**：Windows 10/11 和支持 OpenXR 的头显，例如 Valve Index、通过 Link 连接的 Meta Quest 或通过 Streaming Assistant 连接的 Pico 4。
* **从源码运行**：本分支使用 **Unity 2022.3.22f1 LTS**。没有头显时，可在编辑器里启用 `XR Device Simulator`，用键鼠模拟头显和手柄。

### 2. 手把手教你跑起项目
1. **拉取源码**:
   在终端运行：
   ```bash
   git clone https://github.com/NeonSaya/Project-Ether.git
   ```
2. **导入 Unity Hub**：点击 `Add`，选择 `Project-Ether/ProjectEther` 子目录。首次打开时，等 Unity 下载 URP 和 XR 依赖并编译 Shader。
3. **准备谱面资源**：

    > 曲库在用户数据目录的 `Songs` 文件夹里。请从游戏设置打开这个文件夹或导入谱面。`Assets/Songs` 只供本地测试，克隆仓库时不会下载。

    * 准备一张 osu! Standard 谱面。可以使用从 `osu!` 官网下载的 `.osz` 文件，也可以从现有 `Songs` 目录复制已解压的谱面文件夹。
    * **一体机**：在设置中选择“导入谱面”，通过系统文件选择器选中一个或多个 `.osz` 文件。
    * **PC**：从游戏设置打开 Songs 文件夹，放入 `.osz` 或完整谱面文件夹。需要手动复制时，两个平台的路径如下：
     - **PC**: `C:/Users/<你的用户名>/AppData/LocalLow/Nyaon/ProjectEther/Songs/`
     - **Android**: `内部存储/Android/data/com.Nyaon.ProjectEther/files/Songs/`
    * 手动复制后，进入选歌页。游戏会在后台解压 `.osz`、扫描曲库并显示进度。批量导入后会列出成功、重复和失败的数量。曲库读取失败时，点「重新读取」再试一次。

    > **导入提示** — 已解压的谱面可以直接复制，请保留 `.osu`、音频和图片的目录结构。移走谱面文件夹后，可以重新导入原来的 `.osz`。如果新谱包与已有文件夹同名、内容却不同，游戏会保留两者。给新谱包改名后再导入即可。

4. **从编辑器启动**：在 Project 面板双击 `Assets/Scenes/MainMenuScene.unity`，唤醒头显或配置模拟器，再按 Unity 的 **Play (▶)**。进入主菜单后选择 `Play`，找到刚才导入的谱面。

---

Android 构建已配置为使用自定义签名：keystore 放在 Unity 的用户级目录（Publishing Settings 里选择 Dedicated 位置），签名文件与密码留在本机，仓库里只保留它的名称和别名。正式发布时换成你自己的 keystore 与别名；更新已安装的正式版必须沿用原签名。

## 🕹️ 核心操作与玩法指南 (How to Play)

从主菜单开始游玩。在编辑器中也应从 `MainMenuScene` 启动，以便游戏先初始化设置和曲库。

**舞台定位**　戴好头显，面朝你希望看到舞台的方向进入游戏。头显定位后，你可以探身看曲名，也可以往旁边挪一步。想换个朝向时，用头显系统的重新居中功能。

1. `MainMenuScene`（主菜单）— 在这里切换语言，或打开设置调整画面亮度和音频偏移。昵称可以在「游戏」页修改。启用震动后，调好强度松开扳机，手柄会试震一次。
2. `SongSelectScene`（选歌）— 曲库只列出 osu! Standard 难度。可以搜索、按「有 SB」「有视频」筛选，或从收藏、最近游玩和歌单里选一首。选好难度后，点「玩法修改」开启 AutoPlay 或搭配其他 Mod。BPM 和时长随播放速度换算，DT 标红，HT 标绿。
3. `GameScene` (演奏核心): 想休息一下？按左手柄的 `X` 或右手柄的 `A` 打开暂停面板。再按一次，倒计时三秒后继续。手柄上的 `Menu` / `Options`（设备支持时）和键盘 `Esc` 也能暂停和继续。片尾还有 Storyboard 或音效收尾时，右下角会出现「跳过尾奏」，点它直接进入结算，音乐照常接着放。
4. `ResultScene`（结算大厅）— 查看评级、分数、准确率、最大连击和各档判定次数。手打时还能看到本局与个人最佳的分差。可以重试、返回选歌，或在歌单里点「下一首」。AutoPlay 会在结算后倒计时 5 秒连播，点「取消连播」即可停下。

**个人记录**　选好难度，点「个人记录」就能看到本机排名。选中一局可回看结算和当时使用的 Mod。旧成绩保留当时的昵称。AutoPlay 和中途退出的演奏不入榜。

**防误删（v0.8.5）**　删除成绩、清空成绩、删除歌单或移除曲目时，如果射线已停在确认键上，先用这只手移开，再移回来重新按下。另一只手移动不会触发确认。

**个人统计（v0.8.5）**　在主菜单点「个人统计」，可以看到这台设备上打完了多少局、全连了几次、各个评级的分布和最常玩的五首歌。旧成绩也算局数，演奏时长从 v0.8.5 开始记录，暂停和倒计时不计时。

**存档备份（v0.8.5）**　在主菜单点「存档备份」→「创建本机备份」。ZIP 里有成绩、收藏、最近游玩、歌单、昵称和设置。歌曲和谱面文件请单独保留。

* Windows 上点「打开备份目录」，将 ZIP 复制到别处。要还原时，把 ZIP 放进与 `Songs` 同级的 `PlayerBackups`，再回游戏点「刷新」。
* Android 上用「另存备份」把 ZIP 存到应用目录外，换机或重装后用「导入备份」选回它。请在卸载前另存一份。
* 还原前先退出其他正在运行的 Ether，包括旧版本。点「预览还原」对比两边的存档。确认后，游戏先自动备份当前存档，再用所选备份替换本机数据。跨平台还原会保留目标设备的画质和帧率显示设置。

**怎么打歌？** 菜单用扳机 (Trigger) 点选。打歌时只需移动射线，不用按键击打。

* **单点 (Circle)** — 看外圈 (Approach Circle) 缩到音符边缘，在这一拍用任一手柄的射线瞄准音符。
* **滑条 (Slider)** — 瞄准滑条头，跟着球移动和折返。跟住时球外会亮起一圈当前 Combo 色的柔光，离开跟随范围就熄灭。要拿到完美滑条，起点、浅紫色节拍点、折返点和尾端都得接住。开启 HR 时，整条滑条也会随谱面翻转。
* **转盘 (Spinner)**：在转盘范围内用射线绕中心画圈，像搅拌咖啡一样。

---

## ❓ 常见疑难杂症解答 (FAQ)

**Q1：在 Unity 里按 Play 后看不到界面，怎么办？**
A: 如果在编辑器里直接运行 `GameScene`，`GameContext` 可能还没有选中的谱面。请从 `MainMenuScene` 启动，再到选歌页选择难度。

**Q2：导入谱面后能听到音乐，为什么看不到音符？**
A: 先确认听到的是选歌试听还是正式演奏，并检查是否选中了 osu! Standard 难度。在 Unity 编辑器中可按 `Ctrl+Shift+C` 查看控制台，检查谱面或音频文件是否读取失败。反馈时请附上谱面链接、难度和出错时间点。

**Q3：击打声和节拍对不上，怎么调整？**
A: 使用 Quest Link、Air Link 或 Virtual Desktop 时，串流和音频输出都可能带来延迟。选一首节拍清楚的歌，在主菜单的 `Settings` 里小幅调整 `Audio Offset`（音频偏移值），每次用同一段音乐比较。

**Q4：没有 VR 设备也能参与开发吗？**
A: 可以参与。`XR Device Simulator` 能用键鼠模拟头显和手柄。提交 PR 时请说明模拟了哪些操作，哪些还需要在真机上确认。翻译和文档也欢迎参与。

**Q5：一体机版本支持哪些设备？**
A: 从 v0.7.1 起，Project Ether 提供 Android 一体机安装包，目标机型包括 Pico Neo 3、Pico 4、Pico 4 Ultra、Quest 2、Quest 3 和 Quest 3S。已有玩家反馈 Pico Neo 3、Pico 4 Ultra 和 Quest 3 可以正常打歌和播放 Storyboard。这些反馈未注明游戏版本，手柄输入、视频解码和长时间游玩的表现仍在逐台核对。一体机首次启动默认中画质，可在设置中切换四档画质。

**Q6：为什么 Storyboard 的效果和 osu! 里看到的不完全一样？**
A: Ether 的 SB 引擎参考了 osu!lazer 和 storybrew。Unity 与 osu! 在浮点精度、混合模式和纹理采样上的差异，可能影响最终画面。若某段动画的位置、颜色或时机不对，请附上时间点，并注明对照的是 osu!stable 还是 osu!lazer，方便我们复现和修正。

---

## 📅 未来开发蓝图 (To-Do List)

无论亲手演奏还是开启 AutoPlay，我们都希望你能从前奏到片尾，看到一场属于这首歌的演出。

> 只给正式发布的功能打勾。「待发布」表示已合入源码，尚未发版。

### 阶段一：视觉特效重构与画面张力提升
- [x] **画面与判定** — URP 泛光与暗角、音符淡入淡出、击打粒子和四档判定动画。
- [x] **转盘缩圈与震动** — 半透明圆面向中心收拢，指环和进度浮在上层。哪只手带动转盘，哪只手就有持续震动。

### 阶段二：数据驱动的音频可视化舞台 (Audio $\rightarrow$ Visual)
- [x] **打歌舞台** — 128 点频谱沿直线灯带和双弧展开。实时灯光和 Effekseer 粒子按画质档位启用，响应节拍、击打和 Kiai。
- [x] **环形大厅** — 从主菜单到结算共用星空与暗镜面地台，试听点亮两翼，出成绩时灯光跟着评级换色。
- [x] **动态舞台** — 普通游玩和 AutoPlay 共用舞台。音色与和声影响配色，远景灯阵随开场走势与全曲频段分层舒展，直轨、近弧、远弧与侧翼轮流承担主光，旋律回归时灯束重新展开。v0.8.5 在双弧上方和两侧新增了 14 枚弧翼，随乐句依次亮起。关掉幕布也能看到这段演出。幕布映光只读取视频与 Storyboard 的最终合成画面。
- [ ] **Storyboard 转场** — 进入结算时，两侧灯带从远到近依次熄灭。沿外弧点亮少量光尘的方案仍在考虑中，中央留给读谱。
- [x] **舞台方案对照** — 已在固定曲目和视点下对照观感、遮挡与帧时间。借鉴 Sonosthesia 的多频带形变与 StageLightManeuver 的灯组交接自行实现，保留自研局部体积光；Unity Splines 暂缓，不接入 URP 体积光插件与 UnitySSGIURP。

### 阶段三：osu! 经典特性 VR 重塑
- [x] **Storyboard 与视频** — 支持独立的 `.osb` 和 `.osu` 里的内联动画。背景图、视频与 Storyboard 合成后统一调节亮度和透明度。
- [x] **跳过尾奏** — 最后一个音符过后，游戏会等 Storyboard 的片尾画面和定时音效播完。如果动画已经完全淡出且不再出现，音乐和定时音效结束后就能结算或连播。单独播放视频不会推迟结算。点「跳过尾奏」后，音乐在结算页继续播放。
- [x] **谱面音效** — 支持 Storyboard 定时 `Sample` 和物件自定义击打音。击打音文件缺失时回退到皮肤音效。
- [x] **本地音频兼容** — 支持路径中的 `+`，空 WAV 保持静音。遇到 Xing 头标记为零帧的 MP3，核实音频帧后只在临时副本中修复。

### 阶段四：多平台设备全面适配 (PC / Quest / Pico)
- [x] **双平台构建** — 支持 Windows PC VR 和 Android 一体机。PC 可将 `.osz` 放入 Songs 目录，一体机可用系统文件选择器导入。
- [ ] **真机验证** — 逐台检查手柄输入、震动、视频解码、音画同步和长时间游玩的帧时间。

### 阶段五：多线程全局优化
- [x] **渲染与粒子** — Jobs 和 Burst 并行计算 Storyboard 时间轴、矩阵和环境粒子颜色。GPU 按绘制顺序分批渲染精灵实例。
- [x] **音符与射线** — 用 `NativeArray` 存放音符时间，二分查找生成范围，双手射线复用命中缓冲区。

### 阶段六：曲库与沉浸式播放
- [x] **选歌与试听** — 支持搜索、排序、筛选、收藏、最近游玩和随机选歌，返回时保留浏览位置。
- [x] **媒体筛选** — 按谱面包筛选「有 SB」和「有视频」。两项都选时，满足任一项即可。
- [x] **自定义歌单** — 按难度添加和排序。仅歌单模式提供「下一首」，切歌时保留 Mod。AutoPlay 结算后倒计时 5 秒连播，可取消，末首停下。
- [x] **大曲库** — 导入、扫描和媒体筛选在后台进行。长列表翻页时保留一行。「随机选歌」一轮内不重复，排序不影响进度，筛选后曲目有增减就重新洗牌。
- [x] **本地成绩** — 每个难度单独排名，不同 Mod 按最终分数一起排，同分时新成绩在前。成绩保存在与 `Songs` 同级的 `LocalScores` 目录里。重置设置会保留成绩、收藏和歌单。

### 阶段？？？：星河彼岸 — 🔭 Unity 6

- [ ] **引擎迁移（测试中）** — [`unity6-beta`](https://github.com/NeonSaya/Project-Ether/tree/unity6-beta) 已能在 Unity 6 编辑器中游玩，URP 和 Effekseer 已启用 Render Graph。正式版仍使用 Unity 2022 LTS。
- [ ] **渲染优化** — 评估将 Storyboard 合成移入 Render Graph 的收益，以及 GPU Resident Drawer 和 STP 在 VR 中的适用性。
- [ ] **双平台回归** — 用同一批谱面在 PC VR 和一体机上对比 Unity 2022 和 Unity 6 的判定、媒体播放、舞台效果和帧时间。

---

## 🤝 欢迎加入贡献！(Contributing)

Project Ether 由 [NeonSaya](https://github.com/NeonSaya) 开发和维护。欢迎[报告游戏错误、反馈谱面和设备兼容性或提出建议](https://github.com/NeonSaya/Project-Ether/issues/new/choose)。如果问题只出现在某张谱上，附上谱面链接、难度和时间点就很有帮助。

想改代码、补翻译或完善文档，请先读[贡献指南](CONTRIBUTING.md)。常规 PR 提到 `dev`，仅限 Unity 6 的改动提到 `unity6-beta`。新功能、玩法或视觉设计调整，请先开 Issue 和维护者确认方向。

[社区行为规范](CODE_OF_CONDUCT.md) · [私下报告安全问题](SECURITY.md)

---

## 💖 致谢 (Credits)

感谢以下项目的作者和贡献者。这里列出了 Ether 使用的组件、字体，以及开发时参考的实现。

* **[osu!](https://osu.ppy.sh/) (by peppy)**: Ether 的玩法和谱面支持以 osu! 的节奏机制和 .osu 文件格式为基础。
* **[osu!lazer](https://github.com/ppy/osu)**: 开发 Storyboard 命令求值时，主要参考了时间轴状态、Loop 迭代和属性优先级的处理。
* **[storybrew](https://github.com/Damnae/storybrew)**: 用于对照 Storyboard 命令时间轴、缓动函数、Loop/Trigger 和 Sprite 合成效果。
* **[osu-droid](https://github.com/osudroid/osu-droid)**: 编写 Ether 的 C# 谱面解析器 (`OsuParser`) 时，参考了该项目读取谱面的方式。
* **[OsuParsers](https://github.com/mrflashstudio/OsuParsers)**: 这套 C# 解析库的数据结构和解析逻辑帮助我们对照原版谱面行为。
* **[StbImageSharp](https://github.com/StbSharp/StbImageSharp)** 2.30.16 (StbImageSharpTeam) — 用 C# 解码 Storyboard 的图片和动画帧（Unlicense OR MIT，本项目按 Unlicense 使用）。 [许可与来源](ProjectEther/Assets/Plugins/StbImageSharp/NOTICE.md)
* **[Lasp](https://github.com/keijiro/Lasp)** 2.1.8 (Keijiro Takahashi) — 舞台使用其 FFT 内核分析歌曲中的音高分布，系统捕获路径也基于同版本 Lasp。 [Unlicense](ProjectEther/Assets/Scripts/Visuals/Stage/Music/Lasp/LICENSE.txt)
* **[AudioLink](https://github.com/llealloo/audiolink)** 3.1.2 (llealloo 及贡献者) — 实时频谱驱动脚边的灯带和头顶的双弧。[代码许可（MIT）与上游素材声明](ProjectEther/Assets/Resources/ThirdPartyLicenses/AudioLink.txt)
* **[KlakMath](https://github.com/keijiro/KlakMath)** (Keijiro Takahashi) — 灯头用 `CdsTween` 平滑转向，在乐句交替时自然收束、展开。 [Unlicense](ProjectEther/Assets/Plugins/KlakMath/LICENSE.txt)
* **[VideoAreaLight](https://github.com/towneh/VideoAreaLight)** (Matt Town) — 移植了 `RectAreaLight.hlsl` 的镜面反射计算，让幕布的光落到地板上。 [MIT](ProjectEther/Assets/Shader/Stage/Upstream/LICENSE.txt)
* **[X-PostProcessing-Library](https://github.com/QianMo/X-PostProcessing-Library)** (浅墨，MIT) — 后期效果与参数设计的灵感参考，目前仅作参考保留。在此深切缅怀浅墨。
* **[Effekseer](https://effekseer.github.io/)** — 用于舞台浮尘、击打火花、大厅粒子与 Kiai 时的粒子喷发。[Unity 插件许可（MIT）](ProjectEther/Assets/Resources/ThirdPartyLicenses/EffekseerForUnity.txt)
* **[Graphy](https://github.com/Tayx94/graphy)** (Tayx94 / Martín Pane) — 地面性能监视器的 FPS、内存与音频统计图表，使用 v4.0.0，固定提交为 [`1068f3de2bc9f1e4a905150abd59f31e6dead679`](https://github.com/Tayx94/graphy/commit/1068f3de2bc9f1e4a905150abd59f31e6dead679)。采用 [MIT](ProjectEther/Assets/Resources/ThirdPartyLicenses/Graphy.txt) 许可（`Copyright (c) 2018 Martín Pane`），许可全文随游戏附带并在制作人员页展示。
* **[Unity](https://unity.com/)**: 项目使用 XR Interaction Toolkit、OpenXR / Oculus XR Plugin、Universal Render Pipeline 和 VFX Graph。相关包采用 Unity Companion License，XR 运行时二进制另含 Unity Package Distribution License。
* **Source Han Sans（Adobe & Google，SIL OFL 1.1）** — 中文与日文界面字形（`SourceHanSansSC` 与 `SourceHanSans` SDF 字体）。 [随项目附带的许可](<ProjectEther/Assets/TextMesh Pro/Resources/Fonts & Materials/SourceHanSans - OFL.txt>)
* **Liberation Sans（Google / Red Hat，SIL OFL 1.1）** — 拉丁字形与判定的回退字体。 [随项目附带的许可](<ProjectEther/Assets/TextMesh Pro/Fonts/LiberationSans - OFL.txt>)
* **Oxanium SemiBold（Severin Meyer，SIL OFL 1.1）** 用于游戏主标题、游玩 HUD、暂停与结算界面的显示字形。[字体项目](https://github.com/sevmeyer/oxanium) · [随游戏附带的许可](ProjectEther/Assets/Resources/MainMenu/Oxanium-OFL.txt)

**舞台演出参考**

* **[pychorus](https://github.com/vivjay30/pychorus)** (vivjay30，MIT) — 借鉴音级与时滞相似度的分析思路，在 C# 中识别反复出现的乐句。 [MIT](ProjectEther/Assets/Scripts/Visuals/Stage/Music/pychorus-LICENSE.txt)
* **[Sonosthesia](https://github.com/jbat100/sonosthesia-unity-packages)** (jbat100) — 多频带信号驱动几何形变的思路参考，用在远景灯阵的分层舒展上。
* **[Unity StageLightManeuver](https://github.com/murasaqi/Unity_StageLightManeuver)** (murasaqi，MIT) — 灯具分组、主光交接与段落留白的编排参考。
* **[Unity URP Volumetric Light](https://github.com/CristianQiu/Unity-URP-Volumetric-Light)** (CristianQiu，MIT) — 对照过局部体积光方案，最终保留自研局部光锥。
* **[Volumetric Lines](https://github.com/johannesugb/VolumetricLinesUnity)** (johannesugb，MIT) — 用少量几何体表现细光束的思路参考。

---

## 📄 开源协议 (License)
本项目始终拥抱开源精神，基于 **GNU General Public License v3.0 (GPL-3.0)** 协议开源。GPL-3.0 **允许商业使用**——你可以自由使用、修改、分发本项目；相应地，复制、修改与分发也请遵循许可证的义务：分发衍生作品时保留相应声明，并以 GPL-3.0 提供对应源码等。详情请参阅仓库根目录里的 [LICENSE](LICENSE) 文件；第三方资源可能另有各自的许可，请分别确认。

随游戏分发的第三方组件保留各自许可。Lasp、KlakMath 与 StbImageSharp 采用 [Unlicense](ProjectEther/Assets/Scripts/Visuals/Stage/Music/Lasp/LICENSE.txt)（StbImageSharp 另有 MIT 选项，本项目按 Unlicense 使用，见 [NOTICE.md](ProjectEther/Assets/Plugins/StbImageSharp/NOTICE.md)）。VideoAreaLight、pychorus、Effekseer Unity 插件和 AudioLink 的代码采用 MIT 许可。Source Han Sans、Liberation Sans 和 Oxanium 采用 SIL OFL 1.1。插件附带的其他字体和媒体应按各自的许可使用。
