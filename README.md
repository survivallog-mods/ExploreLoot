# 野外一键拾取 ExploreLoot（Survival Log MOD）

> 作者 Night · 抖音 166660371 · 免费分享 · 不改存档 / 不改游戏文件
> 版本以本仓 csproj 为准；适配游戏版本以仓库兼容说明为准。

## 一、这是干什么的

灾后去野外探索时，地上散落的和各楼层柜子、箱子里的物品要一件件走近、搜寻读条，上锁的还要开锁器或撬棍，家具要逐个拆。本 mod 在探索界面左下加一个「一键拾取」按钮，点一下、确认一次，当前区域所有楼层的物品一次收完，能拆的家具一并拆掉。

## 二、功能清单

- 灾后进入任意探索地点（社区检修小屋、加油站、废弃学校、科技公司、残破超市、废弃医院等）后，HUD 左下竖排图标列的最上方出现「一键拾取」图标按钮（在背包图标上方），与官方图标按钮同款，悬停显示说明
- 点击后弹确认框，确认即瞬时完成：先把物品收进背包，背包装不下的进载具后备箱（需已有载具），再放不下的留在原处
- 范围是当前区域所有已加载楼层：站在一层点一次，其他楼层的容器也会被清空
- 地上散落和所有容器里的物品都会收走，不用开箱、不用走近；上锁/需撬开容器默认不用开锁器和撬棍直接开，关掉对应开关后改为正常按柜消耗开锁器（1 柜 1 个，不足时能开几个开几个并提示）或检查撬棍（带 1 把即可、不消耗）
- 带拆除操作的家具一并拆掉：纸箱、砖堆、灭火器、打印机这类返还材料的，材料直接进背包；障碍物和门也会清掉（带未完成任务事件或前置条件的家具自动保护不误拆）
- 背包装不下一整套材料时，那件家具不拆、原样留着；回家清出空间再进来点一下即可接着收
- 带剧情的家具与带任务标记的容器由「自动打开家具剧情」开关统一控制（默认关闭，开启存在跳过或漏触发剧情风险）；关闭时普通放大镜箱子只收常规物资并保留放大镜与按 Alt 高亮，任务容器留给手动点；开启后逐段串行弹剧情、等待关联事件收尾并在前置任务满足后自动处理对应任务容器（密码锁箱仍留手动）
- 上锁直接打开、撬开直接打开、拆家具默认开，自动打开家具剧情默认关，均可在配置或 MOD 管理中心随时切换，确认框里的说明会跟着变
- 完成后一条提示「拾取 N 件」，有拆除、有剩余或剧情时一并说明；可以重复点击

## 三、安全与还原

- 不改存档 / 不改游戏文件 / 删 dll 即还原
- 工作方式：只调用游戏自己的拾取、搬运、发道具、拆除接口——不修改任何游戏文件，也不写存档字段
- 只在灾后的探索地点生效；家园、灾前商店和幸存者营地等功能点，以及串门的邻居家（修东西的人家、种花姐姐家），不显示按钮
- 楼梯、载具入口这类不该动的不会被搬空或拆除
- 关闭总开关（General.Enabled）后，下次启动游戏完全还原

## 四、安装与卸载

**前置**：Steam 正版《生存日志》（AppID 4164790）+ BepInEx 6（IL2CPP）注入链（套件基座）。
- 把 `SurvivalLog.ExploreLoot.dll` 放进 `<游戏目录>\BepInEx\plugins\`，重启游戏。

**卸载** = 删掉该 dll，存档不受影响。游戏更新后失效属正常，等适配新版即可；本 mod 不改任何游戏文件。

## 五、配置说明

配置文件：`BepInEx\config\com.local.survivallog.exploreloot.cfg`。总开关为重启级；也可以在「MOD 管理中心」的「野外一键拾取」页启停。用记事本可改。

「拾取内容」一节的前三项默认开启、「自动打开家具剧情」默认关闭，在「MOD 管理中心」的「野外一键拾取」页也能直接改，不用重启，下次点击生效。

| 节.键 | 默认 | 说明（人话） |
|---|---|---|
| General.Enabled | true | 总开关（关闭=不注入不执行；对已在档对局下次启动生效）。 |
| Debug.Verbose | false | 扫描与执行明细日志（排查问题用，平时保持关闭）。 |
| 拾取内容.上锁容器直接打开 | true | 开 = 上锁的箱子、柜子不用开锁器直接打开；关 = 正常消耗背包或后备箱里的开锁器（1 柜 1 个），不够时能开几个开几个并提示未开数。 |
| 拾取内容.需撬开的容器直接打开 | true | 开 = 需撬开的箱子、冰柜、货车等不用撬棍直接打开；关 = 背包或后备箱带 1 把撬棍即可全撬且不消耗，没带则跳过并提示未开数。 |
| 拾取内容.拆除可拆家具 | true | 开 = 带拆除类按钮的家具一并拆、材料直接进背包（带未完成任务事件或前置条件的自动保护不误拆）；关 = 家具全部保留。 |
| 拾取内容.自动打开家具剧情 | false | 默认关。开 = 串行自动弹放大镜剧情并在前置任务满足后自动处理任务容器与情报标记（有跳过/漏触发剧情风险；密码锁箱仍留手动）；关 = 不弹剧情、任务容器留给手动点。 |

## 六、English

**Explore Loot** — Adds a one-click "Loot All" button to the post-disaster exploration HUD that gathers every item lying on the ground or stored in containers across all loaded floors of the current site.

**Features**
- The button appears in the exploration HUD (at the top of the bottom-left icon column, above the bag button, same style as the official icon buttons; hover for a description) while you are inside any post-disaster exploration site
- Click, confirm, done in an instant: items go into the backpack first, overflow into the vehicle trunk (requires owning a vehicle), and whatever still does not fit stays where it is
- Covers every loaded floor of the site: click once on the ground floor and containers upstairs are emptied too
- Ground items and the contents of every container are collected without walking or opening anything; locked containers need no lockpick or crowbar and consume none
- Furniture with a demolish action is torn down as well; returned materials go straight into the backpack. Obstacles ("move away") and doors ("uninstall") are cleared regardless of carrying-capacity level or crowbar
- If a whole set of materials does not fit, that piece of furniture is left intact; free some space and click again to continue
- Furniture and scene props carrying a story (file piles, trucks, cash registers, notebooks, photo frames ... whatever shows a magnifier icon) opens its story window right after the pickup; closing one opens the next. Furniture whose story is still unread is left standing; click again after reading to demolish it
- A short toast reports "Picked N" plus demolition, leftover and story counts; the button can be used repeatedly

**Requirements / Install / Uninstall**
Survival Log (Steam AppID 4164790) + BepInEx 6 IL2CPP. Drop `SurvivalLog.ExploreLoot.dll` into `BepInEx\plugins\` and restart the game. Uninstall = delete the DLL; saves are not affected.

**Configuration**
Config file: `BepInEx\config\com.local.survivallog.exploreloot.cfg`. Master switch (takes effect on the next launch) and a verbose logging toggle. Four content switches, all on by default and editable in the Mod Center page or the config file (applied on the next click): open lockpick-locked containers without a lockpick, open crowbar-pried containers without a crowbar, demolish furniture, auto-open furniture stories. The confirmation text follows them.

**Credits**
By Night (Douyin 166660371). Free for personal use. Do NOT re-upload or redistribute anywhere without permission.
