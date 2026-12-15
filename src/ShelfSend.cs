// Kapsula — «остров» для Windows. Часть исходного кода: ShelfSend.cs
// «Отправить → Полка kapsula.txt» из Проводника. Ярлык в папке «Отправить» запускает Kapsula.exe с путями выделенных
// файлов. Если kapsula.txt уже работает, пути уходят в окно острова сообщением WM_COPYDATA, а этот запуск сразу выходит;
// остров кладёт файлы на полку и пишет «На полке · 3 файла». Версия работающей копии не важна: после обновления новый
// Kapsula.exe уже на месте, а прежняя копия работает до перезапуска — файлы берёт она. Формат сообщения меняется только
// вместе с Magic. Работающую копию из-за файлов никто не закрывает и не перезапускает. Ярлык создаёт и убирает только
// переключатель в настройках (раздел «Вкладки» → «Полка»).
// Проверочные копии (KAPSULA_TEST_STORE) узнают друг друга по своей папке настроек и настоящую Kapsula не задевают,
// а ярлык кладут в свою папку настроек, а не в настоящую «Отправить».
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Kapsula
{
    static class ShelfSend
    {
        public const int WM_COPYDATA = 0x004A;
        public const long Magic = 0x4B53484C;   // «KSHL»: в dwData — что это пути для полки, а не чужое сообщение
        public const string LinkName = "Полка kapsula.txt.lnk";   // так пункт и называется в меню «Отправить»
        const int MaxFiles = 1000, MaxBytes = 4 * 1024 * 1024;

        // Аргументы запуска — пути для полки? Только полные пути (C:\… или \\сервер\…) и ничего больше: любой ключ
        // (--wait после обновления, --capturable, --demo) — обычный запуск, null. Повторы убираются
        public static List<string> Paths(string[] args)
        {
            if (args == null || args.Length == 0) return null;
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string a in args)
            {
                if (!IsFull(a)) return null;
                if (seen.Add(a)) list.Add(a);
            }
            return list;
        }

        // Полный путь Windows: с буквой диска или сетевой, без запрещённых знаков (среди них и перевод строки — он разделяет пути)
        public static bool IsFull(string p)
        {
            if (string.IsNullOrEmpty(p) || p.Length > 32000 || p.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return false;
            if (p.StartsWith("\\\\")) return p.Length > 2 && p[2] != '\\';
            return p.Length >= 3 && char.IsLetter(p[0]) && p[1] == ':' && (p[2] == '\\' || p[2] == '/');
        }

        // Пути — в одну строку для WM_COPYDATA и обратно
        public static string Pack(List<string> files) { return string.Join("\n", files.ToArray()); }

        public static List<string> Unpack(string s)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in (s ?? "").Split('\n'))
                if (IsFull(p) && seen.Add(p) && list.Count < MaxFiles) list.Add(p);
            return list;
        }

        // Лежит ли путь на полке. Windows не различает «C:\A.txt» и «c:\a.txt» — и полка тоже
        public static bool OnShelf(List<string> shelf, string path)
        {
            foreach (string s in shelf) if (string.Equals(s, path, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Надпись в капсуле: «На полке · 3 файла»; все уже лежали на полке — «Уже на полке»; класть нечего — null
        public static string Text(int added, int total)
        {
            if (total <= 0) return null;
            if (added <= 0) return "Уже на полке";
            return "На полке · " + added + (char)0xA0 + TextTools.Plural(added, "файл", "файла", "файлов");
        }

        // Метка окна острова (SetProp), по которой второй запуск его находит. У проверочной копии — своя, по её папке настроек
        public static string PropName(string testStore)
        {
            if (string.IsNullOrEmpty(testStore)) return "Kapsula.Shelf";
            uint h = 2166136261;   // FNV-1a: одинаковый в любом процессе, в отличие от string.GetHashCode
            foreach (char c in testStore.TrimEnd('\\', '/').ToLowerInvariant()) { h ^= c; h *= 16777619; }
            return "Kapsula.Shelf." + h.ToString("x8");
        }

        static string MyProp { get { return PropName(Environment.GetEnvironmentVariable("KAPSULA_TEST_STORE")); } }

        // Папка ярлыка: настоящая «Отправить» (shell:sendto), у проверочной копии — папка SendTo в её папке настроек
        public static string LinkDir(string testStore)
        {
            if (!string.IsNullOrEmpty(testStore)) return Path.Combine(testStore, "SendTo");
            return Environment.GetFolderPath(Environment.SpecialFolder.SendTo);
        }

        public static string LinkPath(string dir) { return Path.Combine(dir, LinkName); }

        static string MyLink { get { return LinkPath(LinkDir(Environment.GetEnvironmentVariable("KAPSULA_TEST_STORE"))); } }

        public static bool LinkOn() { try { return File.Exists(MyLink); } catch { return false; } }

        // Создать или убрать ярлык — только по переключателю в настройках. null — получилось, иначе текст для человека
        public static string SetLink(bool on)
        {
            string lnk = MyLink;
            object wsh = null, sc = null;
            try
            {
                if (!on) { if (File.Exists(lnk)) File.Delete(lnk); return null; }
                Directory.CreateDirectory(Path.GetDirectoryName(lnk));
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                sc = wsh.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, wsh, new object[] { lnk });
                Type t = sc.GetType();
                t.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exe });
                t.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(exe) });
                t.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exe + ",0" });
                t.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { "Положить на полку kapsula.txt" });
                t.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                return null;
            }
            catch (Exception ex)
            {
                Store.LogError("ярлык «Отправить»", ex);
                return on ? "Не получилось добавить kapsula.txt в меню «Отправить»." : "Не получилось убрать kapsula.txt из меню «Отправить».";
            }
            finally { Shell.Release(sc); Shell.Release(wsh); }
        }

        // ---- окно острова: метка, по которой его находят, и приём путей. Если kapsula.txt запущена от администратора, а
        // «Отправить» — обычный запуск из Проводника, без разрешения Windows не пропустила бы WM_COPYDATA снизу вверх.
        // Чужое сообщение не пройдёт и так — его отсекает Magic, а пути проверяет Unpack
        public static void Mark(IntPtr hwnd)
        {
            try { SetProp(hwnd, MyProp, new IntPtr(1)); } catch { }
            try { ChangeWindowMessageFilterEx(hwnd, WM_COPYDATA, 1, IntPtr.Zero); } catch { }   // 1 — MSGFLT_ALLOW
        }
        public static void Unmark(IntPtr hwnd) { try { RemoveProp(hwnd, MyProp); } catch { } }

        // WM_COPYDATA с путями для полки? true — наше сообщение (files — годные пути, может быть и пустым)
        public static bool Read(IntPtr lParam, out List<string> files)
        {
            files = null;
            if (lParam == IntPtr.Zero) return false;
            CopyData cd;
            try { cd = (CopyData)Marshal.PtrToStructure(lParam, typeof(CopyData)); } catch { return false; }
            if (cd.dwData.ToInt64() != Magic) return false;
            files = new List<string>();
            if (cd.lpData == IntPtr.Zero || cd.cbData <= 0 || cd.cbData > MaxBytes || cd.cbData % 2 != 0) return true;
            try { files = Unpack(Marshal.PtrToStringUni(cd.lpData, cd.cbData / 2)); } catch { }
            return true;
        }

        // ---- второй запуск: отдать пути работающему острову. true — остров их принял
        public static bool Deliver(List<string> files)
        {
            IntPtr win = FindIsland(MyProp);
            if (win == IntPtr.Zero) return false;
            IntPtr mem = IntPtr.Zero;
            try
            {
                string s = Pack(files);
                mem = Marshal.StringToHGlobalUni(s);
                var cd = new CopyData { dwData = new IntPtr(Magic), cbData = s.Length * 2, lpData = mem };
                IntPtr res;
                // 0x0002 — SMTO_ABORTIFHUNG: зависший остров не держит Проводник
                if (SendMessageTimeout(win, WM_COPYDATA, IntPtr.Zero, ref cd, 0x0002, 5000, out res) == IntPtr.Zero) return false;
                return res.ToInt64() == 1;
            }
            catch { return false; }
            finally { if (mem != IntPtr.Zero) Marshal.FreeHGlobal(mem); }
        }

        // Окно острова с этой меткой в другом процессе Kapsula — любой версии, в которой есть полка из «Отправить»
        // (метку ставят только они)
        static IntPtr FindIsland(string prop)
        {
            IntPtr found = IntPtr.Zero;
            uint me = (uint)Process.GetCurrentProcess().Id;
            EnumProc f = delegate(IntPtr h, IntPtr l)
            {
                if (GetProp(h, prop) == IntPtr.Zero) return true;
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (pid == 0 || pid == me || !IsKapsula(pid)) return true;
                found = h;
                return false;
            };
            EnumWindows(f, IntPtr.Zero);
            GC.KeepAlive(f);
            return found;
        }

        // Окно с меткой — правда Kapsula: у её exe то же название продукта, что и у этого. Путь к exe — у самой системы
        // (IslandWindow.ProcessExe): MainModule у копии, запущенной от администратора, отказал бы в доступе
        static bool IsKapsula(uint pid)
        {
            try
            {
                string exe = IslandWindow.ProcessExe(pid);
                if (exe == null) return false;
                string mine = FileVersionInfo.GetVersionInfo(System.Reflection.Assembly.GetExecutingAssembly().Location).ProductName;
                return !string.IsNullOrEmpty(mine) && FileVersionInfo.GetVersionInfo(exe).ProductName == mine;
            }
            catch { return false; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CopyData { public IntPtr dwData; public int cbData; public IntPtr lpData; }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string name, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h, string name);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, ref CopyData l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr info);
    }

    partial class IslandWindow
    {
        public List<string> PendingShelf;   // kapsula.txt запустили из «Отправить»: эти файлы лягут на полку, когда окно готово

        // Окно готово (OnSourceInitialized): метка для второго запуска и файлы, с которыми запустили. Метку ставит обычный
        // запуск и проверочная копия со своей папкой настроек — проверочная с настоящими настройками файлов не берёт
        void ShelfSendInit()
        {
            if (Plain || Store.Test) ShelfSend.Mark(hwnd);
            if (PendingShelf == null) return;
            List<string> files = PendingShelf;
            PendingShelf = null;
            ClaudeAfter(1200, delegate { ShelfFromSendTo(files); });   // после первых кадров острова: надпись видна целиком
        }

        // WM_COPYDATA (WndProc): пути из второго запуска. Отвечаем сразу — пути уже скопированы из сообщения, а Проводник
        // не ждёт, пока остров проверит файлы и перерисуется
        bool ShelfMessage(IntPtr l)
        {
            List<string> files;
            if (!ShelfSend.Read(l, out files)) return false;
            ShelfFromSendTo(files);
            return true;
        }

        // Файлы из «Отправить» — на полку, как брошенные на остров: те, что уже лежат, не повторяются, пропавшие пропускаются.
        // Есть ли файлы, проверяем в фоне: сетевая папка или уснувший диск отвечают секундами, а остров не должен замирать
        void ShelfFromSendTo(List<string> files)
        {
            if (files == null || files.Count == 0) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var real = new List<string>();
                foreach (string f in files)
                    try { if (System.IO.File.Exists(f) || System.IO.Directory.Exists(f)) real.Add(f); } catch { }
                Dispatcher.BeginInvoke(new Action(delegate { ShelfTake(real); }));
            });
        }

        void ShelfTake(List<string> real)
        {
            int added = 0;
            foreach (string f in real)
                if (!ShelfSend.OnShelf(shelf, f)) { shelf.Add(f); added++; }
            if (added > 0) { SaveShelf(); RenderShelf(); }
            string text = ShelfSend.Text(added, real.Count);
            if (text != null) Toast(((char)0xE8F1).ToString(), text, null, -1, accent);
        }
    }
}
