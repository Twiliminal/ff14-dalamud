#!/usr/bin/env python3
"""Build a standalone candidate from the configured, matching ff-wine tree."""
import argparse
import hashlib
from pathlib import Path
import shlex
import subprocess

REVISION = '64615fefcac818b48085b9a62b9caa33e22964b7'
VIRTUAL = 'b711ab1fcaa4cbe68261a8d1f06a0bc2a1425556122ba71aa0120df55924c1bf'
VENDOR = 'fb7a96a4b8867f300a0fc1a0b4158fbdc3eb6bf1aca26dafb324aa370a3392e8'
LIB = 'lib/wine/x86_64-unix/ntdll.so'
OBJ = 'dlls/ntdll/unix/virtual.o'
TARGET = 'dlls/ntdll/ntdll.so'


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def run(*args, cwd=None):
    return subprocess.check_output(args, cwd=cwd, text=True).strip()


def require(condition, msg):
    if not condition:
        raise SystemExit(msg)


def flags(plan, target):
    matches = [args for args in plan if '-o' in args and args[args.index('-o') + 1] == target]
    require(len(matches) == 1, f'无法确定 {target} 的构建命令')
    args = matches[0]
    require(Path(args[0]).name == 'clang' and 'x86_64' in args, '仅支持 macOS x86_64 clang')
    return args


def exports(path):
    return set(run('nm', '-gUj', path).splitlines())


def dependencies(path):
    return [row.split(' (compatibility')[0].strip() for row in run('otool', '-L', path).splitlines()[1:]]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ['src', 'build', 'wine', 'out']:
        parser.add_argument('--' + key, type=lambda v: Path(v).resolve(), required=True)
    args = parser.parse_args()
    src, build, out = args.src, args.build, args.out
    original = args.wine / LIB
    virtual = src / 'dlls/ntdll/unix/virtual.c'
    require(digest(original) == VENDOR, 'Wine 原文件版本不匹配')
    require(run('git', 'rev-parse', 'HEAD', cwd=src) == REVISION, 'Wine 源码版本不匹配')
    require(not run('git', 'status', '--porcelain', '--', 'dlls/ntdll', 'include', cwd=src),
            '请先检查 ntdll 或头文件的本地修改')
    require(digest(virtual) == VIRTUAL, 'virtual.c 不匹配')
    source = virtual.read_text()
    start = source.index('static kern_return_t (*p_thread_get_register_pointer_values)')
    end = source.index('#elif defined(__linux__) && defined(__NR_membarrier)', start)
    require(source[:start].rstrip().endswith('#ifdef __APPLE__'), '未识别 Apple 分支')
    out.mkdir(parents=True, exist_ok=False)
    patched = out / 'virtual.c'
    patched.write_text(source[:start] + Path(__file__).with_name('barrier.c').read_text() + '\n' + source[end:])

    # Reuse the original build flags and objects, leave the baseline intact.
    src_dir = next((s.partition('=')[2].strip() for s in (build / 'Makefile').read_text().splitlines()
                    if s.startswith('srcdir = ')), '')
    require(src_dir and (build / src_dir).resolve() == src, '构建目录不对应指定源码')
    relative = src_dir.rstrip('/') + '/dlls/ntdll/unix/virtual.c'
    subprocess.run(['make', '-j4', TARGET], cwd=build, check=True)
    dry = run('make', '-n', '-W', relative, TARGET, cwd=build)
    plan = [shlex.split(line) for line in dry.replace('\\\n', ' ').splitlines() if line.startswith('clang ')]
    compile_cmd = flags(plan, OBJ)
    link_cmd = flags(plan, TARGET)
    require(relative in compile_cmd and OBJ in link_cmd, '源码或目标文件路径不匹配')
    compile_cmd[compile_cmd.index(OBJ)] = str(out / 'virtual.o')
    compile_cmd[compile_cmd.index(relative)] = str(patched)
    compile_cmd.append('-I' + str(virtual.parent))
    result = out / 'ntdll.so'
    link_cmd[link_cmd.index(TARGET)] = str(result)
    link_cmd[link_cmd.index(OBJ)] = str(out / 'virtual.o')
    link_cmd[link_cmd.index('-install_name') + 1] = 'ntdll.so'
    for cmd in (compile_cmd, link_cmd):
        subprocess.run(cmd, cwd=build, check=True)
    require(exports(original) == exports(result), '导出符号不匹配')
    require(dependencies(original) == dependencies(result), '动态库依赖不匹配')
    require('thread_get_register_pointer_values' not in run('strings', result), '仍包含原遍历路径')
    run('codesign', '--force', '--sign', '-', '--identifier', 'ntdll', result)
    run('codesign', '--verify', '--strict', result)
    print(f'OK  {len(exports(result))} exports  {digest(result)}  {result}')


if __name__ == '__main__':
    main()
