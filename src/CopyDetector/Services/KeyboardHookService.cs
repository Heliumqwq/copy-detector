using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace CopyDetector.Services;

/// <summary>
/// 全局低级键盘钩子：只识别“单独按下 Ctrl+C”（不含 Shift / Alt / Win），
/// 并忽略按住不放产生的自动重复。
/// </summary>
public sealed class KeyboardHookService : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const uint WM_QUIT = 0x0012;

    private const int VK_C = 0x43;
    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr DwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int PtX;
        public int PtY;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern int GetMessage(out Msg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref Msg lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref Msg lpMsg);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly LowLevelKeyboardProc _proc;
    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hookHandle;
    private volatile bool _cKeyDown;
    private bool _disposed;

    /// <summary>在钩子线程上触发，订阅方需要自行切回 UI 线程。</summary>
    public event Action? CtrlCPressed;

    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    public KeyboardHookService()
    {
        _proc = HookCallback;
    }

    public bool Start()
    {
        if (_thread != null)
        {
            return IsRunning;
        }

        _ready.Reset();
        _thread = new Thread(ThreadProc)
        {
            IsBackground = true,
            Name = "CopyDetector.KeyboardHook"
        };
        _thread.Start();
        _ready.Wait(3000);
        return IsRunning;
    }

    private void ThreadProc()
    {
        _threadId = GetCurrentThreadId();
        _hookHandle = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hookHandle == IntPtr.Zero)
        {
            LastError = new Win32Exception(Marshal.GetLastWin32Error()).Message;
            IsRunning = false;
            _ready.Set();
            return;
        }

        IsRunning = true;
        _ready.Set();

        try
        {
            while (GetMessage(out Msg msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        finally
        {
            IsRunning = false;
            if (_hookHandle != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookHandle);
                _hookHandle = IntPtr.Zero;
            }
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            int message = wParam.ToInt32();

            if (info.VkCode == VK_C)
            {
                bool isDown = message == WM_KEYDOWN || message == WM_SYSKEYDOWN;
                bool isUp = message == WM_KEYUP || message == WM_SYSKEYUP;

                if (isDown)
                {
                    // 按住 C 不放时系统会连续发送 keydown，这里只认第一次。
                    if (!_cKeyDown)
                    {
                        _cKeyDown = true;
                        bool ctrl = IsKeyDown(VK_CONTROL);
                        bool shift = IsKeyDown(VK_SHIFT);
                        bool alt = IsKeyDown(VK_MENU);
                        bool win = IsKeyDown(VK_LWIN) || IsKeyDown(VK_RWIN);

                        if (ctrl && !shift && !alt && !win)
                        {
                            CtrlCPressed?.Invoke();
                        }
                    }
                }
                else if (isUp)
                {
                    _cKeyDown = false;
                }
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_threadId != 0)
        {
            PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }

        if (_thread != null && _thread.IsAlive)
        {
            _thread.Join(1500);
        }

        _ready.Dispose();
    }
}
