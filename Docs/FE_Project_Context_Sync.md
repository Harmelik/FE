# FE 项目跨设备上下文同步文档（PC ↔ 手机 Gemini / Google Docs）

> **最后同步时间**：2026-12-24  
> **当前 Git 分支**：`feat/hd2d-vertical-slice`（回滚锚点：`main @ f95d7bb`）  
> **工程路径（PC）**：`D:\unity\unity projects\FE`

---

## 0. 跨端协作指南 & 手机 Gemini 一键开聊模板

### 同步流程（每次跨设备切换时）
1. **统一以 Google Doc (`FE_Project_Context_Sync`) 为云端主文档**：手机 Gemini 与网页端直接原地追加更新，避免重复建档；PC 端同步时从 Google Docs 导出（或由 PC 合并后回填云端）。
2. **聊完准备换设备时**：让当前窗口把本轮「新决定 / 新改动 / 新灵感」更新到本文档第 6 节（**变更日志 & 灵感收件箱**），并同步更新顶部「最后同步时间」。
3. **在手机或新窗口开聊时**：直接引用最新 Google Doc，或复制下面模板作为首条消息。

### 复制即用开聊引导词（手机 Gemini / 新聊天窗口）
```text
我们正在一起开发一款 Unity 独立战棋 + 卡牌构筑游戏（下文附当前项目完整同步文档）。
协作约定：
1. 这是咱们俩共同的项目，请始终称呼“咱们 / 我们”，不要说“你们”。
2. 回答简洁直白、结构清晰，涉及设计决定先对齐需求再出方案/代码。
3. 严守工程红线：Assets/Scripts/Core/ (FE.Core) 必须保持 100% 纯 C# 9.0 零 Unity 引用。
4. 如果我们本轮聊出了新的玩法点子或设计修改，最后请帮我整理成可直接追加到《FE 项目跨设备上下文同步文档》第 6 节的简短条目。

【以下是项目当前状态文档】：
（粘贴或附带本文件）
```

### 双端分工 & 手机端角色/剧情交付字段模板
- **手机端 Gemini 负责**：世界观、剧情大纲、角色设定（人设、羁绊关系、台词风格）及角色向创意。
- **PC 端 Antigravity 负责**：系统架构设计、卡牌五色机制与数值、配表与程序落地。
- **角色设计交付模板**（方便手机端产出直接对齐咱们 `CommanderProfile` / `BattleUnit` / `CardRole` 代码字段）：
  - 角色名与阵营定位
  - 初始职业与武器资质（二元制：天生资质 / 可习得资质 / 禁修或高成本方向，以及契合人设的 1~2 个潜在转职方向）
  - 体格与攻速手感定位（轻灵高速 / 均衡 / 重装高体格），以及**专属武器（Prf，可选）**思路
  - 个人特技思路（槽位预留数组，后续可随等级解锁强化或新特技）
  - **角色专属卡（1~2 张）**：上场即加入本关可用卡池；构筑时可选不带，带则每张最多 1 张
  - **若为特定指挥官候选人（仅少数核心主角/领主可担任）**：自定义构筑色系等级权限（如红 5+蓝 2、红 3+绿 3 等灵活配置）+ 指挥官被动思路 + 强制编入的「指挥官特殊专属卡（`Signature`）」与「指挥官特殊专属弱点（`Weakness`）」
  - 核心关系网与剧情弧光（注：我方采用「创伤撤退制」，队员战败不会永久删角，可放心安排贯穿全章的剧情线）

---

## 1. 项目核心定位与设计支柱

- **一句话定位**：**《火焰纹章》深度大地图战棋（主） + 《诡镇奇谈 LCG》指挥官牌库构筑（辅）**。
- **差异化护城河**（对比《逸剑风云决》等小场地固定技能战棋）：
  - 我们做的是**真·火纹尺度大地图推演**（推进、卡山口、抢据点、多兵种配合）；
  - **真实地形 + 动态地形覆盖层**（林地回避、山脉/城墙阻隔、迷雾/陷阱/燃烧/增幅阵即时改写战场）；
  - **指挥官牌库循环**（抽牌 → 打牌/屏幕中央展示 → 待办区/弃牌堆 → 洗牌），让每回合的战术手牌组合感拉满。
- **视角与规则基线**：
  - 采用 **正 `0°` 视角 + `41°` 俯角** 的 HD-2D 战棋布局（数射程、看 4 方向十字/线性技能最清晰，不强制斜 45°）。
  - **不引入高低差** 与 **背后暴击** 机制；角色默认待机 **正面优先**（`preferFrontWhenIdle = true`），面向敌方阵营，移动向北时切换背面帧。
  - **UI 视觉风格**：参考《火焰纹章：万缕千丝》墨青羽化底 + 古金细描边，配合《Engage》菱形武器克制图标与极简状态提示。

---

## 2. 工程架构与技术红线

| 维度 | 当前基线 |
| :--- | :--- |
| **Unity 版本** | `2022.3.62f3c1`（注意：Editor 打开时**严禁**跑 batchmode） |
| **渲染管线** | **3D URP `14.0.12`**（已开启 HDR、4× MSAA、Depth Texture、`postProcessData` 绑定） |
| **核心纯逻辑层** | `Assets/Scripts/Core/` (`FE.Core.asmdef`) — **100% 纯 C# 9.0，`noEngineReferences: true`** |
| **离线校验工程** | `VerifyCore.csproj`（在 scratch 目录编译全部 Core 脚本并跑 8 个核心场景测试） |
| **战斗数据流** | `Command → Processor → Event → View` + 全量快照 **Rewind（回溯）** |
| **配表规范** | **Luban v5.2.0**（`ConfigTables/luban.conf` + `Defines/*.xml` + `Tables/*.xlsx`）；`cs-simple-json` 零 Unity 依赖导出至 `Assets/Scripts/Core/Config/Generated/Luban/` 与 `Assets/Resources/ConfigData/`；Unity 菜单 `Tools → FE → Export Luban Configs` 一键导表并重载 |
| **被动技能架构** | 采用「核心循环发广播 + 技能/Buff 监听执行单元方法 + 复杂特技单独写」架构（参考 `Skill.xlsx` + 导表器） |
| **美术资产目录** | `Assets/_Project/Art/HD2D/Terrain/`（地形与法线）、`Assets/_Project/Art/HD2D/Units/`（角色精灵）、`Assets/Settings/URP/`（URP 与 Volume 资产） |

