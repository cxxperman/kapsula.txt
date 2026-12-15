// Kapsula — «остров» для Windows. Часть исходного кода: Interop.cs
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WF = System.Windows.Forms;
using Windows.Media.Control;

namespace Kapsula
{
    // ================================================================ WinAPI
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct FILETIME { public uint Low, High; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);   // -1 — любой программе
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint thread);
        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        // Сколько миллисекунд не было ввода с клавиатуры и мыши
        public static int IdleMs()
        {
            var li = new LASTINPUTINFO();
            li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            return GetLastInputInfo(ref li) ? unchecked(Environment.TickCount - (int)li.dwTime) : 0;
        }
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int idx);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int idx, IntPtr v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
        [DllImport("gdi32.dll")] public static extern int GetDeviceCaps(IntPtr dc, int index);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
        [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hibernate, bool force, bool wakeDisabled);
        [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint winIni);
        [StructLayout(LayoutKind.Sequential)] public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] public static extern bool PlaySound(string sound, IntPtr module, uint flags);

        public const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
        public const long WS_CAPTION = 0x00C00000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20;
        public const int WM_CLIPBOARDUPDATE = 0x031D, WM_HOTKEY = 0x0312, WM_DISPLAYCHANGE = 0x007E, WM_SETTINGCHANGE = 0x001A, SPI_SETWORKAREA = 0x002F;
        public const int SPI_GETCLIENTAREAANIMATION = 0x1042, SPI_SETCLIENTAREAANIMATION = 0x1043;   // «Эффекты анимации» Windows
        public const uint SND_ASYNC = 0x0001, SND_NODEFAULT = 0x0002, SND_ALIAS = 0x00010000, SND_SYSTEM = 0x00200000;

        // «Эффекты анимации» в Windows (Параметры → Специальные возможности → Визуальные эффекты). Спрашиваем саму Windows:
        // SystemParameters в WPF помнит прежнее значение, пока не обработает своё сообщение о смене
        public static bool WindowsAnimations()
        {
            try { int on = 1; if (SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref on, 0)) return on != 0; } catch { }
            return SystemParameters.ClientAreaAnimation;
        }

        // Режим экономии энергии (на ноутбуке — «Экономия заряда»): Windows сама убирает при нём прозрачность и лишнее движение
        public static bool EnergySaver()
        {
            try { SYSTEM_POWER_STATUS s; return GetSystemPowerStatus(out s) && s.SystemStatusFlag == 1; } catch { return false; }
        }
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        public static void Key(byte vk, bool up) { keybd_event(vk, 0, up ? 2u : 0u, UIntPtr.Zero); }
        public static void MediaKey(byte vk) { keybd_event(vk, 0, 1, UIntPtr.Zero); keybd_event(vk, 0, 1 | 2, UIntPtr.Zero); }
        public static void PasteIntoActiveWindow() { Key(0x11, false); Key(0x56, false); Key(0x56, true); Key(0x11, true); }
        public static ulong ToU64(FILETIME f) { return ((ulong)f.High << 32) | f.Low; }

        public static int RefreshRate()
        {
            try
            {
                IntPtr dc = GetDC(IntPtr.Zero);
                int hz = GetDeviceCaps(dc, 116);
                ReleaseDC(IntPtr.Zero, dc);
                return hz >= 30 && hz <= 1000 ? hz : 60;
            }
            catch { return 60; }
        }
    }

    // ==================================================== Звук (Core Audio)
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPERTYKEY { public Guid fmtid; public uint pid; }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p1, p2; }

    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceTopology
    {
        [PreserveSig] int GetConnectorCount(out uint count);
        [PreserveSig] int GetConnector(uint index, out IConnector connector);
    }

    [Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IConnector
    {
        [PreserveSig] int GetType(out int type);
        [PreserveSig] int GetDataFlow(out int flow);
        [PreserveSig] int ConnectTo(IConnector to);
        [PreserveSig] int Disconnect();
        [PreserveSig] int IsConnected([MarshalAs(UnmanagedType.Bool)] out bool connected);
        [PreserveSig] int GetConnectedTo(out IConnector to);
        [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KSPROPERTY { public Guid Set; public uint Id; public uint Flags; }

    [Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IKsControl
    {
        [PreserveSig] int KsProperty(ref KSPROPERTY property, int propertyLength, IntPtr data, int dataLength, out int bytesReturned);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr p);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr p);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
        [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    // ---- громкость отдельной программы (то же, что ползунки в «Микшере громкости» Windows)
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out IntPtr name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(IntPtr group, IntPtr context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig] int GetProcessId(out uint pid);
    }

    [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);   // BOOL в 4 байта, а не VARIANT_BOOL
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // Звук одной программы в микшере на «Главной»: все её потоки на устройстве вывода по умолчанию. У браузера их
    // несколько (вкладки, звуковой процесс), у программ на WebView2 звучит дочерний msedgewebview2 — всё это одна строка.
    class AppSound
    {
        public uint Pid;               // процесс программы, к которому отнесены её потоки (AppVolume.GroupPid)
        public string Process = "";    // имя exe без «.exe»
        public double Volume = -1;     // громкость 0…1 — самая громкая из её потоков; -1 — не прочиталась
        public bool Muted = true;      // «без звука» — только если выключены все её потоки
        public double Peak;            // громкость звука прямо сейчас, 0…1
        public readonly List<ISimpleAudioVolume> Vols = new List<ISimpleAudioVolume>();

        // Одна громкость на все потоки программы; true — хоть один поток её принял
        public bool SetVolume(double level)
        {
            bool any = false;
            Guid g = Guid.Empty;
            float f = (float)Math.Max(0, Math.Min(1, level));
            foreach (var v in Vols) { try { if (v.SetMasterVolume(f, ref g) == 0) any = true; } catch { } }
            if (any) Volume = f;
            return any;
        }

        public bool SetMuted(bool on)
        {
            bool any = false;
            Guid g = Guid.Empty;
            foreach (var v in Vols) { try { if (v.SetMute(on, ref g) == 0) any = true; } catch { } }
            if (any) Muted = on;
            return any;
        }

        // Потоки больше не нужны (микшер взял свежие или закрылся) — отпускаем их сразу, а не когда дойдёт сборщик мусора.
        // Тот же поток в свежем списке не пропадает: каждое получение потока из Windows держит его отдельно
        public void Release()
        {
            foreach (var v in Vols) Shell.Release(v);
            Vols.Clear();
        }
    }

    static class AppVolume
    {
        static List<ISimpleAudioVolume> cached = new List<ISimpleAudioVolume>();
        static string cachedFor;
        static int cachedAt;

        // Подходит ли процесс к названию плеера: «spotify» ↔ «SpotifyMusic», «chrome» ↔ «Chrome»
        public static bool Matches(string process, string player)
        {
            string p = (process ?? "").ToLowerInvariant(), k = (player ?? "").ToLowerInvariant();
            if (p.Length < 3 || k.Length < 3) return false;
            return p == k || p.Contains(k) || k.Contains(p);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public uint dwSize, cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID;
            public uint th32ModuleID, cntThreads, th32ParentProcessID; public int pcPriClassBase; public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        // Все процессы: номер → (номер родителя, имя без «.exe»)
        static Dictionary<uint, KeyValuePair<uint, string>> Snapshot()
        {
            var map = new Dictionary<uint, KeyValuePair<uint, string>>();
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return map;
            try
            {
                var e = new PROCESSENTRY32();
                e.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                if (Process32First(snap, ref e))
                    do
                    {
                        string n = e.szExeFile ?? "";
                        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                        map[e.th32ProcessID] = new KeyValuePair<uint, string>(e.th32ParentProcessID, n);
                    } while (Process32Next(snap, ref e));
            }
            finally { CloseHandle(snap); }
            return map;
        }

        static List<ISimpleAudioVolume> Find(string player)
        {
            int now = Environment.TickCount;
            if (cachedFor == player && unchecked(now - cachedAt) < 2500) return cached;
            var list = new List<ISimpleAudioVolume>();
            Dictionary<uint, KeyValuePair<uint, string>> procs = null;
            try
            {
                var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                IMMDevice dev;
                if (en.GetDefaultAudioEndpoint(0, 1, out dev) == 0 && dev != null)
                {
                    Guid iid = typeof(IAudioSessionManager2).GUID;
                    object o;
                    if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 && o != null)
                    {
                        IAudioSessionEnumerator sessions;
                        int n;
                        if (((IAudioSessionManager2)o).GetSessionEnumerator(out sessions) == 0 && sessions != null && sessions.GetCount(out n) == 0)
                            for (int i = 0; i < n; i++)
                            {
                                object s;
                                if (sessions.GetSession(i, out s) != 0 || s == null) continue;
                                uint pid;
                                var c2 = s as IAudioSessionControl2;
                                if (c2 == null || c2.GetProcessId(out pid) != 0 || pid == 0) continue;
                                var vol = s as ISimpleAudioVolume;
                                if (vol == null) continue;
                                // Звук плеера часто играет не он сам, а его дочерний процесс (у Cider и других программ
                                // на WebView2 это msedgewebview2), поэтому поднимаемся по цепочке родителей.
                                if (procs == null) procs = Snapshot();
                                uint cur = pid;
                                for (int depth = 0; depth < 5 && cur != 0; depth++)
                                {
                                    KeyValuePair<uint, string> info;
                                    if (!procs.TryGetValue(cur, out info)) break;
                                    if (Matches(info.Value, player)) { list.Add(vol); break; }
                                    cur = info.Key;
                                }
                            }
                    }
                }
            }
            catch { }
            cached = list; cachedFor = player; cachedAt = now;
            return list;
        }

        // Выводит ли программа звук прямо сейчас (её поток в микшере в состоянии «активен»).
        // В звонке Discord, Zoom и другие всё время воспроизводят голосовой поток, а вне звонка — молчат.
        public static bool SessionActive(string app) { return SessionPeak(app, 0) >= 0; }

        // Громкость звука программы прямо сейчас (0…1) среди её активных потоков; flow 0 — вывод, 1 — микрофон.
        // -1 — активных потоков нет.
        public static double SessionPeak(string app, int flow)
        {
            double best = -1;
            Dictionary<uint, KeyValuePair<uint, string>> procs = null;
            try
            {
                var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                IMMDeviceCollection col;
                if (en.EnumAudioEndpoints(flow, 1, out col) != 0 || col == null) return best;
                uint dn; col.GetCount(out dn);
                for (uint d = 0; d < dn; d++)
                {
                    IMMDevice dev;
                    if (col.Item(d, out dev) != 0 || dev == null) continue;
                    Guid iid = typeof(IAudioSessionManager2).GUID;
                    object o;
                    if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) continue;
                    IAudioSessionEnumerator sessions; int n;
                    if (((IAudioSessionManager2)o).GetSessionEnumerator(out sessions) != 0 || sessions == null || sessions.GetCount(out n) != 0) continue;
                    for (int i = 0; i < n; i++)
                    {
                        object s;
                        if (sessions.GetSession(i, out s) != 0 || s == null) continue;
                        var c2 = s as IAudioSessionControl2;
                        int st; uint pid;
                        if (c2 == null || c2.GetState(out st) != 0 || st != 1 || c2.GetProcessId(out pid) != 0 || pid == 0) continue;
                        if (procs == null) procs = Snapshot();
                        uint cur = pid;
                        for (int depth = 0; depth < 5 && cur != 0; depth++)
                        {
                            KeyValuePair<uint, string> info;
                            if (!procs.TryGetValue(cur, out info)) break;
                            if (Matches(info.Value, app))
                            {
                                float pk = 0;
                                var meter = s as IAudioMeterInformation;
                                if (meter != null) meter.GetPeakValue(out pk);
                                best = Math.Max(best, pk);
                                break;
                            }
                            cur = info.Key;
                        }
                    }
                }
            }
            catch { }
            return best;
        }
        // Процесс, который выводит звук плеера (у браузеров и WebView2 — их звуковой дочерний процесс); 0 — не нашли.
        // Активный поток предпочтительнее: у браузера бывает несколько сессий, звучит обычно одна.
        public static uint SessionPid(string app)
        {
            uint found = 0;
            Dictionary<uint, KeyValuePair<uint, string>> procs = null;
            try
            {
                var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                IMMDevice dev;
                if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return 0;
                Guid iid = typeof(IAudioSessionManager2).GUID;
                object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) return 0;
                IAudioSessionEnumerator sessions; int n;
                if (((IAudioSessionManager2)o).GetSessionEnumerator(out sessions) != 0 || sessions == null || sessions.GetCount(out n) != 0) return 0;
                for (int i = 0; i < n; i++)
                {
                    object s;
                    if (sessions.GetSession(i, out s) != 0 || s == null) continue;
                    var c2 = s as IAudioSessionControl2;
                    int st; uint pid;
                    if (c2 == null || c2.GetState(out st) != 0 || c2.GetProcessId(out pid) != 0 || pid == 0) continue;
                    if (procs == null) procs = Snapshot();
                    uint cur = pid;
                    for (int depth = 0; depth < 5 && cur != 0; depth++)
                    {
                        KeyValuePair<uint, string> info;
                        if (!procs.TryGetValue(cur, out info)) break;
                        if (Matches(info.Value, app))
                        {
                            if (st == 1) return pid;   // звучит прямо сейчас
                            if (found == 0) found = pid;
                            break;
                        }
                        cur = info.Key;
                    }
                }
            }
            catch { }
            return found;
        }

        // Процессы оболочки Windows: WebView2, который открыли они, — не часть «программы» для микшера
        static readonly string[] Hosts = { "explorer", "svchost", "sihost", "runtimebroker", "dllhost", "taskhostw", "services", "wininit", "winlogon", "smss", "csrss" };

        // Относится ли звук дочернего процесса к родителю: процессы браузера и Discord с тем же именем — к главному,
        // встроенный браузер Steam (steamwebhelper) — к Steam, msedgewebview2 — к программе, которая его открыла
        // (Cider, Teams), а не к оболочке Windows
        public static bool JoinsParent(string child, string parent)
        {
            string c = (child ?? "").ToLowerInvariant(), p = (parent ?? "").ToLowerInvariant();
            if (c.Length == 0 || p.Length == 0) return false;
            if (c == p || c == p + "webhelper") return true;
            return c == "msedgewebview2" && Array.IndexOf(Hosts, p) < 0;
        }

        // К какому процессу отнести звук процесса pid: поднимаемся по родителям, пока они — та же программа (JoinsParent).
        // procs — номер → (номер родителя, имя), как из Snapshot. Не больше восьми шагов: номера процессов переиспользуются,
        // и цепочка родителей может замкнуться
        public static uint GroupPid(uint pid, Dictionary<uint, KeyValuePair<uint, string>> procs)
        {
            uint cur = pid;
            for (int depth = 0; depth < 8; depth++)
            {
                KeyValuePair<uint, string> me, up;
                if (!procs.TryGetValue(cur, out me) || me.Key == 0 || me.Key == cur || !procs.TryGetValue(me.Key, out up)) break;
                if (!JoinsParent(me.Value, up.Value)) break;
                cur = me.Key;
            }
            return cur;
        }

        static readonly uint selfPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        // Снимок процессов для микшера: он опрашивает программы раз в секунду, а снимок нужен реже — раз в 4 секунды
        // и сразу, когда звучит процесс, которого в снимке ещё нет (только что запустился). pid — процесс потока;
        // snapped — свежий снимок в этом опросе уже брали: второй раз подряд он ничего нового не скажет
        static Dictionary<uint, KeyValuePair<uint, string>> mixerProcs;
        static int mixerProcsAt;

        static Dictionary<uint, KeyValuePair<uint, string>> MixerProcs(uint pid, ref bool snapped)
        {
            int now = Environment.TickCount, age = unchecked(now - mixerProcsAt);
            if (!snapped && (mixerProcs == null || age < 0 || age > 4000 || !mixerProcs.ContainsKey(pid))) { mixerProcs = Snapshot(); mixerProcsAt = now; snapped = true; }
            return mixerProcs;
        }

        // Все программы со звуком на устройстве вывода по умолчанию, как в «Микшере громкости» Windows: потоки склеены
        // по процессу программы (GroupPid). Без «Системных звуков», без самой kapsula.txt и без закрытых потоков.
        // Всё, что не ушло в список, отпускается сразу; потоки из списка отпускает тот, кто его взял (AppSound.Release)
        public static List<AppSound> Sessions()
        {
            var res = new List<AppSound>();
            var byPid = new Dictionary<uint, AppSound>();
            Dictionary<uint, KeyValuePair<uint, string>> procs = null;
            bool snapped = false;
            object en = null, dev = null, mgr = null, list = null;
            try
            {
                var enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                en = enumerator;
                IMMDevice device;
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return res;
                dev = device;
                Guid iid = typeof(IAudioSessionManager2).GUID;
                object o;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) return res;
                mgr = o;
                IAudioSessionEnumerator sessions; int n;
                if (((IAudioSessionManager2)o).GetSessionEnumerator(out sessions) != 0 || sessions == null) return res;
                list = sessions;
                if (sessions.GetCount(out n) != 0) return res;
                for (int i = 0; i < n; i++)
                {
                    object s;
                    if (sessions.GetSession(i, out s) != 0 || s == null) continue;
                    bool kept = false;
                    try
                    {
                        var c2 = s as IAudioSessionControl2;
                        var vol = s as ISimpleAudioVolume;
                        int st; uint pid;
                        // состояние 2 — поток закрыт (программа ушла); номер процесса 0 — «Системные звуки»
                        if (c2 == null || vol == null || c2.GetState(out st) != 0 || st == 2 || c2.GetProcessId(out pid) != 0 || pid == 0) continue;
                        if (procs == null || !procs.ContainsKey(pid)) procs = MixerProcs(pid, ref snapped);
                        uint root = GroupPid(pid, procs);
                        KeyValuePair<uint, string> info;
                        if (pid == selfPid || root == selfPid || !procs.TryGetValue(root, out info)) continue;   // свой звук и процессы, которых уже нет
                        AppSound a;
                        if (!byPid.TryGetValue(root, out a)) { a = new AppSound { Pid = root, Process = info.Value }; byPid[root] = a; res.Add(a); }
                        a.Vols.Add(vol);
                        kept = true;
                        float f; bool m;
                        if (vol.GetMasterVolume(out f) == 0 && f > a.Volume) a.Volume = f;
                        if (vol.GetMute(out m) != 0 || !m) a.Muted = false;
                        if (st == 1)
                        {
                            float pk;
                            var meter = s as IAudioMeterInformation;
                            if (meter != null && meter.GetPeakValue(out pk) == 0 && pk > a.Peak) a.Peak = pk;
                        }
                    }
                    finally { if (!kept) Shell.Release(s); }
                }
            }
            catch { }
            finally { Shell.Release(list); Shell.Release(mgr); Shell.Release(dev); Shell.Release(en); }
            return res;
        }

        // Громкость плеера от 0 до 1; -1 — у этого плеера нет своего звука в микшере
        public static double Get(string player)
        {
            try
            {
                double max = -1;
                foreach (var v in Find(player)) { float f; if (v.GetMasterVolume(out f) == 0 && f > max) max = f; }
                return max;
            }
            catch { cachedFor = null; return -1; }
        }

        public static bool Set(string player, double level)
        {
            try
            {
                bool any = false;
                Guid g = Guid.Empty;
                foreach (var v in Find(player)) { if (v.SetMasterVolume((float)Math.Max(0, Math.Min(1, level)), ref g) == 0) any = true; }
                return any;
            }
            catch { cachedFor = null; return false; }
        }
    }

    static class Audio
    {
        static IAudioEndpointVolume[] cache = new IAudioEndpointVolume[2];
        static int[] cachedAt = new int[2];
        static IAudioMeterInformation meter;
        static int meterAt;

        // Текущий пик громкости того, что играет на колонках (0..1). Звук не записывается.
        public static double Peak()
        {
            try
            {
                int now = Environment.TickCount;
                if (meter == null || unchecked(now - meterAt) > 5000)
                {
                    var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                    IMMDevice dev;
                    if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return 0;
                    Guid iid = typeof(IAudioMeterInformation).GUID;
                    object o;
                    if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return 0;
                    meter = o as IAudioMeterInformation;
                    meterAt = now;
                }
                float p;
                if (meter == null || meter.GetPeakValue(out p) != 0) { meter = null; return 0; }
                return p;
            }
            catch { meter = null; return 0; }
        }

        static IAudioEndpointVolume Endpoint(int flow)
        {
            int now = Environment.TickCount;
            if (cache[flow] != null && unchecked(now - cachedAt[flow]) < 5000) return cache[flow];
            cache[flow] = null;
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
            IMMDevice dev;
            if (en.GetDefaultAudioEndpoint(flow, flow == 0 ? 1 : 0, out dev) != 0 || dev == null) return null;
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            object o;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return null;
            cache[flow] = o as IAudioEndpointVolume;
            cachedAt[flow] = now;
            return cache[flow];
        }

        public static double GetVolume()
        {
            try { var e = Endpoint(0); if (e == null) return -1; float v; if (e.GetMasterVolumeLevelScalar(out v) != 0) { cache[0] = null; return -1; } return v; }
            catch { cache[0] = null; return -1; }
        }

        public static void SetVolume(double v)
        {
            try { var e = Endpoint(0); if (e == null) return; Guid g = Guid.Empty; e.SetMasterVolumeLevelScalar((float)Math.Max(0, Math.Min(1, v)), ref g); }
            catch { cache[0] = null; }
        }

        public static bool MicMuted()
        {
            try { var e = Endpoint(1); if (e == null) return false; bool m; e.GetMute(out m); return m; }
            catch { cache[1] = null; return false; }
        }

        public static void SetMicMuted(bool m)
        {
            try { var e = Endpoint(1); if (e == null) return; Guid g = Guid.Empty; e.SetMute(m, ref g); }
            catch { cache[1] = null; }
        }
    }
}
