# 野外一键拾取 ExploreLoot 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 新建独立 mod `ExploreLoot`：灾后探索图里一键把所有已加载楼层的地上和容器物品收进背包 → 载具后备箱 → 留原处，并把带拆除类操作的家具拆掉、材料直接进背包。

**Architecture:** 注入 CoreUI0 的 page.js 提供按钮 / 确认框 / toast；点击经 `WebUIVm.RegisterCallback` 原生回调入队（`MessageEmitted` 兜底）；按需唤醒的 MonoBehaviour 在主线程瞬时编排官方搬运、发道具、拆除函数，全程借用官方批量标志。零 Harmony、零轮询、不写存档。

**Tech Stack:** C#（net6.0）+ BepInEx（IL2CPP）+ Il2CppInterop；原生 JS（ES5 风格，同底本 page.js）；PowerShell 5.1（发版脚本）。

**Spec:** `docs/superpowers/specs/2026-12-20-explore-loot-design.md`（下文 § 均指该文档）

## Global Constraints

- 仓根 `E:\Game\Mod\survivallog-mods\ExploreLoot\`，工程目录 `SurvivalLog.ExploreLoot\`，命名空间 `SurvivalLog.ExploreLoot`，日志前缀 `[ElLoot]`。
- 标识：`Guid = com.local.survivallog.exploreloot`、`Name = ExploreLoot`、`Version = 1.0.0`；csproj `<Version>` 与 Plugin 的 `Version` 常量同字面；版本号由作者定义，不得自增。
- 只调用官方函数；不写 `Data_Item` / 存档；不改配置表；不新增依赖；不挂 Harmony。
- 按作者约定：不写注释、不写测试夹具。每个任务以「标准构建通过」收口，运行期行为靠 Task 7 的实机核对。
- 按作者 Git 约定：只做本地 `git init`（Task 1），不 commit、不建远程仓、不发版。各任务末尾的「提交点」只是给作者的提交建议，格式 `<type>：<描述>`。
- 写任何代码前先读 `karpathy-guidelines` skill 全文（作者全局约定）。page.js 的视觉照搬前作（前作已按 `ui-ux-pro-max` 出稿）；若要改视觉，先读 `ui-ux-pro-max` 全文。
- 不使用 worktree。游戏运行时不碰 `<游戏>\BepInEx\plugins\`（单实例红线，`suite/AGENTS.md` 硬规则 3）。
- 单个 `.cs` / `.js` 文件 ≤ 500 行，辅助文件 ≤ 300 行。
- **标准构建**（下文各任务引用）：
  ```bash
  "E:/Game/Mod/survivallog-mods/sdk/dotnet/dotnet.exe" build "E:/Game/Mod/survivallog-mods/ExploreLoot/SurvivalLog.ExploreLoot" -c Release > "$TEMP/el_build.log" 2>&1; echo $?
  ```
  通过 = 退出码 `0`。失败时 `grep -n "error" "$TEMP/el_build.log" | head`。日志一律落 `$TEMP`，不落仓内；禁用 `| tail` 管道。
- `modcenter.json`：UTF-8 无 BOM、mcSpec 3、`"groups": []`；不写 `id` / `en` / `suite`。
- 消息 type `EL_LOOT`、事件实体 id `-0x50454C01L`：已核对与其他 mod 不冲突，不得更改。页面全局函数前缀 `__el`，页面守卫 `window.__ElInstalled`。
- 底本：`E:\Game\Mod\survivallog-mods\PreDisasterLoot\`（HEAD `7f3c598`，零 Harmony 版）。除非本计划写明要改，文件内容原样照搬。
- 判定口径（spec §6，逐字）：拆除类 = `Config_Furniture.RemoveFunc` 非空，或 `FurnitureFunc` 中某功能的 `ActionIds` 含 `Config_Action.EffectConfigID == 199` 的动作；拾取型 = `FurnitureFunc` 含 1765；排除 `FuncType` 为 7 / 8 / 9 的家具与 `InstanceId == VehicleConfig.TrunkOwnerId` 的实体；**不照搬**前作的 `NonStorageFurnitureIds`。
- 楼层范围：`ConfigManager.IsSameFloorScope(主角地图, 目标地图)`；`ConfigManager` 取不到时退化为 `目标地图 == 主角地图`。
- 空回调必须传给 `TryAddItemToBag`（spec §3.5）：不传时官方默认回调会把材料掉在脚边。
- 面向玩家的文案以 spec §9 为准，逐字。

## 文件结构

| 文件 | 职责 | 任务 |
|---|---|---|
| `SurvivalLog.ExploreLoot/ExploreLootPlugin.cs` | 插件入口、cfg、`ElRunner`（按需唤醒的主线程执行点） | 1、4、5 |
| `…/LootContext.cs` | 世界上下文、探索图判定、楼层范围 | 2 |
| `…/LootScanner.cs` | 地上物品 / 容器 / 可拆家具 / 拾取型家具快照 | 2 |
| `…/LootDemolish.cs` | 拆除一步：材料预检、发放、回滚、移除家具 | 3 |
| `…/BatchGuard.cs` | 借用官方批量标志（照搬前作） | 4 |
| `…/LootEngine.cs` | 扫描 / 执行 / 请求队列 / 计数 | 4 |
| `…/Injector.cs` | 事件订阅、page.js 注入、回调绑定、状态与结果推送 | 5 |
| `…/page.js` | 按钮 / 确认框 / toast | 5 |
| `…/modcenter.json` | ModCenter 清单 | 1 |
| `…/VERIFY.md` | 装机核对清单（逐任务追加） | 2–6 |
| `…/DESIGN.md`、`CHANGELOG.md`；仓根 `README.md`、`ReleaseREADME.md`、`release.ps1`、`LICENSE`、`.gitignore`、`ModShared/WelcomeTip.cs` | 套件惯例件 | 1、6 |

## Review Focus

spec 隐含、但没有自动化测试覆盖、最可能伤到使用者的五种情况。每条在所属任务里落为 `VERIFY.md` 核对项：

1. 确认框开着时玩家已经撤离或切图——点「确认拾取」必须零操作，并提示「当前不在探索地图，未执行」。（Task 5）
2. 背包和后备箱都满——容器余量留原处、可拆家具不拆、地上没有新增掉落物，对账无丢失无重复。（Task 4）
3. 背包只差一两格——家具不拆、背包里不残留材料；清出空间再点，材料恰好发一次。（Task 3）
4. 切图 / 读档瞬间世界未就绪时点击——只提示未执行，无异常、无日志刷屏。（Task 2）
5. 楼梯、载具入口、幸存者营地这类不该碰的——楼梯和载具入口绝不被搬空或拆除，功能点地图按钮不出现。（Task 2）

---

### Task 1: 仓骨架与可加载的空插件

**Files:**
- Create: `.gitignore`、`LICENSE`（照抄底本同名文件）
- Create: `ModShared/WelcomeTip.cs`（镜像 `suite/ModShared/WelcomeTip.cs`）
- Create: `SurvivalLog.ExploreLoot/SurvivalLog.ExploreLoot.csproj`
- Create: `SurvivalLog.ExploreLoot/ExploreLootPlugin.cs`
- Create: `SurvivalLog.ExploreLoot/modcenter.json`

**Interfaces:**
- Produces：`ExploreLootPlugin.Log`（`ManualLogSource`）、`ExploreLootPlugin.Enabled` / `.Verbose`（`ConfigEntry<bool>`）；`ElRunner.Wake()` 唤醒主线程执行点，`ElRunner.Update()` 是后续任务接线的位置。

- [ ] **Step 1: 仓根本地 `git init`（仅初始化，不提交、不加远程）**

Run: `git -C "E:/Game/Mod/survivallog-mods/ExploreLoot" init -b main`
Run: `git -C "E:/Game/Mod/survivallog-mods/ExploreLoot" rev-parse --is-inside-work-tree`
Expected: `true`

- [ ] **Step 2: 复制底本文件**

`.gitignore`、`LICENSE` 从 `PreDisasterLoot/` 复制到仓根；`E:/Game/Mod/survivallog-mods/suite/ModShared/WelcomeTip.cs` 复制到 `ModShared/`。
Run: 对三个文件各做一次 `cmp` 与源文件比对。
Expected: 无输出（逐字节一致）

- [ ] **Step 3: 写 csproj**

以 `PreDisasterLoot/SurvivalLog.PreDisasterLoot/SurvivalLog.PreDisasterLoot.csproj` 为底，只改三处：`AssemblyName` / `RootNamespace` → `SurvivalLog.ExploreLoot`；`<Version>` → `1.0.0`；注释「ModCenter mcSpec 2」→「ModCenter mcSpec 3」。`<Reference>` 清单原样保留。`page.js` 的内嵌行留到 Task 5 加。

- [ ] **Step 4: 写 `ExploreLootPlugin.cs`**

签名与常量：

```csharp
[BepInPlugin(Guid, Name, Version)]
public sealed class ExploreLootPlugin : BasePlugin
{
    public const string Guid = "com.local.survivallog.exploreloot";
    public const string Name = "ExploreLoot";
    public const string Version = "1.0.0";
    internal static new ManualLogSource Log;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<bool> Verbose;
    public override void Load() { }
}

