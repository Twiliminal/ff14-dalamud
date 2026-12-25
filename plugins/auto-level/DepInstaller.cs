using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace AutoLevel;

// 依赖插件"一键装好"：把放在 devPlugins/<名字>/<版本>/ 里的插件自动登记到卫月并加载，
// 不用去 /xlsettings 手动加路径，也不用重启游戏。只处理下面白名单里的插件；
// 已经从官方/第三方仓库装过的（不管开没开）一律不碰。
internal sealed class DepInstaller : IDisposable {
    public sealed record Dep(string InternalName, string Display, string Why, bool Required);

    public static readonly Dep[] Deps = [
        new("vnavmesh", "vnavmesh", "寻路 · 采集跑图必需", true),
        new("GatherBuddyReborn", "GatherBuddy Reborn", "采集/钓鱼/制作的执行核心", true),
        new("AutoHook", "AutoHook", "钓鱼自动提竿", false),
        new("AllaganItemSearch", "Allagan Item Search", "自动找 NPC 买材料/鱼饵/装备", false),
        new("ICE", "ICE 宇宙探索", "宇宙探索任务自动化 · 练级最快", false),
        new("Artisan", "Artisan", "ICE 做制作任务时需要", false),
        new("Lifestream", "Lifestream", "空岛进出、城内以太之光传送", false),
    ];

    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private readonly IDalamudPluginInterface _pi;
    private readonly IPluginLog _log;
    private readonly CancellationTokenSource _lifetime = new();
    private int _busy;
    public string Status { get; private set; } = "";

    public DepInstaller(IDalamudPluginInterface pi, IPluginLog log) { _pi = pi; _log = log; }

