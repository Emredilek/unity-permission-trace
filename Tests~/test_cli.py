"""Offline integration tests. Fixtures are synthetic and contain no game content."""
import io
import json
import os
from pathlib import Path
import struct
import subprocess
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]
NAME = "unity-permission-trace"
BIN = os.environ.get("SCAN_DLL")


def wire(field, data):
    def number(value):
        return bytes([value]) if value < 128 else bytes([128 | (value & 127)]) + number(value >> 7)
    if isinstance(data, int):
        return number(field * 8) + number(data)
    if isinstance(data, str):
        data = data.encode()
    return number(field * 8 + 2) + number(len(data)) + data


class Integration(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if BIN:
            cls.dll = Path(BIN)
            return
        build = tempfile.TemporaryDirectory()
        cls.addClassCleanup(build.cleanup)
        subprocess.run(["dotnet", "build", ROOT / "Tools~/Scan.csproj", "-v:q",
                        "--artifacts-path", build.name, "-p:UseSharedCompilation=false"], check=True)
        cls.dll = Path(build.name) / "bin/Scan/debug" / (NAME + ".dll")

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.calls = 0

    def call(self, *args, code=0):
        self.calls += 1
        output = self.root / f"report{self.calls}.json"
        cmd = ["dotnet", self.dll, *args, "--json", output]
        res = subprocess.run(cmd, cwd=self.root, capture_output=True, encoding="utf8")
        self.assertEqual(res.returncode, code, res.stderr + res.stdout[:700])
        return json.loads(output.read_text(encoding="utf8")) if code != 2 else res.stderr

    def write(self, name, content):
        path = self.root / name
        path.write_bytes(content if isinstance(content, bytes) else content.encode("utf8"))
        return path

    def test_missing_input(self):
        self.call("--input", "missing", code=2)

    def test_unknown_option(self):
        self.call("--mystery", "abc", code=2)

    def xml(self, *ids, app="org.test.game", version=1, max_api=""):
        attrs = f' android:maxSdkVersion="{max_api}"' if max_api else ""
        perms = [f'<uses-permission android:name="{name}"{attrs}/>' for name in ids]
        return self.write("input.xml", '<manifest xmlns:android="http://schemas.android.com/apk/res/android" '
                          f'package="{app}" android:versionCode="{version}">' + "".join(perms) + "</manifest>")

    def aab(self, *names, feature=False):
        def attr(k, v, android=True):
            prefix = wire(1, "http://schemas.android.com/apk/res/android") if android else b""
            val = wire(6, wire(7, wire(6, v))) if isinstance(v, int) else wire(3, v)
            return wire(4, prefix + wire(2, k) + val)
        def node(items):
            perms = b"".join(wire(5, wire(1, wire(3, "uses-permission") + attr("name", n))) for n in items)
            return wire(1, wire(3, "manifest") + attr("package", "org.test.game", False)
                        + attr("versionCode", 1) + perms)
        archive = self.root / "test.aab"
        with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as z:
            z.writestr("base/manifest/AndroidManifest.xml", node(names))
            if feature:
                z.writestr("extra/manifest/AndroidManifest.xml", node(["demo.addon"]))
        return archive

    def test_shared_removed_and_path_redaction(self):
        log = self.write("merger.txt", """uses-permission#demo.network
ADDED from [com.example:common:1] C:/private/a.xml
MERGED from [test:inbox:2] C:/private/b.xml
MERGED from [test:inbox:2] C:/private/b.xml
uses-permission#demo.suppressed
ADDED from [x:remove:1] /private/unwanted
REJECTED from [x:other:1] /private/unwanted
""")
        tree = self.write("tree.txt", "+--- project :unityLibrary\n     +--- com.studio:alerts:2\n     |    \\--- test:inbox:2\n")
        gradle = self.write("build.gradle", "implementation 'com.studio:alerts:2' // Packages/com.studio.push/Editor/Dependencies.xml:9")
        r = self.call("--input", self.aab("demo.network"), "--paired", self.xml("demo.network"),
                      "--merger", log, "--tree", tree, "--gradle", gradle)
        self.assertEqual(r["summary"], "1 permissions · 1 shared · 1 absent")
        self.assertIn("com.studio.push > com.studio:alerts", str(r))
        self.assertNotIn("private", str(r))
        self.assertEqual(len(r["rows"][0]["sources"]), 2)

    def test_unmatched_input_withholds_owners(self):
        log = self.write("trace", "uses-permission#a\nADDED from [x:y:1] path\n")
        data = self.aab("a")
        for variation in (0, 1, 2):
            pair = [] if variation == 0 else ["--paired", self.xml("a", version=2) if variation == 1 else self.xml("b")]
            report = self.call("--input", data, "--merger", log, *pair, "--fail-on", "review", code=1)
            self.assertNotIn("x:y:1", str(report))

    def test_what_if_keeps_real_inventory(self):
        log = self.write("report", "uses-permission#demo\nADDED from [org:a:1] a\nMERGED from [org:b:2] b\n")
        r = self.call("--input", self.xml("demo"), "--merger", log, "--without", "org:a")
        self.assertIn("Remaining sources · org:b:2", r["rows"][0]["action"])
        self.assertEqual(len(r["rows"][0]["sources"]), 2)
        self.call("--input", self.xml("demo"), "--without", "org:a", code=2)

    def test_feature_module(self):
        r = self.call("--input", self.aab("demo.base", feature=True))
        self.assertTrue(any("extra" in row["detail"] for row in r["rows"]))

    def test_snapshot_changes(self):
        self.call("--input", self.xml("demo.same", "demo.old"))
        p = self.call("--input", self.xml("demo.same", "demo.new", max_api=32),
                      "--baseline", "report1.json", "--fail-on", "review", code=1)
        self.assertIn("1 added · 1 changed · 1 removed", p["summary"])
        self.call("--input", self.xml("demo.same", app="other.game"), "--baseline", "report1.json", code=2)

    def test_source_change(self):
        for i in [1, 2]:
            log = self.write("report.txt", f"uses-permission#demo\nADDED from [org:demo:{i}] /tmp/some.xml\n")
            extra = [] if i == 1 else ["--baseline", "report1.json"]
            r = self.call("--input", self.xml("demo"), "--merger", log, *extra)
        self.assertIn("Sources changed", str(r))

    def test_bad_metadata(self):
        z = self.root / "test.aab"
        with zipfile.ZipFile(z, "w") as out:
            out.writestr("base/manifest/AndroidManifest.xml", b"\x0a\xff")
        self.call("--input", z, code=2)
        self.call("--input", self.write("bad.xml", '<!DOCTYPE x><manifest package="abc"/>'), code=2)

    def test_markdown_no_overwrite(self):
        path = self.xml("example")
        self.call("--input", path, "--markdown", "table.md")
        old = (self.root / "table.md").read_bytes()
        self.call("--input", path, "--markdown", "table.md", code=2)
        self.assertEqual(old, (self.root / "table.md").read_bytes())



if __name__ == "__main__":
    unittest.main(verbosity=2)