---

## 3. 已完成的全部玩法与 UI 模块清单

### 3.1 战棋核心机制
- **光标与移动交互（对齐《万缕千丝》）**：鼠标驱动光标选格 + 镜头跟随，悬停显示移动范围（浅蓝填充 + 最外圈连续蓝边框）与攻击范围（红色），移动预览支持逐格路径与动态威胁箭头。
- **全背包射程统计与自动切武器**：
  - 点击我方未行动单位后直接点击范围内敌方，优先按卡牌个人技最远射程停靠，否则按背包最长射程武器停靠并自动切换。
  - 移动到位后攻击按钮与红色预览范围统计全背包武器，攻击时自动切到可够到目标的武器（敌方同样按全背包计算）。
- **三色武器克制 + 逆武器 + Break（Engage 规则）**：
  - **红（剑 / 魔导书） > 绿（弓 / 斧） > 蓝（枪 / 弩·机括） > 红**（2026-12-21 已将蓝色第二类由原「拳套」改为「弩 / 机括」，实现三色“一近一远”对称；**魔导火枪**归入其中作为专属/传说级武器）。
  - 克制：`命中 +20 / 伤害 +2`，被克制：`命中 -20 / 伤害 -2`。
  - **逆武器**（`ReversesWeaponTriangle`）：反转颜色且双金描边提高区分度；双重克制预留抵消开关。
  - **Break**：需打出真实扣血才触发（护盾可挡，有总开关），按 Engage 原版持续时长。
- **被动特技与光环系统**：
  - 角色预留 4 类槽位：个人特技数组、职业特技数组、可装备特技列表、指挥官技能。
  - 支持概率触发（可配 100%）、免疫 Break、守备队形、地形移动消耗修正、以及 **敌我双阵营范围光环**（会实时汇总到格子上显示）。
- **地形与动态覆盖层**：
  - 枚举 `TerrainType`：`Plain`、`EmpowermentArray`、`Forest`、`Mountain`、`Wall`。
  - 覆盖层 `TileOverlayType`：`None`、`EmpowermentArray`、`Mist`（迷雾）、`Trap`（陷阱，敌方隐藏）、`Burning`（燃烧）。
- **危险范围总开关**：`X` 键开关全图敌方威胁范围（仅红紫攻击格，去掉敌方蓝色移动底）。
- **指挥官牌库与动画**：
  - 抽牌（从抽牌堆放大移向手牌）、打牌（移到屏幕中偏上展示 0.3~0.5s 后入待办区或弃牌堆）、弃牌飞入动画、洗牌动画。
  - 已支持 A 类战术/事件卡、个人技卡与四方向技能（仅在能命中敌人的方向亮红格并支持切方向）。
- **Rewind（回溯）**：完整回溯命令历史、被动计数、随机种子与表现状态。

### 3.2 UI 三大模块（已完成并实机验证）
1. **模块 1：地图单位 HUD（Engage 风）**：`38×38` 三色菱形武器标（逆武器双金边）、`22×22` 指挥官/Boss 皇冠、仅统计主动 `unit.Statuses` 的 `↑/↓` 交替闪烁箭头（不混入被动光环）、中毒/禁锢小标、Break 红色斜杠 `⊘`、预测面板闪烁 `BREAK!` 提示。
2. **模块 2：左上角简略单位面板（《万缕千丝》风）**：墨青羽化底 `436×254`（含动态状态/特技条，`TerrainInfoView` 无缝贴靠下方展示地形 + 覆盖层 + 影响此格的敌我光环），2×3 属性网格（`Overflow` 防中文截断），显示 `[I / 右键] 详情`。
3. **模块 3：左右分栏详细面板（`BattleUnitDetailView`）**：6 张停靠半透明卡片留出中央战场，含 `≪[Q]/[E]≫` 切换存活单位、10 项战斗能力悬停拆解、8 项基本能力、竖排特技说明、右侧「持有物品 / 状态与卡牌」分页、常驻「状态速览 + 武器克制速查」。

### 3.3 快捷键速查（已去冲突）
| 按键 | 功能 |
| :--- | :--- |
| `Q` / `E` | 常规：镜头 ±90° 旋转；预测/技能选向：切换目标/方向；详情面板：切换存活单位 |
| `[` / `]` | 切换下一个/上一个未行动我方单位 |
| `I` / 手柄 `Y` / 闲置右键单位 | 打开 / 关闭单位详细面板 |
| `←` / `→`（详情面板内） | 切换右侧「持有物品 / 状态与卡牌」标签 |
| `X` | 全局危险范围总开关 |
| `Esc` / 右键 | 取消当前操作 / 关闭面板 |

