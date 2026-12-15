// Kapsula — «остров» для Windows. Часть исходного кода: PlayerGestures.cs
// Плеер на острове: щелчок по обложке выводит вперёд окно программы, которая играет (Cider, Spotify, браузер), а
// горизонтальная прокрутка над плеером — наклон колёсика или свайп двумя пальцами по тачпаду — листает треки,
// а с зажатым Shift перематывает трек на 10 секунд.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Kapsula
{
    // ---- окно плеера
    static class PlayerWindow
    {
        // Подходит ли окно к плееру, который сейчас играет: 0 — нет, больше — лучше. source — системное имя плеера
        // (MediaInfo.Source), process — имя процесса окна без «.exe», title — заголовок окна, track — название трека.
        // Процесс узнаём, как звук плеера (AppVolume.Matches): «Spotify.exe» ↔ Spotify, хеш Firefox ↔ firefox; или имя
        // процесса прямо в системном имени («sh.cider…» ↔ Cider). У браузера окон много — лучше то, где в заголовке
        // играющий трек: там выбрана вкладка с плеером
        public static int Score(string source, string process, string title, string track)
        {
            string src = (source ?? "").ToLowerInvariant(), p = (process ?? "").ToLowerInvariant();
            if (src.Length == 0 || p.Length < 3) return 0;
            if (!AppVolume.Matches(p, MediaWatcher.PrettyName(source)) && !(p.Length >= 4 && src.Contains(p))) return 0;
            string t = (track ?? "").Trim().ToLowerInvariant();
            return t.Length > 1 && (title ?? "").ToLowerInvariant().Contains(t) ? 2 : 1;
        }

        // Плеер из магазина: системное имя — «пакет_издатель!приложение», его запускают через shell:AppsFolder.
        // Только безопасные знаки: имя уходит в командную строку explorer.exe
        public static bool Packaged(string source)
        {
            if (string.IsNullOrEmpty(source) || source.Length > 200) return false;
            int bang = source.IndexOf('!');
            if (bang <= 0 || bang == source.Length - 1 || source.IndexOf('_') < 0 || source.IndexOf('_') > bang) return false;
            foreach (char c in source)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-' || c == '!')) return false;
            return true;
        }

        // Видимое окно плеера верхнего уровня (не всплывающее, не служебное, не наше); среди равных — верхнее. Нет — Zero
        public static IntPtr Find(string source, string track)
        {
            IntPtr best = IntPtr.Zero;
            int bestScore = 0;
            int me;
            using (var cur = Process.GetCurrentProcess()) me = cur.Id;
            var names = new Dictionary<uint, string>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true;   // 4 = GW_OWNER: всплывающие окна не нужны
                if ((GetWindowLongW(h, -20) & 0x80) != 0) return true;                     // GWL_EXSTYLE, WS_EX_TOOLWINDOW
                var sb = new StringBuilder(512);
                GetWindowText(h, sb, 512);
                string title = sb.ToString();
                if (title.Length == 0) return true;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == (uint)me) return true;
                string pn;
                if (!names.TryGetValue(pid, out pn)) { try { using (var p = Process.GetProcessById((int)pid)) pn = p.ProcessName; } catch { pn = ""; } names[pid] = pn; }
                int s = Score(source, pn, title, track);
                if (s > bestScore) { bestScore = s; best = h; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        // Вперёд; свёрнутое — развернуть. Щелчок только что был по острову — Windows разрешает нам сменить активное окно
        public static void Bring(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9);   // SW_RESTORE
            Native.SetForegroundWindow(h);
        }

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int index);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
    }

    // ---- горизонтальный жест → трек вперёд или назад. Наклон колёсика шлёт по 120 за щелчок, тачпад — много мелких
    // сдвигов подряд (и ещё инерцию после того, как пальцы ушли). Сдвиги копятся, пока идут без паузы дольше GapMs.
    // Срабатывает один раз за жест: щелчок колёсика — сразу, тачпад — когда набралось TouchNeed, и только если вбок
    // вдвое больше, чем вверх-вниз за тот же жест: прокрутка громкости с лёгким уводом вбок трек не листает.
    // Хвост сработавшего жеста ничего не листает, пока сдвиги не стихнут
    class TrackSwipe
    {
        public const int Notch = 120, TouchNeed = 240, GapMs = 250;
        int h, v, lastAt;
        bool any, fired;

        // Сдвиг вбок (WM_MOUSEHWHEEL: больше нуля — вправо, свайп пальцами влево). 1 — следующий трек, −1 — предыдущий, 0 — ничего
        public int Horizontal(int delta, int now)
        {
            Step(now);
            if (fired || delta == 0) return 0;
            h += delta;
            int need = Math.Abs(delta) >= Notch ? Notch : TouchNeed;
            if (Math.Abs(h) < need || Math.Abs(h) < 2 * Math.Abs(v)) return 0;
            fired = true;
            return h > 0 ? 1 : -1;
        }

        // Колёсико вверх-вниз над островом — в счёт того же жеста
        public void Vertical(int delta, int now)
        {
            Step(now);
            v += delta;
        }

        // Пауза дольше GapMs — новый жест. По разности, а не по сравнению: через 25 дней работы Windows счётчик уходит в минус
        void Step(int now)
        {
            int gap = unchecked(now - lastAt);
            if (!any || gap < 0 || gap > GapMs) { h = 0; v = 0; fired = false; }
            any = true;
            lastAt = now;
        }
    }

    partial class IslandWindow
    {
        readonly TrackSwipe swipe = new TrackSwipe();

        // Щелчок по обложке в мини-плеере и в плеере «Главной»: окно плеера — вперёд. Окна нет, а плеер из магазина —
        // запуск по его имени: Windows выводит уже открытую программу. Панель при этом не сворачивается, как после ярлыков
        void ShowPlayerApp()
        {
            if (media == null || !media.Has || string.IsNullOrEmpty(media.Source)) return;
            IntPtr h = IntPtr.Zero;
            try { h = PlayerWindow.Find(media.Source, media.Title); } catch (Exception ex) { Store.LogError("окно плеера", ex); }
            if (h != IntPtr.Zero) { PlayerWindow.Bring(h); return; }
            if (PlayerWindow.Packaged(media.Source)) { LibStart("explorer.exe", "shell:AppsFolder\\" + media.Source, "player " + media.Source); return; }
            Toast(((char)0xE8D6).ToString(), "Окно " + MediaWatcher.DisplayName(media.Source) + " не найдено", null, -1, null);
        }

        // Обложка: подсказка «Открыть …» и щелчок. e.Handled — иначе щелчок дойдёт до мини-плеера и раскроет панель
        void CoverOpens(System.Windows.Controls.Border cover)
        {
            cover.Cursor = System.Windows.Input.Cursors.Hand;
            cover.MouseLeftButtonDown += delegate(object s, System.Windows.Input.MouseButtonEventArgs e) { e.Handled = true; ShowPlayerApp(); };
            Fx.Press(cover, 0.95);
        }

        bool compactTrack;   // свёрнутая капсула сейчас показывает играющий трек, а не таймер, звонок или встречу (RenderCompactCore)
        public const int SwipeSeekSec = 10;

        // WM_MOUSEHWHEEL (WndProc): над капсулой с музыкой, мини-плеером или плеером «Главной» — трек вперёд или назад,
        // а с Shift — перемотка на 10 секунд тем же путём, что у полосы трека и команды хаба media.seek (SeekTo).
        // true — сдвиг наш, дальше его не передавать
        bool SwipeWheel(int delta)
        {
            if (media == null || !media.Has || !SwipeOverPlayer()) return false;
            int dir = swipe.Horizontal(delta, Environment.TickCount);
            if (dir == 0) return true;
            if ((GetAsyncKeyState(0x10) & 0x8000) != 0)   // VK_SHIFT
            {
                if (SeekOk()) SeekTo(SwipeSeekTarget(media.Now(), media.Dur, dir));
                return true;
            }
            if (dir > 0) { trackDir = 1; trackDirAt = Environment.TickCount; watcher.Command(0xB0); }
            else { trackDir = -1; trackDirAt = Environment.TickCount; watcher.Command(0xB1); }
            return true;
        }

        // Куда перемотать жестом с Shift: на SwipeSeekSec вперёд (dir 1) или назад (−1), не дальше начала и конца трека
        public static double SwipeSeekTarget(double pos, double dur, int dir)
        {
            double t = pos + Math.Sign(dir) * SwipeSeekSec;
            return Math.Max(0, dur > 0 ? Math.Min(dur, t) : t);
        }

        // Жест — только над тем, что сейчас показывает трек: капсула с музыкой (а не с таймером или звонком поверх
        // музыки на паузе), мини-плеер, плеер на «Главной»
        bool SwipeOverPlayer()
        {
            if (state == 0) return compactTrack && IsMouseOver;
            if (state == 1) return miniHost != null && miniHost.IsVisible && miniHost.IsMouseOver;
            return expanded && page == 0 && homePlayerCard != null && homePlayerCard.IsVisible && homePlayerCard.IsMouseOver;
        }
    }
}
