# 课程要求 — 当前证据 — 缺口（2026-11-22）

来源标记：**[官网]** = Fall 2026 课程网站 Course Project / Project Timeline / Course Schedule / Course Policies（2026-11-22 读取）；
**[Proposal]** = 原 proposal 的设计目标（PDF 本轮无法读取，下列 proposal 项暂据执行 prompt 转述，待与 PDF 原文核对）；
**[团队]** = 团队自定的验收标准。官网与教师最新通知优先。

## A. 官网明确要求

| # | 要求 | 来源 | 对应产物 | 验收方法 | 当前证据 | 状态 / 缺口 |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 小组项目占总评 50%，覆盖 proposal、implementation、demo、final report；内部权重未给出 | [官网] Course Project | 全部 | — | — | 内部权重未知，向教师确认 |
| 2 | 有原创贡献、应用课程概念的 VR/AR 应用 | [官网] | `UnityProject/` | 真机完成一次疏散 | Unity 6.6 编译通过；编辑器内自动走查 4 轮通过；macOS 与 iOS 构建成功 | **缺口**：手机/头显实机运行 |
| 3 | Initial proposal（11/2）：题目、成员姓名/学号/角色、目标与理由、设备与数据清单 | [官网] Timeline | 已提交稿 | 对照原稿 | 本轮未能访问 | 待团队提供原稿与提交记录 |
| 4 | Full proposal（11/15）：2–3 页描述、架构图、实现计划、含负责人和里程碑的时间线、资源、风险及对策、评价指标 | [官网] | proposal PDF | 逐项核对 | PDF 位于 `~/Downloads`，本会话无权限读取 | **待授权或复制到项目文件夹** |
| 5 | 开发阶段：实现、迭代测试、regular check-ins | [官网] Phase 2 | `docs/progress_log.md` | 每个里程碑一条记录 | 已建立第 1 条记录 | 进行中 |
| 6 | 评价阶段：用户测试、性能分析、文档 | [官网] Phase 3 | `analysis/`、帧时 CSV | 真实会话数据 + 真机帧时 | 管线已用夹具和模拟数据走通 | **缺口**：真人测试、真机性能 |
| 7 | 期末展示与 demo：时间线写 12/13–19，课表 Finals 写 12/14–18 | [官网] | 幻灯片、现场 demo、备用录像 | 全流程彩排 | 未开始 | 按 12/13 准备；场次、时长待教师通知 |
| 8 | 约十页 IEEE 格式报告，12/19 截止 | [官网] | `report/` | 导出 PDF 逐页检查 | 未开始 | 参考文献是否计入十页待确认 |
| 9 | 同伴评价 | [官网] Phase 4 | 成员本人完成 | — | 不代做 | 权重与流程未说明 |
| 10 | 原创与署名；剽窃或未经授权的合作导致课程不及格 | [官网] Policies | README 资产与许可表 | 逐项核对 | 当前无第三方资产：几何由代码生成，警报与火声由代码合成，字体为 Unity 内置 | 满足（当前） |
| 11 | 保留备份；技术故障不作为迟交理由（全班受影响除外） | [官网] Policies | git 仓库 + 备份 | 每日提交 | git worktree 已存在；本会话的 Linux 环境无法执行 git 提交 | **需团队在 Mac 上提交** |
| 12 | 迟交每天扣 10%（写在 Assignments 下，是否适用项目不明），须事先安排 | [官网] Policies | — | — | — | 向教师确认 |
| 13 | 人体受试/伦理要求 | 官网未说明 | 同意书、问卷、执行清单 | 教师书面答复 | — | **团队向教师确认后才招募** |

## B. Proposal 设计目标（待与 PDF 核对）

| 目标 | 本项目中的落点 | 证据 | 状态 |
| --- | --- | --- | --- |
| 低成本手机头显、凝视交互 | 凝视 + 停留确认 / 按键确认；腰带式 MAP/EXIT 按钮 | `Runtime/Gaze.cs`、`Interactables.cs` | 代码完成，未上机 |
| 60 fps 工程目标（16.7 ms 帧预算） | 每帧帧时记录 + `analysis/perf_summary.py` | 编辑器：中位数 0.9 ms（非手机数据） | 待真机测量 |
| 倒计时 120 s 作为试测起点 | 布局默认 120 s，简报面板 ±15 s 可调 | `house_layout.json`、`EvacuationGame` | 完成 |
| 组间随机分配，约 20 名成人 | 区组随机分配表（24 行，种子 806）+ 主持稿、问卷、同意书草稿 | `study/` | 草稿完成，待教师确认要求 |

## C. 团队验收标准（本轮已执行的部分）

| 验收项 | 方法 | 结果 |
| --- | --- | --- |
| 正确出口可达，到达集合点结束为 `arrived` | 夹具 F01、F02 | 通过（Python） |
| 受阻路线不可通过且计为路线错误；同一次停留重复尝试只计一次 | F02、F03 | 通过（Python） |
| 关门阻止传送且不计错误；关门后再次阻止 | F01、F05 | 通过（Python） |
| 两种地图权限仅地图不同 | `test_conditions_differ_only_in_map_permission` | 通过（Python） |
| 超时、主动退出分别记录；地图在结束时自动关闭并计时 | F03、F04 | 通过（Python） |
| 连续两轮独立日志与复位 | EditMode 测试 + Unity 走查（4 轮、每轮独立日志、复位后门全部关闭） | 通过 |
| 只凭日志还原路线选择 | `test_route_choice_matches_the_actions_that_were_taken`、`reconstruct_route.py` | 通过 |
| C# 与 Python 输出逐字节一致 | `tools/compare_impl.py` | 通过（0 差异） |
| 用真实 Unity 运行日志还原路线 | `analysis/reconstruct_route.py data/unity_playmode/...` | 通过 |
