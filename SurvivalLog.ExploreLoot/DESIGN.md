# SurvivalLog.ExploreLoot 设计文档

> 野外一键拾取：灾后探索图里，把当前区域所有已加载楼层的地上散落物和容器物品瞬时收进背包 → 载具后备箱，装不下的留在原处；带拆除类操作的家具一并拆掉，材料直接进背包。
> 决策记录与全部实证依据见 `docs/superpowers/specs/2026-12-20-explore-loot-design.md`（唯一来源，冲突以 spec 为准）。
> 本文档随源码存放；每次迭代改动必须同步更新。

## 1. 机制

- **零 Harmony + 零轮询**：不挂任何补丁，不留常驻 `Update()`。生命周期与切图订阅游戏原生事件总线 `EventDispatcher`（`LoadingEnd` / `BattleLoadReady` / `MapJumpFinished` / `UpdateMapConfigId` / `DisasterTransitionStart`），页面就绪与重建订阅 `IWebView.MessageEmitted`，点击请求经 Root 协议 3 中继到 `WebUI_CoreUI0` 原生回调（`WebUIVm.RegisterCallback`），主线程执行由按需单帧唤醒的 `ElRunner`（默认 `enabled = false`）承载；离开灾后时退订 WebView 并休眠，灾后内部切图只重推状态。骨架与 PreDisasterLoot 相同。
- **只编排官方函数**：地上拾取 `DropItemManager.TryPickupItem(dropId, owner, out n, showPopup:false)`、容器搬运 `ItemManager.TryMoveBagAll(from, to, false)`（装不下的余量退回 `TryQuickMoveItems`）、材料发放 `ItemManager.TryAddItemToBag`、拆除 `AE_DisableFurniture.DemolishFurniture`。不写 `Data_Item` / 存档，删 dll 即还原。
- **探索图口径**：当前地图的楼层组 hub（`ConfigManager.GetFloorGroupHub`）对应的 `Config_MapPoint.PointCategory == 2` ∧ 灾后 ∧ 不在家。原版 `ExploreSearchStateManager.IsExploreMap` 不用——它还把 `PointCategory == 1` 且 `Type != 1` 的图（灾前商店、邻居家、卧室）算作探索图。幸存者营地等功能点不算探索图。楼层范围 = `ConfigManager.IsSameFloorScope(主角地图, 目标地图)`。
- **上锁容器**：`IsBagLocked` 只是标志位（`ItemManager.IsLockedBagOwner` 只读它），搬运期间临时清掉；搬动过的容器置 `HasSearched = true` 并保持解锁，一件没动的恢复原锁。开锁器、撬棍的消耗都发生在动作里，直接搬数据不经过动作。
- **拆除类口径**（三条都要记住）：
  1. 候选 = `Config_Furniture.RemoveFunc` 非空，或 `FurnitureFunc` 中某功能的 `ActionIds` 含 `Config_Action.EffectConfigID == 199` 的动作（覆盖「回收」「拆除」「拆卸」「搬走」「拆除回收」；12-05 快照探索图共 164 处，其中「回收」99 处且多数不是容器家具）。不写死功能 id。
  2. **不能**按摆放表 `Config_GuidanceFurniture.CanRemove` 判定：探索图 740 处摆放里 739 处为真，连楼梯都是。
  3. 楼层通道（`FuncType 7`）、买车 / 整理后备箱入口（`FuncType 8 / 9`）、`InstanceId == VehicleConfig.TrunkOwnerId` 的实体显式排除；前作的「非储物家具」名单**不照搬**（它会漏掉检修小屋的「材料堆」）。
- **材料直接进背包**：按 cfgId 汇总后逐组 `TryAddItemToBag(目标, cfgId, n, …, 空回调)`，每组发放前先对当前状态 `CanBagAcceptNewItem`。`TryAddItemToBag` 不是原子的（材料堆叠上限 1，n 件逐件放入，放一半也会返回失败），所以发放前先记目标包的实例快照；任一组不成立就按快照恢复（新增实例 `ForceRemoveItem`、增量 `ReduceItemCountByInstance`），再试后备箱，两处都不行就不拆。拆除调用抛异常且家具实体仍在时同样恢复；家具实体已不在则视为已拆。材料要么全发、要么一件不发。`BatchCostItems` 不能用于恢复：它对后备箱这类非 agent 的 owner 取不到物品。
- **拾取型家具收尾**（功能 1765）：原版只在背包界面关闭时（通知 1073）移除取空的拾取型家具；本 mod 不经过背包界面，所以搬空后按同一条判定（已空 ∧ `CanDemolish`）自行移除，不计数。
- **卡顿**：搬运期间借用 `DropItemManager._groundDockBatching`（同 PreDisasterLoot `BatchGuard`），批末恢复并补推一次。
- 原版的功能条件（撬棍、搬运能力 Lv2–Lv5）不看：「搬走」的障碍物、需撬棍「拆卸」的门，低搬运能力角色也会被清掉（作者定，见 spec §7 / C10）。剧情道具、任务道具、带剧情的容器不做特殊处理，一并收（作者定）。

