"""Self-contained native decoder fixtures; no game, account, network or xdelta CLI."""
import argparse
import hashlib
import json
import platform
import subprocess
import tempfile
from pathlib import Path


def integer(value):
    out = bytearray([value & 127])
    value >>= 7
    while value:
        out.insert(0, 128 | (value & 127))
        value >>= 7
    return bytes(out)


def delta(target, source_size=0, copy_offset=None, copy_size=0, source_position=0):
    if copy_offset is None:
        data, instructions, addresses = target, b'\x01' + integer(len(target)), b''
        window = b'\0'
    else:
        data = target[copy_size:]
        instructions = b'\x13' + integer(copy_size)
        if data:
            instructions += b'\x01' + integer(len(data))
        addresses = integer(copy_offset)
        window = b'\x01' + integer(source_size) + integer(source_position)
    encoding = (integer(len(target)) + b'\0' + integer(len(data))
                + integer(len(instructions)) + integer(len(addresses))
                + data + instructions + addresses)
    return b'\xd6\xc3\xc4\0\0' + window + integer(len(encoding)) + encoding


def run(helper, architectures):
    reports = []
    with tempfile.TemporaryDirectory(prefix='v3-portable-native-') as temporary:
        root = Path(temporary)
        for name in ['tiny_literal', 'source_offset_above_4GiB']:
            source, patch = root / (name + '.old'), root / (name + '.delta')
            offset = None
            if name == 'tiny_literal':
                original = b'Original text.\n'
                source.write_bytes(original)
                target = b'Portable V3 decoder: arm64 and x86_64.\n'
                patch.write_bytes(delta(target))
            else:
                offset = (1 << 32) + 0x2040
                payload = bytes(range(96)) + b'copy beyond 32-bit source offset'
                with source.open('wb') as stream:
                    stream.write(b'unchanged-prefix')
                    stream.seek(offset)
                    stream.write(payload)
                    stream.truncate(offset + len(payload) + 4096)
                target = payload + b' + literal tail\n'
                # A VCDIFF source segment has a 32-bit length and a 64-bit
                # position. Place the small segment beyond 4 GiB in the source.
                patch.write_bytes(delta(target, len(payload), 0, len(payload), offset))
            before_size = source.stat().st_size
            before_prefix = source.open('rb').read(64)
            for architecture in architectures:
                output = root / (name + '-' + architecture + '.new')
                result = subprocess.run(['/usr/bin/arch', '-' + architecture, str(helper),
                                         str(source), str(patch), str(output), str(len(target))],
                                        capture_output=True, text=True)
                if result.returncode:
                    raise RuntimeError(name + '/' + architecture + ': ' + result.stderr)
                assert output.read_bytes() == target
                assert source.stat().st_size == before_size
                with source.open('rb') as stream:
                    assert stream.read(64) == before_prefix
                    if offset is not None:
                        stream.seek(offset)
                        assert stream.read(len(payload)) == payload
                statistics = json.loads(result.stdout)
                assert statistics['decoded_bytes'] == len(target)
                assert statistics['apfs_clone'] is True
                reports.append({'fixture': name, 'executed_architecture': architecture,
                                'source_size': before_size, 'copy_source_offset': offset,
                                'output_sha256': hashlib.sha256(target).hexdigest(),
                                'output_matches': True, 'source_unchanged': True,
                                'statistics': statistics})
    return {'result': 'PASS', 'fixtures_executed': len(reports),
            'game_or_account_files_accessed': False, 'network_used': False,
            'reports': reports}


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('helper', type=Path)
    parser.add_argument('--architectures', nargs='+', default=[platform.machine()],
                        choices=['arm64', 'x86_64'])
    args = parser.parse_args()
    print(json.dumps(run(args.helper.resolve(), args.architectures), indent=2))
