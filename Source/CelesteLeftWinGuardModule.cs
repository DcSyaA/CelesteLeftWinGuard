using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Celeste.Mod.CelesteLeftWinGuard;

/// <summary>
/// Blocks the left Windows key while Celeste owns the foreground window.
///
/// The hook runs on its own background thread with a GetMessage loop instead of relying on the
/// game's message pump. It decides once per physical key press whether to swallow the press, and
/// swallows the matching key-up as well, so Windows cannot open the Start menu on release.
/// </summary>
public class CelesteLeftWinGuardModule : EverestModule
{
    private const string LogTag = "CelesteLeftWinGuard";

    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const uint WmQuit = 0x0012;
    private const uint VkLeftWin = 0x5B;
    private const uint VkRightWin = 0x5C;

    public static CelesteLeftWinGuardModule Instance { get; private set; }

    public override Type SettingsType => typeof(CelesteLeftWinGuardSettings);

    public static CelesteLeftWinGuardSettings Settings => (CelesteLeftWinGuardSettings)Instance._Settings;

    private readonly LowLevelKeyboardProc _hookProc;
    private readonly ManualResetEventSlim _hookReady = new(false);
    private readonly object _threadGate = new();

    private Thread _hookThread;
    private IntPtr _hookHandle = IntPtr.Zero;
    private uint _hookThreadId;
    private volatile bool _stopping;

    // These are touched only by the hook thread. A press is either swallowed from key-down through
    // key-up, or passed through for its entire duration; focus changes mid-press cannot leave a
    // modifier stuck or let the key-up open the Start menu.
    private bool _leftWinIsDown;
    private bool _leftWinWasBlocked;
    private bool _rightWinIsDown;
    private bool _rightWinWasBlocked;

    public CelesteLeftWinGuardModule()
    {
        Instance = this;
        _hookProc = HookCallback;
    }

    public override void Load()
    {
        try
        {
            StartHookThread();
            Logger.Log(LogLevel.Info, LogTag, "Loaded: left Win is blocked by default while Celeste is the foreground window.");
        }
        catch (Exception ex)
        {
            Logger.Log(LogLevel.Error, LogTag, "Could not start the keyboard hook: " + ex);
        }
    }

    public override void Unload()
    {
        try
        {
            StopHookThread();
            Logger.Log(LogLevel.Info, LogTag, "Unloaded: keyboard hook removed.");
        }
        catch (Exception ex)
        {
            Logger.Log(LogLevel.Error, LogTag, "Error while stopping the keyboard hook: " + ex);
        }
    }

    private void StartHookThread()
    {
        lock (_threadGate)
        {
            if (_hookThread != null && _hookThread.IsAlive)
            {
                return;
            }

            _stopping = false;
            _leftWinIsDown = false;
            _leftWinWasBlocked = false;
            _rightWinIsDown = false;
            _rightWinWasBlocked = false;
            _hookReady.Reset();

            _hookThread = new Thread(HookThreadMain)
            {
                IsBackground = true,
                Name = "CelesteLeftWinGuard.Hook",
            };
            _hookThread.Start();

            // Wait briefly so installation failures are already logged before Load returns.
            _hookReady.Wait(3000);
        }
    }

