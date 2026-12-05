using System;
using System.Collections.Generic;
using Xui.Core.Abstract;
using Xui.Runtime.IOS;
using static Xui.Runtime.IOS.ObjC;

namespace Xui.Runtime.IOS.Actual;

internal class IOSApplicationDelegate : NSObject
{
    internal static IOSApplicationDelegate? Current { get; private set; }
    private readonly List<IOSWindow> windows = [];
    private NSObject? connectedScene;
    internal nint ConnectedScene => connectedScene is null ? 0 : (nint)connectedScene;
    private bool started;
    [ThreadStatic]
    public static Application? ApplicationOnStack;

    public static unsafe new readonly Class Class = NSObject.Class
        .Extend("XUIIOSApplicationDelegate")
        .AddProtocol(Xui.Runtime.IOS.UIKit.UIApplicationDelegate)
        .AddMethod("init", Init)
        .AddMethod("application:willFinishLaunchingWithOptions:", ApplicationWillFinishLaunchingWithOptions)
        .AddMethod("application:didFinishLaunchingWithOptions:", ApplicationDidFinishLaunchingWithOptions)
        .Register();

    protected Xui.Core.Abstract.Application Application { get; }

    public IOSApplicationDelegate(nint self) : base(self)
    {
        this.Application = ApplicationOnStack!;
        Current = this;
    }

    public IOSApplicationDelegate() : base(Class.New())
    {
        this.Application = ApplicationOnStack!;
    }

    public IOSApplicationDelegate(Xui.Core.Abstract.Application application) : base(Class.New())
    {
        this.Application = application;
    }

    [MonoPInvokeCallback(typeof(IdSel_Id))]
    public static nint Init(nint self, nint sel)
    {
        // TRICKY: Entry from UIApplicationMain

        new IOSApplicationDelegate(self);
        Super super = new Super(self, NSObject.Class);
        ObjC.objc_msgSendSuper(ref super, sel);
        return self;
    }

    [MonoPInvokeCallback(typeof(IdSelIdId_Bool))]
    public static bool ApplicationWillFinishLaunchingWithOptions(nint self, nint sel, nint app, nint options) =>
        Marshalling.Get<IOSApplicationDelegate>(self)
            .ApplicationWillFinishLaunchingWithOptions();

    [MonoPInvokeCallback(typeof(IdSelIdId_Bool))]
    public static bool ApplicationDidFinishLaunchingWithOptions(nint self, nint sel, nint app, nint options) =>
        Marshalling.Get<IOSApplicationDelegate>(self)
            .ApplicationDidFinishLaunchingWithOptions();

    private bool ApplicationWillFinishLaunchingWithOptions()
    {
        return true;
    }

    private bool ApplicationDidFinishLaunchingWithOptions()
    {
        // Existing hosts without a scene manifest keep their legacy startup.
        var bundle = objc_msgSend_retIntPtr(new Class(ObjC.Lib, "NSBundle"), new Sel("mainBundle"));
        using var key = new CoreFoundation.CFStringRef("UIApplicationSceneManifest");
        if (objc_msgSend_retIntPtr(bundle, new Sel("objectForInfoDictionaryKey:"), key) == 0)
            StartOnce();
        return true;
    }

    private void StartOnce()
    {
        if (started) return;
        started = true;
        Application.Start();
    }

    internal void ConnectScene(nint scene)
    {
        connectedScene?.Dispose();
        // Own a retain until sceneDidDisconnect; callback arguments are borrowed.
        connectedScene = new NSObject(CoreFoundation.CFRetain(scene));
        foreach (var window in windows) window.ConnectScene(scene);
        StartOnce();
    }

    internal void DisconnectScene(nint scene)
    {
        if (connectedScene is null || (nint)connectedScene != scene) return;
        foreach (var window in windows) window.DisconnectScene();
        connectedScene.Dispose();
        connectedScene = null;
    }

    internal void SetSceneActive(nint scene, bool active)
    {
        if (connectedScene is null || (nint)connectedScene != scene) return;
        foreach (var window in windows) window.SetSceneActive(active);
    }

    internal void AddWindow(IOSWindow window)
    {
        windows.Add(window);
        if (connectedScene is not null) window.ConnectScene(connectedScene);
    }

    internal void RemoveWindow(IOSWindow window) => windows.Remove(window);
}
