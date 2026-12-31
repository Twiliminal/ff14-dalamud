# Mac Wine 1.0.0

仅针对国服 XIVLauncherCN 的 x86_64 Wine 10.0 指定构建。两次间隔采样均显示线程停在 `NtFlushProcessWriteBuffers → thread_get_register_pointer_values → thread_get_state` 时可考虑此补丁。导航进度文字本身不能判断原因。

[Wine 原实现](https://github.com/marzent/winecx/blob/64615fefcac818b48085b9a62b9caa33e22964b7/dlls/ntdll/unix/virtual.c#L6925-L6963) 逐线程读取寄存器。补丁借鉴 [.NET 的 Unix 备用方案](https://github.com/dotnet/runtime/blob/v8.0.0/src/coreclr/pal/src/thread/process.cpp#L2438-L2500)，串行修改一块常驻私有内存，收回写权限以触发跨核地址转换缓存失效。分配、锁页或切换权限失败会返回错误，首次失败写入 Wine 错误日志。改动影响使用该 Wine 的进程。导航算法、卫月和插件开关保持原样。

## 构建和测试

需要 Xcode 命令行工具、Bison 3、Rosetta、Python 3 和 .NET 10 SDK。使用 [winecx](https://github.com/marzent/winecx) 提交 `64615fefcac818b48085b9a62b9caa33e22964b7`。在本目录运行，`SRC` 指向该提交的本地源码绝对路径。仅编译 Unix 侧动态库，配置里的 `ac_cv_mabi_ms` 仅用于这个目标，不要用该构建目录编译 Windows 模块。

~~~bash
set -eu
work=$(mktemp -d)
wine="$HOME/.xlcore_cn/compatibilitytool/beta/wine"
mkdir "$work/build"
(
  cd "$work/build"
  export CC='clang -arch x86_64' CXX='clang++ -arch x86_64'
  export CFLAGS='-O2 -mmacosx-version-min=13.5' LDFLAGS='-mmacosx-version-min=13.5'
  export ac_cv_mabi_ms=yes
  "$SRC/configure" --build=x86_64-apple-darwin --host=x86_64-apple-darwin \
    --enable-win64 --without-mingw --disable-tests --without-x --without-freetype \
    --without-gstreamer --without-cups --without-pcap --without-vulkan --without-wayland \
    --without-sane --without-pulse --without-dbus --without-alsa --without-capi \
    --without-gphoto --without-gnutls --without-oss --without-udev --without-usb
)
python3 build.py --src "$SRC" --build "$work/build" --wine "$wine" --out "$work/result"
bash verify.sh "$wine" "$work/result/ntdll.so" "$HOME/.xlcore_cn/runtime"
~~~

构建时核对源码、原文件、导出和依赖，输出本地签名的候选文件。验证使用 APFS 副本和独立 Wine 前缀。成功时可见两行 OK。新建纯 64 位前缀时可能有 `syswow64/rundll32.exe` 提示。测试覆盖并发调用、GC 和读写顺序，不能替代真实战斗和长时间切图。

## 部署与回滚

确认 FF14 和使用同一 Wine 的程序已结束。以下命令接续上面的构建环境。

~~~bash
lib="$wine/lib/wine/x86_64-unix/ntdll.so"
backup="$HOME/.xlcore_cn/backups/wine-barrier-$(date +%Y%m%d-%H%M%S)"
test "$(shasum -a 256 "$lib" | cut -d' ' -f1)" = fb7a96a4b8867f300a0fc1a0b4158fbdc3eb6bf1aca26dafb324aa370a3392e8
mkdir -p "$backup"
cp -p "$lib" "$backup/ntdll.so"
cmp "$lib" "$backup/ntdll.so"
tmp=$(mktemp "$lib.XXXXXX")
cp "$work/result/ntdll.so" "$tmp"
chmod 755 "$tmp"
codesign --verify --strict "$tmp"
mv -f "$tmp" "$lib"
~~~

回滚时先核对当前文件仍是这次部署的版本，退出使用该 Wine 的程序，将备份拷到同目录的临时文件，核对原始指纹和签名后替换。登录器更新 Wine 后请重新检查版本，避免覆盖新版。

从编译终端打开登录器时用 [open-clean.sh](../../launcher/open-clean.sh)。先关闭仍在运行的旧登录器。Mac 的 `DOTNET_ROOT` 会让卫月误入本机 SDK 查找 Windows 的 `hostfxr.dll`，引发登录器内部错误。脚本只隔离本次启动环境。
