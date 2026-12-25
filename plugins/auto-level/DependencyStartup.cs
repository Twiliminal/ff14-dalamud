using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace AutoLevel;

internal static class DependencyStartup {
    // 本机卫月在进入角色后才分批加载插件。只认加载完成信号，不能用登录状态或固定延时替代。
    internal static async Task<bool> WaitAsync(object manager, CancellationToken token) {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var ready = manager.GetType().GetProperty("PluginsReady", flags);
        var safe = manager.GetType().GetProperty("SafeMode", flags);
        if (ready?.PropertyType != typeof(bool) || safe?.PropertyType != typeof(bool)) return false;

        while (true) {
            token.ThrowIfCancellationRequested();
            if (safe.GetValue(manager) is not false) return false;
            if (ready.GetValue(manager) is true) return true;
            await Task.Delay(500, token).ConfigureAwait(false);
        }
    }
}
