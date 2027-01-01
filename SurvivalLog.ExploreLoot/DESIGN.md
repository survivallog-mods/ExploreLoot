# SurvivalLog.ExploreLoot 设计文档

> 野外一键拾取：灾后探索图里，把当前区域所有已加载楼层的地上散落物和容器物品瞬时收进背包 → 载具后备箱，装不下的留在原处；带拆除类操作的家具一并拆掉，材料直接进背包。
> 决策记录与全部实证依据见 `docs/superpowers/specs/2026-12-20-explore-loot-design.md`（唯一来源，冲突以 spec 为准）。
> 本文档随源码存放；每次迭代改动必须同步更新。

## 1. 机制

- **零 Harmony、零轮询**：不挂任何补丁，不留常驻轮询；`ElRunner` 只在事件到来时唤醒一帧。进入探索时游戏会整页重载 CoreUI1，重载后由「页面就绪」消息重装，并在 Root 页面挂钩 `notifyPageReady`，页面可见之前就装好（§3）。
- **页面是 `CoreUI1`**：灾后 HUD（暴露值、撤退、手机 / 背包）在 `CoreUI1`，不是前作的 `CoreUI0`（那是灾前 HUD）。实机首测注入 CoreUI0 时 C# 判定正确（日志 `状态 Explore:1004:True`）但按钮不可见，改注 CoreUI1 后解决。
- **只编排官方函数**：地上拾取 `DropItemManager.TryPickupItem(dropId, owner, out n, showPopup:false)`、容器搬运 `ItemManager.TryMoveBagAll(from, to, false)`（装不下的余量退回 `TryQuickMoveItems`）、材料发放 `ItemManager.TryAddItemToBag`、拆除 `AE_DisableFurniture.DemolishFurniture`。不写 `Data_Item` / 存档，删 dll 即还原。
- **探索图口径**：当前地图的楼层组 hub（`ConfigManager.GetFloorGroupHub`）对应的 `Config_MapPoint.PointCategory == 2` ∧ 灾后 ∧ 不在家。原版 `ExploreSearchStateManager.IsExploreMap` 不用——它还把 `PointCategory == 1` 且 `Type != 1` 的图（灾前商店、邻居家、卧室）算作探索图。幸存者营地等功能点不算探索图。楼层范围 = `ConfigManager.IsSameFloorScope(主角地图, 目标地图)`。
- **串门不算探索图（v1.11）**：「修东西的人家」(1201)、「种花姐姐家」(1202) 是剧情拜访场景（副标题「串门」，解锁标记 `CatEp_Visit_Open`），配置里却也标成探索点，而且屋里几乎所有家具的包都是锁着的。按探索图处理会把人家搬空、家具拆光。沿用原版自己的判定 `CatExploreEntryRule.IsVisitMap(地图 id)`（游戏写死这两个 id），命中时按钮不出现；地图本身和它的楼层组 hub 都查。
- **上锁、需撬开与任务容器（`LootLocks.cs` + `LootQuestGuard.cs`）**：探索图（`1000..10061`）里的 9 处加锁容器和 72 处需撬开容器在摆放表里 `IsBagLocked` 都是 `false`，原版是通过 `FurnitureFunc` 的 `VisibilityConditionSetId.EventNoTag`（如 `T_F<id>_Unlock` / `T601` / `T602`）与 `TagManager.HasTag` 判定当前是否仍未解锁。本 mod 扫描时按 `FurnitureFunc` 识别普通锁/撬开容器以及带任务门控/任务标签副作用的容器（由「自动打开家具剧情」统一控制）：
  - **任务容器统一口径（`LootQuestGuard.cs`）**：凡所有开箱按钮均受 `VisibilityConditionSetId.EventTag` 门控（如 `90482 导弹车`、`90601 导弹运输框堆`）或开箱/查看按钮挂有非解锁类 `RewardSet.AddTag` / `ActiveEvent` / `ItemChange`（如 `90603 指挥控制台` 查看写 `TAG_VET_INTEL_D90`）的容器：①「自动打开家具剧情」关闭时，只要任务步骤尚未完成就整箱跳过留给手动点（普通带放大镜的 59 处容器仍照常收走常规物资，保留放大镜与按 Alt 轮廓高亮）；②「自动打开家具剧情」开启时，前置 `EventTag` 尚未满足的仍严格跳过（绝不提前偷走任务道具或写标记），前置已满足或无前置限制的则按撬棍/开锁规则收走物品并同步补写对应任务标签；无普通格子的密码锁机关箱（`90532 核弹头存放箱`）始终保留手动。
  - **防误拆任务家具（`LootQuestGuard.IsDemolishProtected`）**：带未完成 `ActiveEvent` 按钮的可拆家具（`67058 损坏的门`、`66007 病床`）及拆除动作受未满足 `EventTag` 门控的家具（`90522 拒马` 需 `VET_BaseZombieCleared`），无论开关状态均禁止一键拆除。
  - 搬运按「普通容器 → 需撬开容器 → 加锁容器」顺序执行，确保地上或普通容器新捡到的撬棍/开锁器当次即可生效；对应开关打开时免工具直接开。
  - `上锁容器直接打开` 关闭时，每个加锁容器正常消耗背包或后备箱里 1 个开锁器（`20320`），不够则能开几个开几个并在结果 toast 提示「开锁器不足，N 个加锁柜子未开」；若因背包与后备箱全满导致一件都没搬出，则退回该开锁器且不写解锁标签，绝不白耗。
  - `需撬开的容器直接打开` 关闭时，只要背包或后备箱有 1 把撬棍（`20330`）即可全部撬开且不消耗撬棍；没带撬棍则跳过并在结果 toast 提示「缺少撬棍，N 个需撬开容器未开」。
  - 成功搬出至少 1 件物品后置 `HasSearched = true`、`IsBagLocked = false` 并通过 `TagManager.AddTags` 写入该容器的解锁标签与任务标签，避免满包残留物品后界面仍显示「解锁/撬开」或下次重复耗开锁器。
