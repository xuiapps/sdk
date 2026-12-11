# DemoApp releases

The Tests workflow builds DemoApp after its test job passes. Pull requests get
Actions artifacts. A successful desktop build on main publishes the four desktop
packages and checksums as a GitHub prerelease. When Android signing is enabled,
the same release also requires the signed APK and iOS simulator bundle. Re-run failed jobs from the
original run to retain the same build number. Desktop packages use NativeAOT;
the ARM64 Android APK and Apple Silicon iOS Simulator bundle use Mono.
The simulator ZIP runs on a Mac with Xcode. Extract it and run
`xcrun simctl install booted "/path/to/DemoApp.Mobile.app"` with a booted simulator.

The Windows executables are unsigned. The macOS bundles have ad hoc signatures.
Public Developer ID distribution additionally requires a Developer ID Application
certificate, notarization and stapling. Windows Authenticode and Apple Developer ID
signing can be added independently of the Android signing setup.

## Enable Android signing for public prereleases

Create a GitHub environment called `demoapp-signing` in xuiapps/sdk and restrict
deployments to the main branch. Generate the **app signing key** on a trusted
computer outside the checkout. The command prompts for a password.

```sh
keytool -genkeypair -storetype PKCS12 -keystore demoapp-signing.p12 \
  -alias demoapp -keyalg RSA -keysize 4096 -validity 12000
keytool -list -v -keystore demoapp-signing.p12 -alias demoapp
```

Save an encrypted offline backup of the keystore and retain the password in a
password manager. Record the SHA256 certificate fingerprint printed by keytool.
From a signed-in GitHub CLI, run the following. Enter the PKCS12 password at
both password prompts. Paste the SHA256 fingerprint at the variable prompt.

```sh
base64 < demoapp-signing.p12 | tr -d '\n' | gh secret set ANDROID_KEYSTORE_BASE64 -R xuiapps/sdk --env demoapp-signing
gh secret set ANDROID_STORE_PASSWORD -R xuiapps/sdk --env demoapp-signing
gh secret set ANDROID_KEY_PASSWORD -R xuiapps/sdk --env demoapp-signing
gh variable set ANDROID_KEY_ALIAS -R xuiapps/sdk --env demoapp-signing --body demoapp
gh variable set ANDROID_CERT_SHA256 -R xuiapps/sdk --env demoapp-signing
```

After configuring the secrets and fingerprint, set the repository Actions variable
`DEMOAPP_ANDROID_SIGNING` to `true` to enable signing on subsequent main builds.
The signing job verifies the final APK certificate against that fingerprint.
On Play enrollment, choose the option to provide the existing app signing key
and follow Play Console's encrypted key export instructions. Register a separate
upload key for AAB submissions. Keep the application ID `com.xuiapps.DemoApp`.
The Tests workflow run number is the Android versionCode. Keep the workflow's
counter when evolving CI. Build a Play AAB with the next allocated versionCode
above the GitHub APK being upgraded (and every previous Play upload).
Test the transition by installing the GitHub APK, creating app data, then
updating via Play internal testing and checking that the data survives.

## Enable TestFlight for iPhones and iPads

Register the bundle ID and app in App Store Connect. Create an Apple Distribution
certificate and an App Store distribution profile for this app. On GitHub create
a main-only environment named `demoapp-apple`. Set its `APPLE_P12_BASE64`,
`APPLE_P12_PASSWORD` and `APPLE_PROFILE_BASE64` secrets from your exported
certificate with private key, its password and the provisioning profile. Store
the App Store Connect API private key (.p8 file contents) as `ASC_PRIVATE_KEY`.
Set environment variables `APPLE_SIGNING_IDENTITY` (the certificate's full
common name), `ASC_KEY_ID` and `ASC_ISSUER`. Enable the job by setting the
repository variable `DEMOAPP_TESTFLIGHT` to `true`. Each prerelease will then
trigger a signed device build and upload. Configure tester groups and external
beta review in App Store Connect. The IPA is distributed through TestFlight.
Set the optional repository variable `DEMOAPP_TESTFLIGHT_URL` to the public
TestFlight invitation URL to include it in GitHub release notes.
