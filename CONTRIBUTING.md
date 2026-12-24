# 参与 Project Ether

**中文** · [English](CONTRIBUTING_EN.md) · [返回 README](README.md)

Project Ether 是由 [NeonSaya](https://github.com/NeonSaya) 开发和维护的 VR osu! 谱面播放器。你可以帮忙确认一张谱的表现、分享头显上的实际体验、修正文档或提交代码。Issue 和 PR 都可以用中文或英文，交流时请遵守[社区行为规范](CODE_OF_CONDUCT.md)。

## 我想反馈问题

先[搜索已有 Issue](https://github.com/NeonSaya/Project-Ether/issues?q=is%3Aissue)，也看看已关闭的记录。如果有人报过同样的问题，请在原帖补充你的游戏版本、设备和复现步骤。新开 Issue 时，每帖只讨论一件事。

| 遇到的情况 | 最有帮助的信息 |
| --- | --- |
| [游戏错误](https://github.com/NeonSaya/Project-Ether/issues/new?template=bug_report.yml) | 从哪一步开始出错、预期和实际结果、能否再次复现 |
| [谱面兼容性](https://github.com/NeonSaya/Project-Ether/issues/new?template=beatmap_issue.yml) | 谱面链接或 ID、难度、时间点、Mod。例如「开 DT 后，跳过前奏，谱面时间 01:24.500 的字幕提前消失」 |
| [设备反馈](https://github.com/NeonSaya/Project-Ether/issues/new?template=device_feedback.yml) | 头显型号、独立运行还是 PC 串流、实际试过哪些功能。运行正常也欢迎反馈 |
| [功能建议](https://github.com/NeonSaya/Project-Ether/issues/new?template=feature_request.yml) | 你想完成什么、现在卡在哪里、改完后希望怎样操作 |

Issue 是公开的。只贴相关日志片段，遮掉用户名、个人路径和设备序列号。请用链接定位谱面，不要上传整包、原曲或无权分发的素材。涉及漏洞或凭据泄露，请按[安全说明](SECURITY.md)私下报告。

## 哪些改动要先讨论？

**可以直接提 PR**：错别字、翻译和文档修正，复现明确且不改变既有设计的小修复。认领 `good first issue` 或 `help wanted` 时，先在原帖留言，避免两个人同时开工。

**以下改动请先在 Issue 里讨论，和维护者确认范围后再动手：**

- 新增功能、玩法或 Mod，调整判定、计分、AutoPlay 或 Storyboard 的行为。
- 改版界面或舞台。涉及交互或观感时，先贴草图或前后对比图即可。
- 支持新平台、引入依赖、升级引擎、更改存档或曲库格式，以及大规模重构或性能优化。

已有相关讨论时，直接在原帖回复即可。

判断不准时，先说清楚玩家会看到什么变化。例如，修复切换语言后下拉菜单仍显示旧语言，可以直接提 PR；重新设计画质选项及各档效果，需要先讨论。

维护者根据项目方向、兼容性和长期维护成本决定是否合并，也可能要求缩小范围或关闭提案。认可一个方向不代表承诺合并或排期。你可以按[许可证](LICENSE)在自己的 Fork 中尝试其他设计。

## 从哪个分支开始？

| 改动 | 从此分支创建工作分支，PR 也指向它 | Unity 编辑器 |
| --- | --- | --- |
| 通用修复、功能、翻译和文档 | `dev` | `2022.3.22f1` |
| 仅 Unity 6 出现的问题或专属适配 | `unity6-beta` | `6000.0.67f1` |

`main` 用于稳定版本，由维护者合并。两版共用的改动只向 `dev` 提一次，在 PR 里注明对 Unity 6 的影响，维护者负责同步。无需安装两套 Unity。只改文档也不必启动编辑器。

1. [Fork 仓库](https://github.com/NeonSaya/Project-Ether/fork)，将 `YOUR-USERNAME` 换成你的 GitHub 用户名。下面以修复选歌试听为例，即使 Fork 里只有 `main`，也能从上游 `dev` 开始：

   ```bash
   git clone https://github.com/YOUR-USERNAME/Project-Ether.git
   cd Project-Ether
   git remote add upstream https://github.com/NeonSaya/Project-Ether.git
   git fetch upstream
   git switch --no-track -c fix/song-preview upstream/dev
   ```

2. 在 Unity Hub 中打开子目录 `ProjectEther/`。版本以**目标分支**的 `ProjectEther/ProjectSettings/ProjectVersion.txt` 为准。不要用 Unity 6 打开 `dev` 并保存升级结果。
3. 从 `Assets/Scenes/MainMenuScene.unity` 进入 Play Mode。按 [README](README.md) 准备一张有权使用的 osu! Standard 谱面，先确认改动前的表现。没有头显时可以使用 XR Device Simulator，注明模拟范围即可。
4. 一个 PR 只解决一个问题。分支名用 `fix/…`、`feat/…`、`docs/…` 等，提交标题用简短的英文 Conventional Commits，例如 `fix: stop stale previews after changing songs`。
5. 检查 `git status --short`，只暂存相关文件。用 `git diff --cached` 和 `git diff --cached --check` 复核后提交，再用 `git push -u origin fix/song-preview` 推到自己的 Fork。开 PR 时手动检查 **base**，不要沿用默认的 `main`。

## 工程与设计约定

- **保护谱面原作。** 不改写玩家的原始谱面和媒体。保留 Storyboard 的图层顺序、触发和黑场。对照上游时注明是 osu!stable 还是 osu!lazer，并说明 Ether 原有的设计差异。
- **先保证能舒服地读谱。** 普通游玩和 AutoPlay 共用舞台。保持视点稳定、双眼一致，避免频闪和遮挡。灯光跟随音乐，给中央读谱区留白。PC 保留完整演出，一体机沿用四档画质。性能优化若要牺牲画质，请先说明取舍并征得同意。
- **沿用项目写法。** 标识符用英文，项目自有代码的注释用简体中文。遵循 [.editorconfig](.editorconfig)，只对改动的自有 C# 文件运行 `csharpier check`。界面文案接入 `LocalizationManager`，同步中、英、日三语。播放期间复用对象，检查 GC Alloc，及时释放原生缓冲和渲染资源。
- **保留 Unity 引用。** 新增或移动资源时一并提交 `.meta`，移动时保留 GUID。别顺手重排目录、全库格式化，或删除标明封存、保留、学习参照的内容。
- **先确认配置改动。** 未经讨论不要改 `ProjectSettings/`、包清单与锁文件、XR、输入、渲染管线、版本号或第三方插件。不要提交无关的场景重写、TMP 字体图集、AudioLink 材质变化。
- **本机文件留在本机。** 不提交 `Library/`、`Temp/`、`Logs/`、`obj/`、`UserSettings/`、个人工具配置、曲库、存档、构建产物、签名文件、密码或令牌。尤其要检查 Unity 自动改写的 `ProjectSettings.asset`。

## PR 里怎么说明验证结果？

说明改动原因，附上相关 Issue（如有）。仓库不包含维护者的本地测试集，请写出别人能照着做的验证步骤、实际结果和还没测到的部分。只需填写与本次改动有关的内容。

| 改动 | 请提供 |
| --- | --- |
| 文档 | 链接检查结果；涉及双语文档时同步对应内容 |
| UI、翻译 | 运行截图，检查切换语言后的缺字、截断和交互 |
| 游戏逻辑、谱面与计分 | 修复前后的复现结果、相关难度、Mod 和时间点，至少一个相邻边界或正常用例 |
| 舞台与特效 | 同曲、同时间、同视点的前后对照，注明画质与媒体设置 |
| 性能 | 同设备、同场景、同设置下的前后数据及测量方法，例如帧时间和 GC Alloc |
| VR 输入、平台适配 | 设备、运行时、输入方式及测试结果，区分编辑器模拟、独立构建和头显实测 |

改动运行逻辑后，请检查 Unity Console。如果有关键步骤暂时无法验证，先开 Draft PR，写明原因和需要的帮助。未执行或超时的测试不能算通过，编辑器模拟也不能算真机实测。

## 署名、许可与 AI 辅助

你保留原创贡献的著作权。提交前请确认你有权按 [GPL-3.0](LICENSE) 提供所贡献的代码。第三方代码和资产另附来源、版本、许可及再分发依据，保留原有版权声明。能下载的模型、皮肤、字体和音乐不一定能随项目再分发。

允许 AI 辅助开发和翻译。如果主要代码或素材由 AI 生成，请在 PR 里说明涉及哪些部分、你亲自检查了什么。提交者负责解释实现、核实来源和验证结果。不要批量提交未经审查的内容，也不要编造测试数据或引用。