### 3.4 卡牌五色身份与牌库构筑规范（v1.0 已拍板）
- **五色学派（Color Pie）与特色续航**：
  - **红 · 烈锋（Red）**：正面物理攻坚、单次爆发、破防/Break 强化；特色续航：击杀/进攻吸血（以战养战）。
  - **蓝 · 坚盾（Blue）**：护盾（挡伤 + 防 Break）、筑墙封路、援护反击；特色续航：战地急救/护盾转化小回血。
  - **绿 · 游影（Green）**：机动、攻速追击、暗置陷阱、中毒/禁足；特色续航：草药/持续再生。
  - **紫 · 秘术（Purple）**：**主治疗（单奶/群奶/净化）** + 无反击法伤/魔法 AoE + 魔力操控；限制：依赖施法者条件与魔力代价。
  - **黄 · 运筹（Yellow）**：地形阵法覆写（迷雾/强化阵）、过牌调度、换位/再动、信息与命中支援；特色续航：地形回血阵/补给点。
  - **灰 · 中立（Neutral）**：基础通用卡 & 弱点卡载体。
- **卡牌三大类型**：
  - `CommanderTactic`（指挥官战术卡：全局施放，不耗单位行动）
  - `UnitSkill`（单位技：由满足武器/职业条件的场上单位执行）
  - `FieldConstruct`（**战地召唤物/设施卡**：部署到地图空地，带次数或回合上限；是否带血量/可破坏/可移动均做成配置以兼容固定大炮与独立召唤物；操控设施消耗单位本回合行动；场上同阵营默认上限 **3 个**并配入全局 `Const` 表；纯抽象全局驻场 Buff 槽暂缓）
- **战前构筑与牌库规则**：
  - **指挥官资格**：仅特定核心角色/领主可担任指挥官；色系等级权限完全由角色自身配置决定（支持如红 5+蓝 2、红 3+绿 3 等任意组合）。
  - **可用卡池** = 指挥官允许的颜色等级池（+ 中立）+ **本关所有上场角色的「角色专属卡」**（可选不带，带则每张最多 1 张）。
  - **牌组张数** = 自选 `基础 10 张 + 上场人数` 张 **+ 额外强制编入**「指挥官特殊专属卡」+「指挥官特殊专属弱点」（例如上场 5 人时：自选 15 + 指挥官专属 1 + 指挥官弱点 1 = 总计 17 张）。
  - **同名卡携带上限**：除最初始的基础卡（类似打击/防御，默认上限 **3 张**，走配置）外，其余非基础卡一律**限带 1 张**；XP 梯度为 `0 级基础 → 1~2 级强化/副色可碰 → 3~5 级质变核心`。
  - **对局循环**：支持第 1 回合开局免费调度（Mulligan）一次（起手弱点先移开重抽再洗回）；牌库抽空免费重洗（暂不加惩罚）；弱点沿用「抽到即触发型（Revelation）」与「滞留卡手付费解除型」，现阶段每位指挥官固定 1 张专属弱点，后续战役预留剧情/创伤弱点槽。

### 3.5 双轨成长与战棋局内规则边界（v1.0 已拍板）
- **双轨成长体系**：
  - **角色升级加点**：采用**《火焰纹章：Engage》原版固定成长率**（入队初始累加器 `acc = 个人成长率`，每级 `acc += 个人成长率 + 职业成长补正`，满 `100` 进 `1` 取余，允许极低概率 0 跳点并在后续等级自然补回，无白送保底；`GlobalConst.minLevelUpStatGains = 2` 预留给未来随机成长难度开关）。
  - **攻速减重公式**：`AS = max(0, Speed - max(0, Weapon.Weight - Stats.Build))`。
  - **职业与转职（方案 C：条件融合制 + 对称底板差值）**：转职属性按 `新属性 = 旧属性 - 旧职业底板 + 新职业底板` 对称计算；门槛为「等级 + 二元武器资质 + 转职证」，不适配武器自动退回运输队；职业特技拆分「在职特性」与「精通可带走特技」（跨职业槽默认 2 个）。**HD-2D 美术护栏**：转职保留角色个人默认像素造型，只切换武器图标/独立武器挂点层、职业徽章（及必要时的坐骑）。
  - **战役卡牌 XP（空洞骑士护符槽式预算制）**：全队共享一个随关卡推进与次要目标不断提升的「构筑 XP 上限（XP Budget Cap）」，而非不可逆消耗的升卡货币；权限内的低级/高级卡版本同时可用（同 `upgradeGroup` 限选 1 张），只要整副自选牌组满足 `Σ xpLevel ≤ 当前战役 XP 上限` 即可每关自由拆装调配，彻底消除“升错卡焦虑”。
- **阵亡与回溯规则**：
  - **创伤制（方案 B · 《诡镇奇谈》风味）**：我方指挥官阵亡 = 本关失败；普通队员 HP 归 0 = 本关撤退并标记创伤。创伤队员**仍可强行上场**，但开战挂永久 `AllStatsDelta = -2`，且难度开启时每名带伤出战队员往指挥官牌库塞 1 张无额外负面、1 费 `ClearSelf` 的卡手弱点 **`9003 战地创伤`**；通过 `安神药膏` 或坐 1 关板凳轮休即可痊愈。
  - **Rewind 回溯**：**每关限次数**，具体次数随游戏难度在配置表中设定。
- **战棋规则与动作边界**：
  - **武器耐久**：**武器无限耐久**；仅消耗品药水与战地设施/召唤物（如 3 发大炮）计算使用次数。
  - **交换物品（Trade）**：支持相邻我方单位之间免费交换背包武器与消耗品。
  - **位移与再动**：推拉/换位/救出/再动等不做成全员基础按钮，统一交给**卡牌与特定职业/个人特技**承载，保持棋盘基础菜单清爽。
