# SurvivalLog.ExploreLoot — 灾后野外探索一键拾取（设计文档）

日期：2026-12-20 ｜ 状态：已批准（2026-12-20，作者指示进入实现计划阶段）｜ 目标版本：v0.1.0（2026-12-22 作者定为首个预览版；2026-12-20 原定 v1.0.0，未发布过）
依据：gamekb `2026-12-19_27500070`（dump.cs 行号与反汇编二进制；其 `GameAssembly.dll` SHA256 与本机已安装游戏一致）与 `2026-12-05_27111138`（tables 快照；较旧，表相关事实须实机复核，见 §13）。2026-12-22 起另有 `2026-12-22_27567359`（当前安装版本的二进制、类型清单与 1.2.24613 全表），§19 及之后的事实以它为准。
前作：`PreDisasterLoot`（灾前一键拾取，`../PreDisasterLoot/docs/superpowers/specs/2026-11-27-pre-disaster-loot-design.md`）。骨架、卡顿对策、页面契约直接沿用，本文只写差异。
修订：v1.1（2026-12-20）——**拆除范围放宽**。作者指示：不限容器型家具，只要带拆除类操作都拆。取证据此改写 §3.4（探索图家具的四种拆除类操作），§2、§6、§7、§9、§12、§13、§14、§16、附录 A 同步。
修订：v1.2（2026-12-20）——builder 审阅后：更正拾取型家具的原版移除时机（关背包界面时，不是切图时）并补 §7 第 2b 步；`TryAddItemToBag` 失败路径反汇编落实（§3.5、C4）；前作排除名单不照搬（§6）；C2 退路更正。
修订：v1.7（2026-12-21）——**新增家具剧情自动打开**：带剧情的家具（文件堆、货车、收银台等）拾取后自动打开其剧情窗口，关掉一段自动开下一段；剧情未读的家具本次不拆（§17.2）。
修订：v1.8（2026-12-21）——更正 §17.1 剧情窗口的关闭事实：9014 只在点确认时发，点 ✕ 只发 `ResumeBattleLogic`；§17.2 改为两条通知接续。拾取型带剧情家具在剧情未读时也不收尾移除。
修订：v1.9（2026-12-21）——**撤销自动查看**：作者澄清「查看事件」指场景里头顶有放大镜图标的家具与道具（均为 `Furniture` 实体），不含背包物品，原版拾取也不自动使用物品。v1.6 的背包物品自动查看整体移除，§17 改写为只含家具剧情。
修订：v1.10（2026-12-21）——**新增四个内容开关，默认全开**（§18）：上锁容器直接打开、需撬开的容器直接打开、拆除可拆家具、自动打开家具剧情；默认行为不变，确认框与悬停说明随开关变化。
修订：v1.11（2026-12-22）——**排除串门场景**（§19）：新表对比发现「修东西的人家」「种花姐姐家」在配置里也标成探索点，按原规则会被搬空并拆光家具；改用游戏自己的拜访场景判定排除。同时加家具普查追踪（排查「拾取到的物品少」）。
修订：v1.12（2026-12-22）——版本号定为 v0.1.0，作为首个预览版发布（作者定）。
修订：v1.6（2026-12-20）——**新增自动查看**：拾取后对本次收进背包的「查看类」剧情物品，替玩家向游戏排入它们自己的查看动作，剧情、奖励、配方解锁由游戏原生完成（§17）。
修订：v1.5（2026-12-20）——按钮不出现的原因逐层查清并修复（游戏内追踪文件 + 游戏同构测试页实证）：① 注错页面（v1.4 已改）；② `page.js` 会在 Vue 挂载前把按钮挂进原始模板节点，随后被 Vue 丢弃——改为先确认 Vue 应用已挂载，用 MutationObserver 在挂载点出现的那一刻挂载；③ 页面就绪消息的前缀写成了单个字面量 `"2\x1ECoreUI1\x1E"`，C# 的 `\x` 贪吃十六进制，`\x1EC` 被编译成 U+01EC，前缀永远匹配不上，页面重载后从不重装——改为拼接，并在 Root 页面挂钩 `notifyPageReady`，页面变为可见之前就装好按钮；④ 切图瞬间 mod 是在页面刚开始加载、连 `<html>` 都还没解析出来时装入的（游戏内追踪：`push … -> 2|0|loading`，随后 `load` / `ready` 时仍是 `1|0`）；`page.js` 把监听器挂在 `<html>` 上，那一刻挂不上就直接放弃，之后不再重试——改为挂在 `document` 上，并且每次套用状态时也尝试挂载。全程事件驱动、无轮询。注入结果写入 `BepInEx\ExploreLoot_trace.txt`（§3.6、§10、§14、§16）。
修订：v1.4（2026-12-20）——实机首测按钮不出现：灾后 HUD 是 `CoreUI1` 不是 `CoreUI0`，改注入 CoreUI1；按钮悬停说明改用 CoreUI1 原生 `.entry-tip`（§3.6、§9、§10、§14、§16）。用浏览器加载 CoreUI1 镜像实测，按钮出现在左下图标列。
修订：v1.3（2026-12-20）——最终审阅后修正四处，均为反汇编 / 表数据实证：① 原版 `IsExploreMap` 比预想的宽（灾前商店、卧室也算），改为自判 `PointCategory == 2`（§3.1、§5、C1）；② 漏统计了「回收」（功能 1764，与「拆除回收」同一动作，探索图 99 处，多为非容器家具），拆除类实际是五种、164 处（§3.4、§6、§12）；③ `BatchCostItems` 对后备箱是空操作，回滚改为按实例恢复（§3.5、§7、§14）；④ `TryAddItemToBag` 不是原子的，逐组发放前重新预检，失败按发放前快照恢复（§3.5、§7）。另：确认后所在地图与扫描时不一致则不执行（§7）。

决策来源说明：带「作者定」的条目出自 2026-12-20 的确认（附录 A）；带「【取舍】」的条目是设计者代做的选择，作者过目即可。

---

## 1. 意图与动机

灾后野外探索图（社区检修小屋、加油站、废弃学校、科技公司、残破超市、废弃医院等）里，地上散落物和各楼层容器要逐个走近、搜寻读条，锁柜还要开锁器或撬棍，家具要逐个拆。重复操作多，还消耗工具。

本 mod 在探索 HUD 加一个「一键拾取」按钮：点一下，把当前副本**所有已加载楼层**的地上物品和容器物品收进背包，背包装不下进载具后备箱，再装不下的留在原处；可拆的家具一并拆掉，材料直接进背包。免走近、不读条、不消耗开锁器和撬棍。

只做搬运编排：全程调用游戏自己的搬运、发道具、拆除函数，不写存档字段，删掉 dll 即还原。

## 2. 目标 / 非目标 / 反目标

**目标**
- 灾后、身处探索图时 HUD 左下出现「一键拾取」按钮；家园、灾前商店不出现。
- 范围 = 当前副本全部已加载楼层（§5 的楼层范围）。
- 拾取对象 = 地面散落物 + 所有储物容器（含上锁、需撬的）内的全部物品；剧情道具、任务道具不做特殊处理，一并收（作者定）。
- 带拆除类操作（拆除 / 拆除回收 / 搬走 / 拆卸）的家具全部拆除，不限容器型；返还材料直接进背包（作者定）。
- 去向固定：背包 → 载具后备箱（有车时）→ 留在原处。全程不往地上掉任何东西。
- 瞬时完成，无可感知卡顿；完成后一条结果提示。
- 装不下的留在原处；下次再进来点一下即接着收，直到收完。

**非目标**
- 不做物品过滤、快捷键、自动模式（进图自动拾取）、进度条。
- 不动没有拆除类操作的家具（货架、楼梯等），不动陷阱与玩家自建物。
- 不记「拾取进度」：每次点击都是对当前场景做一次完整扫描（§7）。
- 不改探索暴露值、游戏时间。

