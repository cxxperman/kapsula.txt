// Kapsula — «остров» для Windows. Часть исходного кода: Chrono.cs
// Секундомер: счёт вверх в капсуле, круги, «Стоп» (пауза — «Старт» продолжает с того же места) и «Сброс». Живёт
// на вкладке «Заметка» в карточке таймера («Таймер · Секундомер» в её заголовке) и запускается командой «секундомер»
// в строке острова. С таймером и помодоро (timerEnd) не связан: идут оба — капсула показывает таймер, он важнее.
// После перезапуска kapsula.txt секундомер начинается с нуля, поэтому сама после обновления она не перезапускается, пока
// секундомер не сброшен (IslandWindow.CanRestartNow).
using DevTxt;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kapsula
{
    // Сам счёт — без окна, его проверяет tests.ps1. Время — DateTime.UtcNow: переход на летнее время счёт не сбивает
    class Chrono
    {
        public const int MaxLaps = 99;   // дальше кругов не запоминаем — список в подсказке и так длинный

        DateTime startedAt = DateTime.MinValue;   // идёт с этого мгновения; MinValue — стоит
        TimeSpan before = TimeSpan.Zero;          // сколько набежало до последнего «Старта»
        readonly List<TimeSpan> laps = new List<TimeSpan>();   // отметки кругов — время на секундомере в миг щелчка

        public bool Running { get { return startedAt != DateTime.MinValue; } }
        public bool Zero { get { return !Running && before == TimeSpan.Zero && laps.Count == 0; } }   // сброшен: ни счёта, ни кругов
        public List<TimeSpan> Laps { get { return laps; } }

        public TimeSpan Elapsed(DateTime now) { return Total(startedAt, before, now); }
        public void Start(DateTime now) { if (!Running) startedAt = now; }
        public void Stop(DateTime now) { if (!Running) return; before = Elapsed(now); startedAt = DateTime.MinValue; }
        public void Lap(DateTime now) { if (Running && laps.Count < MaxLaps) laps.Add(Elapsed(now)); }
        public void Reset() { startedAt = DateTime.MinValue; before = TimeSpan.Zero; laps.Clear(); }

        // Сколько на секундомере: набежавшее до «Старта» и, если идёт, — с него. Часы ушли назад — не меньше набежавшего
        public static TimeSpan Total(DateTime startedAt, TimeSpan before, DateTime now)
        {
            if (startedAt == DateTime.MinValue || now <= startedAt) return before;
            return before + (now - startedAt);
        }

        // «0:07», «12:34», с часа — «1:02:03». Целые секунды вниз: секундомер не забегает вперёд (таймер — вверх, Fmt)
        public static string Text(TimeSpan t)
        {
            long s = t.Ticks <= 0 ? 0 : (long)Math.Floor(t.TotalSeconds);
            if (s >= 3600) return (s / 3600) + ":" + ((s / 60) % 60).ToString("00") + ":" + (s % 60).ToString("00");
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        // Круги — каждый своей строкой, последний сверху: «Круг 3 — 0:42». marks — отметки от нуля секундомера, длина
        // круга — разница с предыдущей. Строк не больше max — самые свежие
        public static List<string> LapLines(IList<TimeSpan> marks, int max)
        {
            var lines = new List<string>();
            for (int i = marks.Count - 1; i >= 0 && lines.Count < max; i--)
                lines.Add("Круг " + (i + 1) + " — " + Text(marks[i] - (i > 0 ? marks[i - 1] : TimeSpan.Zero)));
            return lines;
        }

        // Команда в строке острова: начало слова «секундомер» (с четырёх букв), само слово и слово с текстом после
        // него, «stopwatch». «Секунды», «90 сек» — не она
        public static bool Word(string q)
        {
            q = (q ?? "").Trim().ToLowerInvariant();
            return q.StartsWith("секундомер") || q.Length >= 4 && "секундомер".StartsWith(q) || q.StartsWith("stopw");
        }

        // Что показывать в карточке таймера, когда открывают вкладку «Заметка»: то, что идёт. Идёт таймер (или звенит),
        // а секундомер стоит — таймер; идёт только секундомер — секундомер; иначе — как было (chrono)
        public static bool CardShows(bool timerOn, bool chronoRunning, bool chrono)
        {
            if (timerOn && !chronoRunning) return false;
            if (chronoRunning && !timerOn) return true;
            return chrono;
        }
    }

    partial class IslandWindow
    {
        readonly Chrono chrono = new Chrono();
        bool chronoMode;                                  // карточка таймера на «Заметке» показывает секундомер
        TextBlock timerTab, chronoTab, lapText, chronoLeftLabel, chronoRightLabel;
        FrameworkElement timerPresets, timerStart, lapRow, chronoRow;
        Border chronoLeft;

        // Идёт отсчёт, который показывает капсула: таймер или секундомер
        bool CountOn { get { return timerEnd > DateTime.Now || chrono.Running; } }

        // Заголовок карточки таймера: «Таймер · Секундомер» — что из двух показывает карточка
        FrameworkElement TimerTabs()
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0), ClipToBounds = true };
            timerTab = TimerTab("Таймер", false);
            chronoTab = TimerTab("Секундомер", true);
            chronoTab.Margin = new Thickness(10, 0, 0, 0);
            sp.Children.Add(timerTab); sp.Children.Add(chronoTab);
            PaintTimerTabs();
            return sp;
        }

        TextBlock TimerTab(string text, bool chronoSide)
        {
            var tb = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center };
            tb.MouseEnter += delegate { if (chronoMode != chronoSide) tb.Foreground = Fg; };
            tb.MouseLeave += delegate { PaintTimerTabs(); };
            tb.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; SetChronoMode(chronoSide); };
            return tb;
        }

        void PaintTimerTabs()
        {
            if (timerTab == null) return;
            timerTab.Foreground = chronoMode ? Faint : Dim;
            chronoTab.Foreground = chronoMode ? Dim : Faint;
        }

        // Строка кругов — на месте минут таймера, той же высоты: при переключении ничего не прыгает
        FrameworkElement ChronoLapRow()
        {
            lapText = new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            lapRow = new Border { Height = 24, Margin = new Thickness(0, 9, 0, 0), Background = Brushes.Transparent, Child = lapText, Visibility = Visibility.Collapsed };
            return lapRow;
        }

        // «Круг» / «Сброс» и «Старт» / «Стоп» — на месте кнопки «Старт» таймера
        FrameworkElement ChronoButtons()
        {
            var g = new Grid { Height = 30, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            chronoLeft = Btn("Круг", false, double.NaN, 30, delegate
            {
                if (chrono.Running) ChronoLap(false);
                else if (!chrono.Zero) ChronoReset(false);
            });
            chronoLeft.HorizontalAlignment = HorizontalAlignment.Stretch;
            chronoLeftLabel = (TextBlock)chronoLeft.Child;
            g.Children.Add(chronoLeft);
            var right = Btn("Старт", false, double.NaN, 30, delegate { ChronoStartStop(false); });
            right.HorizontalAlignment = HorizontalAlignment.Stretch;
            chronoRightLabel = (TextBlock)right.Child;
            Grid.SetColumn(right, 2);
            g.Children.Add(right);
            chronoRow = g;
            return g;
        }

        void SetChronoMode(bool on)
        {
            chronoMode = on;
            if (timerPresets == null) return;
            timerPresets.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            timerStart.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            lapRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            chronoRow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            PaintTimerTabs();
            UpdateRing();
        }

        // Вкладку «Заметка» открыли: карточка — на том, что идёт (Chrono.CardShows)
        void ChronoPick()
        {
            bool to = Chrono.CardShows(timerEnd > DateTime.Now || timerRinging, chrono.Running, chronoMode);
            if (to != chronoMode) SetChronoMode(to);
        }

        // Кольцо в режиме секундомера: время, а дуга обходит круг за минуту, как секундная стрелка
        void UpdateChronoRing()
        {
            TimeSpan el = chrono.Elapsed(DateTime.UtcNow);
            if (ringPet != null) ringPet.Mood(timerRinging ? "alarm" : chrono.Running ? "run" : "idle");
            ringText.Text = Chrono.Text(el);
            ringText.FontSize = ringText.Text.Length > 5 ? 14 : 18;
            ringArc.Opacity = chrono.Running ? 1 : 0.35;
            DrawRingArc(chrono.Zero ? 1 : (el.TotalSeconds % 60) / 60);
            chronoLeftLabel.Text = chrono.Running || chrono.Zero ? "Круг" : "Сброс";
            chronoLeft.Opacity = chrono.Zero ? 0.45 : 1;   // сбрасывать нечего, а круг — только на ходу
            chronoRightLabel.Text = chrono.Running ? "Стоп" : "Старт";
            List<string> lines = Chrono.LapLines(chrono.Laps, 30);
            if (lines.Count > 0) { lapText.Text = lines[0]; lapText.Foreground = Fg; }
            else { lapText.Text = "«Круг» отмечает время"; lapText.Foreground = Faint; }
            SetTip(lapRow, lines.Count > 1 ? string.Join("\n", lines.ToArray()) : null);
        }

        // Подсказка у счёта в капсуле: что это и круги, если они есть
        string ChronoTip()
        {
            List<string> lines = Chrono.LapLines(chrono.Laps, 10);
            return "Секундомер" + (lines.Count > 0 ? "\n" + string.Join("\n", lines.ToArray()) : "");
        }

        void ChronoChanged()
        {
            if (ringArc != null) UpdateRing();
            if (!toastOn) RenderCompact();
            SetTargets();
        }

        // say — нажали в строке острова: панель закрылась, и что вышло, говорит короткая надпись на капсуле
        void ChronoStartStop(bool say)
        {
            DateTime now = DateTime.UtcNow;
            if (chrono.Running)
            {
                chrono.Stop(now);
                if (say) Toast(((char)0xE916).ToString(), "Секундомер: " + Chrono.Text(chrono.Elapsed(now)), null, -1, accent);
            }
            else
            {
                chrono.Start(now);
                if (!chronoMode) SetChronoMode(true);   // открыли «Заметку» — карточка уже на секундомере
                // идёт таймер — капсула показывает его, и без надписи не видно, что секундомер пошёл
                if (say && timerEnd > DateTime.Now) Toast(((char)0xE916).ToString(), "Секундомер запущен", null, -1, accent);
            }
            ChronoChanged();
        }

        void ChronoLap(bool say)
        {
            int had = chrono.Laps.Count;
            chrono.Lap(DateTime.UtcNow);
            List<string> lines = Chrono.LapLines(chrono.Laps, 1);
            if (say && chrono.Laps.Count > had) Toast(((char)0xE916).ToString(), lines[0], null, -1, accent);
            ChronoChanged();
        }

        void ChronoReset(bool say)
        {
            chrono.Reset();
            if (say) Toast(((char)0xE916).ToString(), "Секундомер сброшен", null, -1, null);
            ChronoChanged();
        }

        // «секундомер» в строке острова: запустить; идёт — круг и стоп; стоит — продолжить и сбросить
        void FillChronoCmd(string pq)
        {
            if (!Chrono.Word(pq)) return;
            string glyph = ((char)0xE916).ToString();
            string at = Chrono.Text(chrono.Elapsed(DateTime.UtcNow));
            if (chrono.Running)
            {
                AddCmd("Круг", "секундомер · " + at, glyph, null, delegate { ChronoLap(true); });
                AddCmd("Остановить секундомер", at, glyph, null, delegate { ChronoStartStop(true); });
            }
            else if (!chrono.Zero)
            {
                AddCmd("Продолжить секундомер", "стоит на " + at, glyph, null, delegate { ChronoStartStop(true); });
                AddCmd("Сбросить секундомер", "вместе с кругами", glyph, null, delegate { ChronoReset(true); });
            }
            else AddCmd("Запустить секундомер", "счёт в капсуле, круги — на вкладке «Заметка»", glyph, null, delegate { ChronoStartStop(true); });
        }
    }
}