internal sealed class ElRunner : MonoBehaviour
{
    public ElRunner(IntPtr ptr) : base(ptr) { }
    public ElRunner() { }
    private static ElRunner _instance;
    internal static void Init(ElRunner runner);
    internal static void Wake();
    private void Update() { }
}
```

`Load()` 顺序：绑两条 cfg → `Enabled.Value` 为真时注册并挂载 `ElRunner`（GameObject 名 `"ExploreLoot.Runner"`，`DontDestroyOnLoad`，写法照 `PreDisasterLootPlugin.cs:30-38`）→ `Log.LogInfo("[ElLoot] loaded（Enabled=" + Enabled.Value + "）")` → `WelcomeTip.Install(Log)`。`Injector.Install()` 留到 Task 5 加。

cfg 原文：
- `Config.Bind("General", "Enabled", true, "野外一键拾取总开关（关闭=不注入不执行；对已在档对局下次启动生效）。")`
- `Config.Bind("Debug", "Verbose", false, "扫描与执行明细日志。")`

- [ ] **Step 5: 写 `modcenter.json`（全文，UTF-8 无 BOM）**

```json
{
  "mcSpec": 3,
  "display": "野外一键拾取",
  "summary": "灾后探索时一键把所有已加载楼层的地上和容器物品收进背包，放不下的进载具，再放不下的留在原处；带拆除操作的家具一并拆掉。",
  "usage": {
    "intro": "探索不用再逐个走近开箱：HUD 左下点「一键拾取」，确认后一次收完当前区域所有楼层。",
    "sections": [
      {
        "heading": "怎么用",
        "bullets": [
          "灾后进入任意探索地点（社区检修小屋、加油站、废弃学校、科技公司、残破超市、废弃医院等）后，HUD 左下出现「一键拾取」",
          "点击后弹确认框，确认即完成：先装背包，放不下的进载具后备箱（需已有载具），再放不下的留在原处",
          "地上散落和所有容器里的物品都会收走；上锁的容器不用开锁器或撬棍，不用走近",
          "带拆除操作的家具（纸箱、砖堆、障碍物、门等）一并拆掉，材料直接进背包；装不下一整套材料时该家具不拆，下次再点",
          "背包装满后回家存放，再进来点一下即可接着收，直到收完"
        ]
      },
      {
        "heading": "提示",
        "bullets": [
          "只在灾后的探索地点生效；家园、灾前商店和幸存者营地等功能点不显示按钮",
          "只调用游戏自带的搬运、发道具、拆除接口，不改存档；删除 dll 即还原",
          "可以重复点击；没有可拾取物品时只出一条提示"
        ]
      }
    ]
  },
  "groups": []
}
```

- [ ] **Step 6: 标准构建**

Expected: 退出码 `0`；`SurvivalLog.ExploreLoot/bin/Release/SurvivalLog.ExploreLoot.dll` 存在。

- [ ] **Step 7: 校验 `modcenter.json` 无 BOM、是合法 JSON、且已内嵌进 dll**

Run:
```bash
python -I -c "import json,sys; b=open(sys.argv[1],'rb').read(); assert not b.startswith(b'\xef\xbb\xbf'); json.loads(b.decode('utf-8')); d=open(sys.argv[2],'rb').read(); assert b'SurvivalLog.ExploreLoot.modcenter.json' in d; print('ok')" "E:/Game/Mod/survivallog-mods/ExploreLoot/SurvivalLog.ExploreLoot/modcenter.json" "E:/Game/Mod/survivallog-mods/ExploreLoot/SurvivalLog.ExploreLoot/bin/Release/SurvivalLog.ExploreLoot.dll"
```
Expected: `ok`

提交点：`.gitignore`、`LICENSE`、`ModShared/WelcomeTip.cs`、`SurvivalLog.ExploreLoot/SurvivalLog.ExploreLoot.csproj`、`ExploreLootPlugin.cs`、`modcenter.json` → `chore：搭建 ExploreLoot 仓骨架与空插件`

---

### Task 2: 上下文判定与扫描

**Files:**
- Create: `SurvivalLog.ExploreLoot/LootContext.cs`
- Create: `SurvivalLog.ExploreLoot/LootScanner.cs`
- Create: `SurvivalLog.ExploreLoot/VERIFY.md`

**Interfaces:**
- Produces：

```csharp
internal enum LootAvail { Explore, NotReady, NotPostDisaster, Home, NotExplore }

internal sealed class LootContext
{
    public GameCore.HotUpdate.Battle.Logic.BattleLogicWorld World;
    public GameCore.HotUpdate.Battle.Logic.AgentManager Am;
    public GameCore.HotUpdate.Battle.Logic.ItemManager Im;
    public GameCore.HotUpdate.Battle.Logic.DropItemManager Dim;
    public GameCore.HotUpdate.ConfigManager Cm;
    public int MapId;
    public int MapPlayer;
    public int MapShow;
    public int MapRedux;
    public long BagOwner;
    public long Trunk;
}

internal static class LootContextResolver
{
    internal static LootContext Resolve();
    internal static LootAvail Check(LootContext ctx);
    internal static bool IsExploreMap(int mapId);
    internal static bool InFloorScope(LootContext ctx, int mapId);
    internal static string Describe(LootContext ctx);
    internal static void ReadPlayerRedux(out long playerId, out int mapId);
    internal static Il2CppSystem.Collections.Generic.Dictionary<int, GameCore.HotUpdate.Config_Furniture> FurnitureDict();
}