- **拆除类口径**（三条都要记住）：
  1. 候选 = 仅检查 `FurnitureFunc` 中某功能的 `ActionIds` 是否含 `Config_Action.EffectConfigID == 199` 的动作（覆盖探索图正常交互里的「回收」「拆除」「拆卸」「搬走」「拆除回收」「撬开坏门」）。不写死功能 id。**不能**用 `Config_Furniture.RemoveFunc`（如 299）：反汇编确认该字段只在 `BattleLogicWorld.IsPlanMode`（家园规划模式，`Furniture.BuildPlanModeBtnDataList`）读取，探索图不可进规划模式、普通选中（`Furniture.BuildBtnDataList`）从不读取它；社区检修小屋（1000）的床、柜子等 17 件家具虽残存 `RemoveFunc=[299]` 但探索图原版不可拆。
  2. **不能**按摆放表 `Config_GuidanceFurniture.CanRemove` 判定：探索图 740 处摆放里 739 处为真，连楼梯都是。
  3. 楼层通道（`FuncType 7`）、买车 / 整理后备箱入口（`FuncType 8 / 9`）、`InstanceId == VehicleConfig.TrunkOwnerId` 的实体显式排除；前作的「非储物家具」名单**不照搬**（它会漏掉检修小屋的「材料堆」容器拾取）。
