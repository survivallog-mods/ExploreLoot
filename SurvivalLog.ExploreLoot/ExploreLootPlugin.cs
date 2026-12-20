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
    public const string Version = "1.0.0";

    internal static new ManualLogSource Log;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<bool> Verbose;

    public override void Load()
    {
        Log = base.Log;
        Enabled = Config.Bind("General", "Enabled", true, "野外一键拾取总开关（关闭=不注入不执行；对已在档对局下次启动生效）。");
        Verbose = Config.Bind("Debug", "Verbose", false, "扫描与执行明细日志。");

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
    }
}
