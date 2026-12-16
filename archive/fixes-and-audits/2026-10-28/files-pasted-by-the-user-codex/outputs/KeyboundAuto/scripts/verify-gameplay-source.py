#!/usr/bin/env python3
"""Verify the 15 pinned KeyKing gameplay method bodies without executing C#.

The baseline is the checked-in 0.2.2 SHA-256 record, not a private work directory
or a freshly generated baseline. Diagnostics may have their own callback; they
must not add operations to the protected OnFrameworkUpdate method. The only
new framework guard allowed is the exact key-capture guard specified below.

One user-authorized difference is required in HandleAutoDuty: its sole
SendKey(96) call now reads the manually configured registration confirmation
key through RegistrationConfirmKey.Normalize. Only that exact statement is
normalized back before hashing; the pinned baseline is never rewritten.

OnFrameworkUpdate must retain its existing KeyKing coexistence guard first,
immediately followed by exactly one `if (_configWindow.IsCapturingKey) return;`.
Only these two guard lines are excluded from the pinned body hash. This script
checks their source position and multiplicity, not the UI capture lifecycle.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
BASELINE = ROOT / "docs/evidence/direct-keyking-source-verification.json"
METHODS = (
    "GetRandomizedInterval", "HandleAutoDuty", "IsPartyLeaderOrSolo", "ClickButton",
    "AddonContainsText", "ClickButtonByText", "ClickButtonByTextInUld", "SetInputText",
    "GetAddonByName", "GetVisibleWords", "CollectFromUld", "SafeReadText", "StripColorCodes",
    "SendKey", "OnFrameworkUpdate",
)
COEXISTENCE_GUARD = (
    'if (Service.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "KeyKing" && p.IsLoaded)) return;'
)
CAPTURE_GUARD = "if (_configWindow.IsCapturingKey) return;"
ORIGINAL_CONFIRM_CALL = "SendKey(96);"
CONFIGURED_CONFIRM_CALL = (
    "SendKey((ushort)RegistrationConfirmKey.Normalize(Service.Configuration.RegistrationConfirmVirtualKey));"
)


def quoted_end(source: str, index: int, quote: str, verbatim: bool = False) -> int:
    """Skip a C# string/char literal; index identifies its opening quote."""
    if quote == '"':
        count = 1
        while index + count < len(source) and source[index + count] == '"':
            count += 1
        if count >= 3:  # Raw string literal; method hashes still retain its exact text.
            end = source.find('"' * count, index + count)
            if end < 0:
                raise ValueError("Unclosed raw string literal in C# source.")
            return end + count
    position = index + 1
    while position < len(source):
        if verbatim and source.startswith('""', position):
            position += 2
        elif source[position] == quote:
            return position + 1
        elif not verbatim and source[position] == "\\":
            position += 2
        else:
            position += 1
    raise ValueError("Unclosed string/character literal in C# source.")


def extract_body(source: str, method: str) -> str:
    declaration = re.compile(
        r"^[ \t]*(?:public|private|internal|protected)\b[^\n;{}=]*\b"
        + re.escape(method) + r"\s*\([^\n;{}]*\)\s*(\{)", re.MULTILINE
    )
    matches = list(declaration.finditer(source))
    if len(matches) != 1:
        raise ValueError(f"{method}: expected exactly one method declaration, found {len(matches)}.")
    start = matches[0].start(1)
    position, depth = start, 0
    while position < len(source):
        if source.startswith("//", position):
            end = source.find("\n", position + 2)
            position = len(source) if end < 0 else end + 1
            continue
        if source.startswith("/*", position):
            end = source.find("*/", position + 2)
            if end < 0:
                raise ValueError(f"{method}: unclosed block comment.")
            position = end + 2
            continue
        if source.startswith('$@"', position) or source.startswith('@$"', position):
            position = quoted_end(source, position + 2, '"', verbatim=True)
            continue
        if source.startswith('@"', position):
            position = quoted_end(source, position + 1, '"', verbatim=True)
            continue
        character = source[position]
        if character in ('"', "'"):
            position = quoted_end(source, position, character)
            continue
        if character == "{":
            depth += 1
        elif character == "}":
            depth -= 1
            if depth == 0:
                return source[start:position + 1]
        position += 1
    raise ValueError(f"{method}: closing method brace was not found.")


