# MM806 期末项目 · 最终打磨执行 Prompt（v4，2026-12-11）

> 在 v3.1（tag `final-push-done`）和两轮可玩性审查（`docs/review/playability_review.md`、`playability_rereview.md`）的基础上写成。Tim 12/11 要求：画面层次更丰富、动效更流畅、模型细节更好、光影接近真实世界；上网找细节更高的素材，更好的就替换；**原有功能和研究规则不变**；房屋周边多布置一些；从“一个真人在火灾里会遇到什么”的角度增加真实感。
> 时间：12/16 展示，按 **约 21 小时（两个满工作日）** 工作量设计；必做 13 项，其余放“可选”。平台仍是 **iOS 为主**，Built-in RP 不换管线。

从下一段开始复制给负责执行的主代理。

---

你是 MM806 期末项目 “An Affordable Unity-Based VR System for Residential Fire Evacuation Training” 的 Unity 集成负责人。工作区：`/Users/timyan/life journey/codex_projects/mm806/FinalProject-claude`（分支 `claude/work`）。开始前先读以下文件：
- `AGENTS.md`、`README.md`
- `docs/progress_log.md`、`docs/decisions_and_risks.md`（D14–D26）、`docs/data_dictionary.md`
- `docs/instructor_feedback_2026-11-25.md`
- `docs/review/playability_rereview.md`

和团队用中文沟通；面向课程的 UI、README、截图说明、报告图用英文。

**现状**：
- 场景：Unity 6.6（6000.6.0f1，Built-in RP），整座房子在运行时由 `Resources/house_layout.json` 构建。两个岔路口（走廊 J1、厨房 J2：门厅后门正确、通客厅的热门、洗衣间死路），默认时限 150 s。
- 画面效果：距离雾加烟雾贴片；凝视摸门；三个立体声烟感器；双圆镜片立体模式；主持人与参与者分离；5 Hz 位置轨迹。
- 已通过的检查：EditMode 14/14、Python 8/8、夹具 7/7、C#/Python 0 差异、自动走查 4/4、`tools/sightline_check.py` 全部门边可见。iOS Xcode 工程可以导出。
- 未做的：从未上过真机。画面仍是“方盒子 + 少量 CC0 模型 + 1K 贴图”，缺少层次和真实光影。

**目标**：在不改研究规则的前提下，让一个第一次戴上头显的人觉得“这是一栋真房子，真的着火了”。同时守住 iPhone 立体 60 fps 的预算，并留下前后对比截图和性能证据。

## 0. 规则（不可违反）

1. **功能和规则冻结**：节点图、门、阻塞边、`zones`、`decision_nodes`、路线错误规则、日志格式、夹具都不改。只能改两样：节点和门的**坐标**（改了必须重跑 `tools/sightline_check.py`），以及**纯视觉**的东西。新增事件一律走 `session.LogRuntime(...)`，不进夹具比对，并写进 `docs/data_dictionary.md`。两组只差地图权限，所有新增的视觉和声音线索两组完全相同。
2. **先保底**：开工前确认 `git status` 干净，打 tag `pre-polish-v4`。每完成一项提交一次。
3. **单编辑器锁**：只有主代理运行 Unity。最多两名子代理并行，各改各自名下的文件（见第 1 节），不跑 Unity。
4. **性能预算**（以 iPhone 12 级设备、双眼立体为准）：
   - 每眼绘制调用 ≤ 150，三角形 ≤ 250k
   - 实时阴影灯 ≤ 1 盏
   - 贴图最大 2K，iOS 用 ASTC 6×6
   - 粒子总数 ≤ 400；不用全屏后处理 pass
   - 每加一类效果，就在 `docs/perf_budget.md` 记一行“加了什么 / 估算开销 / 关掉的开关”
   - 每个重效果都要有 `QualityTier`（High / Low）开关，Low 档在主持人面板可切换
5. **素材许可**：只用 CC0，或允许再分发并已记录署名的素材。来源、许可、用途写进 `Assets/ThirdParty/LICENSES.md`。下载走 `Editor/OpenAssetImporter.cs`（扩展它的下载清单），不手动拖文件。下载的大文件不进 git（检查 `.gitignore`）。
6. **时间盒**：任何一项超出预算 30 分钟就停下，提交已完成的部分，记进最后的“未完成”表。
7. **证据**：只说跑过的检查。每一项完成后编译并跑 EditMode；第 7、12 项后跑全套回归。全套回归包括：
   - EditMode
   - `tools/run_fixtures.py`、`BatchSetupAndRunFixtures`、`compare_impl` 0 差异
   - `python -m unittest`
   - `tools/sightline_check.py`
   - `BatchWalkthrough` 4/4