- **材料直接进背包**：按 cfgId 汇总后逐组 `TryAddItemToBag(目标, cfgId, n, …, 空回调)`，每组发放前先对当前状态 `CanBagAcceptNewItem`。`TryAddItemToBag` 不是原子的（材料堆叠上限 1，n 件逐件放入，放一半也会返回失败），所以发放前先记目标包的实例快照；任一组不成立就按快照恢复（新增实例 `ForceRemoveItem`、增量 `ReduceItemCountByInstance`），再试后备箱，两处都不行就不拆。拆除调用抛异常且家具实体仍在时同样恢复；家具实体已不在则视为已拆。材料要么全发、要么一件不发。`BatchCostItems` 不能用于恢复：它对后备箱这类非 agent 的 owner 取不到物品。
- **拾取型家具收尾**（功能 1765）：原版只在背包界面关闭时（通知 1073）移除取空的拾取型家具；本 mod 不经过背包界面，所以搬空后按同一条判定（已空 ∧ `CanDemolish`）自行移除，不计数。
- **家具剧情（v1.7；串行防覆盖改造）**：楼层范围内带剧情、且剧情「已激活未完成」的家具，开启「自动打开家具剧情」后逐段打开剧情窗口：`Ac_TriggerUI_Open.SendAction(剧情 id, false, 家具实例 id, 家具配置 id, 零向量, 单位朝向)`，与原版放大镜图标触发后的调用逐参一致。队列分三档排序：第 1 档为纯查看/纯蓝图剧情，第 2 档为立即触发事件的剧情（`Config_RewardSet.ActiveEvent / ActiveStory / UnlockSystem`），第 3 档为可能触发异步延迟事件的无蓝图 `AddTag` 剧情（如导弹运输框堆），永远排在整轮队列最后；每次关窗后不立即顶出下一段，而是等待 `WebUI_TriggerUI` 与 `WebUI_EventChoice` 均关闭、`DynamicEventManager._explorePopupEventId == 0 && !_choicePanelOpen && !IsChoiceUIShowing` 且 `VetPlanProgress._strikeEventPending == 0`，进入异步延迟等待超过 0.3 秒时通过 toast 提示「正在等待后续剧情事件，请稍候…」，并在选择型事件（`DynamicEvent_ChoiceSelected`）后多留 6 帧缓冲等待 `ShowExploreChildAfterPanelClosed` 弹出子事件，确保一个剧情及其整条关联事件链完全收尾后再开下一段。点确认广播 `PromptTrigger_StoryCompleted(剧情 id)`，点 ✕ 只广播 `ResumeBattleLogic`（剧情保持未读）；本 mod 订阅这两条通知及 `DynamicEvent_ChoiceSelected / DynamicEvent_EndResult / DynamicEvent_ChoiceUIClosed` 推进队列，仅在过渡帧或延迟事件倒计时期间短暂唤醒 `ElRunner`，平时零轮询、不叠窗。剧情未读的家具无论开关如何都不拆、拾取型也不收尾移除。不要用展示模式（第二参 `true`）：那条路点确认也不发完成通知。
- **不替玩家使用物品**（v1.9）：场景里头顶有放大镜图标的只有 `Furniture` 实体（含笔记本、相框、手机这类看着像物品的道具）；地面掉落物（`DropItem`）没有剧情成员，选中只有「拾取 / 割开」，原版拾取（`TryPickupItem` 的全部调用方）也不带任何剧情触发。所以「查看事件」只处理家具剧情；带剧情的物品进背包后与原版一样，由玩家自己点查看。v1.6 的背包物品自动查看属误读，已移除。
- **卡顿**：搬运期间借用 `DropItemManager._groundDockBatching`（同 PreDisasterLoot `BatchGuard`），批末恢复并补推一次。
- 原版的功能条件（撬棍、搬运能力 Lv2–Lv5）不看：「搬走」的障碍物、需撬棍「拆卸」的门，低搬运能力角色也会被清掉（作者定，见 spec §7 / C10）。剧情道具、任务道具、带剧情的容器不做特殊处理，一并收（作者定）。

## 2. 实现

| 部件 | 文件 | 职责 |
|---|---|---|
| 入口 | `ExploreLootPlugin.cs` | cfg + `ElRunner`（默认 `enabled = false`，仅由事件/请求单帧唤醒执行 `Injector.FlushSync` 与 `LootEngine.Pump` 后立即休眠）+ WelcomeTip |
| 上下文 | `LootContext.cs` | 世界 / 地图 / 背包 owner / 后备箱 owner；`Check` 判定 `NotReady / NotPostDisaster / Home / NotExplore / Explore`；`IsExploreMap`（按地图缓存成功结果）；`InFloorScope` 楼层范围 |
| 扫描 | `LootScanner.cs` | 地上 `DropItem` 快照 + 家具一遍过：有物品的容器（附带锁分类）、可拆家具、拾取型家具、带剧情家具；`IsExcluded` / `HasDemolishOp` / `IsPickupOnly` 三条口径 |
| 锁与工具 | `LootLocks.cs` | 按 `FurnitureFunc` + `ConditionSet` + `TagManager` 判定容器是否仍加锁/需撬开，校验撬棍（`20330` 不消耗）、消耗开锁器（`20320` 1 柜 1 个）及写入解锁/任务标签 |
| 任务门控 | `LootQuestGuard.cs` | 识别前置任务标签门控（`EventTag`）与开箱任务副作用（`AddTag / ActiveEvent / ItemChange`）容器并随 `AutoStory` 统一放行或跳过；保护带未完成任务事件或条件门控的可拆家具不被误拆 |
| 拆除 | `LootDemolish.cs` | 材料计数、预检（`CanBagAcceptNewItem`）、发放、回滚、移除家具 |
| 家具剧情 | `LootStories.cs` | 家具剧情分桶排队（普通剧情优先、关联事件剧情在后），等待 `TriggerUI`、`EventChoice`、选项子事件与延迟事件（`VetPlanProgress._strikeEventPending`）逐一收尾后再开下一段 |
| 批量标志 | `BatchGuard.cs` | 搬运期间置 `DropItemManager._groundDockBatching = true`，`finally` 恢复并 `PushGroundDock()` 一次 |
| 引擎 | `LootEngine.cs` | 请求队列 `Enqueue / Pump`（入队即唤醒 `ElRunner`，单次最多执行一个 Run）、`Scan`、`Run` 与计数 |
| 注入 | `Injector.cs` | 事件订阅、`WebUI_CoreUI1` 回调绑定、page.js 注入与状态推送、结果 / 提示推送 |
| 注入辅助 | `InjectorSupport.cs` | page.js 加载与 JS 转义、追踪文件 `ExploreLoot_trace.txt` |
| UI | `page.js`（EmbeddedResource） | 按钮 / 确认框 / toast |