internal sealed class LootSnapshot
{
    public System.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.DropItem> Drops;
    public System.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.Furniture> Boxes;
    public System.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.Furniture> Demolishable;
    public System.Collections.Generic.List<GameCore.HotUpdate.Battle.Logic.Furniture> PickupOnly;
    public int ItemCount;
    public int LockedCount;
}

internal static class LootScanner
{
    internal const int PickupFuncId = 1765;
    internal const int DemolishEffectConfigId = 199;
    internal static LootSnapshot Scan(LootContext ctx);
    internal static bool IsExcluded(GameCore.HotUpdate.Battle.Logic.Furniture f, GameCore.HotUpdate.Config_Furniture cfg, GameCore.HotUpdate.ConfigManager cm);
    internal static bool HasDemolishOp(GameCore.HotUpdate.Config_Furniture cfg, GameCore.HotUpdate.ConfigManager cm);
    internal static bool IsPickupOnly(GameCore.HotUpdate.Config_Furniture cfg);
    internal static Il2CppSystem.Collections.Generic.List<long> ItemIds(GameCore.HotUpdate.Battle.Logic.ItemManager im, long owner);
    internal static string Describe(LootContext ctx);
}
```

- [ ] **Step 1: 写 `LootContext.cs`**

`Resolve()`：以底本 `LootContextResolver.Resolve()` 为底，去掉 `Pos` / `HasPos` / `Csm` / `Rsm`，加 `Cm = BaseSingleton<GameCore.HotUpdate.ConfigManager>.Instance`。`MapId` 取法不变（主角 `UserComponent.MapConfigId` → `BattleShowWorld._mapConfigId` → Redux）；`Trunk` 不变（`VehicleConfig.HasVehicle()` 为真时取 `VehicleConfig.TrunkOwnerId`，否则 `0`）。`ReadPlayerRedux`、`FurnitureDict` 原样照搬。

`Check(ctx)` 顺序：`ctx == null` → `NotReady`；`BagOwner == 0 || MapId == 0` 或 `World._GameTimeManager == null` → `NotReady`；`WorldStateType` 的整数值 ≠ 2 → `NotPostDisaster`；`Am.IsHomeMap(MapId)` → `Home`；`!IsExploreMap(MapId)` → `NotExplore`；否则 `Explore`。

`IsExploreMap(mapId)`：结果按 `mapId` 缓存（`Dictionary<int, bool>`）；未命中时调 `GameCore.HotUpdate.Battle.Logic.ExploreSearchStateManager.IsExploreMap(mapId)`（internal static，interop 下可直接调），异常按 `false` 处理。

`InFloorScope(ctx, mapId)`：`mapId <= 0` → `false`；`ctx.Cm == null` → `mapId == ctx.MapId`；否则 `ctx.Cm.IsSameFloorScope(ctx.MapId, mapId)`，异常按 `mapId == ctx.MapId` 处理。

`Describe(ctx)`：以底本同名为底，去掉 `pos=` 一段与 `Census`，输出 `map=…(player=…,show=…,redux=…) ws=… home=… homeId=… bag=… trunk=… explore=…`（`explore` = `IsExploreMap(MapId)` 的结果）。

- [ ] **Step 2: 写 `LootScanner.cs`**

`Scan(ctx)`：
- `Drops`：`ctx.Dim._dropItems` 中 `InFloorScope(ctx, d.MapConfigId) && d.HasItem` 的全部实体（枚举与判空写法照底本 `LootScanner.CollectDrops`）。
- 家具一遍过：遍历 `ctx.Am.agentList`，`TryCast<Furniture>()`，用 `LootContextResolver.FurnitureDict().TryGetValue(AgentConfigId, out cfg)`；`cfg == null`、`!InFloorScope(ctx, furn.MapConfigId)`、`IsExcluded(furn, cfg, ctx.Cm)` 任一成立则跳过。
  - `cfg.BagId > 0`：`n = ItemIds(ctx.Im, furn.InstanceId).Count`；`n > 0` → 加入 `Boxes`，`ItemCount += n`，`furn.IsBagLocked` 为真则 `LockedCount++`。
  - `HasDemolishOp(cfg, ctx.Cm)` → 加入 `Demolishable`（不论有没有物品）。
  - `IsPickupOnly(cfg)` → 加入 `PickupOnly`（不论有没有物品）。
- 四个列表各自 `try/catch` 包住，异常时该列表留空。

`IsExcluded(f, cfg, cm)`：`f.InstanceId == GameCore.HotUpdate.VehicleConfig.TrunkOwnerId` → `true`；`cfg.FurnitureFunc` 中任一功能经 `cm.Get_Config_FurnitureFunc(id)` 查到且 `FuncType` 为 7、8 或 9 → `true`；否则 `false`。

`HasDemolishOp(cfg, cm)`：`cfg.RemoveFunc` 非空且 `Count > 0` → `true`；否则遍历 `cfg.FurnitureFunc` 的每个功能 `ff = cm.Get_Config_FurnitureFunc(id)`，`ff.ActionIds` 中任一动作 `cm.Get_Config_Action(actionId)?.EffectConfigID == DemolishEffectConfigId` → `true`。

`IsPickupOnly(cfg)`：`cfg.FurnitureFunc` 含 `PickupFuncId`。

`ItemIds(im, owner)`：原样照搬底本同名函数。

`Describe(ctx)`：返回一行 `drops total=… hasItem=… inScope=… maps=[…] | furn inScope=… withItems=… demolish=… pickupOnly=… locked=…`，供 `Debug.Verbose` 日志用。

- [ ] **Step 3: 标准构建**

Expected: 退出码 `0`

- [ ] **Step 4: 新建 `VERIFY.md`**

首部两行照 `PreDisasterLoot/SurvivalLog.PreDisasterLoot/VERIFY.md:3-4`（部署方式、日志看 `[ElLoot]` 打点）。小节与核对项：
- `## 范围与显隐`
  - 家里 / 卧室 / 地下室 / 灾前商店：按钮不出现。
  - 进社区检修小屋、废弃学校、科技公司、残破超市、废弃医院：即时出现，位置在左侧竖排图标列最上方（「查看囤货备忘」之上），与官方图标按钮同列同款，悬停出右侧 tooltip。
  - 幸存者营地、回收站等功能点：按钮不出现。（Review Focus 5）
  - 科技公司站在一层点一次，二层的容器也被清空；上下楼正常。
  - 楼梯（上楼 / 下楼）、载具入口（手推车「整理后备箱」）拾取后原样保留，后备箱里原有的东西不少。（Review Focus 5）
- `## 边界`
  - 切图或读档瞬间立刻点击：只提示「当前不在探索地图，未执行」或「没有可拾取的物品」，日志无异常刷屏。（Review Focus 4）
  - 商店内 / 探索图内存档 → 读档（页面重建）：进档后按钮即时重新出现。

提交点：`LootContext.cs`、`LootScanner.cs`、`VERIFY.md` → `feat：探索图判定与地上物品、容器、可拆家具扫描`

---

### Task 3: 拆除一步

**Files:**
- Create: `SurvivalLog.ExploreLoot/LootDemolish.cs`
- Modify: `SurvivalLog.ExploreLoot/VERIFY.md`

**Interfaces:**
- Consumes：`LootContext`（Task 2）、`LootContextResolver.FurnitureDict()`（Task 2）。
- Produces：

```csharp
internal static class LootDemolish
{
    internal static bool Demolish(LootContext ctx, GameCore.HotUpdate.Battle.Logic.Furniture f, out int matCount);
}
```

