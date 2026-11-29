using static Xui.Runtime.MacOS.ObjC;

namespace Xui.Runtime.MacOS;

public static partial class AppKit
{
    /// <summary>Owns a pressure configuration for the duration of a native view assignment.</summary>
    internal ref struct NSPressureConfigurationRef
    {
        private static readonly Class Class = new(AppKit.Lib, "NSPressureConfiguration");
        private static readonly Sel InitWithPressureBehaviorSel = new("initWithPressureBehavior:");
        private nint self;

        public NSPressureConfigurationRef()
        {
            // NSPressureBehaviorPrimaryGeneric: a broad, single-stage pressure range for drawing.
            self = objc_msgSend_retIntPtr(Class.Alloc(), InitWithPressureBehaviorSel, (nint)2);
            if (self == 0) throw new ObjCException("NSPressureConfiguration initialization failed.");
        }

        public void Dispose()
        {
            if (self == 0) return;
            CoreFoundation.CFRelease(self);
            self = 0;
        }

        public static implicit operator nint(NSPressureConfigurationRef configuration) => configuration.self;
    }
}