### cfg 配置表

| 键 | 默认 | 说明 |
|---|---|---|
| General.Enabled | true | 总开关（ModCenter 面板启停位，仅启停）；关闭 = 不注入不执行，重启级 |
| Debug.Verbose | false | 扫描摘要行 |
| 拾取内容.上锁容器直接打开 | true | 为假时，当前仍加锁的容器正常消耗背包或后备箱里的开锁器（`20320`，1 柜 1 个），不够则能开几个开几个并提示未开数量 |
| 拾取内容.需撬开的容器直接打开 | true | 为假时，当前仍需撬开的容器检查背包或后备箱是否有撬棍（`20330`，有 1 把即可且不消耗），没带则跳过并提示未开数量 |
| 拾取内容.拆除可拆家具 | true | 为假时不收集可拆家具 |
| 拾取内容.自动打开家具剧情 | false | 默认关闭（开启存在跳过或无法触发部分剧情的风险）；为假时不收集剧情家具，放大镜和对应家具原样保留 |

前三项默认开启、「自动打开家具剧情」默认关闭（开启时在面板提醒横幅、开关说明与一键拾取确认框均提示风险）。全部在扫描时读配置（`LootScanner.CollectFurniture`），所以确认框、「没有可拾取的物品」的判定与实际执行一致；ModCenter 页可直接改（清单 `groups`「拾取内容」，徽标 `now`），不用重启。上锁与撬开按 `Config_FurnitureFunc.BtnName_Local` 含「解锁」/「撬」区分（12-05 表：解锁类 8 种家具、撬开类 41 种，没有两者都带的）；一个容器对应的开关任一为假即跳过。被跳过的容器原样保留，里面的物品不动、也不拆它；未读剧情的家具无论开关如何都不拆、不收尾。

去向算法（`LootEngine.Run`）：先地面，再容器，拾取型收尾，再拆家具，最后打开家具剧情。四个内容开关在扫描时生效（见上表）。地面：进背包，失败进后备箱，仍失败留在地上。容器：进背包 → 余量进后备箱 → 余量留原容器。拆家具：容器必须已空；材料进背包 → 后备箱 → 不拆（计入「未拆」）。执行前主角所在地图与扫描时（弹出确认框那次）不一致则整次不执行。执行为同步单帧，所有游戏调用逐个 `try/catch`，单件失败只计数不中断。

## 3. 契约（改前必读）

页面 → C#：页面调 `window.parent.postMessage({ type: 'EL_LOOT', data: { kind }, sourcePageId: 'CoreUI1' }, '*')`（`'scan'` / `'run'`），由 Root.html 转发为 Vuplex 协议 3（`3\x1ECoreUI1\x1EEL_LOOT\x1E...`），命中 `WebUI_CoreUI1` 上通过 `WebUIVm.RegisterCallback` 注册的原生回调（注册异常则由 `IWebView.MessageEmitted` 兜底识别）。`EL_LOOT` 与事件实体 id `-0x50454C01` 全局唯一，不得更改。

C# → 页面：`ExecuteJavaScript` 进 `#CoreUI1` 的 `contentWindow` 调页面全局函数；脚本返回 0（页面未就绪）/ 1（函数缺失或抛错）/ 2（成功），失败由 C# 警告一次。

