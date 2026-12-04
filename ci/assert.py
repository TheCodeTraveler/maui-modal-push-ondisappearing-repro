"""Checks each leg's console output against its expected signature and writes a Markdown table.

Exit code 0 only when every bug leg shows the bug and every control leg is clean. A leg whose
app did not run or whose C05 RESULT line is missing fails.
"""
import json
import pathlib
import sys

results_dir = pathlib.Path(sys.argv[1])

LEGS = [
    ("navpage-bug", "bug", "NavigationPage: ModalB pushed from OnDisappearing of the popping ModalA",
     "ModalStack is empty although the push completed and ModalB appeared; no Window.ModalPopped for ModalB"),
    ("shell-bug", "bug", "Shell: same trigger",
     "ModalStack is empty although the push was started"),
    ("navpage-control", "control", "NavigationPage: ModalB pushed after the pop finished (also the user-code workaround)",
     "ModalStack is [ModalB]"),
    ("shell-control", "control", "Shell: same, pushed after the pop finished",
     "ModalStack is [ModalB]"),
]


def load_result(leg):
    console = results_dir / f"{leg}.txt"
    if not console.exists():
        return None
    for line in console.read_text(errors="replace").splitlines():
        marker = "C05 RESULT "
        if marker in line:
            return json.loads(line.split(marker, 1)[1])
    return None


def bug_shown(leg, result):
    stack_is_empty = result["modalStack"] == []
    push_started = result["pushOfModalBStatus"] != "NotStarted"
    if leg == "shell-bug":
        return stack_is_empty and push_started
    events = result["events"]
    return (stack_is_empty
            and result["pushOfModalBStatus"] == "RanToCompletion"
            and result["modalBAppearingCount"] >= 1
            and result["modalBDisappearingCount"] == 0
            and "Window.ModalPushed ModalB" in events
            and "Window.ModalPopped ModalB" not in events)


def control_clean(result):
    return (result["modalStack"] == ["ModalB"]
            and result["pushOfModalBStatus"] == "RanToCompletion"
            and result["modalBDisappearingCount"] == 0)


lines = ["| Leg | Kind | Expected | Observed | Verdict |", "|---|---|---|---|---|"]
all_ok = True
for leg, kind, description, expectation in LEGS:
    result = load_result(leg)
    if result is None or not result.get("didScenarioRun"):
        observed, ok = "no result: the app did not run or crashed", False
    else:
        observed = (f"ModalStack={result['modalStack']}, push={result['pushOfModalBStatus']}, "
                    f"B appeared {result['modalBAppearingCount']}x, disappeared {result['modalBDisappearingCount']}x")
        ok = bug_shown(leg, result) if kind == "bug" else control_clean(result)
    all_ok &= ok
    verdict = ("bug shown" if kind == "bug" else "clean") if ok else ("BUG NOT SHOWN" if kind == "bug" else "NOT CLEAN")
    lines.append(f"| {leg}: {description} | {kind} | {expectation} | {observed} | {verdict} |")

lines.append("")
lines.append("Overall: " + ("GREEN, every bug leg shows the bug and every control leg is clean." if all_ok else "RED."))
print("\n".join(lines))
sys.exit(0 if all_ok else 1)