- **一期关卡目标与地图事件工具箱**（后续按剧情按需增补）：
  - **5 种胜利目标**：全灭（`Rout`）、斩首（`DefeatBoss`）、压制据点（`Seize`）、坚守 N 回合（`Defend`）、撤离/到达指定点（`Escape/Arrive`）。
  - **失败条件**：指挥官阵亡 / 我方全灭 / 关键据点失守或回合耗尽（按关卡配置）。
  - **3 类地图交互与事件**：宝箱/遗物、村庄/据点拜访、提前 1 回合在出兵点亮预警的回合/踩线增援与战中对话。

### 3.6 核心数据表体系设计（v1.0 已落地 Luban v5.2.0 并离线验证）
- **导表管线**：已从单表自研导表器升级至 **Luban v5.2.0**（`Tools/Luban/Luban.dll` + `ConfigTables/gen.bat`），使用 `cs-simple-json` 纯 C# 零 Unity 依赖运行时（`Assets/Scripts/Core/Config/LubanRuntime/`），完整保留 `FE.Core` C# 9.0 红线；`GameConfigs.Generated.cs` 作为向后兼容的 `FE.Core.Config.Config` 门面，暴露 `Config.Tables` 及全部强类型表（`Config.Passive`、`Config.GlobalConst`、`Config.Card` 等）。Unity 菜单 `Tools → FE → Export Luban Configs`（`Ctrl+Shift+E`）可一键导表并热重载（旧版保留在 `Tools → FE → Legacy` 下）。
- **枚举命名防冲突**：与 `FE.Core` 同名的配置枚举加 `Cfg` 后缀（`WeaponCategoryCfg`、`DamageTypeCfg`、`MovementTypeCfg`、`CardColorCfg`、`CardCastModeCfg`、`CardRoleCfg`、`CardTargetKindCfg`）。
- **已建好的 7 个工作簿 / 11 张样板表（`ConfigTables/Tables/`）**：
  - `Const.xlsx`：`GlobalConst`（单例 `mode="one"`）+ `Difficulty`（3 难度，含 `rewindLimit = 8/5/3`）
  - `Skill.xlsx`：`Passive`（完整无损迁入原全部 29 条被动特技）
  - `Card.xlsx`：`CardEffect`（16 条）+ `FieldConstruct`（攻城重炮 3 发 + 魔导铁傀儡）+ `Card`（17 张，覆盖基础卡/五色/同系 `Lv0+Lv2`/设施卡/角色专属/指挥官专属/弱点）
  - `Class.xlsx`：`Class`（4 职业，拆分在职特性与精通可带走特技）
  - `Character.xlsx`：`Character`（3 角色，9 维属性含 `build` + 二元资质）+ `Commander`（2 指挥官，含 `红5+蓝2` 与 `红3+绿3`）
  - `Weapon.xlsx`：`Weapon`（6 武器，无限耐久 + `weight` + 逆武器 + 专属武器 Prf `exclusiveCharacterIds`）
  - `Item.xlsx`：`Item`（4 道具：伤药/大师证/弓术教材/安神药膏）

### 3.7 战前整备（Prep Screen）与局间大循环规范（v1.0 已拍板）
- **大循环流程**：`主菜单/读档 → 章节/战前 AVG 剧情 → 战前整备（Prep Screen）→ 战棋战斗（Battle）→ 战后结算（战役 XP 上限增长 / 升级与精通 / 撤退创伤 / 战利品）→ 战后剧情 → 自动存档 → 下一章`。
- **极简无大本营原则**：一期不做 3D 走动大本营，所有局间功能（编队、构筑、换装、转职、治创伤、补给商店、羁绊对话入口、存档）全部收口在战前整备菜单。
- **整备 5 大入口**（以本关真实 HD-2D 地图为底）：
  1. **出战编队 & 换位**：选 1 名指挥官 + 勾选出战队员 + 地图蓝格互换站位（变动时实时联动牌库校验提示）。
  2. **牌组构筑 & XP 预算调配（Deckbuilder · 仿《炉石传说》构筑页）**：左侧高密度多列卡牌图鉴（`upgradeGroup` 折叠为单卡位 + 卡面下方 **`◀ ○ ● ○ ▶` 小圆点分页器**点击/滑动原地切换 `Lv0/Lv2/Lv4` 并支持原地替换升降级），底部集成色系/XP 等级过滤栏；右栏顶部锁死指挥官专属卡 + 指挥官弱点卡 + 创伤弱点警告区，下方紧凑条状自选列表，顶部实时显示「张数 `X / (10+上场人数)`」与「XP 预算槽 `当前总XP / 战役XP上限`」。**每位指挥官自动记住上次出战的自选牌组**，换关人数变动时保留旧牌组并高亮差额卡位与新增角色卡。
  3. **角色整备**：单角色页收口 5 格背包与运输队（Prf 专属武器校验）、2 个跨职业特技槽、方案 C 转职预览、创伤处理。
  4. **巡视战场**：直接复用局内光标、`TerrainInfoView`、`UnitBriefView`、`BattleUnitDetailView`。
  5. **补给商店 / 存档 / 出击校验**（不合法时一键高亮定位构筑报错项）。
- **创伤双途径治愈**：可通过道具/商店药膏立刻治愈，**或者让该队员坐 1 关板凳轮休后自动痊愈**（鼓励阵容轮换）。

