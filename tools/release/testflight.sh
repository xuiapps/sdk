#!/usr/bin/env bash
# Runs only on a trusted macOS runner with the demoapp-apple environment.
set -euo pipefail
umask 077
stage=$(mktemp -d)
keychain="$stage/signing.keychain-db"
profiles="$HOME/Library/Developer/Xcode/UserData/Provisioning Profiles"
mkdir -p "$profiles" "$stage/api"
profile=""
cleanup() {
  security delete-keychain "$keychain" 2>/dev/null || true
  if [[ -n "$profile" ]]; then rm -f "$profile"; fi
  rm -rf "$stage"
}
trap cleanup EXIT
printf '%s' "$APPLE_P12" | base64 -D > "$stage/distribution.p12"
printf '%s' "$APPLE_PROFILE" | base64 -D > "$stage/app.mobileprovision"
security cms -D -i "$stage/app.mobileprovision" > "$stage/profile.plist"
uuid=$(/usr/libexec/PlistBuddy -c 'Print UUID' "$stage/profile.plist")
if [[ ! -e "$profiles/$uuid.mobileprovision" ]]; then
  profile="$profiles/$uuid.mobileprovision"
  cp "$stage/app.mobileprovision" "$profile"
fi
password=$(openssl rand -hex 32)
security create-keychain -p "$password" "$keychain"
security unlock-keychain -p "$password" "$keychain"
security set-keychain-settings -lut 7200 "$keychain"
security import "$stage/distribution.p12" -k "$keychain" -P "$APPLE_P12_PASSWORD" -T /usr/bin/codesign
security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" >/dev/null
dotnet publish "$app" -c Release -p:XuiMobileFramework=net10.0-ios -f net10.0-ios \
  -r ios-arm64 -p:UseMonoRuntime=true -p:UseInterpreter=false -p:BuildIpa=true \
  -p:CodesignKey="$APPLE_SIGNING_IDENTITY" -p:CodesignProvision="$uuid" \
  -p:CodesignKeychain="$keychain" -p:ApplicationVersion="$GITHUB_RUN_NUMBER" \
  -p:ApplicationDisplayVersion="0.0.$GITHUB_RUN_NUMBER" -o "$stage/publish"
printf '%s' "$ASC_PRIVATE_KEY" > "$stage/api/AuthKey_$ASC_KEY_ID.p8"
export API_PRIVATE_KEYS_DIR="$stage/api"
files=("$stage/publish/"*.ipa)
[[ ${#files[@]} == 1 && -s "${files[0]}" ]]
xcrun altool --upload-app --type ios --file "${files[0]}" \
  --apiKey "$ASC_KEY_ID" --apiIssuer "$ASC_ISSUER"