返回 `true` = 家具已移除（`matCount` = 发出的材料件数，可为 0）；`false` = 一件材料都没发、家具原样保留。

- [ ] **Step 1: 写 `LootDemolish.cs`**

`Demolish(ctx, f, out matCount)` 的判定顺序（spec §7 第 3 步）：

1. `matCount = 0`；`FurnitureDict()` 按 `f.AgentConfigId` 查不到配置，或 `GameCore.HotUpdate.Battle.Logic.AE_DisableFurniture.CanDemolish(f)` 为假 → 返回 `false`。
2. `mats = cfg.RemoveGet`；`mats` 为空：调 `AE_DisableFurniture.DemolishFurniture(f, "exploreloot", ctx.BagOwner)`，返回 `true`。
3. 把 `mats` 按 cfgId 汇总成托管 `Dictionary<int, int>`（cfgId → 件数，每条 1 件）。
4. 定目标：`Fits(ctx.Im, ctx.BagOwner, counts)` 为真 → 目标 = `ctx.BagOwner`；否则 `ctx.Trunk > 0 && Fits(ctx.Im, ctx.Trunk, counts)` → 目标 = `ctx.Trunk`；否则返回 `false`（spec：装不下一整套就不拆）。
5. 逐 cfgId 发放：每个 cfgId 调一次 `ctx.Im.TryAddItemToBag(target, cfgId, n, startTime, timeLeft, 0, 1f, NoFail)`。`startTime = ctx.World._GameTimeManager.GetTotalSeconds()`；`timeLeft = ctx.Cm.Get_Config_Item(cfgId)?.Life ?? 0`。
   - 全部返回 `true` → 调 `DemolishFurniture(f, "exploreloot", ctx.BagOwner)`，`matCount = mats.Count`，返回 `true`。
   - 任一返回 `false` → 对已成功的 cfgId 调 `Rollback(ctx.Im, target, added)`：回滚成功返回 `false`；回滚抛异常则记一次 warning `[ElLoot] 回滚失败 …`，照常 `DemolishFurniture` 并返回 `true`（spec §14：宁可少返材料，不留可复制的半拆家具）。
   - `DemolishFurniture` 自身抛异常 → warning 一次，返回 `false`（此时材料已发出，日志里带家具 id 与 cfgId 件数）。
6. `Fits(im, owner, counts)`：对每个 `(cfgId, n)` 都 `im.CanBagAcceptNewItem(owner, cfgId, n)`。
7. `NoFail`：类型 `Il2CppSystem.Func<int, int, int, int, bool>`，用 `DelegateSupport.ConvertDelegate<Il2CppSystem.Func<int, int, int, int, bool>>(new Func<int, int, int, int, bool>((a, b, c, d) => true))` 构造，静态只建一次。
8. `Rollback(im, owner, added)`：新建 `Il2CppSystem.Collections.Generic.Dictionary<int, int>()` 装入 `added`，调 `im.BatchCostItems(owner, dict, false)`。

- [ ] **Step 2: 标准构建**

Expected: 退出码 `0`。若 `Il2CppSystem.Func<int,int,int,int,bool>`、`TryAddItemToBag` 的可选参数或 `Config_Item.Life` 的类型在 interop 里与上文不同，以 `E:\SteamLibrary\steamapps\common\Survival Log\BepInEx\interop\` 里的实际签名为准调整调用（`Life` 按 `timeLeft` 形参类型转换），不改本步的判定顺序。

- [ ] **Step 3: `VERIFY.md` 追加 `## 拆除`**

- 用无撬棍、搬运能力 Lv1 的角色：纸箱 / 砖堆（拆除）、灭火器 / 打印机（拆除回收）消失，材料进背包；杂物堆 / 病床 / 路障（搬走）、损坏的门 / 封堵的门（拆卸）消失，无材料。
- 没有拆除类操作的家具原样保留：货架、洗手台、售货机、课桌椅。
- 1000 社区检修小屋：「材料堆」被收走并拆除，返还的 3 件材料进背包。
- 拾取型家具（书本、办公用品、垃圾桶、血袋、零食等）：拾取后消失，不留空壳；之后开关背包界面不报错。
- 背包只留 1 格空位时对返还 2 种材料的家具点拾取：该家具不拆、计入「X 件家具未拆」、背包里没有新增材料；清出空间再点，材料只发一次。（Review Focus 3）
- 拆除后存档 → 读档：已拆家具不回来，材料不重复。

提交点：`LootDemolish.cs`、`VERIFY.md` → `feat：拆除一步——材料预检、直接进包、失败回滚`

---

### Task 4: 执行引擎与批量标志

**Files:**
- Create: `SurvivalLog.ExploreLoot/BatchGuard.cs`
- Create: `SurvivalLog.ExploreLoot/LootEngine.cs`
- Modify: `SurvivalLog.ExploreLoot/ExploreLootPlugin.cs`（`ElRunner.Update` 接线）
- Modify: `SurvivalLog.ExploreLoot/VERIFY.md`

**Interfaces:**
- Consumes：Task 2 的 `LootContextResolver` / `LootScanner`，Task 3 的 `LootDemolish.Demolish`，Task 1 的 `ElRunner.Wake()`。
- Produces：

```csharp
internal enum LootReq { Scan, Run }

internal sealed class LootResult
{
    public bool Ok;
    public string Reason;
    public int Ground;
    public int Box;
    public int Demolish;
    public int Locked;
    public bool HasTrunk;
    public int Bag;
    public int TrunkCount;
    public int Demolished;
    public int MatCount;
    public int Left;
    public int Kept;
    public long Ms;
}

internal static class LootEngine
{
    internal static void Enqueue(LootReq req);
    internal static void Pump();
    internal static LootResult Scan();
    internal static LootResult Run();
}
```

- [ ] **Step 1: 复制 `BatchGuard.cs`**

从底本复制，只把命名空间改为 `SurvivalLog.ExploreLoot`。
Run: `diff <(sed 's/PreDisasterLoot/ExploreLoot/g' "E:/Game/Mod/survivallog-mods/PreDisasterLoot/SurvivalLog.PreDisasterLoot/BatchGuard.cs") "E:/Game/Mod/survivallog-mods/ExploreLoot/SurvivalLog.ExploreLoot/BatchGuard.cs"`
Expected: 无输出

- [ ] **Step 2: 写 `LootEngine.cs`**

以底本 `LootEngine.cs` 为底：

- `Enqueue` / `WarnOnce` 原样照搬；`Pump` 里对 `Injector.PushResult` / `Injector.PushToast` 的调用与 `Prepare` 里对 `Injector.PushDiag` 的调用**本任务先去掉**（`Injector` 在 Task 5 才创建），Task 5 Step 3 补回。`ReasonText`：`"empty"` → 「没有可拾取的物品」，`"busy"` → 「正在拾取中」，其余 → 「当前不在探索地图，未执行」。
- `Prepare`：`LootContextResolver.Check(ctx) != LootAvail.Explore` → `"unavailable"`；`snap.Drops.Count == 0 && snap.Boxes.Count == 0 && snap.Demolishable.Count == 0` → `"empty"`。
- `Scan()`：`Ground = snap.Drops.Count`、`Box = snap.Boxes.Count`、`Demolish = snap.Demolishable.Count`、`Locked = snap.LockedCount`、`HasTrunk = ctx.Trunk > 0`。`Debug.Verbose` 为真时打一行 `[ElLoot] 扫描 map=… 地上=… 容器=… 容器内件数=… 上锁=… 可拆=… 拾取型=… | ` + `LootScanner.Describe(ctx)`。
- `Run()`：
  1. `BatchGuard.Enter(ctx.Dim)`；`try` 里依次 `TakeGround`、`TakeBoxes`、`CleanupPickupOnly`、`TakeDemolish`；`finally` 里 `BatchGuard.Exit(ctx.Dim)`。
  2. 结束打一行 `[ElLoot] 完成 背包=… 载具=… 拆除=… 材料=… 留原处=… 未拆=… 耗时=…ms`。