### 3.8 世界观、主线大纲与核心角色初定（手机端同步）
- **整体体量与王道大纲**：约 **25 关主线 + 外传**（外传用于拿新卡、收伙伴、或净化升级污染卡）。剧情走「王道反叛军抗帝国 + 轻克苏鲁/黑暗古卡反转」：开局起义占优 → 帝国启用黑暗污染古卡反扑，我方惨败撤退 → 遇贵人得知真相 → 全球巡游抢卡与高风险古卡构筑 → 最终决战帝国与幕后黑暗势力。
- **第一幕（第 1–7 关：起义与沦陷）**：
  - 第 1 关（教学）：主角小队追杀帝国逃兵，关底引出反抗军总指挥官。
  - 第 2 关：收复村庄，初见异常黑暗卡牌，得知帝国直扑我方大本营。
  - 第 3–4 关：回援赶路，穿插林地救溃兵、遭遇弱化版黑暗卡埋伏做铺垫。
  - 第 5–7 关（大本营三连防守战）：第 5 关守城/斩首（总帅在场）→ 第 6 关建筑破败、总帅小队出现伤亡、燃烧/增幅阵蔓延，目标死守 → 第 7 关黑暗卡失控（迷雾+火海），总指挥官断后失踪、旗下小队全歼，主角带队突围撤退。
- **武器与魔导火枪方向**：蓝色第二类由「拳套」改为 **「弩 / 机括」**，实现三色“一近一远”对称。**魔导火枪**归入蓝色弩/机括作为专属/传说级武器（仅主角与极少数强敌持有），玩法方向为 1~4 格直线、会被敌我单位阻挡、可装填发射卡牌触发敌我双效（细则待后续深化）。
- **核心角色初定（主角团 5 人 + 第 8 关贵人）**：
  - **主角**（自选性别，官设男）：冷静务实战地参谋/副官，持专属魔导火枪；从“总帅的大脑/精算师”成长为敢担责、聚人心的真正统帅。
  - **总指挥官**（女）：豪迈敢赌的传奇女帅，反抗军精神支柱；第 7 关断后失踪（埋中后期反转伏笔）。
  - **前辈 / 杰刚位**（男）：退隐老佣兵头子 + 黑市军械工匠（与主角共改火枪、兼任流亡期情报网与军械改装担当）。
  - **小红（女） & 小绿（男）**：女小红为直球暴躁先锋尖刀；男小绿为嘴甜高情商气氛润滑剂。
  - **第 8 关贵人**：前帝国首席研究员（察觉黑暗卡牌/火枪项目真相出逃，与老佣兵有旧交），负责点破真相并开启世界巡游抢卡线。

---

## 4. HD-2D 视觉与美术管线规范

- **底层渲染**：URP `14.0.12`，HDR + 4× MSAA（关闭时间性抗锯齿防止像素发糊）+ Depth Texture + ACES + 选择性 Bloom + SplitToning（暖阳冷影）+ **随镜头距离动态跟焦的 Bokeh 移轴景深**（全图总览自动收小虚化保持清晰）。
- **核心 Shader（4 个）**：
  - `BattleTerrainDitherFade.shader`：URP Lit + 4×4 Bayer 遮挡镂空（保护山/墙/林后单位可见）+ 法线贴图 `_BumpMap` + 低频日光波动 `_WorldTintStrength` + 仅朝上地表投影的整数格边界细白线（`_GridLineAlpha` / `_GridLineWidth`）。
  - `HD2DUnitSpriteLit.shader`：Alpha-Clip + 强制 `ZWrite On` + 真实投影 `ShadowCaster` + `DepthOnly` + Wrapped Lambert 受光 + 法线槽 + `_FlipX` + `_Desaturate`（已行动变灰）+ `_HitFlash`（受击闪白）。
  - `BattleOverlayCursor.shader`：`UniversalForward` + `SRPDefaultUnlit` 双 Pass 保留被遮挡透视光标。
  - `BattlePathRibbon.shader`：URP 流光路径指示条。
- **角色纸片与动画架构**：
  - `HD2DUnitBillboardLogic.cs`：Y 轴圆柱 Billboard + `10°` 微仰角，支持 2 向（正/背）× 左右翻转（等价 4 向）。
  - `HD2DUnitSpriteSet.cs`：预留 `Front/Back` `Idle/Walk` 帧数组 + 法线贴图 + **「无武器素体 + 独立武器挂点层」** 槽位。
  - `HD2DUnitSpritePresenter.cs`：优先加载 `Assets/_Project/Art/HD2D/Units/` 下精细 `64×64` PNG（已验证黄金规格：`detailedSpriteSize = 1.08f` 世界格高，避免上下相邻格单位头部与血条重叠，带轻微呼吸起伏动画），缺失时自动回退至 `HD2DPixelArtCatalog` 程序化 `32×32` 占位小人。
- **AI + 本地后处理美术管线结论**：
  - **适合 Nano Banana**：无缝像素地形贴图、角色精细待机/立绘/头像、卡牌插画、静态props（统一走 `2×2` 合图省额度、锁风格）。
  - **不建议硬扛**：多帧连续动画（尤其 3/4 斜背面腿部交替容易闪帧/崩透视）；后续量产走 **Blender 低模白模渲染 Color+Normal 帧** 或 **无武器素体 + 武器挂点层**。
  - **本地一键像素化工具**：`Tools → FE → HD-2D → 2/3. Pixelize Selected Texture (32px / 64px + 64-Color)`（中心采样 + 四角纯色自动抠底 + 中位切分 64 色量化 + `Point/Uncompressed/Mipmaps Off`）。
  - **URP 一键配置工具**：`Tools → FE → HD-2D → 1. Setup URP 14 Pipeline & Upgrade Materials`。

---

## 5. 后续路线图（Roadmap）

