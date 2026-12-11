# Build release packages

Build Xui DemoApp as a Windows executable, a macOS app bundle, an Android APK, or an iOS app for Simulator or TestFlight. The browser build produces a directory you can host on a website. Run the commands from the SDK repository root with .NET 10. The project paths, release property, icon assets, and packaging scripts below belong to DemoApp.

## Windows

On Windows, install the Visual Studio C++ desktop build tools and Windows SDK for the target architecture. Run this in PowerShell on an x64 build machine:

```powershell
dotnet publish Xui/Apps/DemoApp/DemoApp.Desktop.csproj -c Release -r win-x64 -p:XuiReleasePackage=true -o artifacts/win-x64
```

Distribute `artifacts/win-x64/DemoApp.Desktop.exe`. The NativeAOT build embeds the application icon and gallery images in the executable. Copy just the executable to an empty folder and double-click it to check that the gallery opens. For Windows on ARM, use a Windows ARM64 runner and replace both occurrences of `win-x64` with `win-arm64`. The workflow currently produces unsigned executables.

## macOS

Use a Mac with the Xcode command-line tools. On Apple Silicon, publish the executable and pass the output directory to the bundle script. The last two arguments set the visible version and bundle build number.

```sh
rid=osx-arm64
mkdir -p artifacts
dotnet publish Xui/Apps/DemoApp/DemoApp.Desktop.csproj -c Release -r "$rid" \
  -p:XuiReleasePackage=true -o "artifacts/$rid"
tools/release/package-macos.sh "artifacts/$rid" "artifacts/Xui-DemoApp-$rid.zip" 1.0.0 1
```

Use `rid=osx-x64` on an Intel Mac for the Intel build. Extract the ZIP and open **Xui DemoApp.app** in Finder. The script puts the executable in `Contents/MacOS`, the icon and assets in `Contents/Resources`, and the launch metadata in `Contents/Info.plist`. It applies an ad hoc signature. Public distribution with a verified developer identity requires Developer ID signing and notarization.

## Android

On Linux, set `JAVA_HOME` to JDK 21 and `ANDROID_HOME` to an Android SDK installation with the command-line tools. The native bridge and shader compiler use the NDK. These commands produce an ARM64 APK with Mono AOT:

```sh
dotnet workload install maui-android
"$ANDROID_HOME/cmdline-tools/latest/bin/sdkmanager" "platforms;android-36" "ndk;27.2.12479018"
dotnet publish Xui/Apps/DemoApp/DemoApp.Mobile.csproj -c Release \
  -p:XuiMobileFramework=net10.0-android -f net10.0-android -r android-arm64 \
  -p:UseMonoRuntime=true -p:RunAOTCompilation=true -p:AndroidEnableProfiledAot=false \
  -p:AndroidPackageFormats=apk -p:ApplicationVersion=1 -p:ApplicationDisplayVersion=1.0.0 \
  -p:AndroidNdkDirectory="$ANDROID_HOME/ndk/27.2.12479018" -o artifacts/android
```

The release signing input is `artifacts/android/com.xuiapps.DemoApp.apk`. Sign it with the permanent app signing key before sharing it with testers. To let a Google Play installation update this APK in place, keep the same application ID and app signing certificate, then issue a higher Android version code. Replace the example `ApplicationVersion=1` with the allocated version code for the release. The GitHub workflow sets it from the Tests workflow run number.

## iOS

Use a Mac with Xcode and a compatible .NET iOS workload. The release runner pairs Xcode 27.2 with .NET SDK and workload set 10.0.404. Select that Xcode installation and install the workload before building.

```sh
sudo xcode-select --switch /Applications/Xcode_27.2.app/Contents/Developer
dotnet workload install maui-ios --version 10.0.404
dotnet build Xui/Apps/DemoApp/DemoApp.Mobile.csproj -c Release \
  -p:XuiMobileFramework=net10.0-ios -f net10.0-ios -r iossimulator-arm64 \
  -p:UseMonoRuntime=true -p:UseInterpreter=false \
  -p:ApplicationVersion=1 -p:ApplicationDisplayVersion=1.0.0
```

The build produces a `.app` under `Xui/Apps/DemoApp/bin/Release/net10.0-ios/iossimulator-arm64/`. With an Apple Silicon iPhone simulator booted, install and launch it:

```sh
xcrun simctl install booted Xui/Apps/DemoApp/bin/Release/net10.0-ios/iossimulator-arm64/DemoApp.Mobile.app
xcrun simctl launch booted com.xuiapps.DemoApp
```

For physical iPhones and iPads, register the app in App Store Connect and configure its Apple Distribution certificate and provisioning profile. With those installed on the Mac, set `APPLE_SIGNING_IDENTITY` to the certificate's common name and `PROFILE_UUID` to the matching profile's UUID. Choose a fresh build number for each TestFlight upload.

```sh
dotnet publish Xui/Apps/DemoApp/DemoApp.Mobile.csproj -c Release \
  -p:XuiMobileFramework=net10.0-ios -f net10.0-ios -r ios-arm64 \
  -p:UseMonoRuntime=true -p:UseInterpreter=false -p:BuildIpa=true \
  -p:CodesignKey="$APPLE_SIGNING_IDENTITY" -p:CodesignProvision="$PROFILE_UUID" \
  -p:ApplicationVersion=1 -p:ApplicationDisplayVersion=1.0.0 -o artifacts/ios
```

Upload the signed `.ipa` to App Store Connect and distribute it through a TestFlight group. The optional TestFlight job performs this upload using the configured App Store Connect API key.

## Browser

Install the WebAssembly toolchain, then publish the static app:

```sh
dotnet workload install wasm-tools
dotnet publish Xui/Apps/DemoApp/DemoApp.Browser.csproj -c Release \
  -p:RunAOTCompilation=true -p:WasmStripILAfterAOT=true -o artifacts/demoapp-wasm
```

Deploy the contents of `artifacts/demoapp-wasm/wwwroot/` to your HTTP host. Keep the generated asset names and directory structure intact. For deployment under a subpath, see [Browser apps](../browser/index.md).

## Build with GitHub Actions

On a pull request, the Tests workflow runs the test suite, builds the native packages, and uploads CI artifacts. With signing enabled, a successful push to `main` attaches both Windows executables, both macOS bundles, the signed Android APK, the iOS simulator ZIP, and a checksum file to a GitHub prerelease. The Web workflow publishes the browser build separately. While mobile signing is deferred, the prerelease contains the four desktop downloads and their checksums. Mobile builds remain available as Actions artifacts. Set the repository variable `DEMOAPP_ANDROID_SIGNING` to `true` after configuring the Android signing credentials. Enable TestFlight when the Apple credentials are ready. See the [release signing instructions](https://github.com/xuiapps/sdk/blob/main/tools/release/README.md).