**反目标（做成了也算失败）**
- 物品丢失或复制：任何一件物品只能出现在「原处 / 背包 / 后备箱」三者之一；拆家具的材料要么全发、要么一件不发（§7 第 3 步）。
- 往地上掉东西，或把东西掉在主角脚边。
- 拆了不该拆的：楼梯等楼层通道、载具入口、玩家自己的东西。
- 写存档结构、改配置表；注入或调用失败导致游戏 UI 崩溃 / 黑屏。
- 单帧冻结超过约 100 ms 仍不处理。

## 3. 事实依据（已核实）

### 3.1 探索图与楼层

- 原版的「探索图」判定 `ExploreSearchStateManager.IsExploreMap(int mapConfigId)`（dump.cs:591064）反汇编后是：`PointCategory == 2`，**或 `PointCategory == 1` 且 `Type != 1`**——后半条把灾前商店、邻居家、卧室、未知地点也算进去，比本 mod 需要的宽。所以本 mod 不调它，自己判：`hub = ConfigManager.GetFloorGroupHub(mapId)`（≤ 0 时用 `mapId`），`Get_Config_MapPoint(hub)?.PointCategory == 2`。
- `Config_MapPoint.PointCategory`（12-05 快照）：1 = 家与灾前商店（家、特价超市、装修公司、二手车行、农贸市场、未知地点、NPC 家、卧室 8、便利店、工具店、地下室 101、二楼 102）；2 = 探索副本（1000 社区检修小屋、1001 加油站、1002 废弃学校、1003 科技公司及其楼层 10031 / 10032、1004 残破超市、1005 废弃医院）；3 = 功能点（幸存者营地、回收站、育苗棚、堆肥场、安全屋、公寓、工作间、大本营、地下室、岗哨）。
- 楼层范围：`ConfigManager.IsSameFloorScope(int mapIdA, int mapIdB)`（72229，public）；同族还有 `GetFloorGroup`（72217）、`GetFloorGroupHub`（72226）、`IsFloorGroupMap`（72220）。原版 `FurnitureLootManager.RefreshForCurrentMap` 与 `AgentManager.GetLootFurnitures` 都用 `IsSameFloorScope` 圈定「整栋」范围。
- `AgentManager.GetLootFurnitures(int mapConfigId, int playerSelectId, bool onlyVisible = false)`（514619，public）会按可达性过滤（反汇编见 `IsReachableContainer`），不适合「全部楼层」，本 mod 不用。

### 3.2 物资生成时机

`FurnitureLootManager.OnMapJumpFinished → RefreshForCurrentMap`（类在 568838；反汇编 RVA 0x33DC590）：以 `GetFloorGroupHub` 为范围取全部物资容器，逐个 `FurnitureLootTools.FillRandomLoot`，随后 `ApplyRoleFixedItems`、`QuestItemDrop.ApplyOnEnterMap`、`InsightStashDrop.ApplyOnEnterMap` 等。即**进副本时整栋楼层的容器物资已一次生成**，不存在「搜索时才抽取」。所以没去过的楼层也在「已加载」范围内。

### 3.3 容器与锁

- 容器统一是 `Furniture` 实体（516177），`Config_Furniture.BagId > 0` 即储物容器；物品挂在 `ItemManager`，owner id = `furniture.InstanceId`。
- `Furniture.IsBagLocked`（属性 516432，public setter）、`Furniture.HasSearched`（516433，public setter）都只是标志位；上锁时 `ItemManager.IsBagLockedBlocked`（574392）拒绝搬运。
- 原版开容器路径（`Config_FurnitureFunc`，12-05 快照）：未搜过的显示「搜寻 / 搜索 / 清点物资」（1721 / 1726 / 1506 / 215，动作读条 60 游戏秒）；上锁的显示「解锁」（1102 / 1502 / 1832…，开锁器）或「撬开 / 强行开启」（1501 / 1740…，提示「需要消耗 1 把撬棍」）。工具消耗与读条都发生在动作里，直接搬数据不经过动作。
- 拾取型家具（功能 1765「拾取」；12-05 快照探索图里 55 处：书本、办公用品、垃圾桶、血袋、食材、零食等，都是只有这一个功能的容器）。原版在**背包界面关闭**时（通知 `EnumNotify_Furniture.PickupFurnitureBagClosed = 1073` → `FurnitureLootManager.OnPickupFurnitureBagClosed`，568883，RVA 0x33DC2E0）对「功能含 1765 ∧ 包内已空 ∧ `CanDemolish`」的家具调 `DemolishFurniture`。本 mod 不经过背包界面，所以搬空后自己按同一条判定收尾（§7 第 2b 步），否则会留下空壳。【取舍，审阅提出】

### 3.4 拆除

- `Config_Furniture.RemoveFunc`：家具的「拆除」入口功能 id（表里取值只有空或 299）；`RemoveGet`：拆除返还的材料列表，**每个元素 = 1 件**（例：纸箱子1 = `[20001, 20004]`，一箱啤酒 = `[20004, 20004]`）。功能 299「拆除」的确认文案：「该操作无法撤销且只返还部分材料」。
- 原版拆除链路 = `AE_DropFurnitureRemoveGet.Run`（反汇编 RVA 0x31BDBF0）：`CanDemolish` 通过后，在家具位置按 `RemoveGet` 逐条 `DropItemManager.DropItemAtPosition`（**掉在家具原地**）→ `AE_DisableFurniture.DemolishFurniture`（526955，public static）移除家具。逐条之间无随机。
- `AE_DisableFurniture.CanDemolish(Furniture)`（526958，public static）= `TryGetDemolishBlockTip`（526961）为空。拦截原因（反汇编）：压缩机 / 染缸 / 饲料机忙碌、机器人坞、子槽被占用、发电机 / 取暖器未关、设备使用中。它**不**看撬棍、搬运能力这类功能条件。
- 探索图的家具来自 `Config_GuidanceFurniture`（`ChapterType == 5`；12-05 快照共 740 处摆放、305 种：1000 检修小屋 18、1002 学校 204、1003 / 10032 公司 134 + 155、1004 超市 35、1005 医院 194）。其中带拆除类操作的共 **164 处**，分五种：

| 操作 | 功能 → 动作 | 原版门槛 | 摆放数 | 典型家具 | 返还 |
|---|---|---|---|---|---|
| 回收 | 1764 → 1943（`EffectConfigID` 199），文案「拆解后回收部分材料」 | 条件集 2002 | 99（37 种，集中在 1003 / 10032） | 显示器 ×17、洗手台 ×9、笔记本电脑 ×9、纸巾盒、台式电脑、废旧机柜、主机、取款机、微波炉、打印机；多数不是容器 | `RemoveGet` |
| 拆除 | `RemoveFunc`（299）→ 199 | 无 | 17 | 工具箱、纸盒、沙发、电脑、金属柜、单人床、砖堆、材料堆 | `RemoveGet` |
| 搬走 | 1729 → 199；1732–1735 → 199 | 无；搬运能力 Lv2–Lv5（条件集 9130–9133） | 36 | 杂物堆、课桌椅堆、储物柜排、病床、大型医疗设备、路障 | 无 |
| 拆除回收 | 1871 → 1943 | 条件集 2029（有撬棍） | 9 | 灭火器、打印机、收银台、咖啡机、酒架 | `RemoveGet` |
| 拆卸 | 1761 → 199 | 条件集 9101（有撬棍） | 3 | 损坏的门 ×2、封堵的门 | 无 |

- 「搬走」的说明文案是「推开这堆障碍物」「挪开笨重的家具（需搬运能力Lv4）」，作用是清障，不拿材料；它与拆除共用动作 199（`EffectConfigID` 199）。
- **不能按摆放表的 `CanRemove` 判定能否拆**：740 处里 739 处为真，连楼梯（90111 / 90112 / 90254 / 90255，功能「上楼 / 下楼」，`FuncType 7`）都是真；唯一为假的是剧情家具「受困的退伍军人」（42013）。
- 其余 521 处（货架、储物柜、课桌椅、售货机等）没有拆除类操作，原版不给拆，本 mod 也不拆；另有 55 处是拾取型（§3.3）。「回收」v1.2 曾被漏统计，所以旧版里「洗手台等 108 处不拆」的说法作废。
- 载具入口家具（购物车 315–319 / 9299、探索手推车 451 / 452）`BagId = 0`、`RemoveFunc` 为空，唯一功能是「整理后备箱」（`FuncType 9`）。车辆展示件 1026 / 1027 / 1028 虽 `BagId = 2003`，但无功能、不可拆，且已在前作的排除名单里。

