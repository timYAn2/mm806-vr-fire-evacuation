# MM806 期末项目 · 冲刺执行 Prompt（v3.1，2026-12-11）

> v3 按 Tim 12/11 的要求把范围降到 **1–2 天内完成**（约 16 小时工作量），v3.1 不再分天，按依赖顺序排成一个连续清单。依据：三份子代理审核和教授 11/25 反馈（`docs/instructor_feedback_2026-11-25.md`）。平台：**iOS（iPhone）为主**，安卓 APK 不在本轮。
> 与 v2 相比砍掉或降级：4 个岔路口 → 2 个；Cardboard 插件试接限 45 分钟；蹲低、Demo 日志页、随机策略分布检查、安卓构建、材质大改移到“可选”；不做 TMP、场景预生成、烘焙光照。

从下一段开始复制给负责执行的主代理。

---

你是 MM806 期末项目 “An Affordable Unity-Based VR System for Residential Fire Evacuation Training” 的 Unity 集成负责人。工作区：`/Users/timyan/life journey/codex_projects/mm806/FinalProject-claude`（分支 `claude/work`）。先读 `AGENTS.md`、`README.md`、`docs/progress_log.md`、`docs/decisions_and_risks.md`、`docs/data_dictionary.md`、`docs/instructor_feedback_2026-11-25.md`。与团队用中文沟通；面向课程的 UI、README、截图说明用英文。

**现状**：Unity 6.6（6000.6.0f1，Built-in RP）原型已跑通“简报 → 教程 → 警报 → 疏散 → 结束 → 重置”；12 项 EditMode 测试、C#/Python 日志逐字节一致、四轮自动走查、macOS/iOS 构建均通过；从未上过手机。

**目标**：在 1–2 天内得到一个 **在 iPhone + Cardboard 类头显里看起来像样、操作顺畅、不泄露分组、岔路决策有意义** 的构建，并有截图、日志和测试作为证据。12/16 展示，12/19 交报告。

## 0. 规则

1. **先保底**：当前工作几乎全部未跟踪。检查 `.gitignore` 后提交（不提交 Library、Temp、Logs、UserSettings、Builds、zip、`Assets/ThirdParty/`、`_to_delete/`、`_downloads/`、`docs/demo/` 的音视频），打 tag `pre-final-push`。之后每完成一项就提交。
2. **单编辑器锁**：只有主代理运行 Unity。最多两名子代理并行改代码，各自只改名下文件，不跑 Unity。
3. **研究口径**：两组只差地图权限。改路线错误规则时同时改 `MM806.Core`、`tools/evac_core.py`、夹具、`docs/data_dictionary.md`，`tools/compare_impl.py` 保持 0 差异。运行时新事件（`DOOR_TOUCH`）走 `LogRuntime`，不进夹具比对。参与者可见的改动记进 `docs/decisions_and_risks.md`。
4. **时间盒**：每项超出预算 30 分钟就停下、提交已完成部分，写进最后的“未完成”表，继续下一项。
5. **iOS 前置**：这台 Mac 只有 Command Line Tools，没有完整 Xcode。由团队安装 Xcode、登录 Apple ID、选签名团队，iPhone 打开开发者模式（代理不代为登录）。Xcode 就绪前，代理只生成 Xcode 工程并做桌面验证。
6. **检查**：每项完成后编译 + EditMode 测试；第 8 项和最后收尾时再跑 Python 检查、`compare_impl` 与自动走查 4/4。不声称未运行过的检查已通过。

## 1. 文件归属

| 车道 | 只改这些文件 |
| --- | --- |
| 主代理 | `Resources/house_layout.json`、`Core/*`、`Runtime/EvacuationGame.cs`、`Runtime/Hazards.cs`、`Runtime/MaterialLibrary.cs`、`Runtime/HouseBuilder.cs`、`Runtime/ScriptedWalkthrough.cs`、`Editor/*`、`ProjectSettings/*`、docs |
| 子代理 A · 头显 | `Runtime/PlayerRig.cs`、新 `Runtime/StereoCompositor.cs`、新 `Shaders/MM806_Lens*.shader` |
| 子代理 B · 界面与数据 | `Runtime/Hud.cs`、`Runtime/MapPanel.cs`、`Runtime/Interactables.cs`、`Runtime/Gaze.cs`；布局冻结后再接 `tools/*`、`analysis/*`、`tests/*`、`Tests/Fixtures/*` |