## 1. 文件归属

| 车道 | 只改这些文件 |
| --- | --- |
| 主代理 | `house_layout.json`（仅坐标）、`EvacuationGame.cs`、`Hazards.cs`、`MaterialLibrary.cs`、`ScriptedWalkthrough.cs`、`Editor/*`、`ProjectSettings/*`、docs |
| 子代理 V · 房屋与环境 | `HouseBuilder.cs`、新 `Runtime/HouseDetail.cs`、新 `Runtime/Exterior.cs`、`Editor/OpenAssetImporter.cs` 的下载清单 |
| 子代理 F · 动效与 UI | `Interactables.cs`、`Gaze.cs`、`Hud.cs`、`MapPanel.cs`、`PlayerRig.cs`、新 `Runtime/Tween.cs`、`Shaders/MM806_LensComposite.shader` |

## 2. 必做清单（按依赖顺序）

### 1★ 前后对比基线（0.5 h，主代理）
- 打 tag，用当前版本跑一次走查，截图复制到 `docs/screenshots/before_v4/`。
- 从同样的 12 个固定机位再各拍一张：卧室、J1、J2、客厅火、热门、门厅、后门外、集合点、地图、立体、超时页、主持人面板。
- 新增 `ScriptedWalkthrough.CameraTour()`，把这 12 个机位写成固定坐标和朝向，之后每次都用同一组机位，方便前后对比。

### 2★ 素材升级（2.5 h，子代理 V；主代理负责下载和导入）
- **贴图**：ambientCG 现用的 8 套全部换成 **2K** 版本，并加上 Roughness 和 AO 贴图。在 `MaterialLibrary` 里把 Roughness 转成 Standard 的 smoothness（写进 albedo 的 alpha 或 metallic 的 alpha）。另外补这些贴图：
  - 门：木纹 `Wood049`/`Wood066` 一类
  - 踢脚线和门框：漆面木
  - 厨房台面：石材
  - 地毯：织物
  - 外墙：壁板或砖，二选一
  - 屋顶：沥青瓦
  - 人行道：混凝土
  - 车道：沥青
  - 草地：2K
- **模型**：用 Poly Haven（CC0，可以直接用 API `https://api.polyhaven.com/assets?t=models` 查）替换或补充以下物件。下载 1K 或 2K 的 FBX/glTF；替换前后在同一机位截图，**变好了才换**。
  - 室内：`sofa_03`、`television_02`、`modern_ceiling_lamp_01`、`wall_clock`、`hanging_picture_frame_01..03`、`fancy_picture_frame_01`、`throw_pillows_01`、`side_table_01`、`book_encyclopedia_set_01`、`decorative_book_set_01`、`potted_plant_01/04`、`ceramic_vase_*`、`vintage_electric_kettle`、`wooden_cutting_board`、`tea_set_01`、`wicker_basket_01`、`plastic_broom`、`steel_frame_shelves_01`（洗衣间）、`rubber_boots`（门厅门旁的线索，替换现在的方块靴子）、`trashbag`
  - 室外：`street_lamp_01`、`shrub_01..04`、`tree_small_02`、`pine_tree_01`、`fir_sapling`、`planter_box_01/03`、`outdoor_table_chair_set_01`、`garden_hose_wall_mounted_01`、`watering_can_metal_01`、`exterior_aircon_unit`、`power_box_01`、`metal_trash_can`、`security_light`、`covered_car`（车道）、`modular_chainlink_fence` 或木栅栏
- **Poly Haven 没有的**：冰箱、洗衣机、烘干机、室内门。冰箱和洗衣机先看 Kenney Furniture Kit（项目里已有）；不比现有方块好，就用代码做“带圆角、把手、面板缝”的程序化外观。门由第 3 项程序化做。
- **火和烟**：评估 Unity Labs 2016 年公开的 CC0 VFX 序列帧（flames、wispy smoke、fireball）。官方博客是 `https://unity.com/blog/engine-platform/free-vfx-image-sequences-flipbooks`，下载前确认许可。挑 1 张火焰 8×8 flipbook、1 张烟 8×8 flipbook，压到 2K，替换程序化火焰和烟的贴图（粒子 Texture Sheet Animation）。不合适就保留程序化贴图，并写明原因。
- **天空和环境光**：Poly Haven 的 HDRI，选傍晚或夜间住宅街景，1K 即可。用作天空盒，环境光改为 `AmbientMode.Skybox`，运行时用一个反射探针 `RenderProbe()` 渲染一次，给室内金属和玻璃提供反射。
- 每加一个素材都写进 `LICENSES.md`。总下载量 ≤ 400 MB。

