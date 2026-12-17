using System.Diagnostics;
using System.Text.Json;
using XIVLauncher.Common.Game;

namespace MacV3Compatibility;

public static class VersionCheck
{
    public const string Endpoint = "https://v3launcher.jijiagames.com/v3launcher/build/ver2data/100001900/8847/-1/ver2.dat";

    public static Task<Launcher.LoginResult> Check(DirectoryInfo gamePath, bool forceBaseVersion)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("XIVLauncherCN-Mac-V3Compat/2.0");
            var json = client.GetStringAsync(Endpoint).GetAwaiter().GetResult();
            if (EnsureVersion(json, gamePath, forceBaseVersion, ResourceDirectory()))
            {
                // Re-check the public server metadata after installation. Never bypass the game gate.
                json = client.GetStringAsync(Endpoint).GetAwaiter().GetResult();
            }
            Validate(json, gamePath, forceBaseVersion);
            var logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".xlcore_cn", "logs");
            Directory.CreateDirectory(logs);
            File.AppendAllText(Path.Combine(logs, "mac-v3-compat.log"), DateTimeOffset.Now.ToString("O") + " official V3 game version verified; normal login may proceed\n");
            return Task.FromResult(new Launcher.LoginResult { State = Launcher.LoginState.Ok, PendingPatches = null!, OauthLogin = null! });
        }
        catch (Exception ex) { return Task.FromException<Launcher.LoginResult>(ex); }
    }

    private static string ResourceDirectory()
    {
        return Path.GetDirectoryName(Environment.ProcessPath ?? throw new InvalidOperationException("无法定位启动器宿主程序。"))
            ?? throw new InvalidOperationException("无法定位启动器资源目录。");
    }

    // Kept separate so the update transition is testable without contacting login/account services.
    public static bool EnsureVersion(string json, DirectoryInfo gamePath, bool forceBaseVersion, string resources)
    {
        if (forceBaseVersion) throw new InvalidOperationException("Mac V3 更新器暂不支持强制完整重装。请保留现有客户端并使用差分更新。");
        var target = TargetVersion(json);
        var local = File.ReadAllText(Path.Combine(gamePath.FullName, "game", "ffxivgame.ver")).Trim();
        if (local == target) return false;
        RunUpdater(gamePath, resources);
        Validate(json, gamePath, false);
        return true;
    }

    private static void RunUpdater(DirectoryInfo gamePath, string resources)
    {
        var folder = Path.Combine(resources, "MacV3Updater");
        var script = Path.Combine(folder, "v3_update.py");
        var decoder = Path.Combine(folder, "mac-vcdiff-cow");
        if (!File.Exists(script) || !File.Exists(decoder)) throw new FileNotFoundException("缺少 Mac V3 更新器组件，请恢复完整启动器修复包。");
        if (!File.Exists("/usr/bin/python3")) throw new FileNotFoundException("Mac V3 更新器需要系统 Python 3（Xcode Command Line Tools）。");
        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".xlcore_cn", "patches-v3");
        var start = new ProcessStartInfo("/usr/bin/python3") { UseShellExecute = false };
        start.ArgumentList.Add(script); start.ArgumentList.Add("update");
        start.ArgumentList.Add("--game-root"); start.ArgumentList.Add(gamePath.FullName);
        start.ArgumentList.Add("--work-root"); start.ArgumentList.Add(cache);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动 Mac V3 更新器。");
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("V3 客户端更新未完成，已停止登录。请查看 " + Path.Combine(cache, "latest-update.json") + " 及启动器日志。");
    }

    public static void Validate(string json, DirectoryInfo gamePath, bool forceBaseVersion)
    {
        if (forceBaseVersion) throw new InvalidOperationException("Mac V3 更新器暂不支持强制完整重装。");
        var local = File.ReadAllText(Path.Combine(gamePath.FullName, "game", "ffxivgame.ver")).Trim();
        var target = TargetVersion(json);
        if (local != target) throw new InvalidOperationException($"游戏版本尚未完成更新：本机 {local}，官方 {target}。已停止登录。");
    }

    private static string TargetVersion(string json)
    {
        using var document = JsonDocument.Parse(json);
        string? targetData = null;
        foreach (var area in document.RootElement.GetProperty("areas").EnumerateArray())
        {
            if (area.GetProperty("id").GetString() != "0") continue;
            if (targetData != null) throw new InvalidDataException("V3 接口返回重复的正式服版本。");
            targetData = area.GetProperty("must").GetString();
        }
        if (string.IsNullOrWhiteSpace(targetData)) throw new InvalidDataException("V3 接口没有正式服目标版本。");
        string? version = null;
        foreach (var package in document.RootElement.GetProperty("packages").EnumerateArray())
        {
            if (package.GetProperty("to").GetString() != targetData) continue;
            var candidate = package.GetProperty("versionView").GetString()?.Split('_')[0];
            if (string.IsNullOrEmpty(candidate) || !System.Text.RegularExpressions.Regex.IsMatch(candidate, @"^\d{4}\.\d{2}\.\d{2}\.\d{4}\.\d{4}$")) throw new InvalidDataException("无法识别 V3 目标游戏版本。");
            if (version != null && version != candidate) throw new InvalidDataException("V3 目标版本信息冲突。");
            version = candidate;
        }
        return version ?? throw new InvalidDataException("V3 接口没有提供目标游戏版本。");
    }
}