- `TakeGround(ctx, snap, r)`：逐件 `TryPickupItem(d.InstanceId, ctx.BagOwner, out _, false)` → `r.Bag++`；失败且 `ctx.Trunk > 0` 再试 `ctx.Trunk` → `r.TrunkCount++`；仍失败 `r.Left++`。（`TryPickup` 原样照搬。）
- `TakeBoxes(ctx, snap, r)`：以底本同名为底，去掉 `TryDrop` 一段；余量 `r.Left += rest.Count`。`finally` 改为：`moved > 0` → `f.HasSearched = true`，原本上锁的保持 `IsBagLocked = false`；`moved == 0` 且原本上锁 → 恢复 `IsBagLocked = true`。`Move` 原样照搬。
- `CleanupPickupOnly(ctx, snap)`：遍历 `snap.PickupOnly`，对 `ItemIds(ctx.Im, f.InstanceId).Count == 0` 且 `AE_DisableFurniture.CanDemolish(f)` 为真的调 `DemolishFurniture(f, "exploreloot", ctx.BagOwner)`；不计数；每件 `try/catch`。
- `TakeDemolish(ctx, snap, r)`：遍历 `snap.Demolishable`；按 `AgentConfigId` 查配置，`cfg.BagId > 0` 且容器内仍有物品 → `r.Kept++`（没清空就不拆）；否则 `LootDemolish.Demolish(ctx, f, out n)` 为真 → `r.Demolished++`、`r.MatCount += n`，为假 → `r.Kept++`。
- 执行期间的「忙」判定沿用底本的请求队列语义（一次 `Pump` 最多执行一个 `Run`）。

- [ ] **Step 3: `ElRunner.Update` 接线**

把 Task 1 留空的 `Update()` 改为：`enabled = false; LootEngine.Pump();`（`Injector.FlushSync()` 由 Task 5 加在它前面）。

- [ ] **Step 4: 标准构建**

Expected: 退出码 `0`

- [ ] **Step 5: `VERIFY.md` 追加 `## 去向与对账`**

- 单层副本：确认后地上与容器物品进背包；背包满后进后备箱（有车）；再满的留在原处。开背包 / 后备箱页核对数量，地面与容器清空。
- 上锁容器：内容被取走，开锁器与撬棍数量不变；背包满时残留物品可直接「取用」，搜索标记显示正确。
- 背包和后备箱都塞满再点：容器余量留原处、可拆家具不拆、地上没有新增掉落物、主角脚边没有掉落；逐项相加等于拾取前总数，无丢失无重复。（Review Focus 2）
- 回家存放后重进同一副本再点：上次留下的物品被收走。
- 存档 → 读档：背包、后备箱、地面、容器状态一致。
- 感知不到卡顿；连点 / 执行中再点：不重入。
- 拾取后脚边横排（自己丢过东西后才会出现）内容正确，不残留已拾取的物品。

提交点：`BatchGuard.cs`、`LootEngine.cs`、`ExploreLootPlugin.cs`、`VERIFY.md` → `feat：执行引擎——地面、容器、拾取型收尾、拆除`

---

### Task 5: 页面脚本与注入器

**Files:**
- Create: `SurvivalLog.ExploreLoot/page.js`
- Create: `SurvivalLog.ExploreLoot/Injector.cs`
- Modify: `SurvivalLog.ExploreLoot/SurvivalLog.ExploreLoot.csproj`（加内嵌资源）
- Modify: `SurvivalLog.ExploreLoot/ExploreLootPlugin.cs`（`Injector.Install()` 与 `ElRunner.Update` 接线）
- Modify: `SurvivalLog.ExploreLoot/LootEngine.cs`（补回 Task 4 去掉的推送调用）
- Modify: `SurvivalLog.ExploreLoot/VERIFY.md`

**Interfaces:**
- Consumes：Task 4 的 `LootEngine.Enqueue(LootReq)` / `Scan()` / `Run()` 与 `LootResult`。
- Produces：

```csharp
internal static class Injector
{
    internal static void Install();
    internal static void FlushSync();
    internal static void PushAsk(LootResult r);
    internal static void PushResult(LootResult r);
    internal static void PushToast(string text);
    internal static void PushDiag(string text);
}
```

- [ ] **Step 1: 写 `page.js`**

以底本 `page.js` 为底，视觉与结构原样照搬，只做替换与改文案：

- 标识整体替换：`__PdlInstalled` → `__ElInstalled`；`__pdlState` / `__pdlAsk` / `__pdlResult` / `__pdlToast` / `__pdlDiagText` → `__elState` / `__elAsk` / `__elResult` / `__elToast` / `__elDiagText`；`PDL_LOOT` → `EL_LOOT`；元素 id 与 CSS 前缀 `pdl` → `el`（`elOverlay`、`elAsk`、`elAskTitle`、`elAskBody`、`elAskCancel`、`elAskOk`、`elLootBtn`、`elToast`、`elWrap`、动画名 `el-slide-up`）。
- 请求：`window.parent.postMessage({ type: 'EL_LOOT', data: { kind: kind }, sourcePageId: 'CoreUI0' }, '*')`，`kind` 为 `'scan'` / `'run'`。
- tooltip 的 `tip-desc`：「拾取本区域所有已加载楼层的地上和容器物品，并拆除可拆家具」。
- 删除 `TEXT_TAIL_TRUNK` / `TEXT_TAIL_BAG` 与 `hasReward` 参数；`openAsk(hasTrunk)` 的正文逐字：
  - 有载具：「将拾取本区域所有已加载楼层中地上和容器里的物品（含上锁容器，不消耗开锁器和撬棍），并拆除所有带拆除操作的家具（含障碍物和门），材料直接进背包。背包装不下的进载具，仍装不下的留在原处。」
  - 无载具：同上，末句改为「背包装不下的留在原处。」
- `__elAsk(a)` 只读 `a.trunk`；`resultText(r)` 改为：
  - `picked = r.bag + r.trunk`、`demolished = r.demolished`；两者都为 0 → 「背包已满，物品留在原地」；否则主句「拾取 N 件」。
  - `r.trunk > 0` 追加「，其中载具 M 件」；`r.demolished > 0` 追加「，拆除 K 件家具」；`r.left > 0` 追加「，J 件留在原处」；`r.kept > 0` 追加「，X 件家具未拆」。
- 按钮图标、`aria-label="一键拾取"`、确认框按钮「确认拾取」/「取消」、遮罩 `data-interactive`、忙时置灰与 15 秒看门狗、toast 3 秒：全部不变。

- [ ] **Step 2: 写 `Injector.cs`**

以底本 `Injector.cs` 为底，改动清单（未列出的一律原样）：

