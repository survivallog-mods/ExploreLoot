using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using SurvivalLog.ModShared;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SurvivalLog.ExploreLoot;

[BepInPlugin(Guid, Name, Version)]
public sealed class ExploreLootPlugin : BasePlugin
{
    public const string Guid = "com.local.survivallog.exploreloot";
    public const string Name = "ExploreLoot";
    public const string Version = "1.0.2";

    internal static new ManualLogSource Log;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<bool> Verbose;
    internal static ConfigEntry<bool> OpenLocked;
    internal static ConfigEntry<bool> OpenPried;
    internal static ConfigEntry<bool> DemolishFurniture;
    internal static ConfigEntry<bool> AutoStory;

    public override void Load()
    {
        Log = base.Log;
        Enabled = Config.Bind("General", "Enabled", true, "野外一键拾取总开关（关闭=不注入不执行；对已在档对局下次启动生效）。");
        Verbose = Config.Bind("Debug", "Verbose", false, "扫描与执行明细日志。");
        OpenLocked = Config.Bind("拾取内容", "上锁容器直接打开", true, "上锁的箱子、柜子不用开锁器直接打开，不消耗开锁器。关闭 = 正常消耗背包或后备箱里的开锁器（1 个加锁柜子消耗 1 个），不够时能开几个开几个并提示未开数量。");
        OpenPried = Config.Bind("拾取内容", "需撬开的容器直接打开", true, "要用撬棍撬开的箱子、冰柜、货车等不用撬棍直接打开。关闭 = 背包或后备箱有 1 把撬棍即可全部撬开（撬棍不消耗、可永久使用），没带撬棍则原样留着并提示。");
        DemolishFurniture = Config.Bind("拾取内容", "拆除可拆家具", true, "带「拆除 / 拆卸 / 搬走 / 回收」按钮的家具一并拆掉，材料直接进背包。书本、零食堆这类取空即消失的不受影响。");
        AutoStory = Config.Bind("拾取内容", "自动打开家具剧情", false, "头顶有放大镜图标的家具与带任务标记的容器，拾取后按顺序自动弹出剧情，并在前置任务已满足时自动处理对应任务容器与情报标记（有关联事件弹窗时会等上一个处理完再弹下一段；密码锁机关仍留手动）。默认关闭；开启存在跳过或无法触发部分剧情的风险，请按需开启。关闭时放大镜剧情与带任务标记的容器均原样留给手动点击。");

        if (Enabled.Value)
        {
            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<ElRunner>())
                ClassInjector.RegisterTypeInIl2Cpp<ElRunner>();
            var go = new GameObject("ExploreLoot.Runner");
            Object.DontDestroyOnLoad(go);
            ElRunner.Init(go.AddComponent<ElRunner>());
            Injector.Install();
        }
        Log.LogInfo("[ElLoot] loaded（Enabled=" + Enabled.Value + "）");
        WelcomeTip.Install(Log);
    }
}

internal sealed class ElRunner : MonoBehaviour
{
    public ElRunner(IntPtr ptr) : base(ptr) { }
    public ElRunner() { }

    private static ElRunner _instance;

    internal static void Init(ElRunner runner)
    {
        _instance = runner;
        if (runner != null) runner.enabled = false;
    }

    internal static void Wake()
    {
        try
        {
            if (_instance != null) _instance.enabled = true;
        }
        catch { }
    }

    private void Update()
    {
        enabled = false;
        Injector.FlushSync();
        LootEngine.Pump();
        LootStories.Pump();
    }
}