### 3.5 材料直接进包

- `ItemManager.TryAddItemToBag(long ownerId, int itemConfigId, int itemCount, int startTime, int timeLeft, int useTimes = 0, float timeScale = 1, Func<int,int,int,int,bool> onFailed, …)`（574205，public）：奖励集发道具的同款入口，带失败回调 `onFailed`。
- `ItemManager.AddItem`（574151 / 574154）失败时会调 `DropItemManager.TryDropOverflowItemData` **掉在脚边**，本 mod 不能用。
- `ItemManager.CanBagAcceptNewItem(long toOwnerId, int itemConfigId, int count = 1)`（574413，public）：不改状态的容量预检。
- 反汇编 `TryAddItemToBag`（12-19，RVA 0x3461430）：包放不下时只调用 `onFailed`（第 2 参 = 没放进去的件数）并返回 `false`，函数体内没有任何掉落调用；各失败点都是判空后直接返回，不传回调也不会掉脚边。本 mod 仍然传一个空回调。**它不是原子的**：返还材料 `StackLimit = 1`，一组 n 件走拆分路径逐件放入，第 k 件放不下时前 k−1 件留在包里、只返回 `false`。`CanBagAcceptNewItem`（RVA 0x342A500 → `CanBagAcceptStacks`）只是单次调用的模拟，不跨组合计——所以逐组发放前都要对当前状态重新预检，失败后按发放前的实例快照恢复（§7）。
- `ItemManager.BatchCostItems`（574193）**不能用于回滚后备箱**：它从 `GetAllAvailableItems(targetId)` 取物品，该函数第一步 `GetAgent(targetId)`，后备箱 owner 不是 agent，直接返回空列表（反汇编）。回滚因此按实例做：`ForceRemoveItem(long)`、`ReduceItemCountByInstance(long, int)`，两者都认合成 owner。

### 3.6 HUD 与通道

- **灾后 HUD 是 `CoreUI1`**（`UI/CoreUI1/CoreUI1.html`，标题「灾后世界战斗阶段」，暴露值条、撤退按钮、手机 / 背包都在这页）；`CoreUI1` 是灾前 HUD。v1.0 首版照前作注入了 CoreUI1，实机按钮不可见（日志有 `状态 Explore:1004:True`，说明 C# 侧判定正确、页面注错），v1.4 改注 CoreUI1。
- 左下竖排图标列 `.vertical-tools`（`CoreUI1.html:9556`）：`position: fixed; bottom: 90px; left: 14px`，纵向 flex、间距 12px，**自底锚定**，`v-show="!state.isPlanMode"`。原生子项依次是一次性能力、作战计划、手机、背包，都是 45×45 的 `ui-btn icon-sq interactive-btn has-entry-tip` 图标按钮。CoreUI1 没有 `.bottom-left`，也没有前作的 `.tooltip-wrapper` / `.btn-tooltip`。
- 悬停说明是原生 `.entry-tip`：按钮带 `has-entry-tip`（`position: relative; overflow: visible`），子元素 `.entry-tip` 绝对定位在按钮右侧 53px，`.has-entry-tip:hover .entry-tip` 时才显示；标题 `.entry-tip-title`、正文 `.entry-tip-body`。
- 通道（`WebUIVm.RegisterCallback` + `MessageEmitted` 兜底、零 Harmony、零轮询）原样可用，只是页面 id 换成 `CoreUI1`。

### 3.7 可复用的官方函数（前作已在役）

| 用途 | 签名 | 行号 |
|---|---|---|
| 地上 → 指定 owner | `bool DropItemManager.TryPickupItem(long instanceId, long ownerId, out int pickedCount, bool showPopup = true)` | 560480 |
| 整容器搬 | `bool ItemManager.TryMoveBagAll(long fromOwnerId, long toOwnerId, bool tipOnUntransferred = true)` | 574268 |
| 逐件搬 | `int ItemManager.TryQuickMoveItems(List<long> itemIds, long fromOwnerId, long toOwnerId, bool silent, bool avoidMold = false)` | 574872 |
| 列出容器内物品 | `List<ItemData> ItemManager.GetItemDataList(long ownerId)` | — |
| 批量标志 | `DropItemManager._groundDockBatching`（私有，560368） | 560368 |
| 世界与玩家 | `BattleLogicWorld._AgentManager / _ItemManager / _DropItemManager / _GameTimeManager`；`AgentManager.GetLeadingRole()` / `agentList` / `IsHomeMap(int)`（514523） | — |
| 载具 | `VehicleConfig.HasVehicle()`（99179）、`VehicleConfig.TrunkOwnerId` | 99179 |

`TryPickupItem` 内部无距离校验，且 owner 校验放行后备箱 owner（前作 C4 / C5 反汇编已落实）。

## 4. 方案取舍

### 4.1 做法

| 方案 | 取舍 | 结论 |
|---|---|---|
| A. 沿用前作骨架：零 Harmony，只编排官方函数 | 瞬时、免走近、免工具；与套件内任何 mod 无叠加面 | **选** |
| B. 挂 Harmony 改搜寻 / 开锁 / 拆除动作，去掉走位与耗时 | 动作系统牵扯动画、状态机、读条 UI；套件已知 `HandleCallback` 上叠补丁会崩 | 弃 |
| C. 给主角排队原版动作逐个执行 | 保真，但要走位读条，撬棍照扣，不满足需求 | 弃 |

### 4.2 材料去向

| 方案 | 取舍 | 结论 |
|---|---|---|
| A. 材料直接进背包（`TryAddItemToBag`） | 一步到位，不落地、不散落；包满时「不拆」即可，无需回滚地面实体 | **选**（作者定） |
| B. 照原版掉在家具原地再拾取 | 多一轮地面实体生成与脚边同步；包满时材料散在地上 | 弃 |

### 4.3 卡顿对策

同前作 §4.2 方案 B：借用 `DropItemManager._groundDockBatching`，容器走 `TryMoveBagAll`，不挂补丁。

## 5. 可用范围判定

按钮可用 ⇔ 以下同时成立：

1. **灾后**：`world._GameTimeManager.WorldStateType == PostDisaster(2)`。
2. **探索图**：`curMap` 的楼层组 hub（`ConfigManager.GetFloorGroupHub`，≤ 0 时用 `curMap` 本身）对应的 `Config_MapPoint.PointCategory == 2`（§3.1；原版 `IsExploreMap` 偏宽，不用）。
3. **不在家**：`!am.IsHomeMap(curMap)`（与第 2 条重复，留作保险）。
4. 主角、背包 owner、世界管理器就绪。

`curMap` 取法同前作：主角 `UserComponent.MapConfigId` → `BattleShowWorld._mapConfigId` → Redux。

**楼层范围**：地图 `m` 在范围内 ⇔ `cm.IsSameFloorScope(curMap, m)`。

- 家园（家、地下室、二楼、卧室）、灾前商店：不显示按钮。
- 幸存者营地、回收站等功能点（`PointCategory 3`）不是探索图，不显示按钮。【取舍：与原版搜索标记同口径】
- 载具可用 ⇔ `VehicleConfig.HasVehicle()`；可用时后备箱 owner = `VehicleConfig.TrunkOwnerId`。

## 6. 拾取对象

**纳入**
- 地上：`dim._dropItems` 中 `MapConfigId` 在楼层范围内且 `HasItem` 的全部 `DropItem`。
- 容器：`am.agentList` 中 `MapConfigId` 在楼层范围内、`Config_Furniture.BagId > 0`、且有物品的 `Furniture`。不区分上锁、是否搜过、物品类别。
- 可拆家具：楼层范围内带拆除类操作的任意 `Furniture`，**不要求是容器**。判定（运行时结构判定，不写死功能 id）：① `Config_Furniture.RemoveFunc` 非空；或 ② `FurnitureFunc` 中某功能的 `ActionIds` 含 `Config_Action.EffectConfigID == 199` 的动作（覆盖「回收」「拆卸」「搬走」「拆除回收」，§3.4）。拆的前提：若它是容器则须先清空（本次清空或本来就是空），且 `CanDemolish` 为真。原版的功能条件（有撬棍、搬运能力等级）不看。【取舍，作者可改，见 §13 C10】