    public void Dispose() {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    public bool IsLoaded(string internalName)
        => _pi.InstalledPlugins.Any(p => p.InternalName == internalName && p.IsLoaded);

    public bool IsInstalled(string internalName)
        => _pi.InstalledPlugins.Any(p => p.InternalName == internalName);

    private string? DevRoot() {
        try {
            // .../devPlugins/AutoLevel/<ver>/AutoLevel.dll → .../devPlugins
            return _pi.AssemblyLocation.Directory?.Parent?.Parent?.FullName;
        } catch { return null; }
    }

    // 找 devPlugins 里白名单插件的 dll（取版本号最大的那个文件夹）
    private string? FindBundled(string internalName) {
        var root = DevRoot();
        if (root == null) return null;
        var dir = new DirectoryInfo(Path.Combine(root, internalName));
        if (!dir.Exists) return null;
        var direct = Path.Combine(dir.FullName, internalName + ".dll");
        if (File.Exists(direct)) return direct;
        return dir.GetDirectories()
            .Select(d => (d, f: Path.Combine(d.FullName, internalName + ".dll")))
            .Where(x => File.Exists(x.f))
            .OrderByDescending(x => Version.TryParse(x.d.Name, out var v) ? v : new Version(0, 0))
            .Select(x => x.f).FirstOrDefault();
    }

    public bool HasBundled(string internalName) => FindBundled(internalName) != null;

    // 后台执行：登记 + 扫描 + 加载。返回立即，结果写在 Status 里。
    // enableDisabled：顺便把「装了但没启用」的也启用（只在用户点按钮时做；自动安装不动用户关掉的插件）
    public void InstallBundled(IEnumerable<string>? only = null, bool enableDisabled = false) {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        var token = _lifetime.Token;
        var names = (only ?? Deps.Select(d => d.InternalName)).ToList();
        Task.Run(async () => {
            try { Status = await Run(names, enableDisabled, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { Status = "装插件出错：" + (ex.InnerException?.Message ?? ex.Message); _log.Error($"[Deps] {ex}"); }
            finally { Volatile.Write(ref _busy, 0); }
        });
    }

    public bool Busy => Volatile.Read(ref _busy) == 1;

    private async Task<string> Run(List<string> names, bool enableDisabled, CancellationToken token) {
        token.ThrowIfCancellationRequested();
        var dal = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "Dalamud");
        object Svc(string type) {
            var t = dal.GetType(type, true)!;
            var svc = dal.GetType("Dalamud.Service`1", true)!.MakeGenericType(t);
            return svc.GetMethod("Get", All)!.Invoke(null, null)!;
        }
        var pm = Svc("Dalamud.Plugin.Internal.PluginManager");
        // ScanDevPluginsAsync 会以 doNotLoad 登记所有开发插件，抢先扫描会让正常启动因重复路径跳过 BossMod 等。
        Status = "等待卫月完成插件加载…";
        if (!await DependencyStartup.WaitAsync(pm, token)) {
            _log.Warning("[Deps] 安全模式或无法确认卫月启动状态，已跳过依赖扫描");
            return "未扫描依赖，请检查卫月启动状态";
        }
        token.ThrowIfCancellationRequested();
        var todo = names.Where(n => !IsInstalled(n)).Select(n => (n, dll: FindBundled(n))).Where(x => x.dll != null).ToList();
        _log.Info($"[Deps] 卫月已完成启动，待登记依赖 {todo.Count} 个");
        var cfg = Svc("Dalamud.Configuration.Internal.DalamudConfiguration");
        var locs = (IList)cfg.GetType().GetProperty("DevPluginLoadLocations", All)!.GetValue(cfg)!;
        var settings = (IDictionary)cfg.GetType().GetProperty("DevPluginSettings", All)!.GetValue(cfg)!;
        var locType = dal.GetType("Dalamud.Configuration.DevPluginLocationSettings", true)!;
        var setType = dal.GetType("Dalamud.Configuration.Internal.DevPluginSettings", true)!;

        // 让卫月下次启动也自动加载（默认配置档里设为启用）
        async Task Want(object plugin, string name) {
            try {
                var pmType = dal.GetType("Dalamud.Plugin.Internal.Profiles.ProfileManager", true)!;
                var prof = dal.GetType("Dalamud.Service`1", true)!.MakeGenericType(pmType).GetMethod("Get", All)!.Invoke(null, null)!;
                var def = pmType.GetProperty("DefaultProfile", All)!.GetValue(prof)!;
                var id = (Guid)plugin.GetType().GetProperty("EffectiveWorkingPluginId", All)!.GetValue(plugin)!;
                var wants = def.GetType().GetMethod("WantsPlugin", All)!.Invoke(def, [id]) as bool?;
                if (wants == true) return;
                var add = def.GetType().GetMethods(All).First(m => m.Name == "AddOrUpdateAsync" && m.GetParameters().Length == 4);
                await (Task)add.Invoke(def, [id, name, true, false])!;
                _log.Info($"[Deps] {name} set to load on start");
            } catch (Exception ex) { _log.Warning($"[Deps] profile {name}: {ex.Message}"); }
        }

        // 已经由我们装好的（devPlugins 里附带的）：补一下"开机加载"
        var root = DevRoot() ?? "";
        var already = ((IEnumerable)pm.GetType().GetProperty("InstalledPlugins", All)!.GetValue(pm)!).Cast<object>().ToList();
        foreach (var n in names) {
            var p0 = already.FirstOrDefault(x => x.GetType().GetProperty("InternalName", All)?.GetValue(x) as string == n);
            if (p0 == null || p0.GetType().GetProperty("IsDev", All)?.GetValue(p0) is not true) continue;
            var file = (p0.GetType().GetProperty("DllFile", All)?.GetValue(p0) as FileInfo)?.FullName ?? "";
            if (root.Length > 0 && file.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                && p0.GetType().GetProperty("IsLoaded", All)?.GetValue(p0) is true)
                await Want(p0, n);
        }
        var reason0 = Enum.Parse(dal.GetType("Dalamud.Plugin.PluginLoadReason", true)!, "Installer");
        var enabled = new List<string>();
        var enableBad = new List<string>();
        if (enableDisabled) {
            foreach (var n in names) {
                var p0 = already.FirstOrDefault(x => x.GetType().GetProperty("InternalName", All)?.GetValue(x) as string == n);
                if (p0 == null || p0.GetType().GetProperty("IsLoaded", All)?.GetValue(p0) is true) continue;
                try {
                    var load = p0.GetType().GetMethods(All).First(m => m.Name == "LoadAsync" && m.GetParameters().Length == 3);
                    await (Task)load.Invoke(p0, [reason0, false, CancellationToken.None])!;
                    await Want(p0, n);
                    enabled.Add(n);
                    _log.Info($"[Deps] enabled {n}");
                } catch (Exception ex) {
                    var msg = ex.InnerException?.Message ?? ex.Message;
                    enableBad.Add($"{n}：{msg}");
                    _log.Error($"[Deps] enable {n}: {ex}");
                }
            }
        }
        var enabledText = (enabled.Count > 0 ? "已启用：" + string.Join("、", enabled) : "")
                        + (enableBad.Count > 0 ? "  启用失败（去 /xlplugins 手动打开）：" + string.Join("、", enableBad) : "");
        if (todo.Count == 0) return enabledText.Length > 0 ? enabledText : "依赖插件都已就绪";

        token.ThrowIfCancellationRequested();
        foreach (var (name, dll) in todo) {
            var full = Path.GetFullPath(dll!);
            var exists = locs.Cast<object>().Any(l =>
                string.Equals(locType.GetProperty("Path")!.GetValue(l) as string, full, StringComparison.OrdinalIgnoreCase));
            if (!exists) {
                var loc = Activator.CreateInstance(locType)!;
                locType.GetProperty("Path")!.SetValue(loc, full);
                locType.GetProperty("IsEnabled")!.SetValue(loc, true);
                locType.GetProperty("Nickname")!.SetValue(loc, name);
                locs.Add(loc);
            }
            object? st = settings.Contains(full) ? settings[full] : null;
            if (st == null) { st = Activator.CreateInstance(setType)!; settings[full] = st; }
            setType.GetProperty("StartOnBoot")!.SetValue(st, true);
            _log.Info($"[Deps] registered {name}: {full}");
        }
        cfg.GetType().GetMethod("QueueSave", All, Type.EmptyTypes)!.Invoke(cfg, null);

        await (Task)pm.GetType().GetMethod("ScanDevPluginsAsync", All)!.Invoke(pm, null)!;

        var reason = Enum.Parse(dal.GetType("Dalamud.Plugin.PluginLoadReason", true)!, "Installer");
        var installed = ((IEnumerable)pm.GetType().GetProperty("InstalledPlugins", All)!.GetValue(pm)!).Cast<object>().ToList();
        var ok = new List<string>();
        var bad = new List<string>();
        foreach (var (name, _) in todo) {
            token.ThrowIfCancellationRequested();
            var p = installed.FirstOrDefault(x => x.GetType().GetProperty("InternalName", All)?.GetValue(x) as string == name);
            if (p == null) { bad.Add(name + " 扫描不到"); continue; }
            if ((bool)p.GetType().GetProperty("IsLoaded", All)!.GetValue(p)!) { await Want(p, name); ok.Add(name); continue; }
            try {
                var load = p.GetType().GetMethods(All).First(m => m.Name == "LoadAsync" && m.GetParameters().Length == 3);
                await (Task)load.Invoke(p, [reason, false, CancellationToken.None])!;
                await Want(p, name);
                ok.Add(name);
                _log.Info($"[Deps] loaded {name}");
            } catch (Exception ex) {
                bad.Add($"{name}：" + (ex.InnerException?.Message ?? ex.Message));
                _log.Error($"[Deps] load {name}: {ex}");
            }
        }
        return (enabledText.Length > 0 ? enabledText + "  " : "")
             + (ok.Count > 0 ? "已装好并加载：" + string.Join("、", ok) : "")
             + (bad.Count > 0 ? "  失败：" + string.Join("、", bad) : "");
    }
}