| 页面全局函数 | 参数 |
|---|---|
| `__elState({on, demolish, diag})` | 按钮显隐；`on` 为假时同时关确认框；`diag` 存到 `window.__elDiagText`；`demolish` 决定悬停说明是否带「，并拆除可拆家具」 |
| `__elAsk({ground, box, demolish, trunk, demolishOn, openLock, openPry, autoStory})` | 弹确认框（`trunk` 决定去向文案；`demolishOn / openLock / openPry / autoStory` 决定开锁、拆除与自动剧情风险提示文案；数量仅供调试） |
| `__elResult({bag, trunk, demolished, left, kept, story, lpUsed, lpMiss, pryMiss, ms})` | 关确认框、恢复按钮、出结果 toast（含开锁器消耗、开锁器不足未开数、缺撬棍未开数及排入的家具剧情段数） |
| `__elToast({text})` | 恢复按钮、关确认框、出 toast |

- 页面守卫 `window.__ElInstalled`；页面被游戏重建后由 `IWebView.MessageEmitted` 收到 `2\x1ECoreUI1\x1E`（或 `1\x1E` Root 重载）触发即时重装与状态推送。
- 请求在 `ElRunner.Update` 里执行（主线程、不在 WebView 回调栈内，执行完立即 `enabled = false`）。
- 页面重载：进入探索时游戏给 CoreUI1 换 URL（整页重来）。收到就绪消息 `2␟CoreUI1␟…` 即强制重装并重推状态。**消息前缀必须用拼接**（`"2\x1E" + PageId + "\x1E"`），不能合并成单个字面量——C# 的 `\x` 贪吃十六进制，`"2\x1ECoreUI1\x1E"` 会编译出 U+01EC，永远匹配不上。
- Root 挂钩（`EnsureRootHook`，每个 Root 文档装一次）：包装 `window.notifyPageReady`，页面可见之前调用 `__ElRootInstall()` 重装并套用 `window.__ElRootState`；另挂 `#CoreUI1` 的 `load` 事件和 `#iframe-container` 的 MutationObserver 兜底。
- 挂载时机：`page.js` 等 `#app.__vue_app__` 出现后再挂；挂载点未出现时用 MutationObserver 等它插入的同一刻。页面加载中直接找 `.vertical-tools` 会挂进 Vue 的原始模板节点，随后被丢弃。监听器必须挂在 `document` 上（装入时 `<html>` 可能还不存在，挂 `documentElement` 会直接失败且无人重试）；`__elState` 每次套用状态时也调用 `ensureMount()`。
- 注入脚本返回 `r|已挂载|readyState|iframe display|iframe visibility`，异常返回 `ERR:信息`；Root 挂钩通过 `3␟CoreUI1␟EL_LOOT_UI␟{…}` 报回。结果追加到 `BepInEx\ExploreLoot_trace.txt`（游戏日志退出时会丢尾部，排查按钮问题以这个文件为准）。
- 家具普查：每次扫描把地图里的家具按类写进追踪文件，`census map=<地图> <类别>: <名称>×<数量>(<物品数>) …`，类别有 容器 / 空容器 / 非容器 / 排除（楼梯、载具入口等，括号内是其自身包里的件数）/ 范围外 / 跳过，最后一行是地上物品与容器计数。用于排查「拾取到的物品很少」是地图本来就没东西还是漏收。
- 按钮是 CoreUI1 原生同款图标方块按钮（`ui-btn icon-sq interactive-btn has-entry-tip`，内联 Material Icons `move_to_inbox`，带 `aria-label` 与 `data-interactive`），插在 `.vertical-tools` 最上方（该列自底锚定，不影响手机 / 背包位置），悬停说明用原生 `.entry-tip`。找不到 `.vertical-tools` 时退到 `.bottom-left`（CoreUI1 没有这个类）。元素 id 与样式类前缀 `ell`（避开 `el-` 这类常见全局样式名）。
- 文案：`unavailable` → 「当前不在探索地图，未执行」；`empty` → 「没有可拾取的物品」。确认框正文「将拾取本区域所有已加载楼层中地上和容器里的物品」+ 括号（默认「含上锁容器，不消耗开锁器和撬棍」；关了上锁直接打开「上锁容器正常消耗开锁器，需撬开的不用撬棍直接打开」；关了撬开直接打开「上锁容器不用开锁器直接打开，需撬开的需带 1 把撬棍且不消耗」；两个都关「上锁容器正常消耗开锁器，需撬开的需带 1 把撬棍且不消耗」）+（拆除开关为真时）「，并拆除所有带拆除操作的家具（含障碍物和门），材料直接进背包」+（自动打开家具剧情开关为真时）「，并逐段自动打开家具剧情（注意：自动触发存在跳过或无法触发部分剧情的风险）」+「。」。结果 toast 主句「拾取 N 件」，依次追加「，其中载具 M 件」「，消耗 K 个开锁器」「，拆除 D 件家具」「，J 件留在原处」「，X 件家具未拆」「，开锁器不足，Y 个加锁柜子未开」「，缺少撬棍，Z 个需撬开容器未开」「，已打开 S 段剧情」；若仅剩缺工具未开的容器则直接提示缺开锁器/缺撬棍，不再误报「背包已满」。
- 每次执行后打一行 `[ElLoot] 完成 背包=… 载具=… 拆除=… 材料=… 留原处=… 未拆=… 剧情=… 耗时=…ms`；状态变化时打一行 `[ElLoot] 状态 <判定>:<地图>:<有载具> | map=… ws=… home=… explore=…`。