- 常量：`ResourceName = "SurvivalLog.ExploreLoot.page.js"`、`EventEntityId = -0x50454C01L`、`MsgType = "EL_LOOT"`。
- 状态位 `_preDisaster` → `_postDisaster`；`IsPreDisasterNow()` → `IsPostDisasterNow()`，判定 `WorldStateType == 2`；日志「非灾前档，休眠」→「非灾后档，休眠」。
- `OnDisasterTransition`：不再直接休眠，改为重新评估——`IsPostDisasterNow()` 为真 → `_postDisaster = true`、`_sleepWorldId = 0`、`ScheduleSync(true)`；否则走原有休眠分支（`__elState` 的 `diag` 写 `"NotPostDisaster"`），日志「世界状态切换，进入休眠」。
- `FlushSync`：`LootAvail.NotPreDisaster` → `LootAvail.NotPostDisaster`；页面脚本里的守卫与函数名换成 `__ElInstalled` / `__elState`。状态签名 `sig = avail + ":" + MapId + ":" + (Trunk > 0)` 不变。
- `OnLootMessage`：`"run"` → `LootEngine.Enqueue(LootReq.Run)`，否则含 `"scan"` → `LootEngine.Enqueue(LootReq.Scan)`（原样）。
- `PushAsk(LootResult r)`：`{"ground":r.Ground,"box":r.Box,"demolish":r.Demolish,"trunk":r.HasTrunk}`。
- `PushResult(LootResult r)`：`{"bag":r.Bag,"trunk":r.TrunkCount,"demolished":r.Demolished,"left":r.Left,"kept":r.Kept,"ms":r.Ms}`。
- `PushDiag`：写入 `window.__elDiagText`；`Push` 里的守卫换成 `w.__ElInstalled`。
- 日志前缀 `[PdlLoot]` → `[ElLoot]`。

- [ ] **Step 3: csproj、插件接线**

- csproj 的 `<ItemGroup>` 加一行 `<EmbeddedResource Include="page.js" />`。
- `ExploreLootPlugin.Load()`：`ElRunner.Init(...)` 之后加 `Injector.Install();`。
- `ElRunner.Update()` 改为：`enabled = false; Injector.FlushSync(); LootEngine.Pump();`。
- `LootEngine.cs` 补回 Task 4 去掉的四处推送，写法照底本：`Pump` 里 `Run` 成功 → `Injector.PushResult(run)`、失败 → `Injector.PushToast(ReasonText(run.Reason))`；`Scan` 成功 → `Injector.PushAsk(scan)`、失败 → `Injector.PushToast(ReasonText(scan.Reason))`；`Prepare` 的 `"empty"` 分支 → `Injector.PushDiag(detail)`。

- [ ] **Step 4: 标准构建**

Expected: 退出码 `0`

- [ ] **Step 5: 校验 page.js 已内嵌、仓内无底本标识残留**

Run:
```bash
cd "E:/Game/Mod/survivallog-mods/ExploreLoot/SurvivalLog.ExploreLoot" && python -I -c "import sys; d=open(sys.argv[1],'rb').read(); assert b'SurvivalLog.ExploreLoot.page.js' in d; print('ok')" bin/Release/SurvivalLog.ExploreLoot.dll && grep -c -i "pdl" page.js Injector.cs ExploreLootPlugin.cs LootEngine.cs LootContext.cs LootScanner.cs LootDemolish.cs BatchGuard.cs
```
Expected: 先输出 `ok`；随后每个文件的计数都是 `0`（`grep -c` 对零匹配文件返回退出码 1，属正常）。

- [ ] **Step 6: `VERIFY.md` 追加 `## 页面与交互`**

- 无可拾取物品时点击：只出「没有可拾取的物品」。有物品时弹确认，文案按有无载具切换；点遮罩 / 取消不执行。
- 确认框开着时撤离探索图或切到别的地图，再点「确认拾取」：不发生任何搬运与拆除，提示「当前不在探索地图，未执行」。（Review Focus 1）
- 执行中按钮置灰，完成后恢复；结果 toast 按 spec §9 拼接，3 秒消失，不拦截点击。
- 规划模式下按钮自然不可见；进探索图后按钮即时出现（无 2 秒延迟）。

提交点：`page.js`、`Injector.cs`、`SurvivalLog.ExploreLoot.csproj`、`ExploreLootPlugin.cs`、`LootEngine.cs`、`VERIFY.md` → `feat：一键拾取按钮、确认框、提示与注入器`

---

### Task 6: 文档与发版脚手架

**Files:**
- Create: `SurvivalLog.ExploreLoot/DESIGN.md`、`SurvivalLog.ExploreLoot/CHANGELOG.md`
- Create: `README.md`、`ReleaseREADME.md`、`release.ps1`（仓根）
- Modify: `SurvivalLog.ExploreLoot/VERIFY.md`

- [ ] **Step 1: 写 `CHANGELOG.md`**

首部三行引用照 `PreDisasterLoot/SurvivalLog.PreDisasterLoot/CHANGELOG.md:1-4`（名字换成本 mod）。唯一版本节：

```markdown
## v1.0.0（2026-12-20，新 MOD：野外一键拾取）

- **新增**：灾后探索时，HUD 左下一键把当前区域所有已加载楼层的地上和容器物品收进背包，放不下的进载具后备箱，再放不下的留在原处；上锁容器不用开锁器或撬棍，不用走近。
- **新增**：带拆除操作的家具（纸箱、砖堆、灭火器、障碍物、门等）一并拆掉，材料直接进背包；装不下一整套材料时该家具不拆，清出空间再点即可。
```

- [ ] **Step 2: 写 `DESIGN.md`**

小节顺序照 `PreDisasterLoot/SurvivalLog.PreDisasterLoot/DESIGN.md`：机制、实现（部件 / 文件 / 职责表）、cfg 配置表、契约（spec §10 的两张表）、依赖（spec §16 全文）、已知边界（spec §13 校准点与 §14 降级）、迭代维护清单。开头一行指向 spec 作为决策与实证的唯一来源。机制段必须写明三条口径：探索图 = `ExploreSearchStateManager.IsExploreMap`；拆除类判定 = `RemoveFunc` 非空或动作 `EffectConfigID == 199`；不能用摆放表的 `CanRemove` 判定能否拆。

- [ ] **Step 3: 写两份 README**

`README.md`（仓根）小节照 `PreDisasterLoot/README.md`：这是干什么的、功能清单、安全与还原、安装与卸载、配置说明、English。`ReleaseREADME.md` 小节照 `PreDisasterLoot/ReleaseREADME.md`：功能、安装、配置、怎么知道生效了、注意事项、卸载。内容只取 spec §1、§2、§5、§7、§9；配置只有总开关与 `Debug.Verbose`；cfg 文件名 `com.local.survivallog.exploreloot.cfg`；作者署名行照底本。

- [ ] **Step 4: 复制 `release.ps1`**

从 `PreDisasterLoot/release.ps1` 原样复制到仓根（含文件头 BOM），不修改——它按仓目录名推导 mod 名。
Run: `cmp` 两文件。Expected: 无输出

- [ ] **Step 5: `VERIFY.md` 追加 `## 共存与开关`、`## 回归`**

- 与 PreDisasterLoot、TrapPickup、CabinetEverywhere 同装：启动不崩，各自功能正常。
- `General.Enabled = false` 重启：按钮不出现，行为与原版一致。
- 灾前阶段与无尽模式不受扰。
- 开 `Debug.Verbose`：每次点击后日志有 `[ElLoot] 扫描 …` 与 `[ElLoot] 完成 … 耗时=…ms` 两行。