### 3★ 房屋细节与层次感（3 h，子代理 V）
房子仍然在运行时搭建，但要做出前景、中景、背景三层：
- **建筑构件**：
  - 所有门洞加门框（6 cm 凸出）。
  - 门扇程序化做成“四块凹凸面板”：一个 box 加 4 个薄 inset，再加铰链和真实门把手（球形或杆式）。
  - 墙脚踢脚线（10 cm），天花角线，窗户（窗框、两块玻璃、窗台；玻璃用半透明加反射）。
  - 每个房间一个吸顶灯具模型，门边墙上一个开关和插座面板。
  - 厨房有吊柜、水槽和水龙头；浴室有浴缸、镜子、毛巾架。
- **软装和杂物**：
  - 每个房间 3–6 件小物（书、杯子、相框、靠垫、地毯、挂画、时钟、遥控器），让墙和地面不再空白。
  - 客厅地毯；卧室床头柜上放台灯，床上放被子和枕头。
  - 走廊挂一幅画、放一个鞋柜；门厅挂外套（换成模型或更像的布片）、放雨靴，墙上挂钥匙挂钩。
- **假环境光遮蔽**：
  - 家具底下放柔和的暗色接触阴影贴片（一张径向渐变贴图，无光照，乘法混合）。
  - 墙角和墙脚做一条渐暗的顶点色或贴片。
  - 这样能明显增加“东西是放在地上的”的感觉，而且几乎不花性能。
- **合批**：搭完房子后，对所有静态物体调用 `StaticBatchingUtility.Combine(houseRoot)`；材质打开 GPU Instancing。记录合批前后的绘制调用数。
- 每加一件东西都要确认：不挡任何节点之间的视线（跑 `tools/sightline_check.py` 前先把新家具的包围盒加进它的列表），不挡 J1 → J2 的遮挡规则（D15）。

### 4★ 房屋周边（2 h，子代理 V，新文件 `Exterior.cs`）
- **房子外观**：屋顶（坡屋顶加瓦）、外墙壁板、门廊和台阶、门牌号、信箱、门灯、后门小平台、车道上停一辆盖布的车。
- **街道**：人行道和路缘石、两盏路灯（亮灯）、消防栓（已有）、一侧邻居房子的简化外观（远景低模加窗户发光）、栅栏、树和灌木、垃圾桶。
- **集合点**：在街对面或邻居车道上，放一个明确的集合点标志，加一个邻居人影（静态剪影即可）向你挥手，地面一圈指示。
- **远景**：天空盒，加远处的房屋剪影带（一圈低模或贴图），避免看到世界边缘。
- **时间**：傍晚或夜间（住宅火灾多发生在夜间）。室内灯亮，室外靠路灯和 HDRI。夜间下要确认集合点和后门在雾里仍然可读。

### 5★ 真实光影（2.5 h，主代理）
- **光源**：每个房间一盏吸顶灯，用暖白色 2700–3000 K 的点光，不投阴影，灯罩发光材质。只给火焰光一盏点光投软阴影（全场唯一实时阴影）。窗外的月光或路灯用一盏不投影的平行光，偏冷蓝色。
- **火焰光**：用 Perlin 噪声驱动强度和颜色闪烁（1.5–3 Hz，幅度 ±25%）。热门门缝下面放一条橙色发光条，并在门下地面投一片橙光（点光或贴片）。
- **颜色**：线性颜色空间（确认 `PlayerSettings.colorSpace`）。在 `MM806_LensComposite.shader` 里加一段很便宜的 ACES 近似色调映射、轻微对比度和暖色调，以及**仅单眼视图（mono）下**的暗角；这几项在单眼和立体模式下都生效，这样不用加任何后处理 pass。立体模式本身已有圆形边缘，所以不加暗角。
- **假泛光**：火焰、灯泡、门缝的发光处，各加一张朝向镜头、加法混合的光晕贴片。
- **曝光**：烟越浓，整体越暗越灰（雾颜色随时间从浅灰变成深灰带暖色）。
- 前后对比：同一机位截图对比，必须看得出明暗层次（亮部、中间调、暗部都有）。

