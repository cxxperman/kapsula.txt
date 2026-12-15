// Kapsula — «остров» для Windows. Часть исходного кода: Explorer.cs
// Связь с модами Windhawk семьи dev.txt, которые работают внутри explorer.exe (исходники — в папке mods):
//  • devtxt-kapsula-start — одиночное нажатие Win и кнопка «Пуск» открывают библиотеку программ (Library.cs).
//    Мод ищет скрытое окно класса DevTxt.Kapsula.Bridge и шлёт ему сообщение devtxt.kapsula.library
//    (wParam: 1 — клавиша, 2 — кнопка «Пуск»). Окно есть, только пока kapsula.txt готова и включена настройка
//    explorerStart; окна нет — мод ничего не меняет, и «Пуск» у Windows свой.
//  • devtxt-kapsula-badges — значки непрочитанного на кнопках панели задач. kapsula.txt пишет их в именованную память
//    Local\devtxt.kapsula.badges и будит мод событием Local\devtxt.kapsula.badges.changed. Мод только читает.
// Без Windhawk и модов ничего не меняется: окно и память просто никто не читает.
// KAPSULA_TEST_BRIDGE=<суффикс> — для проверок: у окна, сообщения, памяти и события свои имена с этим суффиксом,
// чтобы проверочная копия не пересекалась с настоящей kapsula.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Kapsula
{
    static class ExplorerBridge
    {
        // ---- имена: общие для kapsula.txt и модов (mods/*.wh.cpp). Не менять — их знают моды
        public const string ClassBase = "DevTxt.Kapsula.Bridge";
        public const string LibraryMessageBase = "devtxt.kapsula.library";
        public const string BadgesBase = "Local\\devtxt.kapsula.badges";
        public const string ChangedSuffix = ".changed";

        // Источник нажатия в wParam сообщения devtxt.kapsula.library
        public const int FromKey = 1, FromButton = 2;

        // ---- память значков. Всё в порядке байтов x86 (little-endian):
        //   0: uint32 версия в начале записи, 4: uint32 версия в конце записи (seqlock: пишущий меняет первую, пишет
        //   данные, потом ставит вторую такой же; читающий берёт вторую, копирует, сверяет с первой — не совпали, читает снова),
        //   8: uint32 count — сколько записей, 12: записи по 524 байта, не больше 32:
        //   { wchar_t key[260] — имя exe в нижнем регистре без пути или AUMID, с нулём в конце; int32 value }.
        //   value: −1 — точка, 0 — нет, больше нуля — число (как есть: «99+» рисует мод).
        public const int VerBeginAt = 0, VerEndAt = 4, CountAt = 8, EntriesAt = 12;
        public const int KeyChars = 260, EntrySize = KeyChars * 2 + 4, MaxEntries = 32;
        public const int Size = EntriesAt + MaxEntries * EntrySize;

        // Суффикс проверочных имён (KAPSULA_TEST_BRIDGE): только латиница, цифры, «-» и «_», не длиннее 32; иначе null
        public static string Suffix { get { return CleanSuffix(Environment.GetEnvironmentVariable("KAPSULA_TEST_BRIDGE")); } }

        public static string CleanSuffix(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var b = new StringBuilder();
            foreach (char c in s)
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_') b.Append(c);
            if (b.Length == 0) return null;
            return b.Length > 32 ? b.ToString(0, 32) : b.ToString();
        }

        // Имя с проверочным суффиксом: «DevTxt.Kapsula.Bridge» → «DevTxt.Kapsula.Bridge.t1»
        public static string Name(string baseName, string suffix) { return suffix == null ? baseName : baseName + "." + suffix; }

        // Ключи программ на панели задач для счётчиков непрочитанного (IslandWindow: unreadDiscord, unreadSteam).
        // Те же программы, что сбрасывают счётчик в UnreadTick: Discord любой сборки и Vesktop, Steam и его окна (steamwebhelper)
        public static readonly string[] DiscordKeys = { "discord.exe", "discordptb.exe", "discordcanary.exe", "vesktop.exe", "com.squirrel.discord.discord", "com.squirrel.discordptb.discordptb", "com.squirrel.discordcanary.discordcanary" };
        public static readonly string[] SteamKeys = { "steam.exe", "steamwebhelper.exe" };

        // Что показать на панели задач: on — включены и «Значки непрочитанного на панели задач», и сам счётчик
        public static List<KeyValuePair<string, int>> BadgeEntries(bool on, int discord, int steam)
        {
            var list = new List<KeyValuePair<string, int>>();
            if (!on) return list;
            if (discord > 0) foreach (string k in DiscordKeys) list.Add(new KeyValuePair<string, int>(k, discord));
            if (steam > 0) foreach (string k in SteamKeys) list.Add(new KeyValuePair<string, int>(k, steam));
            return list;
        }

        // Весь блок памяти, кроме версий (они остаются нулями: их ставит Publish). Ключ — в нижнем регистре, не длиннее
        // 259 знаков, с нулём в конце; записей с пустым ключом и значением 0 нет; больше 32 — остальные отбрасываются
        public static byte[] Serialize(IList<KeyValuePair<string, int>> entries)
        {
            var b = new byte[Size];
            int n = 0;
            if (entries != null)
                foreach (var e in entries)
                {
                    if (n >= MaxEntries) break;
                    string key = (e.Key ?? "").Trim().ToLowerInvariant();
                    if (key.Length == 0 || e.Value == 0) continue;
                    if (key.Length > KeyChars - 1) key = key.Substring(0, KeyChars - 1);
                    int at = EntriesAt + n * EntrySize;
                    Encoding.Unicode.GetBytes(key, 0, key.Length, b, at);
                    BitConverter.GetBytes(e.Value).CopyTo(b, at + KeyChars * 2);
                    n++;
                }
            BitConverter.GetBytes((uint)n).CopyTo(b, CountAt);
            return b;
        }

        // Мод «Пуска» прислал нажатие, а библиотека так и не открылась (команда открыть была, а state не 5) —
        // отдаём родной «Пуск». Закрыли её или нажатие было дребезгом — ничего не нужно
        public static bool NeedNativeStart(int act, bool openAfter) { return act == Lib.DoOpen && !openAfter; }

        // Окно-приёмник нужно, только пока kapsula.txt готова и настройка explorerStart не выключена
        public static bool BridgeWanted(string storeValue, bool ready) { return ready && storeValue != "0"; }

        // ---- моды в настройках: в каталоге Windhawk их пока нет, кнопка в строке ведёт к исходнику на GitHub
        public const string StartModId = "devtxt-kapsula-start", BadgesModId = "devtxt-kapsula-badges";
        public static string ModUrl(string id) { return "https://github.com/" + Updater.Repo + "/blob/main/mods/" + id + ".wh.cpp"; }

        // На связи ли мод «Пуска». Он пишет только по нажатию Win или кнопки «Пуск», поэтому знаем лишь, когда он
        // откликался: в этом запуске — точное время (LastHeard), в прошлых — день, ключ explorerSeen (гггг-ММ-дд, раз в день)
        public const string SeenKey = "explorerSeen";
        public static DateTime LastHeard = DateTime.MinValue;

        static void Heard(DateTime now)
        {
            LastHeard = now;
            Store.Set(SeenKey, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        // Строка состояния мода «Пуска» под описанием в настройках; пусто — не показывать. on — explorerStart включена,
        // heard — отклик в этом запуске (MinValue — не было), seen — значение explorerSeen
        public static string StartStatus(bool on, DateTime heard, string seen, DateTime now)
        {
            if (!on) return "";
            var ru = CultureInfo.GetCultureInfo("ru-RU");
            if (heard != DateTime.MinValue)
                return "Мод на связи — откликнулся " + (heard.Date == now.Date ? "" : heard.ToString("d MMMM", ru) + " ") + "в " + heard.ToString("H:mm", ru) + ".";
            DateTime day;
            if (DateTime.TryParseExact(seen ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) && day <= now.Date)
            {
                string when = day == now.Date ? "сегодня" : day == now.Date.AddDays(-1) ? "вчера" : day.ToString("d MMMM", ru) + (day.Year != now.Year ? " " + day.Year : "");
                return "Мод откликался " + when + ". Нажмите Win, чтобы проверить.";
            }
            return "Мод пока не откликался. Нажмите Win: если открылся обычный «Пуск», мода нет или он выключен в Windhawk.";
        }

        // ---- работа

        static IslandWindow island;
        static string suffix;
        static bool started, stopped, badgesBroken;
        static IntPtr bridge;
        static uint libraryMsg;
        static WndProcFn proc;   // держим ссылку: окно зовёт её всё время жизни
        static ushort classAtom;
        static DispatcherTimer timer;
        static MemoryMappedFile mmf;
        static MemoryMappedViewAccessor view;
        static EventWaitHandle changed;
        static string lastBadges;
        static uint seq;

        public static void Start(IslandWindow w)
        {
            if (started) return;
            started = true;
            island = w;
            suffix = Suffix;
            try { libraryMsg = RegisterWindowMessageW(Name(LibraryMessageBase, suffix)); } catch (Exception ex) { Store.LogError("связь с explorer", ex); }
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += delegate { Sync(); };
            timer.Start();
            if (Application.Current != null) Application.Current.Exit += delegate { Stop(); };
            Sync();
        }

        // Сверить окно-приёмник с настройкой и записать значки (только если они поменялись). В потоке окна
        public static void Sync()
        {
            if (!started || stopped || island == null) return;
            try { SetBridge(BridgeWanted(Store.Get("explorerStart"), true)); } catch (Exception ex) { Store.LogError("окно для explorer", ex); }
            try { island.ExplorerBadges(); } catch (Exception ex) { Store.LogError("значки для explorer", ex); }
        }

        public static void Stop()
        {
            if (!started || stopped) return;
            if (view != null) try { WriteBadges(new List<KeyValuePair<string, int>>()); } catch { }   // моду — «значков нет»
            stopped = true;
            if (timer != null) timer.Stop();
            try { SetBridge(false); } catch { }
            try { if (view != null) view.Dispose(); } catch { }
            try { if (mmf != null) mmf.Dispose(); } catch { }
            try { if (changed != null) changed.Close(); } catch { }
            view = null; mmf = null; changed = null;
        }

        // ---- окно-приёмник

        static void SetBridge(bool want)
        {
            if (want == (bridge != IntPtr.Zero)) return;
            if (!want)
            {
                IntPtr h = bridge;
                bridge = IntPtr.Zero;
                DestroyWindow(h);
                return;
            }
            if (libraryMsg == 0) return;
            IntPtr inst = GetModuleHandleW(null);
            string cls = Name(ClassBase, suffix);
            if (classAtom == 0)
            {
                proc = WndProc;
                var wc = new WNDCLASSEX { cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEX)), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = inst, lpszClassName = cls };
                classAtom = RegisterClassExW(ref wc);
                if (classAtom == 0) { Store.LogError("окно для explorer", new System.ComponentModel.Win32Exception()); return; }
            }
            // обычное невидимое окно (не message-only): мод ищет его FindWindowW, а та окна только для сообщений не видит
            bridge = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, cls, "kapsula.txt", WS_POPUP, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, inst, IntPtr.Zero);
            if (bridge == IntPtr.Zero) { Store.LogError("окно для explorer", new System.ComponentModel.Win32Exception()); return; }
            // kapsula.txt запущена от администратора — сообщение из explorer всё равно доходит
            try { ChangeWindowMessageFilterEx(bridge, libraryMsg, 1, IntPtr.Zero); } catch { }
        }

        static IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (msg == libraryMsg && libraryMsg != 0)
                {
                    int from = (int)(long)wParam;
                    try { Heard(DateTime.Now); } catch { }   // мод на связи — для строки в настройках
                    IslandWindow w = island;
                    if (w != null) w.Dispatcher.BeginInvoke(new Action(delegate { w.ExplorerLibrary(from); }));
                    return IntPtr.Zero;
                }
            }
            catch { }
            return DefWindowProcW(hwnd, msg, wParam, lParam);
        }

        // Родной «Пуск»: Ctrl+Esc. Мод его не перехватывает (это не одиночный Win), так что петли нет
        public static void NativeStart()
        {
            // проверочная копия настоящий «Пуск» не открывает: только отмечает в своей папке настроек
            if (suffix != null) { try { System.IO.File.AppendAllText(System.IO.Path.Combine(Store.Dir, "explorer-test.log"), "native start\r\n"); } catch { } return; }
            var inputs = new INPUT[]
            {
                Key(0x11, 0), Key(0x1B, 0), Key(0x1B, KEYEVENTF_KEYUP), Key(0x11, KEYEVENTF_KEYUP)
            };
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        static INPUT Key(ushort vk, uint flags)
        {
            var i = new INPUT { type = 1 };
            i.ki.wVk = vk;
            i.ki.dwFlags = flags;
            return i;
        }

        // ---- память значков

        public static void WriteBadges(IList<KeyValuePair<string, int>> entries)
        {
            if (!started || stopped || badgesBroken) return;
            byte[] data = Serialize(entries);
            string sig = Convert.ToBase64String(data, CountAt, Size - CountAt);
            if (sig == lastBadges) return;   // только когда что-то поменялось
            if (!Open()) return;
            seq++;
            if (seq == 0) seq = 1;
            view.Write(VerBeginAt, seq);
            Thread.MemoryBarrier();
            view.WriteArray(CountAt, data, CountAt, Size - CountAt);
            Thread.MemoryBarrier();
            view.Write(VerEndAt, seq);
            view.Flush();
            lastBadges = sig;
            try { changed.Set(); } catch { }
        }

        static bool Open()
        {
            if (view != null) return true;
            string name = Name(BadgesBase, suffix);
            try
            {
                // доступ — у текущего пользователя: explorer работает от него, даже если kapsula.txt запущена от администратора
                SecurityIdentifier me = WindowsIdentity.GetCurrent().User;
                MemoryMappedFileSecurity ms = null;
                EventWaitHandleSecurity es = null;
                if (me != null)
                {
                    ms = new MemoryMappedFileSecurity();
                    ms.AddAccessRule(new AccessRule<MemoryMappedFileRights>(me, MemoryMappedFileRights.FullControl, AccessControlType.Allow));
                    es = new EventWaitHandleSecurity();
                    es.AddAccessRule(new EventWaitHandleAccessRule(me, EventWaitHandleRights.FullControl, AccessControlType.Allow));
                }
                mmf = ms != null ? MemoryMappedFile.CreateOrOpen(name, Size, MemoryMappedFileAccess.ReadWrite, MemoryMappedFileOptions.None, ms, System.IO.HandleInheritability.None)
                                 : MemoryMappedFile.CreateOrOpen(name, Size);
                view = mmf.CreateViewAccessor(0, Size, MemoryMappedFileAccess.ReadWrite);
                bool created;
                changed = es != null ? new EventWaitHandle(false, EventResetMode.AutoReset, name + ChangedSuffix, out created, es)
                                     : new EventWaitHandle(false, EventResetMode.AutoReset, name + ChangedSuffix);
                // память могла остаться от прошлого запуска (её держит мод) — версии продолжаем с того, что там
                seq = Math.Max(view.ReadUInt32(VerBeginAt), view.ReadUInt32(VerEndAt));
                return true;
            }
            catch (Exception ex)
            {
                Store.LogError("значки для explorer", ex);
                try { if (view != null) view.Dispose(); } catch { }
                try { if (mmf != null) mmf.Dispose(); } catch { }
                view = null; mmf = null; changed = null;
                badgesBroken = true;   // больше не пробуем до перезапуска: без памяти kapsula.txt работает как раньше
                return false;
            }
        }

        // ---- Win32
        const uint WS_POPUP = 0x80000000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, KEYEVENTF_KEYUP = 0x2;

        delegate IntPtr WndProcFn(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public uint cbSize, style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground;
            public string lpszMenuName, lpszClassName;
            public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        // INPUT на x64: type, выравнивание до 8 и объединение размером с MOUSEINPUT (32 байта)
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassExW(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowExW(uint exStyle, string cls, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr info);
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
    }

    partial class IslandWindow
    {
        // Мод «Пуска» прислал нажатие Win или кнопки «Пуск» (ExplorerBridge): библиотека открывается или закрывается,
        // как по команде library.toggle. Не открылась — родной «Пуск»
        public void ExplorerLibrary(int from)
        {
            int now = Environment.TickCount;
            int act = Lib.ToggleAction(state == 5, Lib.Since(libToggleAt, now), Lib.Since(libAutoCloseAt, now));
            bool open = false;
            try { open = ToggleLibrary(""); } catch (Exception ex) { Store.LogError("библиотека из explorer", ex); }
            if (ExplorerBridge.NeedNativeStart(act, open)) ExplorerBridge.NativeStart();
        }

        // Значки на панели задач — из тех же счётчиков непрочитанного, что на острове и в kapsula.unread
        public void ExplorerBadges()
        {
            bool on = Store.Get("explorerBadges") != "0" && Store.Get("unread") != "0";
            ExplorerBridge.WriteBadges(ExplorerBridge.BadgeEntries(on, unreadDiscord, unreadSteam));
        }

        // Проверки: --unreadtest D,S — столько непрочитанного из Discord и Steam сразу после запуска
        public string TestUnread;

        void ApplyTestUnread()
        {
            if (TestUnread == null) return;
            string[] p = TestUnread.Split(',');
            int d, s;
            if (p.Length > 0 && int.TryParse(p[0], out d)) unreadDiscord = Math.Max(0, d);
            if (p.Length > 1 && int.TryParse(p[1], out s)) unreadSteam = Math.Max(0, s);
            TestUnread = null;
        }

        public void ExplorerStart()
        {
            ApplyTestUnread();
            ExplorerBridge.Start(this);
        }
    }
}