    private void StopHookThread()
    {
        Thread thread;
        uint threadId;

        lock (_threadGate)
        {
            _stopping = true;
            thread = _hookThread;
            threadId = _hookThreadId;
            _hookThread = null;
        }

        if (thread == null)
        {
            return;
        }

        if (threadId != 0)
        {
            PostThreadMessage(threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        }

        if (!thread.Join(2000))
        {
            // Extremely unlikely fallback: make sure the hook cannot outlive the mod even if the
            // hook thread is stuck in a defender/AV callback. The thread is a background thread.
            var handle = _hookHandle;
            if (handle != IntPtr.Zero)
            {
                UnhookWindowsHookEx(handle);
                _hookHandle = IntPtr.Zero;
            }

            Logger.Log(LogLevel.Warn, LogTag, "Hook thread did not stop within 2 seconds.");
        }

        _hookThreadId = 0;
    }

    private void HookThreadMain()
    {
        _hookThreadId = GetCurrentThreadId();

        try
        {
            _hookHandle = InstallHook();
            if (_hookHandle == IntPtr.Zero)
            {
                var error = Marshal.GetLastWin32Error();
                Logger.Log(LogLevel.Error, LogTag, "SetWindowsHookEx(WH_KEYBOARD_LL) failed, Win32 error " + error + ".");
            }
            else
            {
                Logger.Log(LogLevel.Info, LogTag, "WH_KEYBOARD_LL hook installed on thread " + _hookThreadId + ".");
            }
        }
        catch (Exception ex)
        {
            Logger.Log(LogLevel.Error, LogTag, "Keyboard hook installation threw: " + ex);
        }
        finally
        {
            _hookReady.Set();
        }

        if (_hookHandle == IntPtr.Zero)
        {
            _hookThreadId = 0;
            return;
        }

        try
        {
            while (!_stopping)
            {
                var result = GetMessage(out var message, IntPtr.Zero, 0, 0);
                if (result == 0 || result == -1)
                {
                    break;
                }

                TranslateMessage(ref message);
                DispatchMessage(ref message);
            }
        }
        finally
        {
            var handle = _hookHandle;
            _hookHandle = IntPtr.Zero;
            if (handle != IntPtr.Zero)
            {
                UnhookWindowsHookEx(handle);
            }

            _hookThreadId = 0;
        }
    }

    private IntPtr InstallHook()
    {
        // For WH_KEYBOARD_LL the callback stays in this process. Passing the host module handle is
        // the conventional choice and works on .NET 8; passing IntPtr.Zero is a fallback accepted
        // by some Windows versions/configurations.
        var hook = SetWindowsHookEx(WhKeyboardLl, _hookProc, GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero)
        {
            hook = SetWindowsHookEx(WhKeyboardLl, _hookProc, IntPtr.Zero, 0);
        }

        return hook;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_stopping)
        {
            try
            {
                var message = wParam.ToInt32();
                var key = Marshal.PtrToStructure<KbdLlHookStruct>(lParam).VkCode;

                if (key == VkLeftWin)
                {
                    if (HandleWinKey(message, ref _leftWinIsDown, ref _leftWinWasBlocked, VkLeftWin))
                    {
                        return (IntPtr)1;
                    }
                }
                else if (key == VkRightWin)
                {
                    if (HandleWinKey(message, ref _rightWinIsDown, ref _rightWinWasBlocked, VkRightWin))
                    {
                        return (IntPtr)1;
                    }
                }
            }
            catch
            {
                // A hook callback must never throw into native code or break the hook chain.
            }
        }

        return CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private bool HandleWinKey(int message, ref bool isDown, ref bool wasBlocked, uint virtualKey)
    {
        var isKeyDown = message == WmKeyDown || message == WmSysKeyDown;
        var isKeyUp = message == WmKeyUp || message == WmSysKeyUp;
        if (!isKeyDown && !isKeyUp)
        {
            return false;
        }

        if (isKeyDown)
        {
            if (!isDown)
            {
                isDown = true;
                wasBlocked = ShouldBlock(virtualKey);
            }

            return wasBlocked;
        }

        var swallowUp = wasBlocked;
        isDown = false;
        wasBlocked = false;
        return swallowUp;
    }

    private bool ShouldBlock(uint virtualKey)
    {
        var settings = _Settings as CelesteLeftWinGuardSettings;
        if (settings == null || !settings.Enabled)
        {
            return false;
        }

        if (virtualKey == VkLeftWin && !settings.BlockLeftWin)
        {
            return false;
        }

        if (virtualKey == VkRightWin && !settings.BlockRightWin)
        {
            return false;
        }

        if (!settings.OnlyWhenCelesteIsForeground)
        {
            return true;
        }

        return IsCelesteForeground();
    }

    private static bool IsCelesteForeground()
    {
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        GetWindowThreadProcessId(foreground, out var processId);
        return processId == GetCurrentProcessId();
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public UIntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int PointX;
        public int PointY;
        public uint Private;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, IntPtr moduleHandle, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hookHandle);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hookHandle, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Msg message, IntPtr hwnd, uint filterMin, uint filterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref Msg message);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref Msg message);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint threadId, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentProcessId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string moduleName);
}
