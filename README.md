# maui-modal-push-ondisappearing-repro

A modal pushed from `OnDisappearing` of a modal that is being popped is silently removed. `PushModalAsync` completes and `Window.ModalPushed` and `Appearing` fire, then the page vanishes with no `Disappearing` or `ModalPopped`.

- CI: (run link added after the first run)
- Upstream issue: (to be filed)

## Repro

```bash
dotnet build -c Debug     # on a Mac with Xcode 27.2 and the iOS workload
xcrun simctl install booted bin/Debug/net11.0-ios/iossimulator-arm64/MauiModalPushRepro.app
xcrun simctl launch --console-pty booted com.example.mauimodalpushrepro navpage-bug
```

The app needs no taps. It pushes `ModalA`, pops it, and after 3 s prints one `C05 RESULT {json}` line and exits. The last argument picks the leg.

## Observed vs expected (`navpage-bug`)

| | `ModalStack` | `ModalB` |
|---|---|---|
| Observed | `[]` | push `Task` completed, `Window.ModalPushed` and `Appearing` fired, no `Disappearing`, no `ModalPopped`; visible for about 0.1 s |
| Expected | `[ModalB]` | stays on screen |

## Legs

CI (`.github/workflows/repro.yml`, `xcode-27` runner, iOS 27 simulator) runs all four. `ci/assert.py` makes the run green only when both bug legs show the bug and both control legs are clean. A missing app run or result line fails the leg. The job summary lists expected against observed per leg.

| Leg | Root | `ModalB` is pushed | Result |
|---|---|---|---|
| `navpage-bug` | `NavigationPage` | from `OnDisappearing` of the popping `ModalA` | bug: `ModalStack` is `[]` |
| `shell-bug` | `Shell` | same | bug: `ModalStack` is `[]` |
| `navpage-control` | `NavigationPage` | 300 ms after `Window.ModalPopped` of `ModalA` | clean: `[ModalB]` |
| `shell-control` | `Shell` | same | clean: `[ModalB]` |

The control legs differ only in the trigger. Pushing after the pop has finished is also the user-code workaround, so there is no separate fix leg. The real fix is in MAUI's modal navigation code.

## Versions

- `Microsoft.Maui.Controls` 11.0.10, .NET SDK 11.0.100, iOS workload set 11.0.100.1, Xcode 27.2, Debug build.
- The same code is in MAUI main. The bug is managed navigation logic, so it is expected on every platform. Earlier runs on MAUI 10.0.110 saw it on iOS 27, Android 36 and Android 28.

## Root cause

Paths are under `src/Controls/src/Core` at 11.0.10.

- `PopModalAsync` (`Platform/ModalNavigationManager/ModalNavigationManager.cs`, L618-625) removes `ModalA` from the logical stack and raises its `Disappearing` before the platform dismisses it.
- The push from `OnDisappearing` makes the platform stack `[A, B]` and the platform "not ready". The pop then skips the platform dismissal, raises `ModalPopped(A)` and defers a sync (L641-670).
- `SyncPlatformModalStackAsync` (L489-599) finds a mismatch at index 0, pops `ModalB` off the platform and removes it from `_modalPages` (L539-541), raising neither `Disappearing` nor `ModalPopped`.
- Under Shell, `PrepareCurrentStackForBeingReplaced` (`Shell/ShellSection.cs`, L438-466) rebuilds its pop list from `ModalStack` after every pop, so it pops `ModalB` too.

## Recommended fix

- In `SyncPlatformModalStackAsync`, do not drop a page from `_modalPages` when it is popped off the platform only to reach a lower mismatch; the push phase presents it again. Alternatively, publish the pop's platform dismissal as `_waitForModalToFinishTask` before `SendDisappearing`, so a push from `OnDisappearing` runs after the dismissal.
- In `PrepareCurrentStackForBeingReplaced`, snapshot the pages to pop once.
- Never drop a page without raising `Disappearing` and `ModalPopped`.