- [ ] **Step 6: 打包演练**

Run: `powershell -NoProfile -ExecutionPolicy Bypass -File "E:/Game/Mod/survivallog-mods/ExploreLoot/release.ps1" -PackageOnly`
Expected: 末行 `package-only done: …SurvivalLog.ExploreLoot_v1.0.0.zip`；zip 内含 `BepInEx/plugins/SurvivalLog.ExploreLoot.dll` 与 `README.md`，不含 cfg。该步骤不触网、不建 tag。

提交点：`DESIGN.md`、`CHANGELOG.md`、`README.md`、`ReleaseREADME.md`、`release.ps1`、`VERIFY.md` → `docs：ExploreLoot 设计文档、更新日志与发版脚手架`

---

### Task 7: 装机验证与校准（作者执行）

**Files:**
- Modify（按核对结果）: `SurvivalLog.ExploreLoot/VERIFY.md`；校准命中时改 `LootContext.cs` / `LootScanner.cs` / `LootDemolish.cs` / `LootEngine.cs` / `Injector.cs` / `page.js`

本任务无法自动化：需要作者进游戏操作。代理只负责部署与按反馈修正。

- [ ] **Step 1: 部署**

确认 `SurvivalLog.exe` 未运行，把 `bin/Release/SurvivalLog.ExploreLoot.dll` 拷到 `E:\SteamLibrary\steamapps\common\Survival Log\BepInEx\plugins\`。游戏在运行则停在此处，交作者处理。

- [ ] **Step 2: 作者按 `VERIFY.md` 逐项核对**

启动方式：`powershell Start-Process 'steam://rungameid/4164790'`。记录每项通过 / 不通过，以及日志里的 `[ElLoot] 状态 …`、`[ElLoot] 完成 …` 行。

- [ ] **Step 3: 按 spec §13 校准点修正**

每个命中的校准点单独走一轮「改 → 标准构建 → Step 1 → 复测」：
- C1：`IsExploreMap` 与实际不符（探索图不出按钮，或功能点出按钮）→ `LootContextResolver.IsExploreMap` 改为按 hub 的 `Config_MapPoint.PointCategory == 2` 自判；功能点是否纳入报作者定。
- C2：楼层范围不对（别的楼层没收，或串到别的副本）→ `InFloorScope` 改用 `AgentManager.GetFurnituresWithBag(ctx.MapId, false, false, true)` 列容器。
- C3：没去过的楼层收不到 → 上报作者，不加逻辑。
- C4：脚边出现材料 → `LootDemolish` 第 5 步改为「预检通过才发」单一路径并上报。
- C5：有车但后备箱收不进 → `LootContextResolver.Resolve` 里 `Trunk` 恒置 `0`（载具一步跳过）。
- C6：搜索标记或按钮状态不对 → `TakeBoxes` 改回只临时清锁、用完恢复，不置 `HasSearched`。
- C7：预检与实际成败不一致 → 已由回滚兜底，仅记录。
- C8：出现带拆除操作却没拆的家具 → 开 `Debug.Verbose` 取该家具的功能 id 与动作 id，补进 `HasDemolishOp` 的判定并同步 spec §3.4。
- C9：带剧情的容器被清空 / 拆除后原版报错 → 上报作者。
- C10：作者改主意要保留撬棍 / 搬运能力门槛 → `TakeDemolish` 加 `ConditionSetManager.CheckConditionSet(功能.ConditionSetId, f.InstanceId, false)` 为真才拆。
- C11：拾取型家具收尾后开关背包界面报错 → 去掉 `CleanupPickupOnly`，留空壳交原版在关背包时收尾。

- [ ] **Step 4: 若出现可感知卡顿**

把 `[ElLoot] 完成 … 耗时` 行上报作者，由作者决定是否追加「分帧搬运 + 进度条」（spec §8）。不自行加。

- [ ] **Step 5: 收尾**

核对全部通过后：`DESIGN.md` §5 移除已落实的校准点、结论写进 §1；同步 spec §13。

---

## 追记（2026-12-20）：最终审阅后的修正

Task 1–7 交付的版本经一次独立整体审阅，发现两处会复制材料的漏洞和一处判定口径问题，已在本轮修正；spec 升到 v1.3，以下取代正文里对应的写法：

- **探索图判定**（Task 2）：原版 `ExploreSearchStateManager.IsExploreMap` 反汇编后是 `PointCategory == 2`，或 `PointCategory == 1` 且 `Type != 1`——会把灾前商店、邻居家、卧室也算进去。`LootContextResolver.IsExploreMap` 改为自判：`hub = GetFloorGroupHub(mapId)`（≤ 0 时用 `mapId`），`Get_Config_MapPoint(hub)?.PointCategory == 2`。
- **材料发放与回滚**（Task 3）：`BatchCostItems` 对后备箱 owner 取不到物品（`GetAllAvailableItems` 第一步 `GetAgent` 失败），弃用；`TryAddItemToBag` 对堆叠上限 1 的材料逐件放入，放一半也只返回失败。`LootDemolish` 改为：发放前记目标包的实例快照（实例 id → 件数），逐组先 `CanBagAcceptNewItem` 再发，任一组不成立按快照恢复（`ForceRemoveItem` / `ReduceItemCountByInstance`），再试后备箱，两处都不行不拆；拆除抛异常且家具实体仍在（`Am.GetAgent` 非空）时同样恢复，实体已不在则视为已拆。
- **确认后跨图**（Task 4）：`LootEngine` 记下扫描时的地图 id，执行时不一致按 `unavailable` 处理（Review Focus 1 的「切图」一支）。
- **拆除类口径的事实更正**（Task 2 / Task 6 文档）：功能 1764「回收」与「拆除回收」用同一动作（1943，`EffectConfigID` 199），探索图 99 处且多数不是容器家具；拆除类实际是五种、164 处。spec §3.1 / §3.4 / §3.5 / §6 / §7 / §12 / §13、`VERIFY.md`「拆除」一节、`DESIGN.md` §1 / §4 已改。Task 2 Step 4 与 Task 3 Step 3 里「洗手台原样保留」的核对项作废。
- **页面改为 `CoreUI1`（实机首测后）**：灾后 HUD 是 `CoreUI1`，不是前作的 `CoreUI0`。Task 5 里所有 `CoreUI0` 字样按 `CoreUI1` 执行；page.js 的按钮改成 CoreUI1 原生写法（`has-entry-tip` + `.entry-tip`，前作的 `.tooltip-wrapper` / `.btn-tooltip` 在 CoreUI1 里不存在），`sourcePageId` 为 `'CoreUI1'`。
- **按钮不出现的四层修复（二次实测后，作者否决了轮询方案）**：① `Injector.cs` 的页面就绪 / 消息前缀改为拼接（单个字面量 `"2\x1ECoreUI1\x1E"` 因 C# `\x` 贪吃被编译成 U+01EC，从未匹配）；② Root 页面挂钩：`EnsureRootHook` 包装 `window.notifyPageReady`，页面可见前重装，另挂 iframe `load` 与容器 MutationObserver 兜底，挂钩经 `EL_LOOT_UI` 消息回报结果；③ `page.js` 等 Vue 应用挂载后挂载，挂载点未出现时用 MutationObserver。`ElRunner` 不保持唤醒，无轮询。注入结果写入 `BepInEx\ExploreLoot_trace.txt`。Task 5 Step 2 / Step 3 里对应的写法以本条为准。 ④ 游戏内追踪显示切图瞬间 mod 装在页面刚开始加载、`<html>` 尚不存在时，`page.js` 把监听器挂在 `documentElement` 上直接失败且无重试——改为挂 `document`，`__elState` 套用状态时也调用 `ensureMount()`。
- **验证**：标准构建 0 警告 0 错误；游戏同构测试页（外层页按 Root 行为隐藏 / 显示 `#CoreUI1`，页面就绪时探测按钮）实测：整页重载、iframe 销毁重建、切图竞态，以及页面加载中三种注入时机（`<html>` 未解析 / 只有头部 / 有 body 但 Vue 未挂载）下，页面变为可见的那一刻按钮均已存在；`release.ps1 -PackageOnly` 重新出包。