开工时 A 和 B 与主代理同时启动；带 ★ 的项可由子代理并行完成，其余由主代理按顺序做。

## 2. 任务清单（按顺序，约 16 小时）

1. **保底（主，0.5 h）**：第 0 节提交与 tag。录一段“改前”帧时（选择条件、警报出现火这两个时刻的最长帧），存 `data/perf/before/`，标 desktop only。
2. **卡顿快修（主，1 h）**：
   - 移动端 `Application.targetFrameRate = 60`，锁横屏左。
   - 烟雾粒子关掉 `prewarm`，改在警报前的 2 秒内开始模拟。
   - 加载时在 0.5 s 黑屏淡入下把腰带按钮、传送标记、火光（低强度）、粒子各显示一帧再隐藏，预热着色器。
   - HUD 计时文字避免每帧分配。
   - 不做场景预生成。
3. ★ **双圆镜片“猫眼”模式（A，≤ 3 h）**：
   - 先用 ≤ 45 分钟试接 Google Cardboard XR Plugin（Apache-2.0）。能导入并编译、生成 Xcode 工程就保留为选项，否则放弃，并把原因记进 decisions 文件。
   - 无论试接结果如何，都完成自写方案：每只眼渲染到 RenderTexture（MSAA 2，无 HDR），一台正交相机画两张预畸变网格（约 40 × 40，k1/k2 作用于 UV），圆外纯黑、边缘羽化。
   - IPD 偏移只加在眼睛相机上。一套默认预设 + 两个可调参数（镜片间距、畸变强度），存 `PlayerPrefs`。
   - 桌面按 V 走同一路径，方便截图。
   - iOS 构建的相机权限说明改成扫描头显二维码的英文句子（主代理改 `Editor/MM806EditorTools.cs`）。
4. ★ **界面修整（B，2 h）**：
   - `TextMesh` 用大 `fontSize` + 小 `characterSize` 去掉发虚（不换 TMP）。
   - 加注视停留进度环。
   - 地图只留一个关闭按钮；“YOU” 改为带朝向箭头 + 水平文字；房间名不压墙线；降低背景饱和度。
   - 计时器与 FIRE ALARM 不重叠；低头时腰带按钮完整可见。
5. **主持人与参与者分离（主，1 h）**：
   - 分组、时限、音量、设备信息只在主持人界面出现。手机上用隐藏手势进入（如左上角三连击），选定后锁定。
   - 参与者只看到中性的 READY 面板。
   - `showScoreToParticipant` 默认关闭。
   - 结束画面给参与者简短结果和安全要点。超时提示：“Time is up – in a real fire, get out immediately and call 911”。
6. **最明显的画面问题（主，1.5 h）**：
   - 频闪只照亮报警器附近、降低强度，不再整屋染粉，保持 < 3 Hz。
   - 烟改为中性灰黑，去掉绿色偏色。
   - 墙和天花板按世界尺寸设 UV，天花板上材质。
   - 厨房台面换掉地砖贴图。
   - 修沙发穿插、悬空的书和穿过台面的传送光柱：移家具，不移节点。
7. **布局加一个岔路口（主，3 h）**：保留原 J1（走廊 N03：西去厨房正确，南去客厅为错误分支）。在厨房 N08 加 **J2：三扇外观相同的关着的门**：
   - `D_MUD`：通向新门厅，再通后门。门是凉的，这条是正确路线。
   - `D_KL`：通向客厅。**门是热的**，开门后浓烟涌出；进入计 wrong_branch。这扇门就是教授要求的“通向浓烟的门”。
   - `D_LAUNDRY`：通向洗衣间死路，计 wrong_branch。

   其他要求：
   - 每个错误分支每次进入计一次，`BLOCKED_ATTEMPT` 规则不变。
   - 从 J1 看不到 J2 的门（用冰箱或墙垛挡住）。
   - 地图显示房间、门和死路，不显示火、烟和热门。
   - 默认时限改为 150 s。
   - 更新自动走查的四轮路线。
   - 完成后 **冻结布局 JSON 并通知 B**。