## 4. 依赖

本 mod 不使用 Harmony。存在性核对（gamekb `2026-12-19_27500070`）：

- `DropItemManager`：`_dropItems`、`_groundDockBatching`、`TryPickupItem`(4 参)、`PushGroundDock`
- `ItemManager`：`GetItemDataList`、`TryMoveBagAll`、`TryQuickMoveItems`、`TryAddItemToBag`(20 参)、`CanBagAcceptNewItem`、`ForceRemoveItem`、`ReduceItemCountByInstance`
- `AE_DisableFurniture`：`CanDemolish`、`DemolishFurniture`
- `AgentManager`：`agentList`、`GetLeadingRole`、`GetAgent(long)`、`GetHomeMapId`、`IsHomeMap`；`AgentTools.GetAgentComponent<UserComponent>`；`UserComponent.MapConfigId`
- 家具剧情：`Furniture.GetStoryId`、`GetValidStoryId`、`IsStoryViewableInCurrentMode`（私有静态）、`BattleLogicWorld._PromptTriggerManager`、`BattleLogicWorld._DynamicEventManager`、`PromptTriggerManager.IsStoryActive` / `IsStoryCompleted`、`DynamicEventManager._explorePopupEventId` / `_choicePanelOpen` / `IsChoiceUIShowing`、`VetPlanProgress._strikeEventPending`、`ReduxUISystem.IsUIActive`（`WebUI_TriggerUI` / `WebUI_EventChoice`）、`Ac_TriggerUI_Open.SendAction`（6 参）
- `ConfigManager`：`IsSameFloorScope`、`GetFloorGroupHub`、`Get_Config_MapPoint`、`Config_MapPoint.PointCategory`、`Get_Config_Furniture`、`Get_Config_FurnitureFunc`、`Get_Config_Action`、`Get_Config_ConditionSet`、`Get_Config_Story`、`Get_Config_RewardSet`、`_Config_Furniture_Dict`；`CatExploreEntryRule.IsVisitMap`
- `Config_Furniture`：`BagId`、`FurnitureFunc`、`RemoveGet`；`Config_FurnitureFunc`：`FuncType`、`ActionIds`、`BtnName_Local`、`VisibilityConditionSetId`、`ConditionSetId`、`RewardSetId`；`Config_ConditionSet`：`EventTag`、`EventNoTag`、`BagRequire`、`ItemNeed`；`Config_Action.EffectConfigID`；`Config_Item.Life`；`Config_Story.RewardSetId`；`Config_RewardSet.{ItemCost, ItemChange, ActiveEvent, ActiveStory, UnlockSystem, AddTag, UnlockProductionCraft}`
- `BattleLogicWorld`：`_AgentManager`、`_ItemManager`、`_DropItemManager`、`_GameTimeManager`、`_TagManager`（`HasTag` / `AddTags`）；`GameTimeManager.WorldStateType`、`GetTotalSeconds`；`BattleShowWorld._mapConfigId`；Redux `State_Data_Player.{PlayerId, MapConfigId}`
- `Furniture`：`InstanceId`、`AgentConfigId`、`MapConfigId`、`IsBagLocked`、`HasSearched`；`ItemData.InstanceId`、`ItemData.ItemConfigId`、`ItemData.ItemCount`
- `VehicleConfig`：`HasVehicle`、`TrunkOwnerId`
- `EventDispatcher.RegisterNotify_Global`（`EnumNotify_Common.LoadingEnd`、`EnumNotify_Lifecycle.BattleLoadReady`、`EnumNotify_Lifecycle.ResumeBattleLogic`、`EnumNotify_MapJump.MapJumpFinished`、`EnumNotify_MapJump.UpdateMapConfigId`、`EnumNotify_Disaster.DisasterTransitionStart`、`EnumNotify_Guide.PromptTrigger_StoryCompleted`、`EnumNotify_DynamicEvent.DynamicEvent_ChoiceSelected`、`EnumNotify_DynamicEvent.DynamicEvent_EndResult`、`EnumNotify_DynamicEvent.DynamicEvent_ChoiceUIClosed`）
- `WebUILayer.PageMap`、`WebUIVm.RegisterCallback`、`Vuplex.WebView.IWebView.MessageEmitted`、`SceneManager.sceneLoaded`
- WebUI：`CoreUI1` 页 `.vertical-tools`、`.ui-btn.icon-sq.interactive-btn`、`.has-entry-tip` / `.entry-tip` / `.entry-tip-title` / `.entry-tip-body`、`.icon-svg`；`Root.html` 协议 2/3 中继

