#!/usr/bin/env bash
# Installs the app on the booted emulator, runs each leg with a fresh process and collects its C05 RESULT line from logcat.
set -u -o pipefail

package="com.example.mauimodalpushrepro"
out="results/android"
mkdir -p "$out"

apk=$(find bin/Release -name "*-Signed.apk" | head -1)
[ -n "$apk" ] || { echo "No signed APK found."; exit 1; }

adb logcat -G 16M
timeout 300 adb install -r "$apk" > "$out/install.txt" 2>&1 || { sleep 10; timeout 300 adb install -r "$apk" > "$out/install.txt" 2>&1; } || { cat "$out/install.txt"; exit 1; }

for leg in navpage-bug shell-bug shell-pushed-bug navpage-control shell-control shell-pushed-control; do
    adb shell am force-stop "$package"
    adb logcat -c
    timeout 60 adb shell am start -W -n "$package/com.example.mauimodalpushrepro.MainActivity" --es scenario "$leg" > "$out/$leg-am-start.txt" 2>&1
    waited=0
    while [ "$waited" -lt 90 ]; do
        if adb logcat -d -s DOTNET:I | grep -q 'C05 RESULT'; then break; fi
        sleep 3
        waited=$((waited + 3))
    done
    adb logcat -d > "$out/$leg-logcat.txt"
    adb logcat -d -s DOTNET:I | grep -E 'C05 (EVENT|CRASH|RESULT)' | sed -E 's/^.*(C05 (EVENT|CRASH|RESULT))/\1/' > "$out/$leg.txt"
done
cat "$out"/*.txt | grep 'C05 RESULT' || true