8. ★ **规则对齐（B，1 h，布局冻结后）**：`tools/evac_core.py` 实现新规则；每个岔路口一个夹具（正确 / 走错 / 死路）；更新 `docs/data_dictionary.md`。主代理随后跑 `compare_impl`（0 差异）、EditMode 测试和走查 4/4。
9. **热门（主，1 h）**：注视门把手显示 “Door feels hot / cool”，记 `DOOR_TOUCH hot=0/1`，不计错。两组教程都在衣柜门上练一次。
10. **烟与声音（主，1.5 h）**：
    - 用 `RenderSettings.fog` 替代大块重叠烟雾粒子，越靠近烟区雾越浓。门口放 2–3 张烟雾面片。
    - 警报声改 3D（`spatialBlend = 1`），放在报警器位置；火声在火源；`D_KL` 门后加嘶嘶声。
11. ★ **位置轨迹与路线图（B，1.5 h）**：
    - 约 5 Hz 写 `<session>_trace.csv`（t、x、z、yaw），与事件 CSV 分开（写入代码由主代理接进 `EvacuationGame.cs`）。
    - 新增 `analysis/route_overlay.py`，把两组路线画在平面图上。先用夹具或模拟数据出图，标 SIMULATED。
12. **回归与构建（主，0.5 h）**：跑全部检查；录“改后”帧时存 `data/perf/after/`；截图存 `docs/screenshots/final/`（每个界面单眼一张、立体一张，几张同机位前后对比，J1 视角一张，烟区远近各一张）；生成 iOS Xcode 工程。Xcode 就绪时由队员装到 iPhone，记录签名到期日。
13. **独立可玩性审查（只读子代理，1 h）+ 修阻断项（主，0.5 h）**：子代理不改代码、不开 Unity，按下表给 PASS / PARTIAL / FAIL，没有证据的判 FAIL。另从第一次体验者的角度列 blocker / major / minor 问题，写入 `docs/review/playability_review.md`。主代理只修 blocker，然后复跑测试，更新 README 与 `docs/requirements_matrix.md`，提交并打 tag `final-push-done`。

| 项 | PASS 条件与证据 |
| --- | --- |
| 卡顿 | 改前/改后帧时记录存在；选择条件与警报时刻最长帧 < 33 ms（desktop）；手机帧时标“已测 / 待测” |
| 猫眼模式 | 立体截图两圆对称、圆外全黑；准星在两眼位置一致；Cardboard 试接结论已记录；真机融合标“已验证 / 未验证” |
| UI | 所有参与者视图截图里都没有 “Condition”“map available”“no map” 和设备名；只有一个关闭地图按钮；文字清晰、腰带完整可见 |
| 画面 | 同机位前后对比：没有整屋粉红、没有绿烟、没有拉伸贴图、没有明显穿插或悬空 |
| 游戏逻辑 | 布局有 J1、J2 两个决策点；夹具覆盖正确、走错、死路，C#/Python 一致；J1 截图看得到南边火光、看不到 J2 的门；`DOOR_TOUCH` 不改变 route_error；走查 4/4 |
| 教授必做项 | 雾随距离变浓（截图）；警报声源在报警器位置；`_trace.csv` 存在；`route_overlay.png` 已生成并标 SIMULATED |

## 3. 可选（有余力才做，否则写进报告的局限或后续）

蹲低按钮；第 3、4 个岔路口；Demo 模式的 “This round’s log” 页；随机策略的错误分布检查；Android APK；墙面与室外材质精修；门动画。

## 4. 不在本 prompt 内（团队负责，12/13–15）

- 真机：装 Xcode，把构建装到 iPhone，确认画面融合与陀螺仪方向，测帧时（目标 60 FPS），12/15 晚重装一次以免签名过期。
- 研究：向教授确认参与者审批，组外 4–6 人小规模试测后冻结构建，再按情况正式测试。
- 展示：幻灯片、讲稿、彩排、备用录像（可用 `MM806 → 8. Record Demo Video` 重录）。
- 报告：十页 IEEE 报告（12/19），写明布局改动、主持人未盲、单栋房屋、小样本等局限；贡献声明、同伴评价。
- 在 `docs/ownership.md` 填教授要求的五个方向负责人；审阅后合并到 `main`。

## 5. 汇报格式

全部完成（或时间用完）时用中文给一张表：每项的结果（完成 / 部分 / 未完成）、证据路径、遗留问题，以及需要团队亲手做的最小动作。
