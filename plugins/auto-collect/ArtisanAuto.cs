using Dalamud.Plugin.Services;
using System;
using System.Linq;
using System.Reflection;

namespace AutoCollect;

// Artisan 的「自动技能模式」(Configuration.AutoMode)：关着时 Artisan 只提示下一个技能、不自己按，
// 宇宙探索/制作练级就会停在制作界面。开练前替用户打开。
internal static class ArtisanAuto {
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

    // 返回：null = Artisan 没加载 / 找不到配置；true = 已经是开的或刚打开；false = 打开失败
    public static bool? EnsureOn(IPluginLog log) {
        try {
            var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "Artisan");
            var cfgType = asm?.GetType("Artisan.Configuration");
            if (asm == null || cfgType == null) return null;
            object? cfg = null;
            foreach (var t in asm.GetTypes()) {
                foreach (var f in t.GetFields(All))
                    if (f.FieldType == cfgType && !t.ContainsGenericParameters) { cfg = f.GetValue(null); if (cfg != null) break; }
                if (cfg != null) break;
                foreach (var p in t.GetProperties(All))
                    if (p.PropertyType == cfgType && p.GetIndexParameters().Length == 0 && !t.ContainsGenericParameters) {
                        try { cfg = p.GetValue(null); } catch { }
                        if (cfg != null) break;
                    }
                if (cfg != null) break;
            }
            if (cfg == null) return null;
            var prop = cfgType.GetProperty("AutoMode", BindingFlags.Public | BindingFlags.Instance);
            if (prop == null) return null;
            if (prop.GetValue(cfg) is true) return true;
            prop.SetValue(cfg, true);
            cfgType.GetMethod("Save", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes)?.Invoke(cfg, null);
            log.Info("[Artisan] 自动技能模式已打开");
            return true;
        } catch (Exception ex) {
            log.Warning($"[Artisan] 打开自动技能模式失败：{ex.InnerException?.Message ?? ex.Message}");
            return false;
        }
    }
}
