using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.System;

namespace NaturplayCalculator.Desktop;

/// <summary>
/// Consumes calculator keys before the focused WinUI text box processes them, as the
/// AppKit host does with a local event monitor. A keyboard hook on this UI thread sees
/// each key message as it is retrieved and before it is dispatched; a consumed key
/// therefore never reaches the text box and produces no character. Keys of other
/// windows, IME processing and keys the calculator does not claim keep their path.
/// </summary>
internal static unsafe partial class NativeKeyboard
{
    internal readonly record struct Key(VirtualKey Code, string Text, bool Command, bool Shift, bool Option);
    private const int KeyboardHook = 2, HookAction = 0, ProcessKey = 0xE5;
    private const int Shift = 0x10, Control = 0x11, Menu = 0x12;
    private const uint KeepKeyboardState = 4;
    private static Func<Key, bool>? handler;
    private static nint hook, window;
    public static bool IsInstalled => hook != 0;

    public static void Remove()
    {
        if (hook != 0) UnhookWindowsHookEx(hook);
        hook = window = 0;
        handler = null;
    }

    public static bool Install(nint calculatorWindow, Func<Key, bool> callback)
    {
        if (calculatorWindow == 0) return false;
        window = calculatorWindow; handler = callback;
        if (hook != 0) return true;
        hook = SetWindowsHookExW(KeyboardHook, &Dispatch, 0, GetCurrentThreadId());
        if (hook == 0) Debug.WriteLine($"Native calculator keyboard unavailable: {Marshal.GetLastPInvokeError()}");
        return hook != 0;
    }

    [UnmanagedCallersOnly]
    private static nint Dispatch(int code, nint key, nint state)
    {
        try
        {
            // A removed key-down message (bit 31 clear) for a focused part of this window.
            if (code == HookAction && ((long)state & 0x80000000) == 0 && handler is { } calculator && OwnsFocus()
                && Describe((int)key, (uint)(((long)state >> 16) & 0xFF)) is { } typed && calculator(typed)) return 1;
        }
        catch (Exception error)
        {
            // Never unwind a managed exception through the system message loop.
            Debug.WriteLine($"Native calculator key failed: {error}");
        }
        return CallNextHookEx(0, code, key, state);
    }

    private static bool OwnsFocus()
    {
        nint focus = GetFocus();
        return focus != 0 && (focus == window || IsChild(window, focus) != 0);
    }

    private static Key? Describe(int key, uint scan)
    {
        // An IME owns this key; composition keeps its native path.
        if (key == ProcessKey) return null;
        bool shift = GetKeyState(Shift) < 0, command = GetKeyState(Control) < 0, option = GetKeyState(Menu) < 0;
        var code = key switch
        {
            0x25 => VirtualKey.Left, 0x27 => VirtualKey.Right, 0x26 => VirtualKey.Up, 0x28 => VirtualKey.Down,
            0x08 => VirtualKey.Back, 0x2E => VirtualKey.Delete, 0x0D => VirtualKey.Enter,
            0x1B => VirtualKey.Escape, 0x24 => VirtualKey.Home, 0x23 => VirtualKey.End, _ => VirtualKey.None
        };
        return new Key(code, Character(key, scan), command, shift, option);
    }

    // The layout's character for this key with its Shift state, as AppKit reports it
    // for a Command shortcut: Ctrl+L reads "l", not a control character.
    private static string Character(int key, uint scan)
    {
        byte* keys = stackalloc byte[256];
        if (GetKeyboardState(keys) == 0) return "";
        keys[Control] = keys[0xA2] = keys[0xA3] = 0;
        char* text = stackalloc char[8];
        int count = ToUnicodeEx((uint)key, scan, keys, text, 8, KeepKeyboardState, GetKeyboardLayout(0));
        return count > 0 ? new string(text, 0, count) : "";
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint SetWindowsHookExW(int hook, delegate* unmanaged<int, nint, nint, nint> procedure, nint module, uint thread);
    [LibraryImport("user32.dll")]
    private static partial int UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nint key, nint state);
    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
    [LibraryImport("user32.dll")]
    private static partial nint GetFocus();
    [LibraryImport("user32.dll")]
    private static partial int IsChild(nint parent, nint child);
    [LibraryImport("user32.dll")]
    private static partial short GetKeyState(int key);
    [LibraryImport("user32.dll")]
    private static partial int GetKeyboardState(byte* keys);
    [LibraryImport("user32.dll")]
    private static partial nint GetKeyboardLayout(uint thread);
    [LibraryImport("user32.dll")]
    private static partial int ToUnicodeEx(uint key, uint scan, byte* keys, char* text, int capacity, uint flags, nint layout);
}