**排除**
- 楼层通道（楼梯等，`FurnitureFunc` 含 `FuncType 7` JumpMap）：显式排除，哪怕将来给它配了拆除类操作也不拆。
- `FuncType 5`（拆除包裹）：那是 `BagFurniture` 类，不是 `Furniture`，走原版另一条链路，不在扫描范围内。
- 载具入口与展示件：`FurnitureFunc` 含 `FuncType 8`（买车）或 `9`（整理后备箱）的家具、`InstanceId == VehicleConfig.TrunkOwnerId` 的实体。
- 前作的「非储物家具」名单（`LootScanner.NonStorageFurnitureIds`）**不照搬**：它与探索图摆放只交集「材料堆」9126 一处，而 9126 在 1000 检修小屋是带固定战利品、可拆的容器，应当收也应当拆。【取舍，审阅提出】
- 玩家背包和后备箱里已有的物品、楼层范围以外的地面物品与容器。
- 陷阱（`PlacedTrap`，不是 `Furniture`）。

**不做的事**：不按剧情 / 任务类别过滤（作者定）。后果：带剧情的容器（如货堆 845、货车 882）会被清空；若它可拆还会被拆。原版对「承载家具被拆」有兜底（`DemolishFurniture` 内调 `PromptTriggerManager.OnStoryCarrierRemoved`，按读完处理），不报错，但那段剧情文本会被跳过。

## 7. 去向与执行算法

去向优先级：**背包 → 载具后备箱（仅有车时）→ 留在原处**。任何情况下都不主动往地上生成物品。

记号：`bag` = `am.GetLeadingRole().InstanceId`；`trunk` = 有车时 `VehicleConfig.TrunkOwnerId`，否则 0；「件」= 一个 `ItemData` 实例（堆叠算 1 件）。

```
扫描（点击时，轻量，只数数）
  drops = 地上物品快照
  boxes = 有物品的容器快照（记上锁数）
  可拆数 = 带拆除类操作的家具数（不论有没有物品、是不是容器；不含拾取型家具）
  drops、boxes 皆空且可拆数为 0 → 提示「没有可拾取的物品」，不弹确认
  否则 → 弹确认框

执行（确认后重新扫描一次；全程置 _groundDockBatching，见 §8）
  1) 地面：逐件 TryPickupItem(drop.InstanceId, bag, out n, showPopup:false)
       成功 → bagCount++；失败且 trunk != 0 → TryPickupItem(…, trunk, …) → trunkCount++
       仍失败 → 留在地上，left++
  2) 容器：逐个
       locked = f.IsBagLocked；若 locked 先置 false
       try：
         moved = Move(f → bag)；余量且 trunk != 0 → moved += Move(f → trunk)
         余量留在原容器，left += 余量件数
       finally：
         moved > 0 → f.HasSearched = true；若原本上锁，保持 IsBagLocked = false
         moved == 0 → 恢复原锁标志
  2b) 拾取型家具收尾：对「功能含 1765 ∧ 包内已空 ∧ CanDemolish(f)」的家具 DemolishFurniture(f)
       不发材料，不计入任何计数（与原版关背包时的收尾同一条判定）
  3) 可拆家具：对「带拆除类操作 ∧（非容器，或容器已空）∧ CanDemolish(f)」的家具，逐个
       counts = cfg.RemoveGet 按 cfgId 汇总（可为空，如「搬走」「拆卸」）
       counts 为空 → DemolishFurniture(f) → demolished++，下一个
       目标 = 背包：before = Snapshot(背包)（实例 id → 件数）
         逐组：CanBagAcceptNewItem(目标, cfgId, n) 为真 且 TryAddItemToBag(目标, cfgId, n, …, 空回调) 为真
           任一组不成立 → Restore(目标, before)：发放后新增的实例 ForceRemoveItem，
             件数增加的实例 ReduceItemCountByInstance(增量) → 有车时目标 = 后备箱重来一遍
           后备箱也不成立 → 不拆，kept++，下一个
       DemolishFurniture(f)
         抛异常且家具实体仍在（Am.GetAgent(id) ≠ null）→ Restore(目标, before)，不拆，kept++
         抛异常但家具实体已不在 → 视为已拆（材料保留）
       成功 → demolished++，matCount = 已发件数
  4) 出窗，记耗时，推结果
```

规则：
- 顺序：先地面，再容器，最后拆家具。材料最不值钱，放最后，包快满时先保证战利品进包。【取舍】
- 带拆除类操作的障碍物（「搬走」）和门（「拆卸」）也会被清掉，不看搬运能力等级和撬棍。等于这些障碍对低搬运能力的角色也不再有约束。【取舍，作者可改，见 §13 C10】
- `Move` 同前作：先 `TryMoveBagAll(from, to, false)`，一件没动时退回 `TryQuickMoveItems`；余量一律以重新读取的容器内容为准。
- 碰过的容器视同已搜索、已解锁（作者可见的后果：地图上的搜索标记不再显示「未搜索」，残留物品可以直接「取用」）。【取舍，见 §13 C6】
- **材料要么全发、要么一件不发**：一套材料只进一个目标（背包或后备箱），不分摊；两处都装不下就不拆，家具原样留着。这样不会出现「拆了一半」和下次再拆导致的复制。
- 恢复按实例做，不按 cfgId 扣：发放前先记下目标包里「实例 id → 件数」的快照，失败后新增的实例移除、件数增加的实例递减。`TryAddItemToBag` 逐件放入、可能放一半就失败，所以恢复必须覆盖「失败那一组已放进去了几件」的情况。
- 执行前若主角所在地图与扫描时（弹出确认框那一次）不一致，整次不执行，按 `unavailable` 提示。确认框开着时切了图，点确认不会在新图上执行。
- 拆除的 `startTime` / `timeLeft` 实参与原版 `AE_DropFurnitureRemoveGet` 一致（材料不会腐坏，取值不影响结果）。
- 主角位置不是必需（本 mod 不往地上掉东西）；主角实体取不到时整次不执行，按 `unavailable` 处理。
- 执行为同步、单帧；执行期间忽略新的拾取请求。所有游戏调用逐个 `try/catch`，单件失败只计数不中断。
- 每次 `DemolishFurniture` 前都重新 `CanDemolish`；它只在主线程同步执行，中间没有帧间隔。

结果计数：`bagCount`（进背包件数，含材料）、`trunkCount`（进后备箱件数，含材料）、`demolished`（拆除家具数）、`left`（留在原处的件数）、`kept`（因装不下没拆的家具数）、耗时 ms。

## 8. 卡顿对策：借用官方批量标志

同前作 §8：`BatchGuard` 在搬运期间置 `DropItemManager._groundDockBatching = true`，`finally` 恢复原值并补推一次 `PushGroundDock()`；容器走 `TryMoveBagAll`；地上拾取逐件调用。不挂任何 Harmony 补丁。进度条的追加条件：实机记录每次耗时，出现可感知卡顿再加「分帧 + 进度条」，v1 不做。

## 9. UI 与交互

全部元素注入 `CoreUI1` iframe 内。按钮用 CoreUI1 原生同款 `ui-btn icon-sq interactive-btn has-entry-tip` 图标方块按钮，插在 `.vertical-tools` 最上方（该列自底锚定，不影响手机 / 背包位置），悬停说明用原生 `.entry-tip`。实现 page.js 视觉部分前先走 `ui-ux-pro-max`（作者全局约定）。