1. **T3 敌方 AI 升级**（当前逻辑最大短板）：修复 `AggressiveEnemyActionProvider` 在山口/障碍后使用曼哈顿距离卡墙不动的问题，升级为全图 Dijkstra 绕墙寻路 + 行为模式（`Aggressive` / `Guard` / `Stationary`）+ 地形回避/光环评分。
2. **正式美术替换与地形打磨**：替换荒漠感 `Plain` 为翠绿草地（并按格子随机转 0/90/180/270° 破重复纹）；把立方体树/山换成低矮雕刻岩堆与像素树立牌；敲定精细 `64×64` 角色视觉比例后推进动画管线。
3. **战棋与卡牌内容扩展**：完善蓝卡与更多指挥官牌库套路、设计正式数值模型与关卡配置表（接 Excel 导表器）、搭建战前整备界面（出战编队 / 武器与特技配装 / 牌组编辑）。
4. **音频与打击感打磨**：接入 CC0 音效（SFXMint）与 BGM、补充受击顿帧/震屏/粒子特效。

---

## 6. 手机 ↔ 电脑双向同步区（Change Log & Idea Inbox）

### 最新变更日志
- **[2026-12-20]** 完成 UI 三大模块（`f95d7bb` 存档于 `main`），新建 `feat/hd2d-vertical-slice` 分支完成 Built-in → **3D URP 14.0.12** 迁移、4 个 URP Shader、动态 Bokeh DoF、无缝 `1×1` 地面 + 整数对齐细白网格、`41°` 正 `0°` 俯角测试（无遮挡）、待机正面优先朝向。
- **[2026-12-20]** 实测 Nano Banana `2×2` 高地地形图（已切片 64×64 + 法线接入）；发现 `Plain` 偏黄沙荒漠且有纵向路纹，后续可换翠绿草地。
- **[2026-12-20]** 实测 Nano Banana `2×2` 精细 `64×64` 角色待机图（皇家骑士指挥官 / 弓箭游侠 / 奥术法师 / 绯红盗贼战士），直接接入 `BattleProto.unity` 实机预览（带呼吸微动）。
- **[2026-12-20]** 建立本跨端同步文档，准备配合 Google Docs / Google Drive 实现手机 Gemini ↔ PC 双向同步。
- **[2026-12-20]** 将 `HD2DUnitSpritePresenter.cs` 的 `detailedSpriteSize` 从 `1.28f` 调整至 `1.08f`（避免上下相邻格单位头部与血条重叠），并在本文档补充 PC/手机双端分工与角色设计交付字段模板。
- **[2026-12-20]** 拍板《卡牌五色身份与牌库构筑规范 v1.0》（五色学派与差异化治疗、战地召唤物/设施卡、自选 10+上场人数 + 额外指挥官专属/弱点、角色专属卡进可用卡池限 1、非基础卡单卡制与基础卡限 3、Const 表配置化）。
- **[2026-12-20]** 拍板《双轨成长与战棋局内规则边界 v1.0》（固定成长+保底跳点、有条件转职方向、全队共享战役 XP、诡镇风创伤撤退制、按难度限次 Rewind、武器无限耐久、支持相邻 Trade、位移/再动归卡牌与特技、一期 5 类目标与 3 类地图事件）。
- **[2026-12-20]** 拍板转职方案 C（等级+武器资质+转职证 + 角色天生/可习得/禁修资质 + 跨职业可装备特技槽）及 HD-2D 外观保留护栏；规则设计第 1~2 步全部封版。
- **[2026-12-20]** 完成全套核心数据表结构设计（`Const / Card / CardEffect / FieldConstruct / Character / Commander / Class / Weapon / Item`），拍板 9 维属性加体格 `build`、武器重量 `weight`、二元武器资质 + 角色专属武器（Prf）、职业在职特性与精通可带走特技拆分，并确认后续正式铺表时切 Luban。
- **[2026-12-20]** 拍板《战前整备与局间大循环规范 v1.0》（不做 3D 大本营、5 大整备入口、指挥官牌组跨关继承、创伤道具/轮休双途径治愈），并将卡牌 XP 正式定为**空洞骑士护符槽式「战役 XP 预算上限制」**（自由切换同系各等级卡、每关按需拆装零试错焦虑）。
- **[2026-12-20]** 完成 **Luban v5.2.0 配表管线全量落地**：建立 `ConfigTables/`（`luban.conf` + 5 个 XML Schema + 7 个 `.xlsx` 样板工作簿，含 29 条完整迁移的被动特技），接入纯 C# `LubanRuntime` 与 `FE.Core.Config.Config` 向后兼容门面及 Unity 一键菜单 `Tools → FE → Export Luban Configs`；离线通过 C# 9.0 编译、`ALL_8_CORE_SCENARIOS_PASSED` 与 `ALL_11_LUBAN_TABLES_AND_FKS_VERIFIED_OK`。
- **[2026-12-20 手机端剧情与角色头脑风暴]** 确立以 Google Doc (`FE_Project_Context_Sync`) 作为云端主文档；定下约 25 关主线+外传与第一幕前 7 关大纲、主角团 5 人+第 8 关贵人初设、以及蓝色第二类武器由「拳套」改为「弩 / 机括」（魔导火枪归入其中作为专属/传说武器）。
- **[2026-12-21]** 无损合并手机端 `.docx` 更新至本地主文档；完成全工程与 Luban 配表 `WeaponCategory.Fist (拳套)` → `WeaponCategory.Crossbow (弩·机括)` 重构，并新增样板武器 `猎手轻弩` 与主角专属 `魔导火枪`。
- **[2026-12-22]** 敲定 **B1 战前整备 MVP UI 方案**（活 HD-2D 地图作底 + 左侧贴边墨青羽化主菜单 + 仿《炉石传说》构筑页与卡面下方圆点等级切换器，角色专属卡占自选槽位，地图地形采用混合制）；完成 **A1 + A3 全量落地**：扩充 Luban `Card.xlsx` 至 54 张可执行卡（含五色 `Lv0/Lv2/Lv4` 升级族）、新增 `Stage.xlsx`（第 1 章·边境初战，混合引用 `Chapter01Map`）、补全 `Class/Character/Commander/Weapon` 样板数据（保留 `Skill.xlsx` 29 条被动）；在 `FE.Core` 新增纯 C# 9.0 `LubanDeckbuilderService`、`CommanderDeckPresetStore` 与 `LubanBattleFactory`（支持 `targetCaster` 自我增益、`upgradeGroup` 原地升降级替换、XP 预算上限校验与失效卡清理），并接入 `BattleSetUpFactory` 与 `BattleBootstrap`（`useLubanStage` 开关，零破坏兼容旧 SO 资产）。离线通过 `VerifyCore`、`VerifyLuban`（12 张表全校验）与 `FE.Core` 零 Unity 引用检查；新增 Unity EditMode 测试 `LubanDeckbuilderAndFactoryTests.cs`。
- **[2026-12-22]** 完成 **B1 战前整备（Prep Screen）MVP 全量落地**：在 `FE.Core` 新增纯 C# `PrepSessionState`；在 `FE.Presentation/Prep/` 新增《万缕千丝》墨青古金风 4 模式整备 UI（`MainMenu` 主菜单 / `RosterAndSwap` 编队换主帅与活地图蓝金格互换 / `Deckbuilder` 仿《炉石传说》4×2 高密度图鉴 + 卡面底部 `◀ ○ ● ○ ▶` 圆点切等级并原地替换升级 + 底部费用/XP 过滤 + 顶部护符槽式 XP 预算条 + 右栏紧凑牌组 / `InspectMap` 复用局内面板巡视战场）；在 `BattleBootstrap` 增加 `openPrepScreenOnStart` 开关无缝衔接整备→第 1 回合开战，并新增 `PrepScreenUiTests.cs`。
- **[2026-12-22]** 完成 **B1 构筑页《炉石传说》方案 A 交互升级与稳定性修复**：全面排查并将构筑引擎/工厂/整备 UI 共 7 个文件里的 `ConfigTable.Get()` 改为安全的 `TryGet()`（修复非指挥官角色 `KeyNotFoundException` 崩溃）；组牌页改为直接操作范式（左栏左键/拖拽入组、右栏单击/横向拖出退 1 张并移除 `[-][+]` 按钮、悬停滚轮或点圆点切等级、空白处拖拽/滚轮/左右大箭头翻页、右键居中放大检视窗并支持多等级横向对比、左栏不足一页改左上角对齐、右栏 `ScrollRect` 冒泡与行高收紧修复）。
- **[2026-12-22]** 完成 **选项 1（A2 双轨成长/方案 C 转职/创伤制 + B1 二期「角色整备」UI）落地**：① 接入 `UnitStats.Build` / `WeaponProfile.Weight` 攻速减重公式；② `Card.xlsx` 新增 `9003 战地创伤`（1 费 `ClearSelf` 纯卡手弱点）、`Item.xlsx` 新增 `103 斧术教材` 与 `104 魔导教材`；③ `FE.Core/Progression/` 新增纯 C# `CharacterProgressionState`、`CampaignRosterState` 与 `ConvoyInventory`（纯正《Engage》固定成长累加器、`new=old-oldBase+newBase` 对称转职、二元资质教材学习与禁修校验、精通特技解锁与跨职业槽、创伤方案 B 与药膏/板凳双途径治愈）；④ 新增 `PrepUnitPrepPanelView`（含测试运输队与 `[+1级][+50精通][切换创伤]` 调试条）并接入 `PrepScreenController`；离线通过 `VerifyCore`、`VerifyLuban` 与零 Unity 引用检查，新增 `ProgressionAndUnitPrepTests.cs`。
- **[2026-12-23]** 按 **《Engage》扁平独立全屏页（方案 1）** 完成整备 UI 拆分重构：将单屏堆叠的整备页拆为 3 个独立全屏专屏——`PrepInventoryPanelView`（装备 & 运输队 + 动态创伤治疗横幅 + 分类筛选 + 实时主手攻速预览）、`PrepSkillsPanelView`（固定特技 + 2 跨职业精通槽 + 精通进度条 + 已解锁池）、`PrepReclassPanelView`（进阶/基础分组职业表 + `全部教材` 浮层 + Engage 10 维前后对比表 + 就地一键解锁教材 + 自动退库警告），并抽取 `PrepUnitPanelCommon`（统一顶栏 `◀ Q / E ▶` 切人与右上角折叠 `⚙ 调试` 抽屉）；`PrepScreenController` 主菜单平铺 6 入口并共享上次选中角色 ID；更新 `ProgressionAndUnitPrepTests.cs` 覆盖全部 3 个独立专屏；本地清理已退场的 `PrepUnitPrepPanelView.cs` 并提交至 `5d7fc0e`（含战斗预测首击增伤/必杀高亮与单位技属性加成修复）。
- **[2026-12-23]** 完成 **B2（选项 1：战中实时经验升级 + 限次 Rewind 败北保底 + 战后结算 + 第 2 章样板关 + 本地 JSON 存档）全量落地**：① 扩展 Luban `GlobalConst`（8 项火纹 EXP/刮痧池/辅助上限/精通参数）与 `Stage.xlsx`（奖励与下一章字段，新增 `Stage 2 第2章·收复边境村` 5 人全灭关 + `ChapterMapCatalog` 12×10 村庄地图）；② `FE.Core` 新增 `BattleExpCalculator`、`CampaignLoopService`、`CampaignSaveSerializer`（复用 `Luban.SimpleJSON` 零 Unity 依赖），`BattleUnit` 支持战中实时固定成长升级（`MaxHP` 与 `CurHP` 同步增）、单敌刮痧池与辅助上限防刷、`CommanderTactic` 0 经验、`1.3B` 消耗品残余次数严格持久化，全部纳入 `BattleSnapshot` 可 100% `Rewind` 撤回；③ `BattleCommandProcessor` 接入 `DifficultyConfig.RewindLimit`（8/5/3 次）与 `ProgressionGained` 事件；④ 表现层新增 `BattleLevelUpToastView`（实时经验/升级跳点浮窗）、`BattleObjectiveHudView` 剩余回溯条、`BattleHistoryPanelController` 败北直开回溯、`BattleSettlementPanelView`（胜结算 + 败北 3 选 1）、`CampaignSaveStore`（1 自动槽 + 3 手动槽）与 `PrepSaveLoadModalView` 并全线接入 `BattleBootstrap`（含 `loadAutoSaveOnStart`）；新增 `CampaignLoopAndSaveTests.cs`。
- **[2026-12-24]** 完成 **B2 实机打磨与《万缕千丝》风经验/精通 UI 重做**：① 修复读档/跨章回整备 UI 被销毁的问题（改 `SetActive` 复用），并在存档与 `PrepSessionState` 中补齐当前主帅 `SelectedCommanderId` 及本关出战站位持久化；② 全面重做 `BattleLevelUpToastView`：底部安全区 `540×98` 经验浮条（10 格刻度缓动滚动）+ 下方职业精通小条与满额金色 `★` 弹跳/金环扩散动效（**取消职业精通独立大弹窗**，仅 `Lv` 升级弹出居中方案 A 九维确认弹窗并等待点击/空格/回车关闭，击杀最后敌人时等确认后再进结算页），同步新增 `BattleHudIconCatalog.GetSolidWhiteSprite()` / `GetStarRingSprite()`；③ 3 处常驻 EXP 显示补齐（`UnitInfoView` 高度零增加细条、`BattleUnitDetailView` 头部 EXP 刻度条 + 精通条/金色 `★`、`PrepRosterPanelView` & `PrepUnitPanelCommon` 整备列表与顶部切换胶囊）；④ 修复第 2 章 `T/R/Esc` 失效与跨章事件残留（`BattleTurnPresentationController` 状态重置 + `BattleBootstrap.TeardownPreviousLiveBattle` 统一 `Dispose`）；⑤ 威胁箭头改为：`Idle` 悬停任意存活我方角色（无论是否已行动、无论开没开危险范围）始终显示全体敌方威胁箭头；⑥ 确立协作规则：后续凡涉及 UI 改动的任务均先出交互示意图确认后再写 Unity 代码。
- **[2026-12-24]** 完成 **核心机制补充批（内联赌徒筹码式开局调度 + 火焰纹章式交换三步流 + 右侧实时预览回溯时间轴 + 自身增益单位技修复）**：① **开局调度（规则 1B + 2A）**：`BattleCardController` 支持弱点卡延后至调度完成后洗入牌库，补抽先于洗回（弃牌堆保持 0）；改为复用底部 `BattleCardHudView` 标准扇形手牌原地多选（新增顶部 `洗回重抽` 徽章与 `InlineMulliganBar`），保留镜头移动/悬停检视敌我地形与红线威胁，并删除旧独立弹窗 `BattleMulliganView.cs`；② **相邻交换三步流**：新增 `TradeItemsCommand`（纯 C#）、`BattleStatus.TradeTarget` 绿青脉冲选人态与纯净双人 `BattleTradeView`（无切换对象按钮），严格校验专属锁/保底 1 件可装备武器/允许 `代持`/交换后锁定移动取消并合并进单一历史节点；③ **右侧回溯时间轴**：`BattleHistoryView` 迁为独立顶层 Overlay Canvas（`ignoreParentGroups=true`）避免被旧 `CanvasGroup` 隐身，仅保留指挥战术出牌与完整单位行动两类可回溯项（交换合并显示）+ 敌方阶段只读红条，`BattleRewindCoordinator` 支持零消耗实时快照预览，`[R]` / `[Esc]` 均可开关且 0 次数支持只读浏览，兼容 EditMode `DestroyImmediate`；④ **自身增益单位技修复**：补齐 `BattleCardInteractionController.TryGetStagedSkillForUnit`、`BattleSkillTargetingController.Begin` 与 `BattleCombatPresentationController.PlayCardSkillRoutine` 对 `IsSelfBuffOnlyCard` 的支持及状态增益飘字（《钢铁壁垒》可正常点击释放并错层显示 `获得护盾` / `物防提升`）。⑤ 敲定战斗表现方向：**路线 C（HD-2D 原地推镜 + 底部 DD2 紧凑对撞血条 + 暴击立绘 Cut-in + `1×/2×` 倍速）**，并选定独立工具目录 `D:\unity\tools\anormal-vfx-pix`（MIT）离线生成前后景双层像素特效。

### 手机端新灵感收件箱（Idea Inbox）
> *在手机上想到新点子时直接往这里追加：*
- [ ] **帝国核心反派阵容定型**：从已讨论的反派原型（黑火枪冷血军师、研究员疯徒弟、摸鱼抢卡队长、正义感帝国年轻将领、阴湿暗杀头子、傲慢贵族将军、女总帅假面兵器反转）中精选 3–4 位，敲定出场章节与宿敌关系。
- [ ] **魔导火枪“发射卡牌”具体规则**：细化 1~4 格直线弹道被敌我阻挡时的正/负面联动（打敌触发地形/破甲、故意打友触发增益/护盾）及首批招牌卡设计。
- [ ] **第 8 关后世界巡游路线**：规划巡游区域划分、各区域专属地形/卡牌主题，以及外传关的触发与奖励机制。