## 5. 已知边界

- 首测与复测按钮都不出现，四层原因，均已修复：① 注错了页面（CoreUI0 → CoreUI1）；② `page.js` 在 Vue 挂载前挂进原始模板节点，被 Vue 丢弃；③ 页面就绪消息前缀的 C# 转义 bug（U+01EC），页面重载后从不重装；④ 切图瞬间 mod 是在页面刚开始加载、连 `<html>` 都还没解析出来时装入的（游戏内追踪：`push … -> 2|0|loading`，随后 `load` / `ready` 时仍是 `1|0`）；`page.js` 把监听器挂在 `<html>` 上，那一刻挂不上就直接放弃，之后不再重试——改为挂在 `document` 上，并且每次套用状态时也尝试挂载。
- 游戏内是否已解决以作者复测和 `BepInEx\ExploreLoot_trace.txt` 为准。
- 家具剧情（v1.7）未实机验证：依据是反汇编读出的原版调用与窗口两种关法的通知（点确认发完成通知、点 ✕ 只发恢复战斗），最坏情况是窗口不出现或只开第一段（追踪文件 `story open id=…` / `story closed id=…` 行）。
- 尚未实机验证：`VERIFY.md` 全部待作者执行；spec §13 的 C1–C11 校准点未落实前不得当作事实引用。
- 表数据有两份快照：12-05（1.1.22650）与 12-22（1.2.24613，gamekb `2026-12-22_27567359`）。拆除类分布、拾取型家具处数等统计仍是 12-05 口径；串门两图与城郊装备基地的事实取自 12-22。两份之间新增 16 张表、约 9,500 行、3 个探索点，另有约 300 处摆放的物品清单和 148 件家具的储物格改动，旧统计数字可能已偏。
- 留在原处的物品下次是否还在，取决于原版对场景的存档行为，本 mod 不记进度。
- 材料发放的 `startTime` / `timeLeft` 取自 `GameTimeManager.GetTotalSeconds()` 与 `Config_Item.Life`；材料不会腐坏，取值不影响结果。
- 若实机发现脚边出现材料或包内残留材料：核对 `LootDemolish.Restore`（按实例恢复）并上报。
- 首版只走独立仓 `release.ps1`，未登记套件。

## 6. 迭代维护清单

- 新增 Harmony 补丁前先核对套件内其他 mod 的挂点（见 PreDisasterLoot DESIGN §6 的崩溃记录）。
- 改 page.js 行为或文案 → 同步 spec §9 / §10、本文 §3 与 `VERIFY.md`。
- 游戏更新后：核对本文 §4 的成员名；开 `Debug.Verbose` 确认带拆除操作的家具有 action `EffectConfigID == 199`（C8）。
- 实机校准点有结论后 → 从本文 §5 与 spec §13 移除，结论写进 §1。
- 发版：版本号由作者定义于 csproj（`ExploreLootPlugin.Version` 同字面）；单 mod 发版 = 本仓 `.\release.ps1`。
- 改 `Injector.cs` 的消息前缀时保持字符串拼接，不要合并成单个字面量（C# `\x` 贪吃十六进制）；`page.js` 的挂载必须先确认 Vue 应用已挂载，监听器挂 `document` 而不是 `documentElement`。
