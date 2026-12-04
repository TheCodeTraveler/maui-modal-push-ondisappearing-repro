# maui-modal-push-ondisappearing-repro

A modal pushed from `Disappearing` (`OnDisappearing`) of a modal that is being popped is lost. On iOS and Mac Catalyst the app crashes with `InvalidOperationException: Page cannot be null here`. On Android the pushed modal is silently removed.

- CI: https://github.com/TheCodeTraveler/maui-modal-push-ondisappearing-repro/actions/runs/47288104844 (green on iOS, Mac Catalyst and Android API 36)
- Upstream issue: dotnet/maui#41256
- Related, not a duplicate: [dotnet/maui#36233](https://github.com/dotnet/maui/issues/36233) (closed, needs-repro; the same exception from `ControlsModalWrapper.DidDismiss` on iPad)

## Repro

```bash
dotnet workload install maui-ios --version 11.0.100.1   # Xcode 27.2 and a booted iOS simulator are required
dotnet build -c Release -p:TargetFrameworks=net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64
xcrun simctl install booted bin/Release/net11.0-ios/iossimulator-arm64/MauiModalPushRepro.app
SIMCTL_CHILD_C05_SCENARIO=navpage-bug xcrun simctl launch --console-pty booted com.example.mauimodalpushrepro navpage-bug
```

The app needs no taps. It pushes `ModalA`, pops it, and after 3 s prints one `C05 RESULT {json}` line and exits. On iOS and Mac Catalyst, `navpage-bug` and `shell-bug` crash instead: they print live `C05 EVENT` lines and a `C05 CRASH {json}` line. `C05_SCENARIO` (and the same value as a launch argument) picks the leg. iOS forwards only `--app-arg=` values to `Main`, so the iOS entry point reads the leg from `NSProcessInfo` arguments. Android takes it as `am start --es scenario <leg>`. The JSON names the leg, the root page type and the loaded `Microsoft.Maui.Controls` version, and CI fails a leg that ran another one.

## Observed vs expected (`navpage-bug`, `shell-bug`)

| Platform | Observed | Expected |
|---|---|---|
| iOS 27.2 simulator, Mac Catalyst | The app crashes: uncaught `InvalidOperationException` "Page cannot be null here" at `ControlsModalWrapper.get_Page` <- `UpdateBackgroundColor` <- `ViewWillAppear`. `ModalStack` is already `[]` when it crashes. No `RESULT` line is printed | `ModalStack` is `[ModalB]` and `ModalB` stays on screen |
| Android API 36 | `ModalStack` is `[]`. The push `Task` completed and `Window.ModalPushed` and `Appearing` fired. Then `ModalB`'s handler is disconnected and it unloads, with no `Disappearing` and no `ModalPopped` | same |

`shell-pushed-bug` (Shell, `ModalA` presented by route and popped with `GoToAsync("..")`) is a different symptom on all three platforms, and may be by design: `ModalB` is popped with `Disappearing` and `Window.ModalPopped ModalB`, so it is not silent. On Android `ModalPopped ModalB` is logged before `ModalPushed ModalB`.

Every event prints a live `C05 EVENT <leg> ...` line. On Apple platforms a `C05 CRASH <leg> {json}` line (from `ObjCRuntime.Runtime.MarshalManagedException`) adds the exception, its top frames, the modal stack and whether the pages' handlers are null.

## Legs

CI (`.github/workflows/repro.yml`) runs all six on iOS (`xcode-27`, simulator), Mac Catalyst and Android API 36. Each platform's `ci/assert.py` run is green only when every bug leg shows its observed signature and every control leg is clean. On iOS and Mac Catalyst, `navpage-bug` and `shell-bug` pass only on the exact crash plus the live trigger events; any other crash fails. A missing or unreadable result, or a leg that ran another scenario, root or MAUI version, fails.

| Leg | Root | ModalA is popped with | `ModalB` is pushed | Result |
|---|---|---|---|---|
| `navpage-bug` | `NavigationPage` | `PopModalAsync` | from `Disappearing` of the popping `ModalA` | bug: Apple crash, Android `ModalStack` is `[]` |
| `shell-bug` | `Shell`, root page only | `PopModalAsync` | same | bug: Apple crash, Android `ModalStack` is `[]` |
| `shell-pushed-bug` | `Shell`, `ModalA` presented by route over a routed page | `GoToAsync("..")` | same | bug: `ModalB` popped with `Disappearing` and `ModalPopped`, `ModalStack` is `[]` |
| `navpage-control` | `NavigationPage` | `PopModalAsync` | right after the pop returned | clean: `[ModalB]` |
| `shell-control` | `Shell`, root page only | `PopModalAsync` | right after the pop returned | clean: `[ModalB]` |
| `shell-pushed-control` | `Shell`, routed page | `GoToAsync("..")` | right after the pop returned | clean: `[ModalB]` |

The control legs differ only in when `ModalB` is pushed. Pushing after the pop has returned is also the user-code workaround, so there is no separate fix leg. The real fix is in MAUI's modal navigation code.

Run 2 ([47288104844](https://github.com/TheCodeTraveler/maui-modal-push-ondisappearing-repro/actions/runs/47288104844)) is green on all three platforms. Run 1 came before the Apple crash gates and the `shell-pushed-bug` gate were added.

## Versions

- `Microsoft.Maui.Controls` 11.0.10+87182d7b, .NET SDK 11.0.100, workload set 11.0.100.1 (maui-ios, maui-maccatalyst, maui-android 11.0.0/11.0.100), Release build.
- Packs: iOS SDK net11.0_27.2 27.2.11039, Mac Catalyst SDK 27.2.11039, Android SDK 37.2.31.
- Apple: runner `xcode-27-arm64` 20261123.0387.2, macOS 27.0.1, Xcode 27.2, iOS 27.2 simulator on iPhone 18 Pro, CoreCLR. Android: ubuntu-24.04, emulator 37.3.10.0, android-36 `google_apis` x86_64.
- The cited logic is unchanged in MAUI main (53475d67). The logic is managed, but this repo only measures iOS, Mac Catalyst and Android API 36 on 11.0.10.

## Root cause

Paths are under `src/Controls/src/Core` at 11.0.10 (5e4acac2).

- `PopModalAsync` (`Platform/ModalNavigationManager/ModalNavigationManager.cs`, L618-625) removes `ModalA` from the logical stack and raises its `Disappearing` before the platform dismisses it.
- The push from `OnDisappearing` makes the platform stack `[A, B]` and the platform "not ready". The pop then skips the platform dismissal, raises `ModalPopped(A)` and defers a sync (L641-670).
- `SyncPlatformModalStackAsync` (L489-599) finds a mismatch at index 0, pops `ModalB` off the platform and removes it from `_modalPages` (L539-541), raising neither `Disappearing` nor `ModalPopped`.
- Under Shell, `GoToAsync("..")` over a routed page reaches `PrepareCurrentStackForBeingReplaced` (`Shell/ShellSection.cs`, L438-466), which rebuilds its pop list from `ModalStack` after every pop, so it can pop `ModalB` too (the `shell-pushed-bug` leg). With a root-only Shell, `..` goes through `PopModalStackToPage` (L938-967) instead, whose loop count is a snapshot, so it does not.

## Crash path (Apple)

Proven by run 2: the `CRASH` line shows `ModalA`'s handler null and `ModalB`'s set, with `ModalStack` already `[]`, and the events show `ModalA Unloaded` and its handler disconnected after `ModalB` was presented. The throwing wrapper is `ModalA`'s, by elimination. Paths are under `src/Controls/src/Core` (5e4acac2).

- `ControlsModalWrapper.Page` throws "Page cannot be null here" when the wrapped modal's `VirtualView` is null ([`Platform/iOS/ControlsModalWrapper.cs` L17](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Controls/src/Core/Platform/iOS/ControlsModalWrapper.cs#L17)). `ViewWillAppear` (L166-172) guards only `_isDisposed`, unlike `ViewDidLayoutSubviews` (L158-163), which also guards a disconnected handler.
- `PopModalAsync` calls `ModalA.SendNavigatedFrom(Pop)` ([`ModalNavigationManager.cs` L663-666](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Controls/src/Core/Platform/ModalNavigationManager/ModalNavigationManager.cs#L663-L666)) even though the platform dismissal is deferred. [`Page.cs` L895-935](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Controls/src/Core/Page/Page.cs#L895-L935) then schedules `ModalA.DisconnectHandlers()` for `Unloaded`.
- The full-screen presentation of `ModalB` unloads `ModalA`, so its handler is disconnected while its `ControlsModalWrapper` is not disposed. The sync then dismisses `ModalB` through that wrapper, which calls `ViewWillAppear` and throws.
- Untested: a transparent (`OverFullScreen`) modal, like the Community Toolkit popup, would not unload `ModalA`, which would explain the silent drop first seen there.

## Recommended fix

The upstream issue has the diff (not compiled or run in a MAUI build; app code can't patch these files, so there is no fix leg).

- Make a push that is issued during a pop wait until the pop has finished: the pop publishes itself as `_waitForModalToFinishTask`, which `PushModalAsync` already awaits. `ModalA` is then dismissed before `ModalB` is presented, which avoids both the sync removal and the crash.
- Guard `UpdateBackgroundColor` against a disconnected handler, as `ViewDidLayoutSubviews` already does.
- `shell-pushed-bug` may be by design: `GoToAsync("..")` targets a routed page with no modals.