### 6★ 火灾真实感：一个真人会遇到什么（2.5 h，主代理）
所有新增都是两组相同的视听线索，不改规则：
- **烟层**：烟先聚在天花板，形成一层随时间往下压的灰黑色层（一张半透明的水平大面片，从 2.5 m 慢慢降到 1.6 m，靠近火的房间降得更快）。站着的视线高度会逐渐进入烟层。这是“蹲低”的物理依据（见第 7 项）。
- **烟感器声音**：改成真实的 T3 模式：响 0.5 s、停 0.5 s，连响三次，停 1.5 s，循环；约 3.1 kHz，程序化合成。关上的门后面的声音做低通处理（用 `AudioLowPassFilter` 按门开合插值），让人能“听出火在哪边”。
- **火**：持续的噼啪声，偶尔有玻璃爆裂和东西掉落的音效（程序化或 CC0）。离火越近声音越大，画面越偏暖。
- **身体反馈**：在烟里时有轻咳和喘息的音效（每 4–8 s 一次）。剩余时间少于 30 s 时，心跳声渐强。这些只是氛围，不提示路线。
- **灯光变化**：警报后 60 s，或者烟到达某个房间时，那个房间的灯闪两下后熄灭（模拟停电），只剩火光、路灯和发光的出口方向，增加紧张感。熄灯前后都必须确认地图和标记仍然可读。
- **门**：开门时门缝先涌出一股烟，并伴随一声闷响。参与者离开房间时随手关门的话，那个房间的烟会少一些（这是一条真实的安全知识），记一条 `DOOR_CLOSED_BEHIND` 运行时事件，**不计分**。
- **到达集合点**：远处由远到近的消防车警笛声（多普勒感用音高变化模拟），远处闪红蓝光，邻居剪影挥手。结束页加一句 “Call 911 from outside.”。
- 安全性：频闪 < 3 Hz，闪光面积小；任何地方都不能出现全屏强闪；音量由主持人面板统一控制。

### 7★ 蹲低（Stay Low）（1 h，主代理 + 子代理 F）
- 教授点名要的功能。在 HUD 底部加一个 “STAY LOW” 注视按钮（桌面用 L 键）。按下后，相机在 0.3 s 内平滑降到 0.9 m 视高。在烟层下面，雾密度乘以 0.4，能见度明显变好。再按一次站起来。
- 记 `STAY_LOW` 运行时事件，写明 on/off 和时间，不计分。教程里加一步“try staying low”（两组都有）。
- 蹲低时传送标记、门和按钮都要能正常注视（检查射线和 UI 高度）。

### 8★ 动效流畅（2 h，子代理 F，新文件 `Tween.cs`）
- **通用补间**：新建 `Tween.cs`，写一个没有分配的小型补间工具（EaseOutCubic、EaseInOutSine）。
- **移动**：传送改成 0.25 s 的缓动平移，移动时加一圈立体安全的隧道暗角（减少晕动），并在主持人面板提供“瞬移 / 平滑”开关，默认平滑。按 VR 舒适度惯例：移动中不旋转，速度曲线先快后慢。
- **门**：开关门做 0.6 s 的缓动，配合嘎吱声或闭合声；热门开门时先卡一下再弹开（0.15 s 停顿）。
- **UI**：面板出现时用 0.2 s 的淡入加 0.95 → 1 缩放；吐司提示淡入淡出；地图从腰带位置滑上来；注视环用平滑插值；传送标记有轻微的呼吸脉动（1 Hz），被凝视时放大 10%。
- **镜头**：被火阻挡时轻微的头部后退和红色边缘闪一下（不晃屏）；进入浓烟时视野边缘渐暗 0.5 s。
- **帧时**：所有动画用 `Time.unscaledDeltaTime`，不能每帧分配内存。用 Profiler 的 GC Alloc 列验证，每帧应为 0 B。

### 9★ 遗留问题收尾（1 h，主代理）
- **镜片校准（B2 剩余部分）**：主持人面板加入“lens spacing − / +”和“distortion − / +”按钮，在手机上可以调，存进 PlayerPrefs。
- **M3**：用本轮新增的 `_startup_frames.csv` 检查“点 START 那一刻”的帧时。如果仍有大于 50 ms 的帧，就用 Profiler 找出原因（着色器、实例化、音频合成），然后修复或做预热。
- **N3（复审报告）**：客厅热门 D_KL 的门板在打开状态下被持续凝视 3 s 会被重新关上，确认这是想要的行为，并写进 decisions。
- 第二轮复审里剩下的次要问题：教程地图重叠、过时的提示。

