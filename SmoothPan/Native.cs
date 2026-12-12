using System.Runtime.InteropServices;
using System.Text;

namespace SmoothPan;

internal static class Native
{
    internal const uint Touchpad = 5;
    internal const uint TouchpadMessageDevice = 0x10;
    internal const uint PointerFlagUp = 0x00040000;
    internal const uint MouseMove = 0x0001;
    internal const uint MouseMiddleDown = 0x0020;
    internal const uint MouseMiddleUp = 0x0040;
    internal const uint MouseWheel = 0x0800;
    internal const uint MouseMoveNoCoalesce = 0x2000;
    internal const nuint InjectedMarker = 0x5350414E;

    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] internal struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public Point Position;
        public uint Private;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct InputMessageSource
    { public uint DeviceType, OriginId; }
    [StructLayout(LayoutKind.Sequential)] internal struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }
    [StructLayout(LayoutKind.Explicit)] internal struct InputUnion
    { [FieldOffset(0)] public MouseInput Mouse; }
    [StructLayout(LayoutKind.Sequential)] internal struct Input
    {
        public uint Type;
        public InputUnion Value;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct PointerInfo
    {
        public uint Type, Id, FrameId, Flags;
        public nint Device, Target;
        public Point Pixel, Himetric, PixelRaw, HimetricRaw;
        public uint Time, HistoryCount;
        public int InputData;
        public uint KeyStates;
        public ulong PerformanceCount;
        public uint ButtonChange;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct TouchInfo
    {
        public PointerInfo Pointer;
        public uint Flags, Mask;
        public Rect Contact, ContactRaw;
        public uint Orientation, Pressure;
    }
    // x64 union alignment: POINTER_TOUCH_INFO is the largest union member.
    [StructLayout(LayoutKind.Explicit, Size = 152)] internal struct TypeInfo
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public TouchInfo Touch;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Transform
    { public float X, Y, Scale, Expansion, Rotation; }
    [StructLayout(LayoutKind.Sequential)] internal struct Output
    {
        public uint Id, Flags, Type;
        public float X, Y;
        public Transform Delta, Cumulative;
        public float VelocityX, VelocityY, VelocityExpansion, VelocityRotation;
        public uint Rails;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Configuration { public uint Id, Flags; }
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] internal delegate void OutputCallback(nint client, nint output);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] internal delegate nint Subclass(nint hwnd, uint msg, nuint wp, nint lp, nuint id, nuint data);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] internal delegate nint Hook(int code, nuint wp, nint lp);
    internal delegate bool EnumWindows(nint hwnd, nint data);

    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterTouchpadCapableWindow(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool enable);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterTouchpadCapableThread([MarshalAs(UnmanagedType.Bool)] bool enable);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetPointerType(uint id, out uint type);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetPointerFrameTouchpadInfoHistory(uint id, ref uint frames, ref uint pointers, [Out] TouchInfo[]? info);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SkipPointerFrameMessages(uint id);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetClientRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] internal static extern nint WindowFromPoint(Point point);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool IsChild(nint parent, nint child);
    [DllImport("user32.dll")] internal static extern bool EnumChildWindows(nint hwnd, EnumWindows callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassName(nint hwnd, StringBuilder name, int size);
    [DllImport("comctl32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowSubclass(nint hwnd, Subclass callback, nuint id, nuint data);
    [DllImport("comctl32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RemoveWindowSubclass(nint hwnd, Subclass callback, nuint id);
    [DllImport("comctl32.dll")] internal static extern nint DefSubclassProc(nint hwnd, uint msg, nuint wp, nint lp);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern nint SetWindowsHookEx(int hookType, Hook callback, nint module, uint threadId);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] internal static extern nint CallNextHookEx(nint hook, int code, nuint wp, nint lp);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCurrentInputMessageSource(out InputMessageSource source);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("ninput.dll")] internal static extern int CreateInteractionContext(out nint context);
    [DllImport("ninput.dll")] internal static extern int DestroyInteractionContext(nint context);
    [DllImport("ninput.dll")] internal static extern int RegisterOutputCallbackInteractionContext(nint context, OutputCallback callback, nint client);
    [DllImport("ninput.dll")] internal static extern int SetInteractionConfigurationInteractionContext(nint context, uint count, Configuration[] config);
    [DllImport("ninput.dll")] internal static extern int SetPropertyInteractionContext(nint context, uint property, uint value);
    // Microsoft documents ordinal 2507; this Windows build does not export the name.
    [DllImport("ninput.dll", EntryPoint = "#2507")]
    internal static extern int ProcessPointerFramesInteractionContext2(nint context, uint frames, uint pointers, TypeInfo[] info);
    [DllImport("ninput.dll")] internal static extern int StopInteractionContext(nint context);

    internal static string ClassName(nint hwnd)
    {
        var name = new StringBuilder(256);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString();
    }
    internal static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

    internal static void SendMouse(uint flags, int x = 0, int y = 0, int data = 0)
    {
        var input = new Input
        {
            Type = 0,
            Value = new InputUnion
            {
                Mouse = new MouseInput
                {
                    X = x,
                    Y = y,
                    Data = unchecked((uint)data),
                    Flags = flags,
                    ExtraInfo = InjectedMarker
                }
            }
        };
        if (SendInput(1, [input], Marshal.SizeOf<Input>()) != 1)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Cannot send middle-mouse input.");
    }

    internal static void SendWheel(int delta) => SendMouse(MouseWheel, data: delta);
}
