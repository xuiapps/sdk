using System.Runtime.InteropServices;
using static Xui.Runtime.IOS.ObjC;

namespace Xui.Runtime.IOS.Actual;

/// <summary>Single-scene UIKit startup for Xui hosts, including iOS 27.</summary>
internal static unsafe class IOSSceneDelegate
{
    // UIKit owns instances. These static callbacks do not wrap or release its delegate.
    internal static readonly Class Class = NSObject.Class
        .Extend("XUIIOSSceneDelegate")
        .AddProtocol(new Protocol("UIWindowSceneDelegate"))
        .AddMethod("scene:willConnectToSession:options:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&Connect, "v@:@@@")
        .AddMethod("sceneDidDisconnect:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Disconnect, "v@:@")
        .AddMethod("sceneDidBecomeActive:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Activate, "v@:@")
        .AddMethod("sceneWillResignActive:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Deactivate, "v@:@")
        .Register();

    [UnmanagedCallersOnly]
    private static void Connect(nint self, nint selector, nint scene, nint session, nint options) =>
        IOSApplicationDelegate.Current!.ConnectScene(scene);

    [UnmanagedCallersOnly]
    private static void Disconnect(nint self, nint selector, nint scene) =>
        IOSApplicationDelegate.Current!.DisconnectScene(scene);

    [UnmanagedCallersOnly]
    private static void Activate(nint self, nint selector, nint scene) =>
        IOSApplicationDelegate.Current!.SetSceneActive(scene, true);

    [UnmanagedCallersOnly]
    private static void Deactivate(nint self, nint selector, nint scene) =>
        IOSApplicationDelegate.Current!.SetSceneActive(scene, false);
}