## 2. 实现

| 部件 | 文件 | 职责 |
|---|---|---|
| 入口 | `ExploreLootPlugin.cs` | cfg + `ElRunner`（默认 `enabled = false`，仅由事件/请求单帧唤醒执行 `Injector.FlushSync` 与 `LootEngine.Pump` 后立即休眠）+ WelcomeTip |
| 上下文 | `LootContext.cs` | 世界 / 地图 / 背包 owner / 后备箱 owner；`Check` 判定 `NotReady / NotPostDisaster / Home / NotExplore / Explore`；`IsExploreMap`（按地图缓存成功结果）；`InFloorScope` 楼层范围 |
| 扫描 | `LootScanner.cs` | 地上 `DropItem` 快照 + 家具一遍过：有物品的容器、可拆家具、拾取型家具；`IsExcluded` / `HasDemolishOp` / `IsPickupOnly` 三条口径 |
| 拆除 | `LootDemolish.cs` | 材料计数、预检（`CanBagAcceptNewItem`）、发放、回滚、移除家具 |
| 批量标志 | `BatchGuard.cs` | 搬运期间置 `DropItemManager._groundDockBatching = true`，`finally` 恢复并 `PushGroundDock()` 一次 |
| 引擎 | `LootEngine.cs` | 请求队列 `Enqueue / Pump`（入队即唤醒 `ElRunner`，单次最多执行一个 Run）、`Scan`、`Run` 与计数 |
| 注入 | `Injector.cs` | 事件订阅、`WebUI_CoreUI0` 回调绑定、page.js 注入与状态推送、结果 / 提示推送 |
| UI | `page.js`（EmbeddedResource） | 按钮 / 确认框 / toast |

### cfg 配置表

| 键 | 默认 | 说明 |
|---|---|---|
| General.Enabled | true | 总开关（ModCenter 面板启停位，仅启停）；关闭 = 不注入不执行，重启级 |
| Debug.Verbose | false | 扫描摘要行 |

去向算法（`LootEngine.Run`）：先地面，再容器，拾取型收尾，最后拆家具。地面：进背包，失败进后备箱，仍失败留在地上。容器：进背包 → 余量进后备箱 → 余量留原容器。拆家具：容器必须已空；材料进背包 → 后备箱 → 不拆（计入「未拆」）。执行前主角所在地图与扫描时（弹出确认框那次）不一致则整次不执行。执行为同步单帧，所有游戏调用逐个 `try/catch`，单件失败只计数不中断。

## 3. 契约（改前必读）

页面 → C#：页面调 `window.parent.postMessage({ type: 'EL_LOOT', data: { kind }, sourcePageId: 'CoreUI0' }, '*')`（`'scan'` / `'run'`），由 Root.html 转发为 Vuplex 协议 3（`3\x1ECoreUI0\x1EEL_LOOT\x1E...`），命中 `WebUI_CoreUI0` 上通过 `WebUIVm.RegisterCallback` 注册的原生回调（注册异常则由 `IWebView.MessageEmitted` 兜底识别）。`EL_LOOT` 与事件实体 id `-0x50454C01` 全局唯一，不得更改。

C# → 页面：`ExecuteJavaScript` 进 `#CoreUI0` 的 `contentWindow` 调页面全局函数；脚本返回 0（页面未就绪）/ 1（函数缺失或抛错）/ 2（成功），失败由 C# 警告一次。

| 页面全局函数 | 参数 |
|---|---|
| `__elState({on, diag})` | 按钮显隐；`on` 为假时同时关确认框；`diag` 存到 `window.__elDiagText` |
| `__elAsk({ground, box, demolish, trunk})` | 弹确认框（`trunk` 决定去向文案；数量仅供调试） |
| `__elResult({bag, trunk, demolished, left, kept, ms})` | 关确认框、恢复按钮、出结果 toast |
| `__elToast({text})` | 恢复按钮、关确认框、出 toast |

