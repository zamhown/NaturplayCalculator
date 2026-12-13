using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace NaturplayCalculator.Desktop;

internal static class NativeGestures
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const nuint MagnifyEvents = 1u << 30;
    [DllImport(ObjC)] private static extern nint objc_getClass(string name);
    [DllImport(ObjC)] private static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint receiver, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint Send(nint receiver, nint selector, nint argument);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nint AddMonitor(nint receiver, nint selector, nuint mask, nint handler);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern double SendDouble(nint receiver, nint selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern Location SendLocation(nint receiver, nint selector);

    [StructLayout(LayoutKind.Sequential)]
    private struct Location { public double X, Y; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint MonitorCallback(nint block, nint nativeEvent);
    [StructLayout(LayoutKind.Sequential)]
    private struct BlockLiteral
    {
        public nint Isa;
        public int Flags, Reserved;
        public nint Invoke, Descriptor;
    }

    private static readonly MonitorCallback Callback = Dispatch;
    private static Func<Point, double, bool>? handler;
    private static XamlRoot? content;
    private static nint monitor, block, window;
    public static bool IsInstalled => monitor != 0;

    public static void Remove()
    {
        if (monitor != 0)
            Send(objc_getClass("NSEvent"), sel_registerName("removeMonitor:"), monitor);
        monitor = window = 0;
        handler = null; content = null;
    }

    public static bool Install(nint calculatorWindow, XamlRoot surface, Func<Point, double, bool> pinched)
    {
        if (!OperatingSystem.IsMacOS() || calculatorWindow == 0) return false;
        try
        {
            window = calculatorWindow; content = surface; handler = pinched;
            if (monitor != 0) return true;
            if (block == 0)
            {
                nint descriptor = Marshal.AllocHGlobal(IntPtr.Size * 3);
                Marshal.WriteIntPtr(descriptor, 0, 0);
                Marshal.WriteIntPtr(descriptor, IntPtr.Size, Marshal.SizeOf<BlockLiteral>());
                Marshal.WriteIntPtr(descriptor, IntPtr.Size * 2, Marshal.StringToHGlobalAnsi("@16@?0@8"));
                block = Marshal.AllocHGlobal(Marshal.SizeOf<BlockLiteral>());
                Marshal.StructureToPtr(new BlockLiteral
                {
                    Isa = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteGlobalBlock"),
                    Flags = (1 << 28) | (1 << 30),
                    Invoke = Marshal.GetFunctionPointerForDelegate(Callback), Descriptor = descriptor
                }, block, false);
            }
            monitor = AddMonitor(objc_getClass("NSEvent"), sel_registerName("addLocalMonitorForEventsMatchingMask:handler:"), MagnifyEvents, block);
            return monitor != 0;
        }
        catch (Exception error)
        {
            Debug.WriteLine($"Native pinch unavailable: {error}");
            return false;
        }
    }

    private static nint Dispatch(nint _, nint nativeEvent)
    {
        try
        {
            if (nativeEvent == 0 || handler == null || content == null || Send(nativeEvent, sel_registerName("window")) != window) return nativeEvent;
            var at = SendLocation(nativeEvent, sel_registerName("locationInWindow"));
            double magnification = SendDouble(nativeEvent, sel_registerName("magnification"));
            return handler(new Point(at.X, content.Size.Height - at.Y), magnification) ? 0 : nativeEvent;
        }
        catch (Exception error)
        {
            Debug.WriteLine($"Native pinch failed: {error}");
            return nativeEvent;
        }
    }
}