- **按钮**：图标同前作（Material Icons `move_to_inbox`），`aria-label="一键拾取"`，带 `data-interactive`。默认隐藏，C# 推 `on` 时显示。悬停说明：标题「一键拾取」，正文「拾取本区域所有已加载楼层的地上和容器物品，并拆除可拆家具」。找不到 `.vertical-tools` 时退到 `.bottom-left`（CoreUI1 没有这个类，等于按钮不出现）。
- **点击**：发 `scan` 请求 → C# 扫描 → 回确认框或提示。
- **确认框**：同前作样式（居中卡片 + 遮罩，点遮罩取消，只响应鼠标）。正文一段：
  - 有载具：「将拾取本区域所有已加载楼层中地上和容器里的物品（含上锁容器，不消耗开锁器和撬棍），并拆除所有带拆除操作的家具（含障碍物和门），材料直接进背包。背包装不下的进载具，仍装不下的留在原处。」
  - 无载具：去掉「进载具，」一句，改为「背包装不下的留在原处。」
  - 按钮：「确认拾取」/「取消」。
- **执行中**：按钮置灰；完成后恢复。
- **结果提示**：顶部居中 toast，3 秒消失。主句「拾取 N 件」（N = `bagCount + trunkCount`）；`trunkCount > 0` 追加「，其中载具 M 件」；`demolished > 0` 追加「，拆除 K 件家具」；`left > 0` 追加「，J 件留在原处」；`kept > 0` 追加「，X 件家具未拆」。N 与 `demolished` 都为 0 时主句改为「背包已满，物品留在原地」。
- **可重复点击**：每次点击都是一次完整的「扫描 → 确认 → 执行」；回家清空背包后再来点一下即接着收。

## 10. JS ↔ C# 契约

页面 → C#：`window.parent.postMessage({ type: 'EL_LOOT', data: { kind }, sourcePageId: 'CoreUI1' }, '*')`（`kind` = `'scan'` / `'run'`），由 `Root.html` 中继为协议 3（`3\x1ECoreUI1\x1EEL_LOOT\x1E…`），命中 `WebUI_CoreUI1` 上通过 `WebUIVm.RegisterCallback` 注册的原生回调，注册异常时由 `IWebView.MessageEmitted` 兜底。消息 type 全局唯一。

C# → 页面：`ExecuteJavaScript` 进 `#CoreUI1` 的 `contentWindow` 调页面全局函数，返回 0 / 1 / 2（未就绪 / 失败 / 成功）。

| 页面全局函数 | 参数 |
|---|---|
| `__elState({on, diag})` | 按钮显隐；`on` 为假时关确认框；`diag` 存到 `window.__elDiagText` |
| `__elAsk({ground, box, demolish, trunk})` | 弹确认框（`trunk` 决定去向文案；数量仅供调试） |
| `__elResult({bag, trunk, demolished, left, kept, ms})` | 关确认框、恢复按钮、出结果 toast |
| `__elToast({text})` | 恢复按钮、关确认框、出 toast |

页面守卫 `window.__ElInstalled`；页面重建后由 `2\x1ECoreUI1\x1E` 触发重装与状态推送。请求在 `ElRunner.Update` 里执行（主线程，执行完立即休眠）。生命周期订阅同前作：`LoadingEnd` / `BattleLoadReady` / `MapJumpFinished` / `UpdateMapConfigId` / `DisasterTransitionStart`。世界状态离开灾后时退订 WebView 并休眠；灾后内部切图只重推状态（状态签名含地图 id）。

页面重载与挂载时机（v1.5，全部事件驱动）：

- 进入探索时 `Root.html` 会给 CoreUI1 换 URL，等于**整页重载**；游戏内追踪证实，切图事件到来时新页面已在加载中（`readyState=loading`，Vue 尚未挂载）。
- `page.js` 不能在那时直接找挂载点：Vue 挂载前 `.vertical-tools` 是原始模板节点，Vue 挂载会把它整个换掉。所以 `mount()` 先确认 `#app.__vue_app__` 已存在；挂载点还没出现时用 MutationObserver 监听、节点插入的同一刻挂载。监听器必须挂在 `document` 上：装入时 `<html>` 可能还不存在，挂 `documentElement` 会直接失败（游戏内追踪实证，v1.5 之前的写法）。`__elState` 每次套用状态时也调用 `ensureMount()`。页面自报就绪在 Vue 挂载 100 ms 之后，按钮早于页面可见。
- 页面就绪消息 `2␟CoreUI1␟…` → 强制同步（重装 + 重推状态）。C# 里这个前缀**必须用拼接**（`"2\x1E" + PageId + "\x1E"`）：单个字面量 `"2\x1ECoreUI1\x1E"` 里的 `\x1EC` 会被编译成 U+01EC，永远匹配不上（v1.0–v1.4 因此从不重装；PreDisasterLoot 的 Injector.cs 有同样写法）。
- 另在 Root 页面挂钩 `window.notifyPageReady`：游戏在这个函数里让页面变可见，挂钩在调用原函数**之前**重装并套用最近一次状态，所以页面显示出来的第一帧就带着按钮。兜底：`#CoreUI1` 的 `load` 事件、`#iframe-container` 的 MutationObserver（iframe 被重建时重新挂钩）。Root 自身重载时由 `1␟` 消息触发重挂钩。
- 注入脚本返回 `r|已挂载|readyState|iframe display|iframe visibility`，异常返回 `ERR:信息`；Root 挂钩通过 `3␟CoreUI1␟EL_LOOT_UI␟{…}` 把每次重装结果报回 C#。结果追加到 `BepInEx\ExploreLoot_trace.txt`（游戏日志退出时会丢尾部，排查按钮问题以这个文件为准）。

## 11. 工程结构与配置

