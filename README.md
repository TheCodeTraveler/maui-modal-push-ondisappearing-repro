# maui-modal-push-ondisappearing-repro

A modal pushed from `Disappearing` (`OnDisappearing`) of a modal that is being popped is silently removed. `PushModalAsync` completes and `Window.ModalPushed` and `Appearing` fire, then the page vanishes with no `Disappearing` or `ModalPopped`.

- CI: (run link added after the first run)
- Upstream issue: (to be filed)

## Repro

```bash
dotnet workload install maui-ios --version 11.0.100.1   # Xcode 27.2 and a booted iOS simulator are required
dotnet build -c Release -p:TargetFrameworks=net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64
xcrun simctl install booted bin/Release/net11.0-ios/iossimulator-arm64/MauiModalPushRepro.app
SIMCTL_CHILD_C05_SCENARIO=navpage-bug xcrun simctl launch --console-pty booted com.example.mauimodalpushrepro navpage-bug
```

The app needs no taps. It pushes `ModalA`, pops it, and after 3 s prints one `C05 RESULT {json}` line and exits. `C05_SCENARIO` (and the same value as a launch argument) picks the leg. iOS forwards only `--app-arg=` values to `Main`, so the iOS entry point reads the leg from `NSProcessInfo` arguments. Android takes it as `am start --es scenario <leg>`. The JSON names the leg, the root page type and the loaded `Microsoft.Maui.Controls` version, and CI fails a leg that ran another one.

## Observed vs expected (`navpage-bug`)

| | `ModalStack` | `ModalB` |
|---|---|---|
| Observed | `[]` | push `Task` completed, `Window.ModalPushed` and `Appearing` fired, no `Disappearing`, no `ModalPopped` |
| Expected | `[ModalB]` | stays on screen |

The per-leg Observed column in the CI job summary shows the same facts for every leg, plus `modalBIsLoaded`.

## Legs

CI (`.github/workflows/repro.yml`) runs all six on iOS (`xcode-27`, simulator), Mac Catalyst and Android API 36. Each platform's `ci/assert.py` run is green only when every bug leg shows the bug and every control leg is clean. A missing or unreadable result, or a leg that ran another scenario, root or MAUI version, fails.

| Leg | Root | ModalA is popped with | `ModalB` is pushed | Result |
|---|---|---|---|---|
| `navpage-bug` | `NavigationPage` | `PopModalAsync` | from `Disappearing` of the popping `ModalA` | bug: `ModalStack` is `[]` |
| `shell-bug` | `Shell`, root page only | `PopModalAsync` | same | bug: `ModalStack` is `[]` |
| `shell-pushed-bug` | `Shell`, `ModalA` presented by route over a routed page | `GoToAsync("..")` | same | bug: `ModalStack` is `[]` |
| `navpage-control` | `NavigationPage` | `PopModalAsync` | right after the pop returned | clean: `[ModalB]` |
| `shell-control` | `Shell`, root page only | `PopModalAsync` | right after the pop returned | clean: `[ModalB]` |
| `shell-pushed-control` | `Shell`, routed page | `GoToAsync("..")` | right after the pop returned | clean: `[ModalB]` |

The control legs differ only in when `ModalB` is pushed. Pushing after the pop has returned is also the user-code workaround, so there is no separate fix leg. The real fix is in MAUI's modal navigation code.

CI has not run yet, so every result above is the expectation from reading the 11.0.10 source, not a measurement. Only the `navpage-bug` signature is gated in full. The Shell legs gate on a completed push, `Window.ModalPushed ModalB`, `Appearing` and an empty stack, and will be tightened once a run shows what Shell does.

## Versions

- `Microsoft.Maui.Controls` 11.0.10, .NET SDK 11.0.100, iOS workload set 11.0.100.1, Xcode 27.2, Debug build.
- The three cited files are byte-identical in MAUI main (90d22f82). The logic is managed, but this repo only measures iOS, Mac Catalyst and Android API 36 on 11.0.10. Earlier agent runs on MAUI 10.0.110 reported it on iOS 27, Android 36 and Android 28; those logs are lost, so treat them as unverified.

## Root cause

Paths are under `src/Controls/src/Core` at 11.0.10 (5e4acac2).

- `PopModalAsync` (`Platform/ModalNavigationManager/ModalNavigationManager.cs`, L618-625) removes `ModalA` from the logical stack and raises its `Disappearing` before the platform dismisses it.
- The push from `OnDisappearing` makes the platform stack `[A, B]` and the platform "not ready". The pop then skips the platform dismissal, raises `ModalPopped(A)` and defers a sync (L641-670).
- `SyncPlatformModalStackAsync` (L489-599) finds a mismatch at index 0, pops `ModalB` off the platform and removes it from `_modalPages` (L539-541), raising neither `Disappearing` nor `ModalPopped`.
- Under Shell, `GoToAsync("..")` over a routed page reaches `PrepareCurrentStackForBeingReplaced` (`Shell/ShellSection.cs`, L438-466), which rebuilds its pop list from `ModalStack` after every pop, so it can pop `ModalB` too (the `shell-pushed-bug` leg). With a root-only Shell, `..` goes through `PopModalStackToPage` (L938-967) instead, whose loop count is a snapshot, so it does not.

## Recommended fix

- In `SyncPlatformModalStackAsync`, do not drop a page from `_modalPages` when it is popped off the platform only to reach a lower mismatch; the push phase presents it again. Alternatively, publish the pop's platform dismissal as `_waitForModalToFinishTask` before `SendDisappearing`, so a push from `OnDisappearing` runs after the dismissal.
- In `PrepareCurrentStackForBeingReplaced` (routed-page case), snapshot the pages to pop once.
- Never drop a page without raising `Disappearing` and `ModalPopped`.