def normalized_body(source: str, method: str) -> tuple[str, dict[str, str]]:
    body = extract_body(source, method)
    details = {}
    if method == "HandleAutoDuty":
        lines = body.splitlines(keepends=True)
        calls = [index for index, line in enumerate(lines) if line.strip() == CONFIGURED_CONFIRM_CALL]
        if len(calls) != 1 or body.count(CONFIGURED_CONFIRM_CALL) != 1 or ORIGINAL_CONFIRM_CALL in body:
            raise ValueError(
                "HandleAutoDuty: exactly one standalone configured registration-confirmation call "
                "is required; no old SendKey(96), duplicate, substitute or additional action is allowed."
            )
        lines[calls[0]] = lines[calls[0]].replace(CONFIGURED_CONFIRM_CALL, ORIGINAL_CONFIRM_CALL)
        body = "".join(lines)
        details["AuthorizedDifference"] = (
            "Exactly one manually configured registration-confirmation call normalized to SendKey(96); "
            "all remaining HandleAutoDuty source must match the pinned 0.2.2 body."
        )
    if method == "OnFrameworkUpdate":
        lines = body.splitlines(keepends=True)
        guards = [index for index, line in enumerate(lines) if line.strip() == COEXISTENCE_GUARD]
        captures = [index for index, line in enumerate(lines) if line.strip() == CAPTURE_GUARD]
        first_statement = next((index for index in range(1, len(lines)) if lines[index].strip()), None)
        if len(guards) != 1 or body.count(COEXISTENCE_GUARD) != 1 or guards[0] != first_statement:
            raise ValueError(
                "OnFrameworkUpdate: the exact existing KeyKing coexistence guard must occur once "
                "as the first statement; no substitute or duplicate is allowed."
            )
        if len(captures) != 1 or body.count(CAPTURE_GUARD) != 1 or captures[0] != guards[0] + 1:
            raise ValueError(
                "OnFrameworkUpdate: the exact key-capture guard must occur once immediately after "
                "the coexistence guard; no substitute, duplicate or reordered guard is allowed."
            )
        del lines[captures[0]]
        del lines[guards[0]]
        body = "".join(lines)
        details["CoexistenceGuard"] = "exact existing first-statement guard only"
        details["CaptureGuard"] = "exact IsCapturingKey guard once immediately after the coexistence guard"
    return body.replace("[KeyboundAuto]", "[KeyKing]").strip(), details


def verify(source_path: Path) -> dict:
    baseline = json.loads(BASELINE.read_text(encoding="utf-8"))
    if set(baseline) != set(METHODS):
        raise ValueError("Pinned baseline must contain exactly the 15 protected gameplay method names.")
    source = source_path.read_text(encoding="utf-8-sig")
    checks, failures = {}, []
    for method in METHODS:
        entry = baseline[method]
        expected = entry.get("NormalizedBodySha256", "")
        if not re.fullmatch(r"[0-9a-f]{64}", expected):
            raise ValueError(f"{method}: pinned baseline SHA-256 is missing or malformed.")
        claim = "IdenticalExceptSourcePluginCoexistenceGuard" if method == "OnFrameworkUpdate" else "IdenticalToProvidedKeyKing"
        if entry.get(claim) is not True:
            raise ValueError(f"{method}: pinned direct-copy verification flag is missing.")
        try:
            body, details = normalized_body(source, method)
            actual = hashlib.sha256(body.encode("utf-8")).hexdigest()
            matched = actual == expected
            checks[method] = {"Match": matched, "ExpectedSha256": expected, "ActualSha256": actual}
            checks[method].update(details)
            if not matched:
                failures.append(f"{method}: gameplay body differs from the pinned 0.2.2 baseline.")
        except ValueError as error:
            checks[method] = {"Match": False, "ExpectedSha256": expected, "Error": str(error)}
            failures.append(str(error))
    try:
        source_label = source_path.relative_to(ROOT).as_posix()
    except ValueError:
        source_label = str(source_path)
    return {
        "Verified": not failures,
        "ProtectedMethodCount": len(METHODS),
        "Source": source_label,
        "Baseline": "docs/evidence/direct-keyking-source-verification.json",
        "Scope": "Pinned method bodies only; no C# execution, gameplay acceptance or configuration-value claim.",
        "Normalization": (
            "LF newlines; outer whitespace stripped; log prefix [KeyboundAuto] -> [KeyKing]; "
            "only the exact OnFrameworkUpdate coexistence guard and its immediately following "
            "single IsCapturingKey guard are excluded; "
            "HandleAutoDuty requires exactly one configured confirmation-key statement, "
            "normalized back to SendKey(96) without changing the fixed baseline."
        ),
        "Checks": checks,
        "Failures": failures,
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=ROOT / "src/KeyboundAuto/Plugin.cs",
                        help="C# source to verify; the checked-in baseline is always fixed.")
    parser.add_argument("--report", type=Path, help="Optionally save the verification report as JSON.")
    arguments = parser.parse_args()
    try:
        report = verify(arguments.source.resolve())
        if arguments.report:
            arguments.report.parent.mkdir(parents=True, exist_ok=True)
            arguments.report.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        for method, check in report["Checks"].items():
            print(f"{'PASS' if check['Match'] else 'FAIL'} {method}")
        for failure in report["Failures"]:
            print(failure, file=sys.stderr)
        passed = sum(check["Match"] for check in report["Checks"].values())
        print(f"Gameplay source verification: {passed}/{len(METHODS)} matched pinned 0.2.2 bodies after authorized normalization.")
        print("Authorized differences: one HandleAutoDuty configured confirmation-key call; one IsCapturingKey guard immediately after the existing coexistence guard.")
        print("Scope: static source verification only; no plugin/game code or native input executed.")
        return 0 if report["Verified"] else 1
    except (OSError, ValueError, KeyError, TypeError) as error:
        print(f"FAIL gameplay source verification: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
