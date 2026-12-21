using System;
using System.IO;
using System.Reflection;
using BepInEx;

namespace SurvivalLog.ExploreLoot;

internal static class InjectorSupport
{
    private const string ResourceName = "SurvivalLog.ExploreLoot.page.js";
    private const string TraceFile = "ExploreLoot_trace.txt";
    private static bool _pageJsWarned;
    private static string _lastTrace = "";

    internal static string LoadPageJs()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
            if (stream == null)
            {
                if (!_pageJsWarned)
                {
                    _pageJsWarned = true;
                    ExploreLootPlugin.Log.LogWarning("[ElLoot] 内嵌资源 " + ResourceName + " 缺失；实际资源: " +
                        string.Join(", ", Assembly.GetExecutingAssembly().GetManifestResourceNames()));
                }
                return null;
            }
            using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
            return "\"" + JsEscape(reader.ReadToEnd()) + "\"";
        }
        catch (Exception e)
        {
            if (!_pageJsWarned) { _pageJsWarned = true; ExploreLootPlugin.Log.LogWarning("[ElLoot] 读取 page.js 失败: " + e.Message); }
            return null;
        }
    }

    internal static string JsEscape(string s)
    {
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
    }

    internal static void Trace(string line)
    {
        try
        {
            if (line == _lastTrace) return;
            _lastTrace = line;
            File.AppendAllText(Path.Combine(Paths.BepInExRootPath, TraceFile), "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line + "\n");
        }
        catch { }
    }
}