- 页面守卫 `window.__ElInstalled`；页面被游戏重建后由 `IWebView.MessageEmitted` 收到 `2\x1ECoreUI0\x1E`（或 `1\x1E` Root 重载）触发即时重装与状态推送。
- 请求在 `ElRunner.Update` 里执行（主线程、不在 WebView 回调栈内，执行完立即 `enabled = false`）。
- 按钮是官方同款图标方块按钮（`ui-btn icon-sq interactive-btn`，内联 Material Icons `move_to_inbox`，带 `aria-label`），插在 CoreUI0 `.vertical-tools` 最上方；找不到时退到 `.bottom-left` 开头。元素 id 与样式类前缀 `ell`（避开 `el-` 这类常见全局样式名）。
- 文案：`unavailable` → 「当前不在探索地图，未执行」；`empty` → 「没有可拾取的物品」。结果 toast 主句「拾取 N 件」，依次追加「，其中载具 M 件」「，拆除 K 件家具」「，J 件留在原处」「，X 件家具未拆」；N 与拆除数都为 0 时「背包已满，物品留在原地」。
- 每次执行后打一行 `[ElLoot] 完成 背包=… 载具=… 拆除=… 材料=… 留原处=… 未拆=… 耗时=…ms`；状态变化时打一行 `[ElLoot] 状态 <判定>:<地图>:<有载具> | map=… ws=… home=… explore=…`。

## 4. 依赖

本 mod 不使用 Harmony。存在性核对（gamekb `2026-12-19_27500070`）：

- `DropItemManager`：`_dropItems`、`_groundDockBatching`、`TryPickupItem`(4 参)、`PushGroundDock`
- `ItemManager`：`GetItemDataList`、`TryMoveBagAll`、`TryQuickMoveItems`、`TryAddItemToBag`(20 参)、`CanBagAcceptNewItem`、`ForceRemoveItem`、`ReduceItemCountByInstance`
- `AE_DisableFurniture`：`CanDemolish`、`DemolishFurniture`
- `AgentManager`：`agentList`、`GetLeadingRole`、`GetAgent(long)`、`GetHomeMapId`、`IsHomeMap`；`AgentTools.GetAgentComponent<UserComponent>`；`UserComponent.MapConfigId`
- `ConfigManager`：`IsSameFloorScope`、`GetFloorGroupHub`、`Get_Config_MapPoint`、`Config_MapPoint.PointCategory`、`Get_Config_Furniture`、`Get_Config_FurnitureFunc`、`Get_Config_Action`、`Get_Config_Item`、`_Config_Furniture_Dict`
- `Config_Furniture`：`BagId`、`FurnitureFunc`、`RemoveFunc`、`RemoveGet`；`Config_FurnitureFunc`：`FuncType`、`ActionIds`；`Config_Action.EffectConfigID`；`Config_Item.Life`
- `BattleLogicWorld`：`_AgentManager`、`_ItemManager`、`_DropItemManager`、`_GameTimeManager`；`GameTimeManager.WorldStateType`、`GetTotalSeconds`；`BattleShowWorld._mapConfigId`；Redux `State_Data_Player.{PlayerId, MapConfigId}`
- `Furniture`：`InstanceId`、`AgentConfigId`、`MapConfigId`、`IsBagLocked`、`HasSearched`；`ItemData.InstanceId`、`ItemData.ItemCount`
- `VehicleConfig`：`HasVehicle`、`TrunkOwnerId`
- `EventDispatcher.RegisterNotify_Global`（`EnumNotify_Common.LoadingEnd`、`EnumNotify_Lifecycle.BattleLoadReady`、`EnumNotify_MapJump.MapJumpFinished`、`EnumNotify_MapJump.UpdateMapConfigId`、`EnumNotify_Disaster.DisasterTransitionStart`）
- `WebUILayer.PageMap`、`WebUIVm.RegisterCallback`、`Vuplex.WebView.IWebView.MessageEmitted`、`SceneManager.sceneLoaded`
- WebUI：`CoreUI0` 页 `.bottom-left > .vertical-tools`、`.icon-svg`、`.btn-tooltip--right`；`Root.html` 协议 2/3 中继

## 5. 已知边界

- 尚未实机验证：v1.0.0 首版，`VERIFY.md` 全部待作者执行；spec §13 的 C1–C11 校准点未落实前不得当作事实引用。
- 表数据基线是 12-05 快照（四种拆除类操作的分布、拾取型家具 55 处等），本机版本以实机 `Debug.Verbose` 的扫描行为准。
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
