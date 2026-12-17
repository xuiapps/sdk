# Tasks on a phone

Open DemoApp → Applications → Tasks. A simple task has a title and completion state. A checklist adds ordered steps. A shopping task groups items by aisle and moves checked items into Packed. Set a due time, reminder offsets and a writable calendar independently on each task. Linked events occupy 30 minutes from the due time. Dates in the editor use the device's local time zone.

## macOS device handoff

Use the repository's .NET 10 SDK, matching Xcode and Android SDK, and the existing DemoApp signing setup. From the repository root:

```sh
git switch feat/tasks-app
dotnet workload install maui-ios maui-android
project=Xui/Apps/DemoApp/DemoApp.Mobile.csproj
dotnet build "$project" -t:Run -f net10.0-ios -p:XuiMobileFramework=net10.0-ios -r ios-arm64 -p:_DeviceName=":v2:udid=$IOS_UDID"
dotnet build "$project" -t:Run -f net10.0-android -p:XuiMobileFramework=net10.0-android -r android-arm64
```

Set `IOS_UDID` to the connected iPhone identifier. The iOS device build needs a development provisioning profile for the DemoApp bundle identifier. Use one connected Android device or select it with the Android tooling.

## Device acceptance

1. Create a shopping task with items in two aisles. Change a quantity, pack one item, close and reopen DemoApp. Confirm quantities, grouping, progress and task identity survive.
2. Set the due time ten minutes ahead and request a reminder five minutes before. Allow notifications, background the app and lock the phone. Tap the notification and check the title of the task that opens. Repeat from a cold start. On Android, the inexact alarm can be delayed by power management.
3. Move the due time and replace the reminder. Confirm only the replacement fires. Complete the task before another reminder and confirm cancellation. Try denying permission and retrying through Settings.
4. Choose a writable test calendar. Save, inspect the event in Calendar, rename and reschedule the task, then verify the same event changed. Disable calendar integration and verify the event disappears. Check the same behavior when deleting the task.
5. On Android, reboot with a pending reminder. Unlock and check the reminder still fires. On iOS verify foreground presentation as well as a notification tap with DemoApp closed.

The Kit contracts are under `Xui/ToolKit/UI/Services`. DemoApp composes adapters in `Platform.cs`. Native implementations and permission declarations live under `Platforms/Android` and `Platforms/iOS`. The app stores the native event ID and scheduled offsets alongside the task, so edits can replace or cancel existing requests.

Run the portable acceptance tests with:

```sh
dotnet test Xui/Tests/Component/Xui.Tests.Component.csproj --filter 'FullyQualifiedName~TaskBookTest|FullyQualifiedName~TaskSchedulingTest|FullyQualifiedName~TasksRenderTest'
```