新仓 `E:\Game\Mod\survivallog-mods\ExploreLoot\`，以 PreDisasterLoot 仓为底本复制改名。

| 文件 | 职责 |
|---|---|
| `SurvivalLog.ExploreLoot/ExploreLootPlugin.cs` | `BepInPlugin`；cfg；`ElRunner`（默认 `enabled = false`，按需唤醒执行 `Injector.FlushSync` 与 `LootEngine.Pump`）；`WelcomeTip.Install(Log)` |
| `Injector.cs` | 同前作，判定改为「灾后 + 探索图」；消息 type `EL_LOOT`；页面函数前缀 `__el` |
| `BatchGuard.cs` | 照搬前作 |
| `LootContext.cs` | §5 判定（`NotReady / NotPostDisaster / Home / NotExplore / Explore`）与楼层范围；`IsExploreMap` 命中结果按 hub 缓存 |
| `LootScanner.cs` | 地上物品、容器、可拆家具快照与计数；排除名单 |
| `LootDemolish.cs` | §7 第 3 步：材料预检、发放、回滚、拆除 |
| `LootEngine.cs` | §7 执行与计数 |
| `page.js`（EmbeddedResource） | §9 按钮 / 确认框 / toast 与 §10 契约 |
| `modcenter.json` | mcSpec 3，`groups: []`，仅启停（`survivallog-manifest` skill：新清单一律用 3） |
| `DESIGN.md` / `CHANGELOG.md` / `VERIFY.md` | 套件惯例三件套 |
| 仓根 `README.md` / `ReleaseREADME.md` / `release.ps1` / `LICENSE` / `.gitignore` / `ModShared/WelcomeTip.cs` | 底本照搬（WelcomeTip 镜像须与 `suite/ModShared` 逐字节一致） |

- 标识：`Guid = com.local.survivallog.exploreloot`，`Name = ExploreLoot`，中文名「野外一键拾取」，`Version = 0.1.0`（作者 2026-12-22 定；csproj 与 Plugin 常量同字面）。
- cfg：`General.Enabled`（默认 true，关闭 = 不注入不执行）、`Debug.Verbose`（默认 false）。
- 日志前缀 `[ElLoot]`；每次执行后一行 `[ElLoot] 完成 背包=… 载具=… 拆除=… 留原处=… 未拆=… 耗时=…ms`。
- 行数上限按作者全局约定：单个文件 ≤ 500 行，辅助文件 ≤ 300 行。
- 不写测试夹具（作者全局约定）；验证见 §12。
- 首版只走独立仓 `release.ps1`，不做套件登记；稳定后再登记（名单与位置见前作 §11）。
- 建远程仓、commit、发版均等作者指示。

## 12. 验证

1. 构建：`E:/Game/Mod/survivallog-mods/sdk/dotnet/dotnet.exe build <工程目录> -c Release`，判退出码（禁管道）。
2. 部署：游戏关闭时把 dll 拷到 `<游戏>\BepInEx\plugins\`；`powershell Start-Process 'steam://rungameid/4164790'` 启动。
3. 实机清单（写入 `VERIFY.md`，作者执行）：
   - 家里 / 卧室 / 地下室 / 灾前商店：按钮不出现。进任一探索图：即时出现，位置与前作相同。
   - 幸存者营地等功能点：按钮不出现。
   - 无可拾取物品时点击：只出「没有可拾取的物品」。有物品时弹确认，文案按有无载具切换；点遮罩 / 取消不执行。
   - 单层副本：确认后地上与容器物品进背包；背包满后进后备箱（有车）；再满的留在原处。开背包 / 后备箱核对，地面与容器清空。
   - 多层副本（如科技公司、废弃医院）：站在入口层点一次，其他楼层的容器也被清空。
   - 上锁容器：内容被取走，无开锁器 / 撬棍消耗；背包满时残留物品可直接「取用」，搜索标记显示正确。
   - 拆除类（用无撬棍、搬运能力 Lv1 的角色测）：纸箱 / 砖堆（拆除）、灭火器 / 收银台（拆除回收）、显示器 / 笔记本电脑 / 洗手台 / 微波炉（回收）消失，材料进背包；杂物堆 / 病床 / 路障（搬走）、损坏的门 / 封堵的门（拆卸）消失，无材料。
   - 没有拆除类操作的家具原样保留：货架、储物柜、课桌椅、售货机；楼梯（上楼 / 下楼）仍在，上下楼正常。
   - 背包剩 3 格时对「打印机」（返还 废塑料 ×2 + 铁皮 ×2）点拾取：家具不拆、计入「X 件家具未拆」、背包里没有新增材料；清出空间再点，材料只发一次。背包放不下、后备箱也只差一格时同样：后备箱里没有残留，再点一次只发一次。
   - 确认框开着时从一张探索图切到另一张探索图，再点「确认拾取」：提示「当前不在探索地图，未执行」，新图上的东西一件不动；重新点击按钮即可正常拾取。
   - 拾取型家具（书本、办公用品、垃圾桶、血袋、零食等）：拾取后消失，不留空壳；之后开关背包界面不报错。
   - 1000 社区检修小屋：「材料堆」被收走并拆除，返还的 3 件材料进背包。
   - 背包和后备箱都塞满再点：容器余量留原处、可拆家具不拆、地上无新增掉落物、无复制；逐项相加等于拾取前总数。
   - 回家存放后重进同一副本再点：上次留下的物品被收走。
   - 存档 → 读档：背包、后备箱、地面、容器、已拆家具状态一致。
   - 感知不到卡顿；连点 / 执行中再点不重入。
   - `General.Enabled = false` 重启：按钮不出现，行为与原版一致。
   - 与前作 PreDisasterLoot、TrapPickup 等同装：启动不崩，各自功能正常。
4. 游戏更新后：`node suite/tools/gamekb/modcompat_check.js <gamekb>`（登记 moddeps 之后）。

## 13. 实机校准点（dump 无方法体，须实机确认）

| 编号 | 待确认 | 若不成立的处理 |
|---|---|---|
| C1 | 已由反汇编落实：原版 `IsExploreMap` = `PointCategory == 2`，或 `PointCategory == 1` 且 `Type != 1`（偏宽）；本 mod 已改为自判 hub 的 `PointCategory == 2` | 实机若探索图不出按钮：核对 `GetFloorGroupHub` 的取值与 hub 行的 `PointCategory` |
| C2 | `IsSameFloorScope(curMap, m)` 覆盖整栋所有楼层（含地下室、二楼），且不串到别的副本 | 改用 `AgentManager.GetFurnituresWithBag(curMap, false, false, true)`（`floorScope: true`，514616）列容器。注意 `IsSameFloorScope` 本身就是 `GetFloorGroup` 相等（反汇编），退路不能还是它 |
| C3 | 未去过的楼层，其容器物资在进副本时已生成（§3.2），点一次即收得到 | 上报作者；不加「切层后再收」逻辑 |
| C4 | 已由反汇编落实（12-19）：`TryAddItemToBag` 失败时不掉脚边、返回 `false`，但会留下已放入的前几件（§3.5），由 `Restore` 按实例恢复 | 实机若出现脚边掉落或包内残留材料：上报并核对 `Restore` |
| C5 | 探索图中 `VehicleConfig.HasVehicle()` 与实际一致，`TryPickupItem` / `TryMoveBagAll` 能进后备箱 | 载具一步跳过（`trunk` 恒 0） |
| C6 | 置 `HasSearched = true`、保持 `IsBagLocked = false` 后，原版搜索标记与按钮状态正确 | 改为只临时清锁、用完恢复 |
| C7 | `CanBagAcceptNewItem(bag, cfgId, n)` 与实际 `TryAddItemToBag` 的成败一致（含堆叠） | 以实际成败为准，靠回滚兜底（§7） |
| C8 | 12-05 快照之后的表改动不影响 §6 判定：带拆除类操作的功能，其动作的 `EffectConfigID` 仍为 199（开 `Debug.Verbose` 打出每件家具的拆除类功能 id 与动作 id 核对） | 补充动作 id 名单，或改按功能 id 名单判定 |
| C9 | 带剧情的容器被清空 / 拆除后原版兜底不报错（作者定：不做保护） | 上报作者 |
| C10 | 无视撬棍与搬运能力门槛后，原版不报错、存读档一致；作者认可「低搬运能力角色也能清掉搬走类障碍」 | 加 `ConditionSetManager.CheckConditionSet(功能.ConditionSetId, 家具 InstanceId, false)` 为真的才拆 |
| C11 | 拾取型家具（1765）被本 mod 搬空并由 2b 收尾后，再开关背包界面不报错、不重复移除 | 去掉 2b，留空壳交给原版在关背包时收尾 |

## 14. 风险与降级

| 风险 | 处置 |
|---|---|
| 游戏更新改了 `.vertical-tools` 结构，或把 HUD 换了页 | 找不到挂载点则按钮不出现（`.bottom-left` 兜底在 CoreUI1 里不生效）；日志里 `[ElLoot] 状态` 行仍能看到判定结果 |
| 批量标志读写失败 | 不置位即等同不合并（功能不变、可能变慢），恢复放在 `finally` |
| 执行中抛异常 | 整体 `try/finally` 保证出窗与锁标志收尾；结果按已发生的计数推送 |
| 材料发出一部分后放不下 | 按发放前的实例快照恢复（新增实例移除、增量递减），再试后备箱；两处都不行则不拆。恢复自身抛异常只记一次 warning |
| 误拆楼层通道（楼梯） | `FuncType 7` 显式排除；只认 §6 的两条拆除类判定，不用摆放表的 `CanRemove` |
| 与套件内其他 mod 叠加 | 本 mod 不挂 Harmony 补丁，没有叠加面 |
| 按钮状态滞后 | 事件驱动推送；执行前重新判定 §5，不在探索图则回提示不执行 |
| 表数据基线滞后（12-05） | 判定全是运行时结构判定，不依赖具体物品 / 家具清单；实机扫描日志复核 |

## 15. 留给实现者

- 扫描与执行的代码组织、日志格式（前缀 `[ElLoot]`）。
- page.js 的具体样式（在 §9 约束与 `ui-ux-pro-max` 结论之内）。
- §13 校准点的具体试探顺序。

（回滚函数、`startTime` / `timeLeft` 取法、空回调的构造方式已在实现计划 `docs/superpowers/plans/2026-12-20-explore-loot.md` Task 3 里定死。）

## 16. 依赖清单（登记套件时写入 moddeps.json）

本 mod 不使用 Harmony，无补丁依赖。

存在性核对（行号为 `2026-12-19_27500070`）：
- `BattleLogicWorld`：`_AgentManager`、`_ItemManager`、`_DropItemManager`、`_GameTimeManager`
- `GameTimeManager.WorldStateType`（`PostDisaster = 2`，76072）；`GameTimeManager.GetTotalSeconds`
- `AgentManager`：`agentList`、`GetLeadingRole`、`GetAgent(long)`、`IsHomeMap`；`AgentTools.GetAgentComponent<UserComponent>` → `UserComponent.MapConfigId`
- `ConfigManager.IsSameFloorScope`（72229）、`GetFloorGroupHub`（72226）、`Get_Config_MapPoint`（71357）、`Get_Config_Furniture`、`Get_Config_FurnitureFunc`、`Get_Config_Action`、`_Config_Furniture_Dict`；`Config_MapPoint.PointCategory`
- `Config_FurnitureFunc.ActionIds`、`FuncType`；`Config_Action.EffectConfigID`（拆除类 = 199）
- `DropItemManager`：`_dropItems`、`_groundDockBatching`（560368）、`TryPickupItem`(4 参， 560480)、`PushGroundDock`
- `ItemManager`：`GetItemDataList`、`TryMoveBagAll`（574268）、`TryQuickMoveItems`（574872）、`TryAddItemToBag`（574205）、`CanBagAcceptNewItem`（574413）、`ForceRemoveItem`、`ReduceItemCountByInstance`
- `Furniture`：`InstanceId`、`AgentConfigId`、`MapConfigId`、`IsBagLocked`、`HasSearched`、`IsShow`；`ItemData.InstanceId`、`ItemData.ItemCount`
- `AgentManager.GetFurnituresWithBag(int, bool, bool, bool floorScope)`（514616，仅作 C2 退路）
- `Config_Furniture`：`BagId`、`FurnitureFunc`、`RemoveFunc`、`RemoveGet`；`Config_FurnitureFunc.FuncType`
- `AE_DisableFurniture.CanDemolish`（526958）、`DemolishFurniture`（526955）
- `VehicleConfig`：`HasVehicle`（99179）、`TrunkOwnerId`
- `EventDispatcher.RegisterNotify_Global`（`EnumNotify_Common.LoadingEnd`、`EnumNotify_Lifecycle.BattleLoadReady`、`EnumNotify_MapJump.MapJumpFinished`、`EnumNotify_MapJump.UpdateMapConfigId`、`EnumNotify_Disaster.DisasterTransitionStart`）
- `WebUILayer.PageMap`、`WebUIVm.RegisterCallback`、`Vuplex.WebView.IWebView.MessageEmitted`、`SceneManager.sceneLoaded`
- WebUI：`CoreUI1` 页 `.vertical-tools`、`.ui-btn.icon-sq.interactive-btn`、`.has-entry-tip` / `.entry-tip` / `.entry-tip-title` / `.entry-tip-body`、`.icon-svg`；`Root.html` 协议 2 / 3 中继

---

## 附录 A 决策记录（2026-12-20）

| 议题 | 结论 |
|---|---|
| 归属 | 新建独立 mod；先独立发版，稳定后再登记套件 |
| 命名 | `ExploreLoot` /「野外一键拾取」/ `com.local.survivallog.exploreloot`，v0.1.0（作者定，2026-12-22；原定 v1.0.0） |
| 仓库 | 新建独立仓 `E:\Game\Mod\survivallog-mods\ExploreLoot\`（作者定：mod 在新项目内开发），以 PreDisasterLoot 仓为底本 |
| 生效地图 | 灾后全部探索图（原版 `IsExploreMap` 口径，含所有已加载楼层）；家园、灾前商店不生效 |
| 拾取内容 | 地面散落 + 所有容器（含上锁、需撬的，免走近、不消耗工具）；可拆家具自动拆 |
| 可拆范围 | **不限容器型，带拆除类操作（拆除 / 拆除回收 / 搬走 / 拆卸）的都拆**（作者定，2026-12-20 更正）；撬棍、搬运能力门槛不看（设计者代定，作者可改） |
| 剧情 / 任务锁定物 | **不做特殊处理，直接忽略**（作者定）：剧情道具、任务道具、带剧情的容器一并收 |
| 拆家具材料 | **直接进背包**（作者定），不落地 |
| 装不下 | 背包 → 载具 → 留原处；不往地上掉；下次再点继续 |
| 确认与反馈 | 二次确认；完成后结果 toast（设计者代定，作者未异议） |
| 顺序 | 地面 → 容器 → 拆家具（设计者代定） |
| 容器状态 | 碰过的容器视同已搜索、已解锁（设计者代定） |
| 拾取型家具（审阅提出） | 搬空后由本 mod 按原版「关背包」的同一条判定移除，不发材料、不计入拆除数（设计者代定） |
| 前作排除名单（审阅提出） | 不照搬；「材料堆」9126 在探索图照收照拆（设计者代定） |
| 「回收」（最终审阅提出） | 功能 1764 与「拆除回收」同一动作、文案「拆解后回收部分材料」，按作者「带拆除操作都拆」计入拆除类：显示器、笔记本电脑、洗手台、微波炉等 99 处会拆（设计者代定，作者可否决） |
| 材料回滚（最终审阅提出） | 改为按实例恢复；`BatchCostItems` 对后备箱无效（反汇编），弃用 |
| 进度 | 不记进度，每次点击全量重扫（设计者代定） |

## 17. 场景查看事件（家具剧情）

作者 2026-12-20 提出：有些物品附带查看事件，没有执行会导致剧情无法触发、配方无法解锁，希望一键拾取时一起自动执行。2026-12-21 作者澄清：指的是**场景里**头顶有放大镜图标的家具、桌面或地面道具，不是拾取到背包里的物品——原版拾取从不自动使用物品。v1.6 做的「背包物品自动查看」属误读，已整体移除（v1.9）。

### 17.1 事实（表数据 12-05 快照 + 反汇编）

- 场景里带放大镜图标的实体只有 `Furniture`。`PromptTriggerManager.GetFurnituresByStoryId` 经 `AgentManager.GetFurnituresByConfigId` 遍历的就是 `agentList`（与本 mod 的扫描同源）；剧情激活时 `ShowFurnitureTriggerIcon` 给每个承载实例发图标。看着像物品的笔记本、相框、手机、报纸、胸牌、文件堆、购物车、帐篷等，配置表里都是 `Config_Furniture.Story > 0` 的家具实体（12-05 快照 169 种，含家园与灾前）。`BagFurniture` 是灾前买下、拎在背包里的待摆放家具，不是场景道具，与本节无关。
- 地面掉落物（`DropItem`）没有剧情成员，选中按钮只有 `DropItemPickup` / `DropItemCut`；原版拾取的全部入口（`AE_PickupDropItem`、`DropItemManager.OnGroundDockPick` / `OnRequestPickAll` 等）都只调 `TryPickupItem`，不带剧情触发。带剧情的物品进背包后，由玩家在背包里自己点查看。所以地面物品没有可代执行的查看事件。
- 原版触发节点 `AE_TriggerUI.Run`（反汇编）：取目标家具 `Furniture.GetStoryId()`（剧情已激活才返回剧情 id，否则 -1），大于 0 时发通知 `EnumNotify_ItemBag.TriggerUIOpen(3034)(剧情 id, false, 家具实例 id, 家具配置 id)`；`LogicAdapter.OnTriggerUIOpen` 在家具实例 id 非零时调 `Ac_TriggerUI_Open.SendAction(剧情 id, false, 家具实例 id, 家具配置 id, 零向量, 单位朝向)`。
- 另有一条「展示模式」：背包、商店等界面点物品时调 `Ac_TriggerUI_Open.SendAction(剧情 id, true, 0, 0, …)`。本 mod 走带家具 id 的那条，与点放大镜图标一致。
- 剧情窗口（`TriggerUI.html`，全屏模态，打开即暂停战斗）的两种关法（v1.8 更正，反汇编 `Reducer_Web_TriggerUI`）：
  - 点确认按钮：`RA_OnClick` 在非展示模式下广播 `EnumNotify_Guide.PromptTrigger_StoryCompleted(剧情 id)`（`PromptTriggerManager.OnStoryCompleted` 在这里发奖），随后派发关闭。
  - 点 ✕（仅 `showClose` 为真的剧情显示）：只派发关闭，**不发** 9014，剧情保持「已激活未完成」，放大镜图标仍在。
  - 关闭 `RA_OnClose` 两条路都会走：解除窗口持有的暂停并广播 `EnumNotify_Lifecycle.ResumeBattleLogic(19005)`（无参）；状态里带家具 id 时执行该剧情的 `Config_Story.FurnitureFunc`。所以家具实例 id、配置 id 必须照原版传。

### 17.2 设计（家具剧情）

- 时机：拾取执行完（地面、容器、拾取型收尾、拆除之后）统一排队。
- 对象：楼层范围内 `Config_Furniture.Story > 0` 的全部家具（不要求有物品），剧情须「已激活且未完成」（`PromptTriggerManager.IsStoryActive` 且 `!IsStoryCompleted`）且 `Furniture.IsStoryViewableInCurrentMode`。不看是否被排除（载具入口等不会带剧情）。
- 打开：`Ac_TriggerUI_Open.SendAction(剧情 id, false, 家具实例 id, 家具配置 id, Vector3.zero, Quaternion.identity)`，与原版放大镜图标触发后的调用逐参一致（反汇编）。瞬时，不需要角色走位。
- 一次只开一段：第一段在拾取执行后立即打开；窗口是全屏模态，关掉才能再点按钮。接续靠两条通知：点确认收 `PromptTrigger_StoryCompleted(当前剧情 id)`，点 ✕ 收 `ResumeBattleLogic`——任一到达即视为当前这段已关，下一帧打开下一段；✕ 关掉的那段保持未读，下次点按钮重新排队。每次执行先清「当前打开」标记（能点到按钮就说明窗口已不在），`RA_ClearUI` 那种不发通知的关闭不会卡死队列。不轮询；同一次执行里同一剧情不会重复排队；切图、换存档世界时清空队列。
- 拆除保护：剧情未读的家具本次不拆（计入「未拆」），拾取型（1765）带剧情的家具（文件堆、工位零食、咖啡杯、食材堆等）同样不收尾移除。原版对「承载家具被拆」只做兜底发奖、跳过剧情文本（`PromptTriggerManager.OnStoryCarrierRemoved`），先让玩家读到剧情；读完后再点一次即可拆。
- 空场景：没有物品可拾但有待读剧情家具时，按钮照常执行，结果提示「已打开 N 段剧情」。
- 实机校准点 C13：打开后窗口内容、关闭后的奖励与完成标记（放大镜图标消失）与手动点图标一致；若窗口不出现，看追踪文件 `story open id=…` 行；✕ 关闭后若下一段不弹，看有没有 `story closed id=…` 行。
- 不做的事：不替玩家使用背包里的物品（带剧情的物品进背包后与原版拾取一样，由玩家自己点查看）；不自动点「确认」（剧情是否读完必须由玩家点，见 17.1）。

## 18. 内容开关（v1.10）

作者 2026-12-21 指示：给「是否跳过上锁容器、是否跳过需要撬开的容器、拆可拆家具、自动打开家具剧情」加开关，名称要让用户一看就懂；随后定「默认全开」。两个「跳过」因此改成正向命名——否则「全开」会变成默认不碰上锁容器，与本 mod 的立身功能（免开锁器、免撬棍直接收）相反。

### 18.1 事实（12-05 表）

- 游戏里锁只有一个标志位 `Furniture.IsBagLocked`，没有「锁的类型」；要哪种工具打开，取决于该家具配置里带哪种功能按钮：「解锁」（开锁器，条件 9262 / 2035 要求持有开锁器 20320）、「撬开 / 强行撬开」（撬棍，条件 9209 / 9101 / 2034 要求持有撬棍 20330）。带「解锁」按钮的家具 8 种（保险柜、消防柜、文件柜、工具箱），带「撬开」的 41 种（货车、冰柜、配电箱、燃油发电机、金属柜……），没有两者都带的。
- 原版的拾取型家具（书本、零食堆等）取空即消失，属于「拾取」的一部分，不属于「拆除」。
- ModCenter 清单 `groups` 可把 cfg 键渲染成页面开关（徽标 `now` = 立即生效）；键名可以直接用中文。

### 18.2 设计

| 键（节 `拾取内容`） | 默认 | 行为 |
|---|---|---|
| 上锁容器直接打开 | 开 | 关 = 当前上锁、且带「解锁」按钮的容器不进容器清单：原样保留，里面的东西不动，也不拆它 |
| 需撬开的容器直接打开 | 开 | 关 = 当前上锁、且带「撬开 / 强行撬开」按钮的容器同上 |
| 拆除可拆家具 | 开 | 关 = 不收集可拆家具，家具全部保留；拾取型家具取空即消失不受影响 |
| 自动打开家具剧情 | 开 | 关 = 不收集剧情家具，不弹剧情；未读剧情的家具照样不拆 |

- 判定口径：上锁 / 撬开按 `Config_FurnitureFunc.BtnName_Local` 含「解锁」/「撬」（与玩家看到的按钮文字一致，不写死功能 id）；只在 `IsBagLocked` 为真时才跳过，已解锁的照常收。容器对应的开关任一为假即跳过。
- 时机：三个开关都在扫描时读（`LootScanner.CollectFurniture`），确认框、空场景判定与执行天然一致；配置可在 ModCenter 页改，不用重启。
- 界面随动：确认框括号里那句按两个开锁开关有四种写法，拆除那句由拆除开关决定；悬停说明是否带「，并拆除可拆家具」由状态推送里的 `demolish` 决定。四个开关全开（默认）时文案与加开关之前逐字相同。
- 不变的底线：未读剧情的家具无论开关如何都不拆、不收尾（拆了原版会把剧情静默算完成、跳过文本）。
- 不做：不拆出「跳过密码锁容器」等更细的开关；范围（全部楼层）、后备箱去向不做开关。
- 校准点 C14：`BtnName_Local` 在实机取到的是中文按钮文字（若游戏切到其他语言导致匹配不上，开关会退化为「不跳过」，不会误伤）；被跳过的容器之后用原版方式能正常打开。

## 19. 串门场景排除（v1.11）

### 19.1 事实（12-22 表 + 当前版本反汇编）

- 冬季更新新增两个探索点：1201「修东西的人家」、1202「种花姐姐家」。`PointCategory = 2`，副标题「串门」，解锁标记 `CatEp_Visit_Open`，出口 `HomeExit`。摆放 80 / 85 件，全是住家家具（床、沙发、马桶、猫爬架、工具台、无人机……），容器 24 / 31 个且固定物品为 0；摆放里 79 / 84 件标着 `IsBagLocked`，即原版不让动。
- 按 §2 的探索图口径它们算探索图：一键拾取会把两户人家的容器解锁搬空，并按拆除口径拆掉 69 / 76 件家具。
- 游戏自己的判定是 `CatExploreEntryRule.IsVisitMap(mapConfigId)`，写死 `1201 || 1202`（反汇编：两个 cmp）。
- 顺带的表对比（12-05 → 12-22）：新增 16 张表、约 9,500 行、3 个探索点（另两个是 1006「城郊装备基地」及其地下存放室 10061）；约 300 处摆放的物品清单、148 件家具的储物格、89 段剧情的奖励有改动。本 mod 的两条判定口径没变：拾取型功能仍是 1765，拆除动作仍是效果 199。

### 19.2 设计

- `IsExploreMap` 先查 `IsVisitMap(地图 id)` 与 `IsVisitMap(楼层组 hub)`，命中即非探索图，按钮不出现。这个调用单独 `try/catch`：旧版本没有这个方法时退回原行为，不会让按钮在所有图都消失。
- 不做：不拿「全部摆放都锁着」之类的间接特征当判据（其他图偶有锁着的摆放，会误伤）；不改动 §2 的其余口径。
- 校准点 C15：进这两户人家按钮不出现；进其余 8 个探索点照常出现。