### 10★ 回归与性能（1.5 h，主代理）
- 全套回归，见第 0.7 节。
- 用第 1 项的机位重拍，存到 `docs/screenshots/after_v4/`。生成一张前后对比拼图 `docs/screenshots/before_after_v4.png`，12 对，并在每张图上标出机位名。
- 记录桌面帧时，用 `analysis/perf_compare.py`，加上 startup 文件；记录合批前后的绘制调用数、三角形数、贴图内存（Unity Profiler 或 `UnityStats`）。写进 `docs/perf_budget.md`，并标注为 desktop-only。
- iOS 工程导出（Builds/iOS），macOS 构建。

### 11★ 独立审查（1 h，子代理，只读）
派两名只读子代理，各自写报告，不改代码：
- **视觉审查**：读 before 和 after 截图，按“层次感、材质细节、光影真实度、周边环境、火灾真实感、动效（看代码和视频）”逐项打 PASS / PARTIAL / FAIL，指出最弱的 3 个画面。
- **可玩性与规则审查**：确认规则没被改动（diff `Core/`、夹具、`tools/evac_core.py` 应为零），新线索两组相同，蹲低和熄灯不让游戏变得不公平，60 fps 预算的风险点。
报告写到 `docs/review/v4_visual_review.md` 和 `docs/review/v4_playability_review.md`。

### 12★ 修复阻塞问题，再回归（1 h，主代理）
修掉两份报告里的阻塞项，再跑一次全套回归，然后提交。

### 13★ 文档和交接（0.5 h，主代理）
- 更新 `README.md`（控制方式加入蹲低和平滑移动开关）、`docs/decisions_and_risks.md`（D27 起）、`docs/data_dictionary.md`（`STAY_LOW`、`DOOR_CLOSED_BEHIND`）、`docs/progress_log.md`、`Assets/ThirdParty/LICENSES.md`。
- 打 tag `polish-v4-done`。
- 用中文给 Tim 一份结果表：每一项的 PASS / PARTIAL、证据路径、未完成表、团队必须亲自做的事。

## 3. 验收标准

| 方面 | 通过标准 | 证据 |
| --- | --- | --- |
| 层次感 | 12 个机位里每张都能看出前景、中景、背景，墙面和地面不再大片空白 | `before_after_v4.png` + 视觉审查 |
| 模型细节 | 门、窗、踢脚线、灯具、软装齐全；靴子、外套用真实模型或明显像样 | 截图 |
| 光影 | 有暖色室内光、冷色室外光、闪烁火光、唯一的软阴影、门缝橙光，亮部和暗部都有 | 截图 |
| 周边 | 屋顶、门廊、车道、路灯、邻居房、集合点、远景剪影，看不到世界边缘 | 截图 |
| 火灾真实感 | 烟层下压、T3 警报、门后低通、停电、开门涌烟、消防车警笛 | 代码 + 走查日志 + 视频 |
| 动效 | 平滑传送（可切换）、门和 UI 动画、每帧 0 B GC | Profiler 截图或日志 |
| 规则不变 | `Core/`、夹具、`evac_core.py` 零 diff，`compare_impl` 0 差异，走查 4/4 | 回归输出 |
| 性能 | 桌面 P95 ≤ 8 ms；绘制调用和三角形在预算内；真机待测 | `docs/perf_budget.md` |

## 4. 可选（必做全部完成后再做）
- 浴室和卧室窗外加窗帘，并随风轻微摆动（顶点动画）。
- 热空气扭曲：靠近火的地方，用一张细小的折射贴片做扰动（只在 High 档开）。
- 墙面和天花板被熏黑：火灾房间的墙上加一张随时间变深的烟熏贴花。
- 赛后回放：Demo 模式在结束页用位置轨迹画出俯视路线回放。
- 字幕：给声音加 `[smoke alarm]`、`[fire crackling]` 字幕（可访问性）。
- 第二场景变体（厨房起火），只作展示，不进研究。
- 安卓 APK 备份。

## 5. 只能团队做的事
- 安装完整 Xcode，登录 Apple ID，选签名团队；iPhone 打开开发者模式。12/15 重新安装一次，因为免费签名 7 天后过期。
- 戴上头显实测：双眼融合、镜片参数、60 fps、晕动感、夜间场景的可读性、声音方向。
- 伦理审批、小规模试测、五个角色分工（`docs/ownership.md`）。
- 演示视频录制（真机录屏加旁白）。