---

## 追记（2026-12-20）：自动查看（2026-12-21 已撤销）

> 撤销原因：作者澄清「物品附带查看事件」指的是场景里头顶有放大镜图标的家具、桌面或地面道具，不是拾取到背包里的物品；原版拾取从不自动使用物品。以下实现属误读，代码、清单、说明已整体移除（spec v1.9）。

作者提出物品附带查看事件、未执行会导致剧情不触发与配方不解锁，指示一起自动执行。新增 `LootStories.cs`（Task 4 之后追加，不在原计划内）：`LootEngine.Run` 在搬运前 `LootStories.Snapshot`、全部搬运与拆除后 `LootStories.Enqueue`；`LootResult` 增加 `Read`，推送 JSON 与 toast 追加「已排队查看 N 件」。做法是排入物品自己的原版查看动作（官方请求 `CrossFloorMainActionsRequest`），不是瞬时结算——原因见 spec §17.1。实机校准点 C12。

---

## 追记（2026-12-21）：家具剧情

作者实测科技公司后反馈：一键拾取后文件堆仍有放大镜查看事件，手动点击获得配方。反汇编定位原版家具剧情触发链：`AE_TriggerUI.Run → TriggerUIOpen(3034) → LogicAdapter.OnTriggerUIOpen → Ac_TriggerUI_Open.SendAction(剧情 id, false, 家具实例 id, 家具配置 id, 零向量, 单位朝向)`；窗口关闭时 `RA_OnClose` 广播 `PromptTrigger_StoryCompleted(9014)`（展示模式不发）。实现：`LootSnapshot.Stories` 收集带剧情家具；`LootStories` 排队并逐段打开，订阅 9014 接续；`TakeDemolish` 跳过剧情未读的家具；`LootResult.Story`。同时把 `Injector.cs` 的追踪 / page.js 加载 / JS 转义拆到 `InjectorSupport.cs`（原文件 516 行超上限）。校准点 C13。

追记（同日，二次反汇编更正）：`RA_OnClose` 并不广播 9014——9014 由确认按钮的 `RA_OnClick` 发（非展示模式），`RA_OnClose`（确认、✕ 两条路都走）只解除暂停并广播 `ResumeBattleLogic(19005)`、执行剧情的 `FurnitureFunc`。只订阅 9014 时，✕ 关掉一段会卡住队列。改为两条通知都接续；`QueueStories` 每次执行先清「当前打开」标记。另：拾取型（1765）带剧情的家具（文件堆、工位零食、咖啡杯、食材堆等）原先会被 `CleanupPickupOnly` 直接收尾，承载家具一没原版就兜底完成剧情、跳过文本——补上与拆除相同的「剧情未读不收尾」。

追记（同日，撤销自动查看）：作者澄清「查看事件」指场景里的家具、桌面或地面道具。复核确认：场景里带放大镜图标的只有 `Furniture` 实体（游戏自己也是从 `agentList` 里按 `Furniture` 类型找承载者，与本 mod 扫描同源）；`DropItem` 没有剧情成员、选中只有「拾取 / 割开」，原版拾取的各入口只调 `TryPickupItem`，不带剧情触发。故背包物品自动查看整体移除：`LootStories` 删 `Snapshot / Enqueue / IsReadStory`，`LootResult.Read`、推送 JSON 的 `read`、toast「已排队查看」、日志 `查看=` 一并去掉；modcenter 清单、README、ReleaseREADME、CHANGELOG、DESIGN、VERIFY、spec §17 同步。一键拾取现在是 4 类：捡地面、收容器、拆家具、家具剧情。

## 追记（2026-12-21）：四个内容开关

作者指示加四个开关并要求名称一看就懂，随后定「默认全开」。绑定在 `ExploreLootPlugin`（节 `拾取内容`，键名直接用中文，四项默认都是 true）：上锁容器直接打开、需撬开的容器直接打开、拆除可拆家具、自动打开家具剧情（前两个原按作者的「跳过」说法命名且默认关，为满足「全开」改成正向命名）。全部在 `LootScanner.CollectFurniture` 扫描时生效：`SkipLockedBox` 按 `IsBagLocked` ∧ `Config_FurnitureFunc.BtnName_Local` 含「解锁」/「撬」判定并计数 `LockedSkipped`（进 `Describe`），拆除与剧情家具按开关决定是否收集。界面随动：`__elAsk` 载荷加 `demolishOn / openLock / openPry`，page.js 用 `askText` 拼确认框正文；`__elState` 载荷加 `demolish`，悬停说明用 `tipText`。清单 `modcenter.json` 加 `groups`「拾取内容」四项（徽标 `now`）并在「提示」里说明可关。README、ReleaseREADME、CHANGELOG、DESIGN、VERIFY 同步。校准点 C14。

## 追记（2026-12-22）：家具普查、资料库刷新、串门排除

作者反馈城郊装备基地拾取很少。加了家具普查：`LootCensus` 在每次扫描时按 容器 / 空容器 / 非容器 / 排除 / 范围外 / 跳过 分类计数，写进追踪文件的 `census map=…` 行。同时发现公共游戏资料（gamekb）自 12-05 后没有再导出过配置表：磁盘上的资源包是加密的，表只能靠 `ConfigDumpProbe` 在游戏运行时导出。补做了当前版本（27567359 / 1.2.24613）的二进制、类型清单、界面镜像和全表（141 张）。

结论：装备基地不是漏收。图内共 211 件容器物品；存档里 30 个上锁容器的解锁标记全部都在，是之前手动搜过的。导弹运输框堆、核弹头存放箱、导弹车给东西靠任务动作，不属于容器物资，本 mod 不碰（作者待定是否顺手做）。

对比 12-05 与 12-22 两份表时发现串门两图（1201、1202）在配置里也标成探索点，按原规则会被搬空并拆光家具。`LootContextResolver.IsExploreMap` 改为先查原版的 `CatExploreEntryRule.IsVisitMap`（含楼层组 hub），命中即不算探索图。校准点 C15。

## 追记（2026-12-22）：发预览版 v0.1.0

作者指示收尾并发预览版 0.1.0。csproj `<Version>` 与 `ExploreLootPlugin.Version` 改为 0.1.0；CHANGELOG 的 `## v0.1.0` 节按发版说明格式重写（只写玩家可感知的结果，首个版本列全部能力；串门排除属于发布前修掉的问题，不单列）。本文前文的 `Version = "1.0.0"` 是当时的实现记录，保持原样。发预览走 `suite\tools\stage.ps1 -Mod ExploreLoot`。

