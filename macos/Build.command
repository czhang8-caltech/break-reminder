#!/bin/bash
set -euo pipefail

if [[ $# -gt 1 || ( $# -eq 1 && ${1:-} != --verify ) ]]; then
    printf 'Usage: bash Build.command [--verify]\n' >&2
    exit 2
fi

if [[ $(uname -s) != Darwin ]]; then
    printf 'Build.command requires macOS with Apple Command Line Tools or Xcode.\n' >&2
    exit 1
fi

if ! sdk_version=$(xcrun --sdk macosx --show-sdk-version); then
    printf 'Install or select Apple Command Line Tools or Xcode, then run this script again.\n' >&2
    exit 1
fi
IFS=. read -r sdk_major sdk_minor _ <<< "$sdk_version"
if (( sdk_major < 14 || ( sdk_major == 14 && ${sdk_minor:-0} < 2 ) )); then
    printf 'Building requires macOS SDK 14.2 or newer (found %s).\n' "$sdk_version" >&2
    exit 1
fi
sdk_path=$(xcrun --sdk macosx --show-sdk-path)
arch=$(uname -m)
if [[ $(/usr/sbin/sysctl -n hw.optional.arm64 2>/dev/null || true) == 1 ]]; then
    arch=arm64
fi

cd -- "$(dirname -- "$0")"
build_dir="$PWD/build"
mkdir -p -- "$build_dir"
staging=$(mktemp -d "$build_dir/.build.XXXXXXXX")
trap 'rm -rf -- "$staging"' EXIT

swiftc=(xcrun --sdk macosx swiftc -target "${arch}-apple-macosx14.2" -sdk "$sdk_path" -swift-version 5)
if [[ ${1:-} == --verify ]]; then
    "${swiftc[@]}" -typecheck Schedule.swift Presence.swift App.swift
    "${swiftc[@]}" Schedule.swift ScheduleTests.swift -o "$staging/ScheduleTests"
    "$staging/ScheduleTests"
    exit 0
fi

bundle="$staging/Break Reminder.app"
contents="$bundle/Contents"
mkdir -p -- "$contents/MacOS"
/usr/bin/plutil -lint Info.plist
cp -- Info.plist "$contents/Info.plist"
"${swiftc[@]}" -O Schedule.swift Presence.swift App.swift -o "$contents/MacOS/BreakReminder"
/usr/bin/codesign --force --sign - "$bundle"
/usr/bin/codesign --verify --strict "$bundle"

destination="$build_dir/Break Reminder.app"
previous="$staging/Previous.app"
if [[ -e "$destination" || -L "$destination" ]]; then
    mv -- "$destination" "$previous"
fi
if ! mv -- "$bundle" "$destination"; then
    if [[ -e "$previous" || -L "$previous" ]]; then
        mv -- "$previous" "$destination"
    fi
    exit 1
fi
/usr/bin/codesign --verify --strict "$destination"
"$destination/Contents/MacOS/BreakReminder" --version
printf 'Built %s\n' "$destination"
