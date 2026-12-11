#!/usr/bin/env bash
# Package the native executable and its resource tree for Finder.
set -euo pipefail
publish=$1
archive=$2
version=$3
build=$4
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
contents="$stage/Xui DemoApp.app/Contents"
mkdir -p "$contents/MacOS" "$contents/Resources"
cp "$publish/DemoApp.Desktop" "$contents/MacOS/"
cp -R "$publish/Assets" "$contents/Resources/"
test -x "$contents/MacOS/DemoApp.Desktop"
cp Xui/Apps/DemoApp/Resources/AppIcon/DemoApp.icns "$contents/Resources/"
python3 - "$contents/Info.plist" "$version" "$build" <<'PY'
import plistlib, sys
with open(sys.argv[1], "wb") as file:
    plistlib.dump(dict(CFBundlePackageType="APPL", CFBundleName="Xui DemoApp",
        CFBundleIdentifier="com.xuiapps.DemoApp", CFBundleExecutable="DemoApp.Desktop",
        CFBundleIconFile="DemoApp.icns", CFBundleShortVersionString=sys.argv[2],
        CFBundleVersion=sys.argv[3], NSHighResolutionCapable=True), file)
PY
codesign --force --sign - "$stage/Xui DemoApp.app"
codesign --verify --strict "$stage/Xui DemoApp.app"
ditto -c -k --keepParent "$stage/Xui DemoApp.app" "$archive"
