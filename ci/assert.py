"""Checks each leg's console output for one platform against its expected signature and writes a Markdown table.

Usage: assert.py <results-dir> <platform>

Exit code 0 only when every bug leg shows its observed signature and every control leg is clean. On iOS and MacCatalyst
the navpage-bug and shell-bug legs crash the app, so they pass only on that exact crash plus the live trigger events. A leg whose app did not run,
whose C05 RESULT line is missing or unreadable, or that ran another leg, root or Microsoft.Maui.Controls version fails.
"""
import json
import pathlib
import sys

EXPECTED_MAUI_VERSION = "11.0.10"
RESULT_MARKER = "C05 RESULT "
CRASH_MARKER = "C05 CRASH "
EVENT_PREFIX = "C05 EVENT "
APPLE_PLATFORMS = ("iOS", "MacCatalyst")
APPLE_CRASH_LEGS = ("navpage-bug", "shell-bug")

results_dir = pathlib.Path(sys.argv[1])
platform = sys.argv[2] if len(sys.argv) > 2 else "unknown"

LEGS = [
    ("navpage-bug", "bug", "NavigationPage", "NavigationPage: ModalB pushed from Disappearing of the popping ModalA",
     "ModalStack is empty although the push completed and ModalB appeared; no Window.ModalPopped for ModalB"),
    ("shell-bug", "bug", "Shell", "Shell (root page only): same trigger, ModalA popped with PopModalAsync",
     "ModalStack is empty although the push completed and ModalB appeared"),
    ("shell-pushed-bug", "bug", "Shell", "Shell (routed page): ModalA presented by route and popped with GoToAsync(\"..\"), same trigger",
     "ModalB is popped with Disappearing and ModalPopped, ModalStack is empty"),
    ("navpage-control", "control", "NavigationPage", "NavigationPage: ModalB pushed right after PopModalAsync returned",
     "ModalStack is [ModalB]"),
    ("shell-control", "control", "Shell", "Shell (root page only): same, pushed right after the pop returned",
     "ModalStack is [ModalB]"),
    ("shell-pushed-control", "control", "Shell", "Shell (routed page): same, pushed right after GoToAsync(\"..\") returned",
     "ModalStack is [ModalB]"),
]


def load_result(leg):
    console = results_dir / f"{leg}.txt"
    if not console.exists():
        return None
    for line in console.read_text(errors="replace").splitlines():
        if RESULT_MARKER in line:
            try:
                return json.loads(line.split(RESULT_MARKER, 1)[1])
            except json.JSONDecodeError:
                return None
    return None


def identity_problem(leg, root, result):
    if result.get("scenario") != leg:
        return f"ran scenario {result.get('scenario')!r}, not {leg!r}"
    if result.get("root") != root:
        return f"root is {result.get('root')!r}, expected {root!r}"
    version = str(result.get("mauiVersion"))
    if not (version == EXPECTED_MAUI_VERSION or version.startswith(EXPECTED_MAUI_VERSION + "+")):
        return f"Microsoft.Maui.Controls is {version!r}, expected {EXPECTED_MAUI_VERSION}"
    return None


def bug_shown(result):
    events = result["events"]
    return (result["modalStack"] == []
            and result["pushOfModalBStatus"] == "RanToCompletion"
            and result["modalBAppearingCount"] >= 1
            and "Window.ModalPushed ModalB" in events)


def navigation_page_signature_shown(result):
    return (bug_shown(result)
            and result["modalBDisappearingCount"] == 0
            and "Window.ModalPopped ModalB" not in result["events"])


def shell_pushed_signature_shown(result):
    return (result["modalStack"] == []
            and result["pushOfModalBStatus"] == "RanToCompletion"
            and result["modalBDisappearingCount"] == 1
            and "Window.ModalPushed ModalB" in result["events"]
            and "Window.ModalPopped ModalB" in result["events"])


def console_text(leg):
    console = results_dir / f"{leg}.txt"
    return console.read_text(errors="replace") if console.exists() else ""


def apple_crash_problem(leg):
    """Returns None when the console shows the expected crash and the trigger, else why it does not."""
    text = console_text(leg)
    if RESULT_MARKER in text:
        return "a RESULT line was printed, so the app did not crash"
    if "Page cannot be null here" not in text or "ControlsModalWrapper.ViewWillAppear" not in text:
        return "the 'Page cannot be null here' crash in ControlsModalWrapper.ViewWillAppear is missing"
    event_lines = [line.split(EVENT_PREFIX, 1)[1] for line in text.splitlines() if EVENT_PREFIX in line]
    if not event_lines or any(not line.startswith(leg + " ") for line in event_lines):
        return "EVENT lines are missing or name another leg"
    if not any("push of ModalB issued from ModalA.Disappearing" in line for line in event_lines):
        return "the push from ModalA.Disappearing never fired"
    if not any("Window.ModalPushed ModalB" in line for line in event_lines):
        return "Window.ModalPushed ModalB never fired"
    for line in text.splitlines():
        if CRASH_MARKER in line:
            report = line.split(CRASH_MARKER, 1)[1]
            if not report.startswith(leg + " ") or "Page cannot be null here" not in report:
                return "a different crash was reported: " + report[:200]
    return None


def control_clean(result):
    return (result["modalStack"] == ["ModalB"]
            and result["pushOfModalBStatus"] == "RanToCompletion"
            and result["modalBDisappearingCount"] == 0
            and "Window.ModalPopped ModalB" not in result["events"])


lines = [f"Platform: {platform}", "",
         "| Leg | Kind | Expected | Observed | Verdict |", "|---|---|---|---|---|"]
all_ok = True
for leg, kind, root, description, expectation in LEGS:
    result = load_result(leg)
    problem = None
    if platform in APPLE_PLATFORMS and leg in APPLE_CRASH_LEGS:
        problem = apple_crash_problem(leg)
        ok = problem is None
        observed = ("the app crashes: 'Page cannot be null here' in ControlsModalWrapper.ViewWillAppear after the push was issued"
                    if ok else f"NOT the expected crash: {problem}")
        expectation = "app crashes (Apple), see README"
    elif result is None or not result.get("didScenarioRun"):
        observed, ok = "no result: the app did not run, crashed or printed unreadable JSON", False
    else:
        problem = identity_problem(leg, root, result)
        observed = (f"ModalStack={result['modalStack']}, push={result['pushOfModalBStatus']}, "
                    f"B appeared {result['modalBAppearingCount']}x, disappeared {result['modalBDisappearingCount']}x, "
                    f"ModalPopped B fired={'Window.ModalPopped ModalB' in result['events']}, "
                    f"B loaded={result['modalBIsLoaded']}, root={result.get('root')}, Maui={result.get('mauiVersion')}")
        if problem:
            observed += f"; WRONG LEG: {problem}"
            ok = False
        elif kind == "bug":
            ok = {"navpage-bug": navigation_page_signature_shown,
                  "shell-bug": bug_shown,
                  "shell-pushed-bug": shell_pushed_signature_shown}[leg](result)
        else:
            ok = control_clean(result)
    all_ok &= ok
    verdict = ("bug shown" if kind == "bug" else "clean") if ok else ("BUG NOT SHOWN" if kind == "bug" else "NOT CLEAN")
    lines.append(f"| {leg}: {description} | {kind} | {expectation} | {observed} | {verdict} |")

lines.append("")
lines.append("Overall: " + ("GREEN, every bug leg shows the bug and every control leg is clean." if all_ok else "RED."))
print("\n".join(lines))
sys.exit(0 if all_ok else 1)
