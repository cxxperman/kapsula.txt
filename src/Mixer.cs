// Kapsula — «остров» для Windows. Часть исходного кода: Mixer.cs
// Микшер на «Главной»: громкость каждой программы, которая выводит звук на устройство по умолчанию, — то же, что
// «Микшер громкости» Windows, только на острове. Третья кнопка у ползунка громкости открывает список на месте
// блоков «Главной»: значок и имя программы, ползунок, «без звука»; колёсико над строкой меняет её громкость.
// Программы опрашиваются, только пока список открыт (раз в секунду), и только устройство вывода по умолчанию.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kapsula
{
    partial class IslandWindow
    {
        bool mixerOpen;
        DockPanel mixerPanel;
        StackPanel mixerList;
        TextBlock mixerFoot;
        Border volMixSeg;
        // строки по процессу программы: строка живёт, пока программа в микшере, — ползунок не пересоздаётся под мышью
        readonly Dictionary<uint, MixerRow> mixerRows = new Dictionary<uint, MixerRow>();
        // имя и значок программы по «процесс:имя» — exe читается один раз, пока список открыт
        readonly Dictionary<string, KeyValuePair<string, ImageSource>> mixerApps = new Dictionary<string, KeyValuePair<string, ImageSource>>();
        List<AppSound> demoMixer;   // в демо — выдуманные программы, их громкость меняется только на экране

        class MixerRow
        {
            public AppSound App;
            public string Name = "";
            public Border Root, Mute;
            public Bar Bar;
            public TextBlock Title, Pct, MuteGlyph;
        }

        // ширина ползунка в строке: значок 44, имя 132, проценты 48, «без звука» 42, кромки и поля
        const double MixerBarW = PageW - 2 - 44 - 132 - 48 - 42 - 12;

        // Кнопка на дорожке режимов громкости: открывает микшер
        Border MixerSeg()
        {
            var b = new Border { Width = VolSegW, Height = 22, CornerRadius = new CornerRadius(11), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Громкость программ",
                Child = new TextBlock { Text = ((char)0xE9E9).ToString(), FontFamily = Icons, FontSize = 11.5, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            Ui.Seg(b, false);
            b.MouseEnter += delegate { ((TextBlock)b.Child).Foreground = Fg; };
            b.MouseLeave += delegate { ((TextBlock)b.Child).Foreground = Dim; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ShowMixer(true); };
            return b;
        }

        // Панель микшера — поверх блоков «Главной», как список Bluetooth на вкладке «Система»
        FrameworkElement BuildMixer()
        {
            mixerPanel = new DockPanel { Width = PageW, Height = PageH, Visibility = Visibility.Collapsed };
            var head = new Grid { Height = 32, Margin = new Thickness(0, 0, 0, 10) };
            var back = Btn("Назад", false, 0, 30, delegate { ShowMixer(false); });
            var backRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            backRow.Children.Add(new TextBlock { Text = ((char)0xE72B).ToString(), FontFamily = Icons, FontSize = 11, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) });
            backRow.Children.Add(new TextBlock { Text = "Назад", Foreground = Fg, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            back.Child = backRow;
            back.HorizontalAlignment = HorizontalAlignment.Left;
            head.Children.Add(back);
            head.Children.Add(new TextBlock { Text = "Громкость программ", Foreground = Fg, FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            DockPanel.SetDock(head, Dock.Top);
            mixerPanel.Children.Add(head);
            mixerFoot = new TextBlock { Foreground = Faint, FontSize = 11.5, Margin = new Thickness(4, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(mixerFoot, Dock.Bottom);
            mixerPanel.Children.Add(mixerFoot);
            mixerList = new StackPanel();
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = mixerList };
            scroll.ScrollChanged += delegate { FadeScrollEdges(scroll, true, 16); };   // длинный список — край тает, а не режет строку
            mixerPanel.Children.Add(scroll);
            return mixerPanel;
        }

        void ShowMixer(bool on)
        {
            if (mixerPanel == null || homeBoard == null || mixerOpen == on) return;
            if (on && homeBoard.Editing) return;   // пока «Главную» правят, микшер не открывается
            mixerOpen = on;
            mixerPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            homeBoard.Root.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            if (!on)
            {
                foreach (MixerRow r in mixerRows.Values) r.App.Release();   // потоки программ больше не опрашиваем
                mixerRows.Clear(); mixerApps.Clear(); mixerList.Children.Clear();
                ApplyHomeLayout();   // блоки «Главной» и её высота — как были
                return;
            }
            homeEmpty.Visibility = Visibility.Collapsed;
            string dev = outLabel != null ? outLabel.Text : "";
            mixerFoot.Text = (dev.Length > 0 && dev != "Звук" ? "Программы со звуком на «" + dev + "»" : "Программы со звуком на устройстве по умолчанию") + ". Колёсико над строкой меняет её громкость.";
            RenderMixer();
            if (state == 2) SetTargets();   // микшеру — вся высота вкладки (HomeHeight)
        }

        // Раз в секунду, пока микшер открыт: какие программы со звуком, их громкость и что звучит прямо сейчас
        void RenderMixer()
        {
            if (!mixerOpen || mixerList == null) return;
            List<AppSound> apps;
            if (Demo) { if (demoMixer == null) demoMixer = DemoMixer(); apps = demoMixer; }
            else apps = AppVolume.Sessions();
            var seen = new HashSet<uint>();
            bool changed = mixerList.Children.Count == 0;
            foreach (AppSound a in apps)
            {
                seen.Add(a.Pid);
                MixerRow r;
                if (mixerRows.TryGetValue(a.Pid, out r)) { if (r.App != a) r.App.Release(); r.App = a; }   // свежие потоки программы и их громкость
                else { r = MixerRowFor(a); mixerRows[a.Pid] = r; changed = true; }
                PaintMixerRow(r);
            }
            foreach (uint pid in new List<uint>(mixerRows.Keys))
                if (!seen.Contains(pid)) { mixerRows[pid].App.Release(); mixerRows.Remove(pid); changed = true; }
            if (!changed) return;
            if (mixerRows.Count == 0)
            {
                mixerList.Children.Clear();
                mixerList.Children.Add(new TextBlock { Text = "Сейчас ни одна программа не выводит звук", Foreground = Dim, FontSize = 13, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20, 70, 20, 0) });
                return;
            }
            // по имени, а с одинаковыми именами — по процессу: строки не прыгают, когда программа замолкает
            var rows = new List<MixerRow>(mixerRows.Values);
            rows.Sort(delegate(MixerRow x, MixerRow y)
            {
                int c = string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase);
                return c != 0 ? c : x.App.Pid.CompareTo(y.App.Pid);
            });
            // Список правится на месте: строки, которые остаются, из него не вынимаются. Иначе ползунок, который вы сейчас
            // тянете, теряет мышь, когда другая программа зазвучала или замолкла
            var keep = new HashSet<UIElement>();
            foreach (MixerRow r in rows) keep.Add(r.Root);
            for (int i = mixerList.Children.Count - 1; i >= 0; i--)
                if (!keep.Contains(mixerList.Children[i])) mixerList.Children.RemoveAt(i);
            for (int i = 0; i < rows.Count; i++)
            {
                UIElement want = rows[i].Root;
                if (i < mixerList.Children.Count && mixerList.Children[i] == want) continue;
                // порядок оставшихся строк не меняется (имя строки и процесс постоянны), так что вставляются только новые
                int at = mixerList.Children.IndexOf(want);
                if (at >= 0) mixerList.Children.RemoveAt(at);
                mixerList.Children.Insert(i, want);
            }
        }

        MixerRow MixerRowFor(AppSound a)
        {
            var r = new MixerRow { App = a };
            KeyValuePair<string, ImageSource> info = MixerInfo(a);
            r.Name = info.Key;
            var g = new Grid { Height = 44 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            FrameworkElement icon = info.Value != null
                ? (FrameworkElement)new Image { Source = info.Value, Width = 22, Height = 22, Stretch = Stretch.Uniform }
                : new TextBlock { Text = ((char)0xE767).ToString(), FontFamily = Icons, FontSize = 16, Foreground = Dim };   // значка у программы нет — динамик
            icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            g.Children.Add(icon);
            r.Title = new TextBlock { Text = r.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 1), ToolTip = r.Name };
            Grid.SetColumn(r.Title, 1); g.Children.Add(r.Title);
            r.Bar = new Bar(MixerBarW, 5, Fg, 22).Knob(17);
            r.Bar.Root.Cursor = Cursors.Hand;
            r.Bar.Root.HorizontalAlignment = HorizontalAlignment.Left;
            r.Bar.Root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; r.Bar.Root.CaptureMouse(); MixerSet(r, r.Bar.ValueAt(e.GetPosition(r.Bar.Root))); };
            r.Bar.Root.MouseMove += delegate(object s, MouseEventArgs e) { if (r.Bar.Root.IsMouseCaptured) MixerSet(r, r.Bar.ValueAt(e.GetPosition(r.Bar.Root))); };
            r.Bar.Root.MouseLeftButtonUp += delegate { r.Bar.Root.ReleaseMouseCapture(); };
            Grid.SetColumn(r.Bar.Root, 2); g.Children.Add(r.Bar.Root);
            r.Pct = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(r.Pct, 3); g.Children.Add(r.Pct);
            r.MuteGlyph = new TextBlock { FontFamily = Icons, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            r.Mute = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Cursor = Cursors.Hand, Child = r.MuteGlyph, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            Glass.Button(r.Mute);
            Fx.Press(r.Mute, 0.92);
            r.Mute.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; MixerMute(r, !r.App.Muted); };
            Grid.SetColumn(r.Mute, 4); g.Children.Add(r.Mute);
            r.Root = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Row, Margin = new Thickness(0, 0, 0, 6), Child = g };
            return r;
        }

        // Имя и значок программы — у её exe. Без доступа к процессу (служба, чужой пользователь) — имя процесса без значка
        KeyValuePair<string, ImageSource> MixerInfo(AppSound a)
        {
            string key = a.Pid + ":" + a.Process;
            KeyValuePair<string, ImageSource> hit;
            if (mixerApps.TryGetValue(key, out hit)) return hit;
            string name = a.Process;
            ImageSource icon = null;
            string exe = Demo ? null : ProcessExe(a.Pid);   // в демо программы выдуманные — настоящие процессы не читаем
            if (exe != null)
            {
                string desc = null;
                try { desc = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch { }
                name = MixerName(desc, a.Process);
                icon = Shell.IconFor(exe);
            }
            hit = new KeyValuePair<string, ImageSource>(name, icon);
            mixerApps[key] = hit;
            return hit;
        }

        // Имя программы в микшере: описание из её exe («Google Chrome», «Discord»), а пустое или слишком длинное — имя файла
        public static string MixerName(string description, string process)
        {
            string d = (description ?? "").Trim();
            return d.Length > 0 && d.Length <= 32 ? d : (process ?? "");
        }

        // Значок громкости: перечёркнутый динамик — без звука или ноль, дальше — одна, две, три волны
        public static int VolGlyph(double v, bool muted)
        {
            if (muted || v <= 0.001) return 0xE74F;
            return v < 0.34 ? 0xE993 : v < 0.67 ? 0xE994 : 0xE995;
        }

        void PaintMixerRow(MixerRow r)
        {
            AppSound a = r.App;
            bool known = a.Volume >= 0;
            // пока ползунок тянут, опрос его не двигает: полосу ставит сам MixerSet — по мыши
            if (known && !r.Bar.Root.IsMouseCaptured) r.Bar.Set(a.Volume);
            r.Bar.SetColor(a.Muted ? (Brush)Dim : Fg);
            r.Pct.Text = known ? Math.Round(a.Volume * 100) + "%" : "—";
            r.Pct.Foreground = a.Muted ? Faint : Dim;
            r.MuteGlyph.Text = ((char)VolGlyph(known ? a.Volume : 1, a.Muted)).ToString();
            r.MuteGlyph.Foreground = a.Muted ? RecRed : Fg;
            r.Mute.ToolTip = a.Muted ? "Включить звук" : "Без звука";
            r.Title.Foreground = a.Peak > 0.001 ? Fg : Dim;   // звучит прямо сейчас — имя ярче
        }

        // Ползунок программы: одна громкость на все её потоки. Тронули ползунок у программы «без звука» — звук включается
        void MixerSet(MixerRow r, double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            if (Demo) r.App.Volume = v; else r.App.SetVolume(v);
            if (r.App.Muted) MixerMute(r, false); else PaintMixerRow(r);
            r.Bar.Set(v);   // полоса и шарик — за мышью и тогда, когда ползунок тянут (PaintMixerRow его в это время не трогает)
        }

        void MixerMute(MixerRow r, bool on)
        {
            if (Demo) r.App.Muted = on; else r.App.SetMuted(on);
            PaintMixerRow(r);
        }

        // Колёсико над строкой микшера — громкость этой программы. false — курсор не над строкой (список листается)
        bool MixerWheel(int delta)
        {
            foreach (MixerRow r in mixerRows.Values)
                if (r.Root.IsMouseOver)
                {
                    if (r.App.Volume >= 0) MixerSet(r, r.App.Volume + (delta > 0 ? 0.02 : -0.02));
                    return true;
                }
            return false;
        }
    }
}
