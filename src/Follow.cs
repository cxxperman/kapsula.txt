// Kapsula — «остров» для Windows. Часть исходного кода: Follow.cs
// «Монитор → Где активное окно»: остров живёт на том мониторе, где окно, в котором вы работаете. Переходит только
// свёрнутым: не во время панели, мини-плеера, карточки, надписи в капсуле и записи экрана, не когда курсор у верхней
// кромки или над капсулой и не раньше, чем активное окно пробудет на другом мониторе секунду, — так остров не дёргается
// от Alt+Tab и меню «Пуск». Ключ «monitor» = «active»; номера мониторов значат то же, что и раньше.
// Масштаб: Kapsula понимает масштаб системы, а не каждого монитора (assets/kapsula.manifest без PerMonitorV2). Windows
// отдаёт ей все мониторы в этом одном масштабе и сама растягивает окно на мониторе с другим, поэтому место на новом
// мониторе считается тем же dpi острова (PlaceWindow) — так же, как при выборе «Монитор 2». Если когда-нибудь включить
// PerMonitorV2, PlaceWindow и Float.cs должны брать dpi нового монитора. Полоса dock.txt есть только на главном мониторе:
// после перехода UpdateBar решает заново, стоит ли остров в полосе.
using System;
using System.Text;
using System.Windows;
using WF = System.Windows.Forms;

namespace Kapsula
{
    partial class IslandWindow
    {
        public const int FollowActive = -2;     // MonitorIndex: «Где активное окно»
        public const int FollowDelayMs = 1000;  // столько активное окно должно пробыть на другом мониторе
        const double FollowEdge = 40;           // «курсор у кромки»: столько точек от верхнего края монитора и от капсулы
        // Мониторы — по имени устройства (\\.\DISPLAY2), а не по номеру: после подключения или отключения монитора и после
        // сна порядок в WF.Screen.AllScreens меняется, и номер указывал бы на другой монитор
        string followScreen;                    // где остров сейчас; null — главный
        string followTo;                        // на каком мониторе активное окно
        int followSince;                        // и с какого момента
        static readonly uint followSelf = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        // Значение ключа «monitor»: «active» — где активное окно, номер — этот монитор, всё остальное — главный (как раньше)
        public static int ParseMonitor(string v)
        {
            if (v == "active") return FollowActive;
            int n;
            return int.TryParse(v, out n) && n >= 0 ? n : -1;
        }

        public static string MonitorValue(int idx) { return idx == FollowActive ? "active" : idx.ToString(); }

        // Переходить ли: активное окно на другом мониторе (to) уже не меньше секунды, а остров спокоен
        public static bool FollowReady(int cur, int to, int seenMs, bool calm)
        {
            return to >= 0 && to != cur && seenMs >= FollowDelayMs && calm;
        }

        // Остров спокоен: свёрнут (state 0 — не мини-плеер, не панель, не карточка, не строка команд, не библиотека),
        // в капсуле нет надписи, курсор не у кромки и не над капсулой, ничего не занято (busy: тащат, перелетает,
        // идёт запись экрана, звонит таймер, снимок области)
        public static bool FollowCalm(int state, bool toast, bool cursorNear, bool busy)
        {
            return state == 0 && !toast && !cursorNear && !busy;
        }

        // Курсор у верхней кромки монитора: полоса FollowEdge точек по всей его ширине
        public static bool AtTopEdge(double x, double y, double left, double top, double right)
        {
            return x >= left && x < right && y >= top && y - top <= FollowEdge;
        }

        // Раз в полсекунды (OnTick). Номера мониторов для FollowReady — по свежему списку мониторов, каждый раз заново
        void FollowTick()
        {
            if (MonitorIndex != FollowActive || hwnd == IntPtr.Zero || GifRec) return;
            var all = WF.Screen.AllScreens;
            int cur = ScreenIndex(all, IslandScreen().DeviceName);   // монитора острова больше нет — остров на главном (IslandScreen)
            string toName = ActiveScreen();
            int to = ScreenIndex(all, toName), now = Environment.TickCount;
            if (toName != followTo) { followTo = toName; followSince = now; }
            if (to < 0 || to == cur) return;
            bool busy = dragging || glideOn || Recorder.Active || timerRinging || snipActive;
            if (!FollowReady(cur, to, unchecked(now - followSince), FollowCalm(state, toastOn, FollowCursorNear(), busy))) return;
            followScreen = toName;
            PlaceWindow();   // отцепленный остров встаёт на то же место нового монитора (доли рабочей области, Float.cs)
            UpdateBar();     // полоса dock.txt — только на главном мониторе
            SetTargets();
        }

        // Монитор окна, в котором вы работаете (имя устройства); null — не понять или не в счёт: окна нет или оно свёрнуто,
        // это окно самой kapsula.txt (настройки, зверёк, подсказки), рабочий стол (он на всех мониторах сразу) или игра и
        // видео на весь экран — от них остров всё равно прячется
        string ActiveScreen()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == hwnd || IsIconic(fg)) return null;
            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            if (pid == followSelf) return null;
            var sb = new StringBuilder(64);
            Native.GetClassName(fg, sb, 64);
            string c = sb.ToString();
            if (c == "Progman" || c == "WorkerW") return null;
            if (DevTxt.FullScreen.Ahead()) return null;
            return WF.Screen.FromHandle(fg).DeviceName;
        }

        // Номер монитора с этим именем устройства в списке all; нет такого — -1
        static int ScreenIndex(WF.Screen[] all, string device)
        {
            if (device == null) return -1;
            for (int i = 0; i < all.Length; i++) if (all[i].DeviceName == device) return i;
            return -1;
        }

        // Монитор по имени устройства; null или такого больше нет — null
        static WF.Screen ScreenByName(string device)
        {
            var all = WF.Screen.AllScreens;
            int i = ScreenIndex(all, device);
            return i >= 0 ? all[i] : null;
        }

        // Курсор у верхней кромки монитора острова или над капсулой (и отцепленной) — вы, может быть, идёте к острову
        bool FollowCursorNear()
        {
            Native.POINT pt;
            if (!Native.GetCursorPos(out pt)) return true;   // не узнали, где курсор, — остаёмся
            double px = pt.X / dpi, py = pt.Y / dpi;
            Rect sc = ScreenDip();
            if (AtTopEdge(px, py, sc.Left, sc.Top, sc.Right)) return true;
            double x = (px - Left) / Scale, y = (py - Top) / Scale;
            return Math.Abs(x - BaseW / 2) <= sw.X / 2 + FollowEdge && y >= -FollowEdge && y <= sh.X + FollowEdge;
        }
    }
}
