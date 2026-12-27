"""Run without starting XIVLauncher, Wine or the game."""
from pathlib import Path
import os
import subprocess
import tempfile
import unittest

SCRIPT = Path(__file__).with_name("script").resolve()


class OutputGuard(unittest.TestCase):
    def test_slow_console(self):
        with tempfile.TemporaryDirectory() as d:
            root = Path(d)
            core = root / "XIVLauncher.Core"
            # The child inherits the same output descriptors as a Wine service.
            core.write_text("""#!/bin/sh
set -e
/bin/sh -ec 'dd if=/dev/zero bs=65536 count=128; dd if=/dev/zero bs=65536 count=128 >&2'
printf 'ok' > launcher.log
exit "$MOCK_EXIT"
""")
            core.chmod(0o755)
            for result in (0, 7):
                with self.subTest(result=result):
                    log = root / "launcher.log"
                    log.unlink(missing_ok=True)
                    with subprocess.Popen(["/bin/sh", SCRIPT], cwd=root, stdout=subprocess.PIPE,
                                          stderr=subprocess.STDOUT, env={**os.environ, "MOCK_EXIT": str(result)},
                                          start_new_session=True) as p:
                        try:
                            # Intentionally never drain the console before exit.
                            self.assertEqual(p.wait(timeout=5), result)
                        except subprocess.TimeoutExpired:
                            os.killpg(p.pid, 15)
                            raise
                        text = p.stdout.read()
                    self.assertEqual(log.read_text(), "ok")
                    self.assertLess(len(text), 200)
                    if result == 0:
                        self.assertEqual(text, b"")
                    else:
                        self.assertIn(b"launcher.log", text)
                        self.assertIn(b"7", text)


if __name__ == "__main__":
    unittest.main()
