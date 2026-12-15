// Kapsula — «остров» для Windows. Часть исходного кода: SettingsWindow.cs
using DevTxt;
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
using AutomationProperties = System.Windows.Automation.AutomationProperties;
using AutomationControlType = System.Windows.Automation.Peers.AutomationControlType;

namespace Kapsula
{
    // ============================================================= Первый запуск
    // Короткое окно, которое один раз объясняет новому человеку, что это за капсула вверху экрана и что с ней делать.
    // Kapsula — украинский проект. Флаг рисуется в коде: две полосы с мягкой волной, как на ветру
    static class Ua
    {
        static readonly Color Blue = Color.FromRgb(0x00, 0x5B, 0xBB), Yellow = Color.FromRgb(0xFF, 0xD5, 0x00);

        // Флаг на ветру: полосы изгибаются бегущей волной, по краю — лёгкая тень складок. Анимация идёт, только пока флаг виден.
        public static FrameworkElement WavyFlag(double w, double h)
        {
            var c = new Canvas { Width = w, Height = h + 6, ClipToBounds = false };
            var top = new Path { Fill = new SolidColorBrush(Blue) };
            var bottom = new Path { Fill = new SolidColorBrush(Yellow) };
            var shade = new Path { Fill = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0x38, 0, 0, 0), 0.5), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }, 0) { MappingMode = BrushMappingMode.RelativeToBoundingBox }, Opacity = 0.9 };
            c.Children.Add(top); c.Children.Add(bottom); c.Children.Add(shade);
            double phase = 0;
            Func<double, double, double> Y = delegate(double x, double y0)
            {
                double k = x / w;   // у древка флаг почти неподвижен, к краю волна сильнее
                return y0 + Math.Sin(phase + k * 5.2) * 2.6 * k + 3;
            };
            Action draw = delegate
            {
                int n = 24;
                Func<double, double, Geometry> band = delegate(double y0, double y1)
                {
                    var g = new StreamGeometry();
                    using (var ctx = g.Open())
                    {
                        ctx.BeginFigure(new Point(0, Y(0, y0)), true, true);
                        for (int i = 1; i <= n; i++) { double x = w * i / n; ctx.LineTo(new Point(x, Y(x, y0)), true, true); }
                        for (int i = n; i >= 0; i--) { double x = w * i / n; ctx.LineTo(new Point(x, Y(x, y1)), true, true); }
                    }
                    g.Freeze();
                    return g;
                };
                top.Data = band(0, h / 2 + 0.4);
                bottom.Data = band(h / 2, h);
                // складки: тень там, где волна уходит вниз
                var sg = new StreamGeometry();
                using (var ctx = sg.Open())
                {
                    ctx.BeginFigure(new Point(0, Y(0, 0)), true, true);
                    for (int i = 1; i <= n; i++) { double x = w * i / n; ctx.LineTo(new Point(x, Y(x, 0)), true, true); }
                    for (int i = n; i >= 0; i--) { double x = w * i / n; ctx.LineTo(new Point(x, Y(x, h)), true, true); }
                }
                sg.Freeze();
                shade.Data = sg;
                double pos = (Math.Sin(phase) + 1) / 2;
                ((LinearGradientBrush)shade.Fill).GradientStops[1].Offset = 0.25 + pos * 0.5;
            };
            draw();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            timer.Tick += delegate { phase += 0.11; draw(); };
            c.Loaded += delegate { timer.Start(); };
            c.Unloaded += delegate { timer.Stop(); };
            c.IsVisibleChanged += delegate { if (c.IsVisible) timer.Start(); else timer.Stop(); };
            return c;
        }

        // Карточка «Украинский проект» для раздела «Общее»
        public static Border Banner(FrameworkElement button)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var flag = WavyFlag(66, 44);
            flag.Margin = new Thickness(2, 2, 20, 0); flag.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(flag);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = "Український проєкт", Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeights.Bold });
            texts.Children.Add(new TextBlock { Text = "kapsula.txt делают в Украине. Программа бесплатная, исходный код открыт — его можно посмотреть и проверить.", Foreground = new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)), FontSize = 12, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });
            button.HorizontalAlignment = HorizontalAlignment.Left;
            texts.Children.Add(button);
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);
            var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x0B, 0x2E, 0x63), 0));
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x14, 0x22, 0x3D), 0.55));
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x3A, 0x33, 0x12), 1));
            return new Border
            {
                Child = g, Background = bg, CornerRadius = new CornerRadius(8), Padding = new Thickness(20, 16, 20, 16), Margin = new Thickness(0, 0, 0, 16),
                BorderBrush = new LinearGradientBrush(Color.FromArgb(0x70, Blue.R, Blue.G, Blue.B), Color.FromArgb(0x70, Yellow.R, Yellow.G, Yellow.B), 0), BorderThickness = new Thickness(1)
            };
        }
    }
    class WelcomeWindow : Window
    {
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
        static readonly Brush Sel = new SolidColorBrush(Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF));          // выбранный раздел — спокойная серая подложка

        // ---- фон окна — сплошной тёмный: полупрозрачный материал Windows (Mica) убран — на некоторых системах окно рисовалось белым
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        void ApplyMaterial()
        {
            try
            {
                IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                // окно настроек простое и почти неподвижное — рисуем его процессором: так оно не остаётся белым после сбоя видеодрайвера
                var hs = System.Windows.Interop.HwndSource.FromHwnd(h);
                if (hs != null && hs.CompositionTarget != null) hs.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                int dark = 1;
                DwmSetWindowAttribute(h, 20, ref dark, 4);   // тёмный заголовок окна
            }
            catch { Background = Bg; }
        }
        static readonly Brush Txt = new SolidColorBrush(Colors.White);
        static readonly Brush Sub = new SolidColorBrush(Color.FromRgb(0xC5, 0xC5, 0xC5));
        static readonly Brush ChipBg = new SolidColorBrush(Color.FromRgb(0x37, 0x37, 0x37));

        public WelcomeWindow(IslandWindow island)
        {
            Title = "kapsula.txt";
            Icon = PetView.WindowIcon();
            Width = 520; SizeToContent = SizeToContent.Height;
            Background = Bg;
            SourceInitialized += delegate { ApplyMaterial(); };
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            UseLayoutRounding = true;

            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            var hello = new StackPanel { Orientation = Orientation.Horizontal };
            var greeter = new PetView(3.2, Bg);   // зверёк встречает нового человека
            greeter.Mood("hello");
            greeter.Root.Margin = new Thickness(0, 0, 4, 0);
            hello.Children.Add(greeter.Root);
            hello.Children.Add(new TextBlock { Text = "kapsula.txt запущена", Foreground = Txt, FontSize = 21, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(hello);
            sp.Children.Add(new TextBlock { Text = "Это капсула у верхнего края экрана. Вот с чего начать:", Foreground = Sub, FontSize = 14, Margin = new Thickness(0, 4, 0, 14) });
            string[][] tips =
            {
                new string[] { "E8B0", "Наведите курсор на капсулу", "Она раскроется в панель: музыка, буфер обмена, заметки, погода и другое. Уберите курсор — свернётся." },
                new string[] { "E721", "Строка команд", "Запуск программ, поиск файлов, калькулятор, таймеры. Открывается сочетанием клавиш: " + island.HotkeyText("cmd") + "." },
                new string[] { "E8D6", "Музыка", "Включите что-нибудь в плеере или браузере — капсула покажет трек, обложку и текст песни." },
                new string[] { "E722", "Снимки и запись экрана", "Плитки на главной вкладке: область, весь экран, запись, распознавание текста." },
                new string[] { "E713", "Настройки", SettingsTip(CoreHub.HideOwnTray) }
            };
            TextBlock trayTip = null;   // совет «Настройки»: о выходе — там, где он сейчас на самом деле
            // у каждой подсказки — белый значок на цветном скруглённом квадрате, как у разделов настроек
            Color[] tipTints = { Tokens.Palette.Blue, Color.FromRgb(0x8E, 0x8E, 0x93), Tokens.Palette.Pink, Tokens.Palette.Orange, Color.FromRgb(0x63, 0x66, 0xF1) };
            int tipN = 0;
            foreach (string[] t in tips)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Color tint = tipTints[tipN++ % tipTints.Length];
                row.Children.Add(new Border
                {
                    Width = 32, Height = 32, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                    Background = new LinearGradientBrush(Color.FromRgb((byte)Math.Min(255, tint.R + 22), (byte)Math.Min(255, tint.G + 22), (byte)Math.Min(255, tint.B + 22)), tint, 90),
                    Child = new TextBlock { Text = ((char)Convert.ToInt32(t[0], 16)).ToString(), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                });
                var texts = new StackPanel();
                texts.Children.Add(new TextBlock { Text = t[1], Foreground = Txt, FontSize = 13.5, FontWeight = FontWeights.SemiBold });
                var desc = new TextBlock { Text = t[2], Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
                if (t[0] == "E713") trayTip = desc;
                texts.Children.Add(desc);
                Grid.SetColumn(texts, 1); row.Children.Add(texts);
                sp.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x1F, 0x1F, 0x23)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 11, 14, 12), Margin = new Thickness(0, 0, 0, 8), Child = row });
            }
            sp.Children.Add(new TextBlock { Text = "kapsula.txt обновляется сама и ничего о вас не собирает. Это ранняя версия: что-то может работать не так.", Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4, 0, 14) });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(Button("Открыть настройки", false, delegate { Close(); island.OpenSettings(); }));
            buttons.Children.Add(Button("Понятно", true, delegate { Close(); }));
            sp.Children.Add(buttons);
            Content = sp;
            // значок у часов перешёл к core.txt или вернулся (связь с хабом появилась уже после показа) — раз в секунду
            // совет встаёт так, как сейчас, как и строки окна настроек
            var trayCheck = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            trayCheck.Tick += delegate { string tip = SettingsTip(CoreHub.HideOwnTray); if (trayTip != null && trayTip.Text != tip) trayTip.Text = tip; };
            trayCheck.Start();
            Closed += delegate { trayCheck.Stop(); };
            // как у окна-сообщения Windows: Enter — главная кнопка «Понятно», Esc закрывает. Кнопка в фокусе забирает
            // Enter себе — «Открыть настройки» с клавиатуры открывает настройки
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Handled || (e.Key != Key.Enter && e.Key != Key.Escape)) return;
                e.Handled = true;
                Close();
            };
        }

        // Совет «Настройки»: где они и как выйти. Пока значок у часов держит core.txt, своего значка kapsula.txt нет, и выход —
        // строка «Выйти из kapsula.txt» в «Общем» (Merged.cs). Условие то же, что у этой строки (CoreHub.HideOwnTray): core.txt
        // установлен, но не запущен или ещё не взял значок — значок kapsula.txt у часов есть, строки нет
        public static string SettingsTip(bool coreTray)
        {
            return coreTray ? "Значок шестерёнки в панели. Выйти из kapsula.txt — в настройках, раздел «Общее»."
                : "Значок шестерёнки в панели или правый клик по значку kapsula.txt возле часов. Там же — выход.";
        }

        static FrameworkElement Button(string text, bool main, Action click)
        {
            var b = new Pressable { Background = main ? Sel : ChipBg, CornerRadius = new CornerRadius(4), Padding = new Thickness(18, 7, 18, 8), Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock { Text = text, Foreground = main ? new SolidColorBrush(Color.FromArgb(0xE4, 0, 0, 0)) : Txt, FontSize = 14, FontWeight = FontWeights.SemiBold } };
            if (main) b.Background = Glass.Tinted(Tokens.Palette.Brand); else Glass.DarkButton(b);   // как в Windows 11: главная — цветом акцента, остальные — ровная заливка
            Fx.Press(b, 0.95);
            A11y.Press(b, click);   // Tab, Enter и пробел; мышью — при отпускании
            return b;
        }
    }

    // ============================================================= Настройки
    class SettingsWindow : Window
    {
        IslandWindow island;
        static readonly Brush Bg = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
        static readonly Brush NavHover = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
        static readonly Brush NavSel = new SolidColorBrush(Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF));   // выбранный раздел: заливка и полоска акцента
        readonly System.Collections.Generic.List<Border> navPills = new System.Collections.Generic.List<Border>();

        // ---- фон окна — сплошной тёмный: полупрозрачный материал Windows (Mica) убран — на некоторых системах окно рисовалось белым
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        void ApplyMaterial()
        {
            try
            {
                IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                // окно настроек простое и почти неподвижное — рисуем его процессором: так оно не остаётся белым после сбоя видеодрайвера
                var hs = System.Windows.Interop.HwndSource.FromHwnd(h);
                if (hs != null && hs.CompositionTarget != null) hs.CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                int dark = 1;
                DwmSetWindowAttribute(h, 20, ref dark, 4);   // тёмный заголовок окна
            }
            catch { Background = Bg; }
        }
        static readonly Brush RowBg = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
        static readonly Brush Txt = new SolidColorBrush(Colors.White);
        static readonly Brush Sub = new SolidColorBrush(Color.FromRgb(0xC5, 0xC5, 0xC5));
        static readonly Brush ChipBg = new SolidColorBrush(Color.FromRgb(0x37, 0x37, 0x37));
        static readonly Brush OnBg = new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5C));    // включённые плашки и главные кнопки — светлее фона, без цвета
        static readonly Brush OnTxt = Brushes.White;
        static readonly Brush Green = new SolidColorBrush(Tokens.Palette.Green);
        static readonly Color[] Palette =
        {
            Colors.Black, Color.FromRgb(0x1C, 0x1C, 0x1E), Color.FromRgb(0x0B, 0x1B, 0x33), Color.FromRgb(0x0C, 0x26, 0x1C),
            Color.FromRgb(0x2A, 0x0E, 0x16), Color.FromRgb(0x1D, 0x12, 0x33), IslandWindow.LightIsland
        };
        // названия цветов Palette для экранного диктора — по порядку
        static readonly string[] SwatchNames = { "Чёрный", "Графитовый", "Тёмно-синий", "Тёмно-зелёный", "Бордовый", "Тёмно-фиолетовый", "Светлый" };
        List<Border> swatches = new List<Border>();

        public SettingsWindow(IslandWindow owner)
        {
            island = owner;
            Title = "kapsula.txt — настройки";
            Icon = PetView.WindowIcon();
            // окно можно растянуть и развернуть — на большом мониторе раздел виден целиком; уже 840 точек и ниже 520 не
            // сжимается: строки рассчитаны на эту ширину. На небольших экранах окно не уходит за край (WindowSize)
            double[] size = WindowSize(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
            Width = size[0]; Height = size[1]; MinWidth = size[2]; MinHeight = size[3];
            Background = Bg;
            SourceInitialized += delegate { ApplyMaterial(); };
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            UseLayoutRounding = true;

            // Полоса прокрутки под тёмное окно: тонкая, без стрелок.
            try
            {
                var sbStyle = (Style)System.Windows.Markup.XamlReader.Parse(
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>" +
                    "<Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/><Setter Property='Background' Value='Transparent'/>" +
                    "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'>" +
                    "<Track Name='PART_Track' IsDirectionReversed='True'>" +
                    "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
                    "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
                    "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Background='#55555E' Margin='2,2,2,2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                    "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>");
                Resources.Add(typeof(ScrollBar), sbStyle);
            }
            catch { }

            // Настройки разложены по разделам: слева список, справа — только выбранный раздел.
            StackPanel sp = Sec("Общее");
            // Версия и обновление — первой строкой, чтобы не искать
            var checkLabel = new TextBlock { Text = "Проверить обновления", Foreground = OnTxt, FontSize = 14, FontWeight = FontWeights.SemiBold };
            var checkBtn = new Pressable { Background = OnBg, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 6, 14, 7), Child = checkLabel };
            Glass.DarkButton(checkBtn);
            var verRow = Row("Версия " + Updater.CurrentText, "—", checkBtn, false);
            TextBlock verStatus = ((StackPanel)((Grid)((Border)verRow).Child).Children[0]).Children[1] as TextBlock;
            Action showStatus = delegate
            {
                string s = Updater.StatusText;
                if (!Updater.Configured) s = "Автообновление в этой сборке не настроено.";
                else if (Updater.Checking) s = "Проверяю…";   // пока идёт проверка, не показываем прошлый итог
                // core.txt на связи — обновления ставит он (Updater), своя проверка — только по кнопке
                else if (s == "") s = CoreHub.Online ? "Обновления ставит core.txt. Проверить можно и здесь." : Store.Get("autoUpdate") == "0" ? "Автообновление выключено. Проверить можно кнопкой." : "Обновления проверяются сами раз в час.";
                if (verStatus != null) verStatus.Text = s;
                // новая версия уже скачана — та же кнопка перезапускает Kapsula, и подпись говорит об этом прямо
                checkLabel.Text = Updater.Ready ? "Перезапустить и обновить" : "Проверить обновления";
            };
            showStatus();
            var statusTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            statusTimer.Tick += delegate { showStatus(); };
            statusTimer.Start();
            Closed += delegate { statusTimer.Stop(); };
            A11y.Press(checkBtn, delegate { if (!Updater.Ready && verStatus != null) verStatus.Text = "Проверяю…"; Updater.CheckNow(); });
            sp.Children.Add(verRow);
            {
                // свой стикер: выбор картинки и сброс
                var stRow = new StackPanel { Orientation = Orientation.Horizontal };
                var stNote = new TextBlock { Foreground = Sub, FontSize = 12, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
                var stCol = new StackPanel(); stCol.Children.Add(stRow); stCol.Children.Add(stNote);
                Action stPaint = null;
                stPaint = delegate
                {
                    stRow.Children.Clear();
                    string cur = IslandWindow.StickerPath;
                    if (cur != null)
                    {
                        var img = new Image { Height = 30, MaxWidth = 60, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                        try { var bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(cur); bi.EndInit(); img.Source = bi; } catch { }
                        stRow.Children.Add(img);
                    }
                    stRow.Children.Add(PillBtn(cur == null ? "Выбрать картинку…" : "Другая картинка…", cur == null, delegate
                    {
                        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Картинка для капсулы", Filter = "Картинки (PNG, GIF, WEBP, JPG)|*.png;*.gif;*.webp;*.jpg;*.jpeg" };
                        if (dlg.ShowDialog(this) != true) return;
                        bool ok = island.SetSticker(dlg.FileName);
                        stNote.Text = ok ? "Готово — стикер уже в капсуле." : "Эту картинку открыть не получилось. Попробуйте PNG или GIF.";
                        stPaint();
                    }));
                    if (cur != null)
                    {
                        var rm = PillBtn("Вернуть зверька", false, delegate { island.SetSticker(null); stNote.Text = "Зверёк вернулся."; stPaint(); });
                        rm.Margin = new Thickness(8, 0, 0, 0); stRow.Children.Add(rm);
                    }
                };
                stPaint();
                stNote.Text = "PNG, GIF (с анимацией) или WEBP. Стикер из Telegram: сохраните его картинкой — анимированные стикеры Telegram в форматах TGS и WEBM не подойдут, GIF — подойдёт. Пока Claude Code чем-то занят или идёт загрузка, вместо стикера ненадолго появляется зверёк — он это показывает.";
                Sec("Внешний вид").Children.Add(Row("Свой стикер вместо зверька", "Поставьте в капсулу любую картинку вместо зверька — например, любимый стикер.", stCol, true));
            }
            var banner = Ua.Banner(LinkButton("Исходный код на GitHub", "https://github.com/cxxperman/kapsula.txt"));
            sp.Children.Add(banner);
            rowsByTitle["Украинский проект"] = banner;
            rowText[banner] = "украинский проект украина сделано в украине github исходный код";
            // Запуск вместе с Windows и автообновление. Пока core.txt установлен, их показывает он (section «startup»):
            // здесь вместо них одна строка с дорогой к core.txt
            if (!InCore("autostart")) sp.Children.Add(Row("Запускать вместе с Windows", null, Toggle(Autostart.IsOn(), delegate(bool v) { Autostart.Set(v); }), false));
            if (!InCore("autoUpdate")) sp.Children.Add(Row("Автообновление", "kapsula.txt сама скачивает новые версии с GitHub, сверяет контрольную сумму файла и перезапускается, когда вы пару минут не трогаете компьютер.", Toggle(Store.Get("autoUpdate") != "0", delegate(bool v) { island.SetFlag("autoUpdate", v); }), false));
            if (InCore("autostart")) sp.Children.Add(CoreLine(CoreStartup, "Запуск вместе с Windows и автообновление kapsula.txt — на странице «Общие».", "general", "запуск и обновления запускать вместе с windows автозапуск автообновление"));
            else
            {
                // дорога к core.txt: открыть, а если его нет — скачать (она есть в каждом приложении dev.txt)
                bool coreHere = CoreHub.Online || CoreInstalled;
                sp.Children.Add(Row("core.txt — лаунчер dev.txt", coreHere ? "Обновления, общие настройки и остальные приложения dev.txt — в одном окне." : DevTxt.CoreApp.Pitch + ". kapsula.txt работает и без него — с ним приложения видят друг друга.",
                    PillBtn(DevTxt.CoreApp.Label(CoreHub.Online), !coreHere, delegate { DevTxt.CoreApp.Go(CoreHub.Online, CoreHub.ShowCore); }), false));
            }

            // То же с «Сообщить об ошибке…»: оно есть в меню своего значка у часов и в строке острова (команда «баг»), а пока
            // значок держит core.txt — здесь. Строка появляется и прячется сама (Merged.Needs)
            sp.Children.Add(Words(Row("Сообщить об ошибке", "Сведения о версии и последние записи журнала ошибок скопируются, откроется страница на GitHub — вставьте их туда и опишите, что случилось.", PillBtn("Сообщить", false, delegate { island.ReportBug(); }), false), "баг"));

            // Пока значок у часов держит core.txt, своего меню с «Выходом» нет, а в меню core.txt выхода для приложений нет:
            // тогда выйти можно здесь, как «Выйти из aura.txt» у aura.txt. Строка появляется и прячется сама (Merged.Needs)
            sp.Children.Add(Row("Выйти из kapsula.txt", "Остров закроется до следующего запуска. Выйти можно и командой «выход» в строке острова.", PillBtn("Выйти", false, delegate { island.Quit(); }), false));

            sp = Sec("Внешний вид");
            // подсветку острова (когда у трека нет обложки) может задавать core.txt — общий акцентный цвет приложений dev.txt;
            // цвет самого острова по-прежнему выбирается здесь. Подсказка следит за этим и при открытом окне (WireDeps)
            var colorRow = Row("Цвет острова", ColorHint(island.SharedAccentOn), BuildSwatches(), true);
            colorDesc = DescOf(colorRow);
            sp.Children.Add(colorRow);
            // по умолчанию спрятана (Merged.ThemeRowShown): видна, когда её выключали или когда она перекрывает выбранный цвет; поиск её находит
            themeRow = (Border)Row("Тема как в Windows", "Светлый остров при светлой теме Windows, тёмный — при тёмной. Выбранный выше цвет при этом используется для тёмной темы.", Toggle(island.FollowWindows, delegate(bool v) { island.SetFlag("followWin", v); }), false);
            sp.Children.Add(themeRow);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            sp.Children.Add(Row("Размер", "Потяните — остров меняется сразу. Для больших мониторов удобнее покрупнее.", SliderCtl(0.8, 2, 0.05, island.Scale,
                delegate(double v) { return Math.Round(v * 100) + "%"; },
                delegate(double v) { island.PreviewScale(v.ToString("0.##", inv)); },
                delegate(double v) { island.ApplyScale(v); }), true));
            // «Шрифт острова», «Характер анимаций» и «Блоки по очереди» спрятаны, пока их не меняли (Merged.Used); поиск их находит
            sp.Children.Add(Row("Шрифт острова", "«Как в Windows» — системный. Остальные готовые есть в каждой Windows; «Другой…» — любой установленный у вас. Остров меняется сразу; буквы, которых в шрифте нет, подставит системный.", Chips(IslandWindow.FontNames, island.FontChoice(), delegate(int i)
            {
                if (i < IslandWindow.FontNames.Length - 1) { island.ApplyFont(island.FontFace(i), true); return; }
                using (var dlg = new System.Windows.Forms.FontDialog { ShowEffects = false, ShowColor = false, FontMustExist = true, AllowVerticalFonts = false, AllowScriptChange = false })
                {
                    try { string cur = island.IslandFont; if (cur.Length > 0) dlg.Font = new System.Drawing.Font(cur.Split(',')[0].Trim(), 11); } catch { }
                    var dlgOwner = new DialogOwner { Handle = new System.Windows.Interop.WindowInteropHelper(this).Handle };
                    if (dlg.ShowDialog(dlgOwner) == System.Windows.Forms.DialogResult.OK) island.ApplyFont(dlg.Font.FontFamily.Name, true);
                }
            }, IslandWindow.FontNames.Length - 1, island.FontChoice), true));   // «Другой…» открывается и повторно; после «Отмены» подсветка — на прежнем шрифте
            QuietLast(sp, "font");
            sp.Children.Add(Row("Ширина капсулы", "Растяните капсулу вширь — например, под вырез вашего монитора или просто для вида. Остров меняется сразу.", SliderCtl(0, 240, 4, island.PillExtraW,
                delegate(double v) { return v < 1 ? "обычная" : "+" + Math.Round(v); },
                delegate(double v) { island.SetPillSize(v, island.PillH, false); },
                delegate(double v) { island.SetPillSize(v, island.PillH, true); }), true));
            sp.Children.Add(Row("Высота капсулы", "Капсула повыше — заметнее и удобнее попадать курсором.", SliderCtl(34, 60, 1, island.PillH,
                delegate(double v) { return Math.Round(v) <= 34 ? "обычная" : "+" + Math.Round(v - 34); },
                delegate(double v) { island.SetPillSize(island.PillExtraW, v, false); },
                delegate(double v) { island.SetPillSize(island.PillExtraW, v, true); }), true));
            sp.Children.Add(Row("Светлая кромка", "Тонкий блик по краю острова — он не сливается с тёмными обоями и окнами.", Toggle(island.RimOn, delegate(bool v) { island.SetFlag("rim", v); }), false));
            sp.Children.Add(Row("Тень под островом", "Мягкая тень: на светлых окнах остров словно парит над ними.", Toggle(island.ShadowOn, delegate(bool v) { island.SetFlag("shadow", v); }), false));
            // характер меняется и не здесь: без своего выбора — вслед за анимациями Windows, или общий «Меньше движения» из
            // core.txt — подсветка встаёт на то, что есть (раз в секунду, вместе со сводными выборами)
            Action<int> motionSel;
            var motionChips = Chips(IslandWindow.MotionNames, island.MotionStyle, delegate(int i) { island.SetMotion(i); }, -1, null, out motionSel);
            pairSync.Add(delegate { motionSel(island.MotionStyle); });
            sp.Children.Add(Row("Характер анимаций", "Как остров раскрывается и сворачивается. Выберите — остров сразу покажет. «Капля» сначала стекает вниз, потом расплывается вширь. «Меньше движения» — без отскоков и прыжков; включается само, если в Windows выключены анимации.", motionChips, true));
            QuietLast(sp, "motion");
            sp.Children.Add(Row("Зверёк в переходах", "Зверёк сам переходит туда, куда вы смотрите: выпрыгивает из капсулы на край панели, перескакивает за вкладками, занимает место зверьков погоды, таймера и пустых списков, приносит уведомления и качается на жидком крае под музыку. Кликните по нему — подпрыгнет.", Toggle(island.RideOn, delegate(bool v) { island.SetFlag("petRide", v); }), false));
            sp.Children.Add(Row("Зверёк гуляет по окнам", "Когда остров свёрнут и ничего не происходит, зверёк иногда садится на верхний край окна, в котором вы работаете, и едет вместе с ним. Что-то случилось — возвращается. Сквозь него можно кликать. На развёрнутых окнах, в играх и на весь экран не гуляет. Наведите на эту строку — сядет на окно настроек.", Toggle(island.WalkOn, delegate(bool v) { island.SetFlag("walk", v); }), false));
            sp.Children.Add(Row("Блоки по очереди", "Когда открывается панель или вкладка, блоки проявляются один за другим, волной сверху вниз.", Toggle(island.CascadeOn, delegate(bool v) { island.SetFlag("cascade", v); }), false));
            QuietLast(sp, "cascade");
            sp.Children.Add(Row("Секунды в часах", "В капсуле вместо 12:30 будет 12:30:45.", Toggle(island.ShowSeconds, delegate(bool v) { island.SetFlag("seconds", v); }), false));
            sp.Children.Add(Row("Матовое стекло · бета", "Раскрытая панель и строка команд становятся полупрозрачными, фон за ними размывается; капсула и карточки остаются чёрными. На некоторых компьютерах фон обновляется с задержкой или нагружает систему — тогда выключите. Не работает при «Показывать остров на скриншотах», а также когда в Windows выключены эффекты прозрачности или включена экономия энергии.", Toggle(island.GlassOn, delegate(bool v) { island.SetGlass(v); }), false));
            Sec("Поведение").Children.Add(Row("Остров можно отцепить", "Потяните остров за пустое место — он отцепится от верхнего края и останется там, где отпустите; у краёв экрана прилипает. Поднесите к верхнему краю — встанет на место. Если панели не хватает места, остров сам приподнимается, пока она открыта.", Toggle(island.AllowDetach, delegate(bool v) { island.SetFlag("detach", v); }), false));
            Sec("Поведение").Children.Add(Row("Вернуть остров наверх", "Если отцепленный остров мешает или потерялся.", PillBtn("Вернуть наверх", false, delegate { island.Attach(true); }), false));
            Sec("Поведение").Children.Add(Row("Автоскрытие", "Остров уезжает за край и возвращается, когда курсор у верхней кромки экрана или есть что показать.", Toggle(island.AutoHide, delegate(bool v) { island.SetFlag("autoHide", v); }), false));
            if (!InCore("showInGames")) Sec("Игры").Children.Add(Row("Показывать остров в играх", "Остров остаётся на месте поверх игр и видео на весь экран, а не прячется за край. Работает в оконном режиме без рамки; в «эксклюзивном» полноэкранном режиме игра сама закрывает собой все окна. Переключается и из меню значка у часов.", Toggle(Store.Get("showInGames") == "1", delegate(bool v) { island.SetFlag("showInGames", v); }), false));
            Sec("Поведение").Children.Add(Row("Прятаться в программах", "Если остров закрывает вкладки или кнопки какой-то программы, добавьте её сюда: пока она активна, остров уезжает за край и возвращается, когда курсор у верхней кромки или есть что показать. В играх и видео на весь экран он прячется и так, если не включено «Показывать остров в играх»" + (InCore("showInGames") ? " (в core.txt, страница «Игры»)." : " (раздел «Игры»)."), HideAppsEditor(), true));
            sp.Children.Add(Row("Зверёк в капсуле", "Следит за курсором, задумывается, пока отвечает нейросеть, пугается таймера, радуется удаче и показывает, чем занят Claude Code. Если выключить, останутся только часы и погода.", Toggle(island.ShowEyes, delegate(bool v) { island.SetFlag("eyes", v); }), false));
            sp.Children.Add(Row("Сезонные наряды зверька", "Колпак под Новый год, шляпа в конце октября, шарф зимой.", Toggle(Store.Get("petSeason") != "0", delegate(bool v) { island.SetFlag("petSeason", v); }), false));
            sp.Children.Add(Row("Наряд зверька", "Обновки за привычки: повязка — за 3 перерыва после долгой работы, бабочка — за 10 выполненных задач на «Сегодня», наушники — за 10 часов музыки, корона — за 10 кругов помодоро. Новый наряд приносит карточка. «Сам» — носит последнюю обновку, а пока их нет — сезонный наряд.", OutfitPicker(), true));
            if (island.MonitorCount > 1)
            {
                // последний вариант — «Где активное окно» (Follow.cs): ключ «monitor» = «active», номера мониторов — как раньше
                int mons = island.MonitorCount;
                var names = new string[mons + 1];
                for (int i = 0; i < mons; i++) names[i] = "Монитор " + (i + 1);
                names[mons] = "Где активное окно";
                int monSel = island.MonitorIndex == IslandWindow.FollowActive ? mons : Math.Max(0, Math.Min(mons - 1, island.MonitorIndex));
                Sec("Поведение").Children.Add(Row("Монитор", "На каком экране живёт остров. «Где активное окно» — свёрнутый остров сам переходит на монитор, где вы работаете.", Chips(names, monSel, delegate(int i) { island.SetMonitor(i == mons ? IslandWindow.FollowActive : i); }), true));
            }

            // Конструктор вкладок: каждая вкладка острова — сетка блоков, которые перетаскиваются прямо на острове
            sp = Sec("Вкладки");
            sp.Children.Add(Header("Как это работает"));
            sp.Children.Add(Row("Карандаш в углу панели", "Нажмите карандаш справа вверху вкладки — блоки закачаются. Перетащите блок мышью: зелёным подсветится место, куда он встанет, красным — если не помещается. «−» прячет блок, кнопки снизу возвращают спрятанные, «Как было» — исходная раскладка. Закончить — Esc или «Готово».", new TextBlock(), false));
            sp.Children.Add(Header("Вкладки"));
            foreach (string[] tab in new[] {
                new[] { "home", "Главная", "Плеер, шесть плиток, громкость и ярлыки." },
                new[] { "clip", "Буфер", "Поиск, фильтры, история и нижняя строка." },
                new[] { "shelf", "Полка", "Кнопки полки и файлы." },
                new[] { "text", "Текст", "Текст из буфера, счётчик и кнопки преобразований." },
                new[] { "note", "Заметка", "Папки, заметка и таймер." },
                new[] { "weather", "Погода", "Небо, прогноз и шесть приборов." },
                new[] { "system", "Система", "Двенадцать плиток и нагрузка." },
                new[] { "claude", "Claude Code", "Статистика, сессии, папка и новая задача." },
                new[] { "today", "Сегодня", "Месяц и день." },
                new[] { "notif", "Уведомления", "Список и нижняя строка." } })
            {
                string id = tab[0];
                var btns = new StackPanel { Orientation = Orientation.Horizontal };
                btns.Children.Add(PillBtn("Настроить", true, delegate { island.OpenEditor(id); }));
                var rs = PillBtn("Как было", false, delegate { island.ResetBoard(id); });
                rs.Margin = new Thickness(8, 0, 0, 0); btns.Children.Add(rs);
                sp.Children.Add(Row(tab[1], tab[2], btns, false));
            }
            sp.Children.Add(Header("Главная"));
            sp.Children.Add(Row("Недавно скопированное вместо плеера", "Когда музыка не играет, в блоке плеера — три последние записи из буфера.", Toggle(Store.Get("homeClips") != "0", delegate(bool v) { Store.Set("homeClips", v ? "1" : "0"); island.ApplyHomeLayout(); }), false));
            // ярлык «Полка kapsula.txt» в папке «Отправить» (ShelfSend.cs) — только по этому переключателю; стоит так, как
            // есть на самом деле: не получилось создать или убрать — возвращается назад
            sp.Children.Add(Header("Полка"));
            Action<bool> stSet = null;
            var stBtn = ToggleSet(ShelfSend.LinkOn(), delegate(bool v)
            {
                string err = ShelfSend.SetLink(v);
                stSet(ShelfSend.LinkOn());
                if (err != null) MessageBox.Show(this, err, "kapsula.txt");
            }, out stSet);
            sp.Children.Add(Row("Полка в меню «Отправить»", "Выделите файлы в Проводнике, щёлкните правой кнопкой — «Отправить» → «Полка kapsula.txt», и они лягут на полку. В Windows 11 пункт «Отправить» — в «Показать дополнительные параметры».", stBtn, false));
            sp = Sec("Музыка");
            sp.Children.Add(Row("Капсула во время музыки", "Что показывать в свёрнутом виде. «Строка песни» работает, когда для трека нашёлся текст; иначе показывается название.", Chips(new string[] { "Часы и погода", "Название", "Строка песни", "Полоса трека" }, island.PillMode, delegate(int i) { island.SetPillMode(i); }), true));
            sp.Children.Add(Row("Плеер на «Главной»", "«Компактный» — обложка слева. «Крупная обложка» — обложка по центру, название под ней. «В цвет обложки» — весь плеер залит её цветом. «Мягкое зеркало» — обложка по центру, а за ней она же, сильно размытая.", Chips(new string[] { "Компактный", "Крупная обложка", "В цвет обложки", "Мягкое зеркало" }, island.PlayerStyle, delegate(int i) { island.SetPlayerStyle(i); }), true));
            // два прежних переключателя — одним выбором (Merged.Mini): hoverMini и miniLyricsOnly
            sp.Children.Add(PairRow("Мини-плеер при наведении", "Во время музыки наведение сначала открывает мини-плеер, клик по нему — всю панель. «Только текст песни» — когда для трека нашёлся текст, мини-плеер показывает только его, крупно, с маленькой обложкой и полосой времени; переключается и кнопкой в самом мини-плеере.", Merged.Mini, "мини-плеер только текст песни"));
            if (!InCore("fsTrack")) sp.Children.Add(Row("Новый трек поверх игр и видео", "Когда остров спрятан от игры или видео на весь экран, он выглядывает на пару секунд с названием нового трека.", Toggle(Store.Get("fsTrack") != "0", delegate(bool v) { island.SetFlag("fsTrack", v); }), false));
            // «Жидкий край» и «Край как эквалайзер» — одним выбором (Merged.Edge): liquid и liquidSpectrum
            sp.Children.Add(PairRow("Край во время музыки", "Нижний край острова: ровный, пляшет от общей громкости или как эквалайзер — слева бас, справа высокие частоты.", Merged.Edge, "жидкий край край как эквалайзер"));
            sp.Children.Add(Row("Тексты песен", "Загружаются с lrclib.net для играющего трека.", Toggle(island.LyricsEnabled, delegate(bool v) { island.SetFlag("lyrics", v); }), false));

            double[] offs = { -1, -0.5, 0, 0.5, 1 };
            int oi = 2;
            for (int i = 0; i < offs.Length; i++) if (Math.Abs(offs[i] - island.LyricOffset) < 0.01) oi = i;
            sp.Children.Add(Row("Сдвиг текста песни", "Если строки отстают от звука — сдвиньте вперёд, если спешат — назад.", Chips(new string[] { "−1 с", "−0,5 с", "Без сдвига", "+0,5 с", "+1 с" }, oi, delegate(int i) { island.SetLyricOffset(offs[i]); }), true));
            sp.Children.Add(Row("«В избранное» и «Не интересует»", "Когда играет Cider, по бокам кнопок плеера появляются звезда (в избранное Apple Music) и перечёркнутый круг (предлагать меньше такого и дальше). У других плееров Windows не даёт программам ставить оценки, поэтому там этих кнопок нет.", Toggle(Store.Get("ciderRate") != "0", delegate(bool v) { Store.Set("ciderRate", v ? "1" : "0"); }), false));
            sp.Children.Add(Row("Ключ Cider", "Cider пускает программы только по ключу: в его настройках, в разделе подключений (Connectivity), создайте ключ для внешних приложений и вставьте сюда. Ключ хранится только на этом компьютере, зашифрованный Windows, и уходит только самому Cider.",
                BuildSecretEditor("ciderKey", "CIDER_TOKEN", "Cider", null, null, null, "Ключ не задан.", null), true));

            // альфа: спрятана, пока её не включали (Merged.Used); поиск по настройкам её находит
            sp.Children.Add(Row("Оценки в других плеерах · альфа", "Сырая функция, по умолчанию выключена. Звезда и «Не интересует» для Spotify, Яндекс Музыки, YouTube Music, SoundCloud и других — в браузере и в приложениях, без расширений и ключей. kapsula.txt сама нажимает «Нравится» и «Не нравится» в окне плеера, не трогая мышь, — если нашла эти кнопки. Вкладка с плеером должна быть выбранной; окно может быть свёрнуто.", Toggle(Store.Get("uiaRate") == "1", delegate(bool v) { Store.Set("uiaRate", v ? "1" : "0"); }), false));
            QuietLast(sp, "uiaRate");

            sp = Sec("AirPods и Beats");
            sp.Children.Add(Row("Заряд AirPods и Beats", "Когда наушники появляются рядом, остров показывает их заряд и предупреждает на 20% и 10%. Наушники сами сообщают заряд по Bluetooth — kapsula.txt только слушает. Команда «наушники» в строке команд покажет заряд в любой момент.", Toggle(Earbuds.Enabled, delegate(bool v) { Store.Set("earbuds", v ? "1" : "0"); if (v) Earbuds.Start(); else Earbuds.Stop(); }), false));
            sp.Children.Add(Row("Пауза, когда сняли наушники", "Музыка встаёт на паузу, когда вы снимаете AirPods, и продолжается, когда надеваете обратно. Проба: на некоторых моделях может срабатывать неточно.", Toggle(Store.Get("earbudsPause") == "1", delegate(bool v) { Store.Set("earbudsPause", v ? "1" : "0"); }), false));

            sp = Sec("Нейросети");
            sp.Children.Add(Row("Кто отвечает в чате", "«Сайты без ключа» — Duck.ai, DeepSeek или Gemini прямо во вкладке «Чат»; в DeepSeek и Gemini войдите в свой аккаунт на сайте. «Qwen на этом ПК» — без ключа и интернета, вопросы не покидают компьютер; сначала скачайте его ниже. Claude и Gemini отвечают по вашему ключу. Кнопкам «Перевести», «Исправить», «Сократить», «Объяснить» ключ нужен всегда. К Claude Code это не относится.", Chips(new string[] { "Сайты без ключа", "Claude по ключу", "Gemini по ключу", "Qwen на этом ПК" }, Ai.Local ? 3 : Ai.Duck ? 0 : Ai.Gemini ? 2 : 1, delegate(int i) { Store.Set("aiProvider", i == 0 ? "duck" : i == 2 ? "gemini" : i == 3 ? "local" : "claude"); if (qwenRefresh != null) qwenRefresh(); }), true));   // кнопка Qwen ниже («Используется в чате») — сразу в лад с выбором
            sp.Children.Add(Header("Qwen на этом компьютере"));
            {
                int rec = QwenLocal.Recommended();
                var names = new string[QwenLocal.Models.Length];
                // «6,2 ГБ» с запятой и при английском формате чисел в Windows
                for (int i = 0; i < names.Length; i++) names[i] = QwenLocal.Models[i].Name + " · " + QwenLocal.Models[i].SizeGb.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + " ГБ";
                string ramNote = "В этом ПК " + Math.Round(QwenLocal.RamGb()) + " ГБ памяти — советуем " + QwenLocal.Models[rec].Name + ".";
                TextBlock desc = null;
                Func<int, string> descOf = delegate(int i) { return "Чем больше модель, тем умнее, но медленнее и тяжелее. " + ramNote + " Выбрана " + QwenLocal.Models[i].Name + ": " + QwenLocal.Models[i].Note + "; нужно около " + QwenLocal.Models[i].RamGb + " ГБ свободной памяти."; };
                int cur = Array.IndexOf(QwenLocal.Models, QwenLocal.Chosen);
                var modelRow = Row("Модель Qwen 3.5", descOf(cur), Chips(names, cur, delegate(int i) { QwenLocal.Choose(QwenLocal.Models[i].Id); if (desc != null) desc.Text = descOf(i); if (qwenRefresh != null) qwenRefresh(); }), true);
                // строка с выбором под описанием — внутри StackPanel, а не Grid: Panel подходит к обеим раскладкам
                try { desc = ((StackPanel)((Panel)((Border)modelRow).Child).Children[0]).Children[1] as TextBlock; } catch { }
                sp.Children.Add(modelRow);
                sp.Children.Add(Row("Скачать на компьютер", "Скачиваются движок llama.cpp (github.com, " + QwenLocal.EngineSizeText + ") и выбранная модель (huggingface.co). Всё лежит в папке kapsula.txt и удаляется кнопкой «Удалить»; во время разговора интернет не нужен. Модель загружается при первом вопросе и выгружается из памяти кнопкой «Очистить» или через 15 минут без вопросов. Работает на видеокарте NVIDIA (CUDA — быстрее всего), AMD и Intel (Vulkan), а без неё — на процессоре, медленнее.", BuildQwenEditor(), true));
            }
            sp.Children.Add(Header("Gemini"));
            sp.Children.Add(Row("Ключ Gemini API", "Ключ создаётся в Google AI Studio под вашим аккаунтом Google; у Gemini есть бесплатный уровень с ограничением числа запросов. Ключ хранится только на этом компьютере, зашифрованный Windows, и отправляется только на generativelanguage.googleapis.com.",
                BuildSecretEditor("geminiKey", "GEMINI_API_KEY", "Gemini", "AIza", "Получить ключ в Google AI Studio", "https://aistudio.google.com/apikey", "Ключ не задан.", null), true));
            sp.Children.Add(Row("Модель Gemini", "Flash-Lite — самая быстрая, на бесплатном уровне отвечает стабильнее всех. Flash умнее, но часто перегружена; если она занята, kapsula.txt сама попробует другую модель.", Chips(GeminiChat.ModelNames, Array.IndexOf(GeminiChat.Models, GeminiChat.Model()), delegate(int i) { Store.Set("geminiModel", GeminiChat.Models[i]); }), true));
            sp.Children.Add(Header("Claude"));
            // без ключа Claude чат всё равно отвечает — через сайты без ключа, Qwen или Gemini; не отвечает только сам Claude
            sp.Children.Add(Row("Ключ Claude API", "Нужен свой ключ из консоли Anthropic. Он хранится только на этом компьютере, зашифрованный Windows, и отправляется только на api.anthropic.com.",
                BuildSecretEditor("claudeKey", "ANTHROPIC_API_KEY", "Claude", "sk-ant-", "Получить ключ в консоли Anthropic", "https://console.anthropic.com/settings/keys", "Ключ не задан — Claude не ответит.", island.SaveClaudeKey), true));
            sp.Children.Add(Row("Модель Claude", "Opus 5.5 — умнее; Sonnet 5.5 — быстрее и дешевле.", Chips(new string[] { "Opus 5.5", "Sonnet 5.5" }, ClaudeChat.Model() == "claude-sonnet-5-5" ? 1 : 0, delegate(int i) { island.SetClaudeModel(i == 1 ? "claude-sonnet-5-5" : "claude-opus-5-5"); }), true));

            if (ClaudeBridge.ClaudeCodeFound)
            {
                Action<bool> cSet;
                Action cClick = null;
                var cBtn = ToggleSet(ClaudeBridge.Installed && ClaudeBridge.Enabled, delegate(bool v) { if (cClick != null) cClick(); }, out cSet);
                var cRow = Row("Claude Code на острове", "—", cBtn, false);
                var cText = ((StackPanel)((Grid)((Border)cRow).Child).Children[0]).Children[1] as TextBlock;
                string cNote = "";
                Action cShow = delegate
                {
                    bool have = ClaudeBridge.Installed && ClaudeBridge.Enabled;
                    bool old = have && !ClaudeBridge.UpToDate;
                    cSet(have);
                    string st = !have ? "kapsula.txt допишет свои строки в настройки Claude Code (прежний файл сохранится рядом). В интернет ничего не уходит."
                        : old ? "Подключение устарело: нажмите на переключатель — оно обновится и останется включённым."
                        : ClaudeBridge.Error != null ? "Не работает: " + Reason(ClaudeBridge.Error) + "."
                        : "Подключено. Новые сессии Claude Code подхватят это сразу, уже открытые — после перезапуска.";
                    // значок у часов держит core.txt — своего меню нет, и «Остановить Claude Code» там не найти
                    if (cText != null) cText.Text = "Пока вы в другой программе, остров показывает запросы разрешений и вопросы Claude Code с кнопками, сообщает, что он закончил, и даёт ответить ему. Остановить его можно " + (CoreHub.HideOwnTray ? "" : "из меню значка kapsula.txt у часов, ") + "командой «стоп claude» или кнопкой «Остановить все» на вкладке «Claude Code». Не ответили за полминуты — Claude Code спросит сам, как обычно. " + st + cNote;
                };
                cClick = delegate
                {
                    if (ClaudeBridge.Installed && ClaudeBridge.Enabled && !ClaudeBridge.UpToDate)
                    {
                        string err = ClaudeBridge.Install();
                        cNote = err == null ? "" : " Не удалось: " + Reason(err) + ".";
                    }
                    else if (ClaudeBridge.Installed && ClaudeBridge.Enabled)
                    {
                        string err = ClaudeBridge.Remove();
                        Store.Set("claudeCode", "0"); if (!ClaudeBridge.McpOn) ClaudeBridge.Stop();   // сервер нужен и другим агентам (MCP)
                        cNote = err == null ? "" : " Не удалось убрать строки из настроек: " + Reason(err) + ".";
                    }
                    else
                    {
                        string err = ClaudeBridge.Install();
                        if (err == null) { Store.Set("claudeCode", "1"); ClaudeBridge.Start(); cNote = ""; }
                        else cNote = " Не удалось: " + Reason(err) + ".";
                    }
                    cShow();
                };
                cShow();
                sp.Children.Add(Header("Claude Code"));
                sp.Children.Add(cRow);
                sp.Children.Add(Row("Звук, когда Claude Code ждёт вас", "Системный звук вместе с карточкой разрешения или вопроса — чтобы не пропустить, если вы отвернулись от экрана.", Toggle(Store.Get("claudeSound") != "0", delegate(bool v) { Store.Set("claudeSound", v ? "1" : "0"); }), false));
                sp.Children.Add(Row("Кнопка «Открыть в VS Code» · альфа", "Сырая функция, по умолчанию выключена. На карточке «Claude закончил» появляется кнопка, открывающая папку проекта в VS Code (без VS Code — в Проводнике), а в строке команд — команда «открыть проект в VS Code».", Toggle(Store.Get("vscodeButton") == "1", delegate(bool v) { Store.Set("vscodeButton", v ? "1" : "0"); }), false));
                QuietLast(sp, "vscodeButton");
                sp.Children.Add(Row("Показывать, что делает Claude Code", "Короткая надпись на острове о каждом его действии: какую команду выполняет, какой файл правит. По умолчанию выключено — без этого остров показывает только важное: запросы разрешений, вопросы и «закончил» после работы дольше полуминуты.", Toggle(Store.Get("claudeActivity") == "1", delegate(bool v) { Store.Set("claudeActivity", v ? "1" : "0"); }), false));
            }

            sp = Sec("Steam и Discord");
            if (DiscordBridge.VencordFound)
            {
                var dRow = Row("Discord через Vencord · бета", "—", Toggle(Store.Get("discordVencord") != "0", delegate(bool v) { island.SetFlag("discordVencord", v); if (v) DiscordBridge.Start(); else DiscordBridge.Stop(); }), false);
                var dText = ((StackPanel)((Grid)((Border)dRow).Child).Children[0]).Children[1] as TextBlock;
                Action dShow = delegate
                {
                    if (DiscordBridge.Enabled && !DiscordBridge.Listening && DiscordBridge.Error == null) DiscordBridge.Start();   // Vencord поставили, пока Kapsula работала, — начать слушать
                    string st = Store.Get("discordVencord") == "0" ? "Выключено."
                        : DiscordBridge.Error != null ? "Не работает: " + Reason(DiscordBridge.Error) + "."
                        : DiscordBridge.Clients > 0 ? "Подключено: сообщения и звонки Discord появляются на острове."
                        : "Ждёт уведомлений: Discord подключается сам, когда приходит сообщение. Если карточек нет — в Vencord откройте Настройки → Плагины и включите XSOverlay.";
                    if (dText != null) dText.Text = "kapsula.txt только принимает уведомления; в Discord ничего не меняется. " + st;
                };
                dShow();
                var dTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                dTimer.Tick += delegate { dShow(); };
                dTimer.Start();
                Closed += delegate { dTimer.Stop(); };
                sp.Children.Add(dRow);
            }
            else
            {
                sp.Children.Add(Row("Discord через Vencord · бета", "Сообщения и звонки Discord на острове. Нужен Vencord — неофициальная модификация Discord; ставить её или нет, решаете вы.", LinkButton("Сайт Vencord", "https://vencord.dev/"), false));
            }
            // Звонки Discord напрямую — наш плагин в сборке Vencord. Ставит и снимает сборку core.txt (карточка Maska);
            // здесь — только что знает сама Kapsula, и кнопка, открывающая core.txt на странице приложений
            {
                var vRow = Row("Звонки Discord на острове · бета", "Канал и время звонка, мут, полный мут и демонстрация экрана — в капсуле; на «Главной» — кнопки микрофона, полного мута и выхода. Нужна наша сборка Vencord (официальный Vencord и плагин kapsula.txt) — её ставит и снимает core.txt. Это неофициальная модификация Discord — решаете вы.",
                    PillBtn(DevTxt.CoreApp.Label(CoreHub.Online), false, delegate { CoreHub.OpenCore("apps"); }), false);
                var vTexts = (StackPanel)((Grid)((Border)vRow).Child).Children[0];
                // что сейчас — своей строкой под описанием, а не в конце длинного абзаца
                var vStatus = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
                vTexts.Children.Add(vStatus);
                Action vShow = delegate
                {
                    bool bad = false, good = false;
                    string st;
                    if (island.DiscordLive) { st = "Плагин на связи."; good = true; }
                    else if (DiscordVoiceServer.Error != null) { st = "Не работает: " + Reason(DiscordVoiceServer.Error) + "."; bad = true; }
                    else if (DiscordBuild.Connected) st = "Подключено — перезапустите Discord, если ещё не перезапускали.";
                    else st = "Подключается в core.txt, на карточке Maska.";
                    vStatus.Text = st;
                    vStatus.Foreground = bad ? Red : good ? Green : Sub;
                    vStatus.Visibility = st.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                };
                vShow();
                var vTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                vTimer.Tick += delegate { if (DiscordVoiceServer.Error != null) DiscordVoiceServer.Start(); vShow(); };   // порт освободился — звонки Discord снова слушаем
                vTimer.Start();
                Closed += delegate { vTimer.Stop(); };
                sp.Children.Add(vRow);
            }
            if (Steam.Found)
                sp.Children.Add(Row("Steam · бета", "Игры в строке команд, карточка «игра готова» после загрузки, время игровой сессии. Данные берутся из папки Steam на этом компьютере — без входа в аккаунт.", Toggle(Store.Get("steam") != "0", delegate(bool v) { island.SetFlag("steam", v); }), false));

            if (Steam.Found && !SteamBridge.MillenniumFound)
                sp.Children.Add(Row("Уведомления Steam · бета", "Сообщения друзей, «друг в игре» и другие уведомления Steam на острове. Нужен Millennium — неофициальная модификация клиента Steam; ставить её или нет, решаете вы.", LinkButton("Сайт Millennium", "https://steambrew.app/"), false));
            else if (Steam.Found)
            {
                // «Уведомления Steam» и «Не дублировать уведомления Steam» — один выбор (Merged.SteamNotify): без плагина
                // уведомления показывает только Steam; с плагином — остров, а окошко Steam остаётся или прячется (steamHideToasts).
                // Плагин ставится и убирается так же, как прежним переключателем; не вышло — выбор встаёт на то, что есть на самом деле
                PrefPair sPair = Merged.SteamNotify;
                string sNote = "";
                Action sShow = null;
                Action<int> sSelect;
                Func<int> sNow = delegate { return Merged.Choice(sPair, SteamBridge.PluginInstalled, IslandWindow.Pref("steamHideToasts")); };
                var sChips = Chips(sPair.Labels, sNow(), delegate(int i)
                {
                    bool have = SteamBridge.PluginInstalled;
                    if (i == 0) { if (have) sNote = SteamBridge.RemovePlugin() ? " Плагин удалён; он выгрузится при следующем запуске Steam." : " Не удалось удалить папку плагина."; }
                    else if (have || SteamBridge.InstallPlugin())
                    {
                        sNote = "";
                        if (IslandWindow.Pref("steamHideToasts") != (i == 2)) island.SetPref("steamHideToasts", i == 2);   // при «Только в Steam» не трогается
                    }
                    else sNote = " Не удалось записать в папку Millennium.";
                    if (sShow != null) sShow();
                }, -1, sNow, out sSelect);
                var sRow = Row("Уведомления Steam · бета", "—", sChips, true);
                Words(sRow, string.Join(" ", sPair.Labels) + " не дублировать уведомления steam");
                var sText = DescOf(sRow);
                sShow = delegate
                {
                    bool have = SteamBridge.PluginInstalled;
                    sSelect(sNow());   // плагин могли поставить или убрать и не отсюда
                    string sv = SteamBridge.InstalledVersion;   // plugin.json не прочитался — версии нет, и пустых скобок тоже
                    string st = !have ? ""
                        : SteamBridge.Error != null ? " Не работает: " + Reason(SteamBridge.Error) + "."
                        : SteamBridge.Clients > 0 ? " Подключено" + (string.IsNullOrEmpty(sv) ? "" : " (плагин " + sv + ")") + "."
                        : " Плагин установлен, но Steam не подключился. В Steam откройте Millennium → Плагины, включите «Kapsula» и перезапустите Steam.";   // так плагин назван в Millennium (plugin.json, common_name)
                    if (sText != null) sText.Text = "Сообщения друзей, «друг в игре» и другие уведомления Steam — карточками на острове. Для этого kapsula.txt кладёт свой плагин в папку Millennium; в интернет ничего не уходит. «Только остров» — окошко Steam справа снизу не появляется (звук остаётся), а в игре Steam показывает уведомления как обычно." + st + sNote;
                };
                sShow();
                var sTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                sTimer.Tick += delegate { sShow(); };
                sTimer.Start();
                Closed += delegate { sTimer.Stop(); };
                sp.Children.Add(sRow);
            }

            sp = Sec("Запись и снимки");
            string ra = Store.Get("recAudio");
            sp.Children.Add(Row("Звук в записи экрана", "Звук компьютера — то, что играет в колонках или наушниках: видео, игра, звонок. Микрофон добавляется поверх, если выбран третий вариант.", Chips(new string[] { "Без звука", "Звук компьютера", "Компьютер и микрофон" }, ra == "0" ? 0 : (ra == "2" ? 2 : 1), delegate(int i) { Store.Set("recAudio", i.ToString()); }), true));
            sp = Sec("Уведомления");
            sp.Children.Add(Row("Смена раскладки", "Короткая подсказка «Раскладка: RU» при переключении языка.", Toggle(island.ShowLayout, delegate(bool v) { island.SetFlag("layout", v); }), false));
            sp.Children.Add(Row("Яркость на острове", "Меняете яркость клавишами ноутбука или в Windows — остров показывает её полоской, как громкость. Колёсико над островом с зажатым Ctrl тоже меняет яркость; у внешних мониторов — если они позволяют это программам.", Toggle(island.BrightHud, delegate(bool v) { island.SetFlag("brightHud", v); }), false));
            // «Уведомления Windows на острове» и «Уведомления только на острове» — один выбор (Merged.WindowsNotify).
            // «Скрывать текст» отдельно: он прячет текст и у уведомлений приложений dev.txt, даже когда уведомления Windows не на острове
            sp.Children.Add(PairRow("Уведомления Windows", "Новые уведомления других программ — карточкой на острове; пропущенные — в истории до закрытия kapsula.txt, на диск не сохраняются. «Только остров» сразу убирает окошко Windows — оно лишь мелькнёт. Предупреждения безопасности Windows не трогаются; пока kapsula.txt закрыта, всё как обычно.", Merged.WindowsNotify, "уведомления windows на острове уведомления только на острове"));
            sp.Children.Add(Row("Скрывать текст уведомлений", "Карточки уведомлений Windows и приложений dev.txt показывают только, от кого уведомление, без текста — если рядом кто-то смотрит на экран.", Toggle(Store.Get("hideNotifText") == "1", delegate(bool v) { Store.Set("hideNotifText", v ? "1" : "0"); }), false));
            // «Напоминать о событиях календаря» и «Отсчёт до встречи в капсуле» — один выбор (Merged.Remind), все четыре сочетания
            sp.Children.Add(PairRow("Напоминания о событиях", "Карточка — за 10 минут до события из календаря Windows или календаря по ссылке. Отсчёт — за 15 минут до события или задачи со временем капсула показывает «Созвон · через 12 мин», а пока играет музыка — только последние 5 минут. Ближайшие события — по команде «календарь» в строке команд.", Merged.Remind, "напоминать о событиях календаря отсчёт до встречи в капсуле"));
            // календарь по ссылке iCal (Calendar.cs): ссылка хранится как ключ Cider; под полем — скачался ли календарь
            {
                var feedEd = (StackPanel)BuildSecretEditor(Calendar.FeedKey, "KAPSULA_ICAL_URL", "календаря", null, null, null, "Ссылка не задана.",
                    delegate(string k) { Secrets.SetKey(Calendar.FeedKey, k); Calendar.FeedChanged(); }, true, Calendar.UrlHint);
                var feedSt = new TextBlock { Foreground = Sub, FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
                feedEd.Children.Add(feedSt);
                Action feedShow = delegate
                {
                    DateTime now = DateTime.Now;
                    string st = Calendar.FeedStatus(Calendar.FeedSet, Calendar.FeedUpcoming(now), Calendar.FeedLoadedAt, Calendar.FeedError, now);
                    feedSt.Text = st;
                    feedSt.Visibility = st.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                };
                feedShow();
                var feedTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                feedTimer.Tick += delegate { feedShow(); };   // календарь скачался, пока окно открыто, — строка сразу говорит об этом
                feedTimer.Start();
                Closed += delegate { feedTimer.Stop(); };
                sp.Children.Add(Words(Row("Календарь по ссылке · бета", "Если ваших событий нет в календаре Windows, вставьте ссылку на календарь Google или Outlook.com в формате iCal. Обновляется раз в 15 минут; ссылка хранится только на этом компьютере в зашифрованном виде.",
                    feedEd, true), "ical ics google outlook ссылка адрес календаря"));
            }
            sp.Children.Add(Row("Счётчик непрочитанного", "Красный кружок с числом сообщений из Discord и Steam, пришедших, пока вы в них не смотрели. Сбрасывается, когда вы открываете программу.", Toggle(Store.Get("unread") != "0", delegate(bool v) { Store.Set("unread", v ? "1" : "0"); }), false));
            // Связь с модами Windhawk в explorer (Explorer.cs): строки переезжают в «Поведение» и «Уведомления» (Layout).
            // В каталоге Windhawk модов пока нет — в строке кнопка к исходнику (ModNote); у мода «Пуска» ещё и когда он откликался
            TextBlock exStatus = null;
            Action exShow = delegate
            {
                if (exStatus == null) return;
                bool on = Store.Get("explorerStart") != "0";
                string st = ExplorerBridge.StartStatus(on, ExplorerBridge.LastHeard, Store.Get(ExplorerBridge.SeenKey), DateTime.Now);
                exStatus.Text = st;
                exStatus.Foreground = ExplorerBridge.LastHeard != DateTime.MinValue ? Green : Sub;
                exStatus.Visibility = st.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            var exStart = Row("Клавиша Win открывает библиотеку", "Одиночное нажатие Win и кнопка «Пуск» открывают библиотеку программ вместо меню «Пуск». Нужен мод Windhawk «dev.txt: Win открывает библиотеку kapsula.txt»: в каталоге Windhawk его пока нет — откройте исходник и создайте в Windhawk новый мод из этого текста. Пока kapsula.txt закрыта или эта настройка выключена, «Пуск» открывается как обычно, а Ctrl+Esc открывает его всегда.", Toggle(Store.Get("explorerStart") != "0", delegate(bool v) { island.SetFlag("explorerStart", v); exShow(); }), false);
            Words(exStart, "пуск windhawk клавиша win библиотека программ мод исходник");
            exStatus = ModNote(exStart, ExplorerBridge.ModUrl(ExplorerBridge.StartModId));
            exShow();
            var exTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            exTimer.Tick += delegate { exShow(); };   // нажали Win, пока окно открыто, — строка сразу говорит, что мод на связи
            exTimer.Start();
            Closed += delegate { exTimer.Stop(); };
            sp.Children.Add(exStart);
            var exBadges = Row("Значки непрочитанного на панели задач", "Точка или число на кнопках Discord и Steam на панели задач Windows — то же, что в счётчике непрочитанного. Нужен мод Windhawk «dev.txt: значки kapsula.txt на панели задач»: в каталоге Windhawk его пока нет — откройте исходник и создайте в Windhawk новый мод из этого текста.", Toggle(Store.Get("explorerBadges") != "0", delegate(bool v) { island.SetFlag("explorerBadges", v); }), false);
            Words(exBadges, "значки панель задач windhawk discord steam мод исходник");
            ModNote(exBadges, ExplorerBridge.ModUrl(ExplorerBridge.BadgesModId));   // мод значков только читает память — откликается ли он, не узнать
            sp.Children.Add(exBadges);

            BuildExtrasSection(Sec("Дополнительно"));
            BuildSecuritySection(Sec("Приватность"));

            sp = Sec("Клавиши");
            sp.Children.Add(new TextBlock { Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 8), Text = "Нажмите на сочетание и введите новое. Backspace отключает, правый клик возвращает исходное. Красным отмечены сочетания, занятые другой программой." });
            foreach (Hot hk in island.Hots) sp.Children.Add(Row(hk.Name, null, HotChip(hk), false));
            PreviewKeyDown += OnCaptureKey;
            // Ctrl+F — в поиск по настройкам, как в проводнике и браузере. Пока вводят сочетание (OnCaptureKey), Ctrl+F — это оно
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Handled || e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control || searchBox == null) return;
                e.Handled = true;
                searchBox.Focus();
                searchBox.SelectAll();
            };
            Closed += delegate { if (capturing != null) { capturing = null; island.SuspendHotkeys(false); } };
            try { Arrange(); } catch (Exception ex) { Store.LogError("порядок настроек", ex); }
            try { Sec("Зверёк").Children.Insert(0, PetHero()); } catch (Exception ex) { Store.LogError("зверёк в настройках", ex); }
            try { WireDeps(); } catch (Exception ex) { Store.LogError("строки настроек", ex); }
            built = true;
            try { BuildLayout(); } catch (Exception ex) { Store.LogError("окно настроек", ex); Content = new TextBlock { Text = ex.ToString(), Foreground = Txt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) }; }
        }

        // ---- разделы настроек: сначала зверёк и общее, потом вид и поведение острова, потом что он умеет, связи с программами
        // и устройствами, приватность и клавиши. Значок — символ Segoe Fluent Icons; у зверька — его лапка
        static readonly string[] SectionOrder = { "Зверёк", "Общее", "Внешний вид", "Поведение", "Вкладки", "Музыка", "Уведомления", "Игры", "Steam и Discord", "Нейросети", "Телефон", "AirPods и Beats", "Запись и снимки", "Приватность", "Дополнительно", "Клавиши" };
        static readonly string[] SectionGlyphs = { "", "\uE713", "\uE790", "\uE8B0", "\uE70F", "\uE8D6", "\uEA8F", "\uE7FC", "\uE8F2", "\uE8BD", "\uE8EA", "\uE7F6", "\uE714", "\uE72E", "\uE71D", "\uE765" };
        static readonly string[] SectionHints =
        {
            "Характер, прогулки по окнам, наряды и свой стикер",
            "Версия, запуск и обновления",
            "Цвет, размер, стекло и форма капсулы",
            "Где остров, когда он прячется и что подсказывает",
            "Конструктор вкладок: блоки перетаскиваются",
            "Плеер, край, тексты песен и оценки",
            "Уведомления Windows, напоминания и календарь",
            "Остров в играх, игровой режим и Twitch",
            "Уведомления, звонки и плагины",
            "Чат, Qwen на компьютере, ключи и Claude Code",
            "Пульт и веб-камера из телефона",
            "Заряд наушников и пауза, когда их сняли",
            "Звук в записи и остров на снимках",
            "Камера и микрофон, пароли и чем делиться",
            "Пробные функции",
            "Сочетания клавиш"
        };

        // Прежние названия разделов: последний открытый раздел запомнен по имени, а ссылки на разделы есть и на острове
        static string SectionName(string name)
        {
            if (name == "Безопасность") return "Приватность";
            if (name == "Вкладки острова") return "Вкладки";
            return name;
        }

        Dictionary<string, StackPanel> sections = new Dictionary<string, StackPanel>();
        List<Border> navItems = new List<Border>();
        readonly StackPanel navList = new StackPanel();   // пункты разделов — отдельно от поиска: для Tab это одна остановка
        TextBlock paneTitle, paneHint;
        string currentSection;

        // ---- Порядок: каждая настройка — там, где её станут искать. Строки создаются по ходу кода, а здесь
        // раскладываются по разделам и подзаголовкам («#…»). Чего нет в списке — остаётся в конце своего раздела.
        readonly Dictionary<string, Border> rowsByTitle = new Dictionary<string, Border>();
        readonly Dictionary<Border, string> rowText = new Dictionary<Border, string>();

        static readonly string[][] Layout =
        {
            new[] { "Зверёк", "#Характер", "Зверёк в капсуле", "Зверёк в переходах", "Зверёк гуляет по окнам", "#Наряды", "Наряд зверька", "Сезонные наряды зверька", "#Вместо зверька", "Свой стикер вместо зверька" },
            new[] { "Общее", "Украинский проект", "Версия ", "Запускать вместе с Windows", "Автообновление", CoreStartup, "core.txt — лаунчер dev.txt", "Сообщить об ошибке", "Выйти из kapsula.txt" },
            new[] { "Внешний вид", "#Остров", "Цвет острова", "Тема как в Windows", "Размер", "Шрифт острова", "Матовое стекло", "Светлая кромка", "Тень под островом", "Секунды в часах", "#Анимации", "Характер анимаций", "Блоки по очереди", "#Форма капсулы", "Ширина капсулы", "Высота капсулы" },
            new[] { "Поведение", "#Где остров", "Монитор", "Остров можно отцепить", "Вернуть остров наверх", "#Когда прятаться", "Автоскрытие", "Прятаться в программах", "#Подсказки", "Смена раскладки", "Яркость на острове", "#Клавиша Win", "Клавиша Win открывает библиотеку" },
            new[] { "Музыка", "#Плеер", "Капсула во время музыки", "Плеер на «Главной»", "Мини-плеер при наведении", "Край во время музыки", "#Тексты песен", "Тексты песен", "Сдвиг текста песни", "#Оценки треков", "«В избранное» и «Не интересует»", "Ключ Cider", "Оценки в других плеерах" },
            new[] { "Уведомления", "#Карточки", "Уведомления Windows", "Скрывать текст уведомлений", "Счётчик непрочитанного", "Значки непрочитанного на панели задач", "#Напоминания", "Напоминания о событиях", "Утренняя карточка", "#Календарь", "Календарь по ссылке", "#Погода", "Предупреждать о дожде" },
            new[] { "Игры", "#Остров в играх", "Игровой режим", "Показывать остров в играх", "Нагрузка в капсуле во время игры", "Новый трек поверх игр и видео", "Нагрузка в играх", CoreGames, "#Twitch", "Чат Twitch поверх игры", "Канал Twitch", "Чат Twitch и вне игр" },
            new[] { "Steam и Discord", "#Discord", "Discord через Vencord", "Звонки Discord на острове", "#Steam", "Steam", "Уведомления Steam" },
            new[] { "Нейросети", "#Чат", "Кто отвечает в чате", "#Qwen на этом компьютере", "Модель Qwen 3.5", "Скачать на компьютер", "#Claude", "Ключ Claude API", "Модель Claude", "#Gemini", "Ключ Gemini API", "Модель Gemini", "#Claude Code", "Claude Code на острове", "Показывать, что делает Claude Code", "Звук, когда Claude Code ждёт вас", "Кнопка «Открыть в VS Code»", "#Другие ИИ-агенты (MCP)", "Остров для любых агентов" },
            new[] { "Телефон", "#Пульт", "Пульт с телефона", "Подключить телефон", "#Камера телефона", "Телефон как веб-камера", "Качество камеры", "Проверка камеры" },
            new[] { "AirPods и Beats", "Заряд AirPods и Beats", "Пауза, когда сняли наушники" },
            new[] { "Запись и снимки", "Звук в записи экрана", "Показывать остров на скриншотах" },
            new[] { "Приватность", "Индикаторы камеры и микрофона", "Не запоминать пароли из буфера", "Делиться с приложениями dev.txt", "Показывать музыку, погоду и события другим приложениям dev.txt", "Показывать счётчик непрочитанного", CoreFamily },
            new[] { "Дополнительно", "Режим звонка" },
        };

        Border FindRow(string key)
        {
            Border b;
            if (rowsByTitle.TryGetValue(key, out b)) return b;
            foreach (var kv in rowsByTitle) if (kv.Key.StartsWith(key)) return kv.Value;   // «Kapsula 0.2.5» и подобные
            return null;
        }

        void Arrange()
        {
            // Игровой режим — отдельной строкой в «Играх», чтобы о нём знали не только по сочетанию клавиш
            var gameRow = (Border)Row("Игровой режим", "Остров уезжает за край и не выезжает от мыши — открыть его можно двойным кликом у верхней кромки. Уведомления приходят как обычно, Qwen выгружается из видеопамяти, курсор с телефона не работает. Быстро включается сочетанием из раздела «Клавиши» (по умолчанию Ctrl+Alt+G).",
                Toggle(island.GamerMode, delegate(bool v) { if (v != island.GamerMode) island.ToggleGamerMode(); }), false);
            Sec("Игры").Children.Add(gameRow);
            rowsByTitle["Игровой режим"] = gameRow;   // одноимённая строка в «Клавишах» — это сочетание, она остаётся там
            // все строки из списка сначала вынимаем из их прежних мест
            var placed = new Dictionary<string, List<UIElement>>();
            foreach (string[] spec in Layout)
            {
                var items = new List<UIElement>();
                for (int i = 1; i < spec.Length; i++)
                {
                    if (spec[i].StartsWith("#")) { items.Add(Header(spec[i].Substring(1))); continue; }
                    Border r = FindRow(spec[i]);
                    if (r == null) continue;   // строки нет на этом компьютере (например, один монитор)
                    var parent = r.Parent as Panel;
                    if (parent != null) parent.Children.Remove(r);
                    items.Add(r);
                }
                // подзаголовок без строк под ним не нужен
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    bool hdr = items[i] is TextBlock && (string)((TextBlock)items[i]).Tag == "hdr";
                    bool nextHdr = i == items.Count - 1 || items[i + 1] is TextBlock && (string)((TextBlock)items[i + 1]).Tag == "hdr";
                    if (hdr && nextHdr) items.RemoveAt(i);
                }
                placed[spec[0]] = items;
            }
            foreach (var kv in placed)
            {
                StackPanel sec = Sec(kv.Key);
                var rest = new List<UIElement>();
                foreach (UIElement k in sec.Children)
                {
                    var tb = k as TextBlock;
                    if (tb != null && (string)tb.Tag == "hdr") continue;   // старые подзаголовки заменяются новыми
                    rest.Add(k);
                }
                sec.Children.Clear();
                foreach (UIElement u in kv.Value) sec.Children.Add(u);
                foreach (UIElement u in rest) sec.Children.Add(u);
            }
            // разделы, из которых всё переехало, могли остаться с одними подзаголовками
            foreach (StackPanel sec in sections.Values)
            {
                bool any = false;
                foreach (UIElement k in sec.Children) if (!(k is TextBlock && (string)((TextBlock)k).Tag == "hdr")) any = true;
                if (!any) sec.Children.Clear();
            }
        }

        // ---- Строки, которые появляются, только когда на что-то влияют (Merged.Needs), и «Тема как в Windows»
        readonly List<KeyValuePair<Border, Func<bool>>> deps = new List<KeyValuePair<Border, Func<bool>>>();
        readonly List<Action> pairSync = new List<Action>();          // сводные выборы: подсветка — по тому, что сейчас в настройках
        readonly HashSet<Border> leaving = new HashSet<Border>();     // строки, которые как раз прячутся
        readonly Dictionary<Border, int> revealSeq = new Dictionary<Border, int>();
        int revealN;
        Border themeRow;
        bool themeSeen, camInstalled, built;

        void WireDeps()
        {
            foreach (string[] n in Merged.Needs)
            {
                Border r;
                if (!rowsByTitle.TryGetValue(n[0], out r)) continue;   // строки нет на этом компьютере или её показывает core.txt
                string what = n[1];
                deps.Add(new KeyValuePair<Border, Func<bool>>(r, delegate { return NeedOn(what); }));
                depNote[r] = Merged.NeedNote(what);   // поиск найдёт её и спрятанной — и скажет, когда она появится
            }
            // переключатели, которые меняют и не здесь, раз в секунду встают так, как сейчас в настройках (SwitchSource)
            foreach (var kv in rowSwitch)
            {
                string title;
                Func<bool> get = rowTitle.TryGetValue(kv.Key, out title) ? SwitchSource(title) : null;
                if (get == null) continue;
                Switch sw = kv.Value;
                switchSync.Add(delegate { bool v; try { v = get(); } catch { return; } if (sw.Value != v) sw.Value = v; });
            }
            if (themeRow != null) deps.Add(new KeyValuePair<Border, Func<bool>>(themeRow, delegate
            {
                // однажды показанная строка остаётся до закрытия окна: не пропадает из-под курсора
                themeSeen = themeSeen || Merged.ThemeRowShown(Store.Get("followWin"), IslandWindow.WindowsDark, IslandWindow.IsLight(island.IslandColor));
                return themeSeen;
            }));
            RefreshDeps(false);
            // спрятанную «Тему как в Windows» поиск тоже находит
            if (themeRow != null && themeRow.Visibility != Visibility.Visible)
                quiet[themeRow] = delegate { return themeSeen || Merged.ThemeRowShown(Store.Get("followWin"), IslandWindow.WindowsDark, IslandWindow.IsLight(island.IslandColor)); };
            // раз в секунду — то, что меняется не в этом окне: остров отцепили, Windows сменила тему, core.txt поменял выбор
            // или переключатель, значок у часов перешёл к core.txt, core.txt задал цвет подсветки
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            t.Tick += delegate
            {
                foreach (Action a in switchSync) a();
                RefreshDeps(true);
                foreach (Action a in pairSync) a();
                if (colorDesc != null) { string h = ColorHint(island.SharedAccentOn); if (colorDesc.Text != h) colorDesc.Text = h; }
                if (scroller != null && scroller.Content != searchPage) RefreshNav();   // во время поиска строки разделов — на его странице
            };
            t.Start();
            Closed += delegate { t.Stop(); };
        }

        readonly Dictionary<Border, string> depNote = new Dictionary<Border, string>();   // зависимая строка → когда она появится
        readonly Dictionary<FrameworkElement, Switch> switchOf = new Dictionary<FrameworkElement, Switch>();
        readonly Dictionary<Border, Switch> rowSwitch = new Dictionary<Border, Switch>();   // строка → её переключатель
        readonly Dictionary<Border, string> rowTitle = new Dictionary<Border, string>();    // строка → её название (как в Layout)
        readonly List<Action> switchSync = new List<Action>();
        TextBlock colorDesc;

        // Переключатели, которые меняют и не в этом окне: в core.txt (его страница и сценарии), в меню значка у часов, в общем
        // меню core.txt, сочетанием клавиш. По названию строки — откуда взять, как он стоит сейчас; null — меняется только здесь
        public static readonly string[] Synced =
        {
            "Автоскрытие", "Секунды в часах", "Светлая кромка", "Тень под островом", "Зверёк в капсуле", "Зверёк в переходах",
            "Зверёк гуляет по окнам", "Сезонные наряды зверька", "Тексты песен", "Показывать остров в играх", "Новый трек поверх игр и видео",
            "Нагрузка в капсуле во время игры", "Делиться с приложениями dev.txt", "Показывать музыку, погоду и события другим приложениям dev.txt",
            "Показывать счётчик непрочитанного", "Запускать вместе с Windows", "Автообновление", "Игровой режим",
            "«В избранное» и «Не интересует»", "Заряд AirPods и Beats", "Чат Twitch поверх игры",
            "Клавиша Win открывает библиотеку", "Значки непрочитанного на панели задач"
        };

        Func<bool> SwitchSource(string title)
        {
            switch (title)
            {
                case "Автоскрытие": return delegate { return island.AutoHide; };
                case "Секунды в часах": return delegate { return island.ShowSeconds; };
                case "Светлая кромка": return delegate { return island.RimOn; };
                case "Тень под островом": return delegate { return island.ShadowOn; };
                case "Зверёк в капсуле": return delegate { return island.ShowEyes; };
                case "Зверёк в переходах": return delegate { return island.RideOn; };
                case "Зверёк гуляет по окнам": return delegate { return island.WalkOn; };
                case "Сезонные наряды зверька": return delegate { return Store.Get("petSeason") != "0"; };
                case "Тексты песен": return delegate { return island.LyricsEnabled; };
                case "Показывать остров в играх": return delegate { return Store.Get("showInGames") == "1"; };
                case "Новый трек поверх игр и видео": return delegate { return Store.Get("fsTrack") != "0"; };
                case "Нагрузка в капсуле во время игры": return delegate { return Store.Get("gameLoad") == "1"; };
                case "Делиться с приложениями dev.txt": return delegate { return CoreHub.ShareOn && CoreHub.ShareUnreadOn; };   // включён — только если оба
                case "Показывать музыку, погоду и события другим приложениям dev.txt": return delegate { return CoreHub.ShareOn; };
                case "Показывать счётчик непрочитанного": return delegate { return CoreHub.ShareUnreadOn; };
                case "Запускать вместе с Windows": return delegate { return Autostart.IsOn(); };
                case "Автообновление": return delegate { return Store.Get("autoUpdate") != "0"; };
                case "Игровой режим": return delegate { return island.GamerMode; };
                case "«В избранное» и «Не интересует»": return delegate { return Store.Get("ciderRate") != "0"; };
                case "Заряд AirPods и Beats": return delegate { return Earbuds.Enabled; };
                case "Чат Twitch поверх игры": return delegate { return Store.Get("twitchOverlay") == "1"; };
                case "Клавиша Win открывает библиотеку": return delegate { return Store.Get("explorerStart") != "0"; };
                case "Значки непрочитанного на панели задач": return delegate { return Store.Get("explorerBadges") != "0"; };
            }
            return null;
        }

        // Подсказка у «Цвета острова»: подсветку (у трека без обложки) может задавать core.txt — цвет самого острова всё равно здесь
        public static string ColorHint(bool sharedAccent)
        {
            return "Наведите на цвет — остров сверху сразу покажет его. Клик сохраняет." + (sharedAccent ? " Цвет подсветки задаёт core.txt." : "");
        }

        // В списке разделов — только те, где сейчас есть что показать: раздел, где всё спрятано, появляется, когда в нём
        // появилась строка (например, нашли поиском и открыли строку «пока не трогали»)
        void RefreshNav()
        {
            foreach (Border b in navItems)
            {
                StackPanel sec;
                Visibility want = sections.TryGetValue((string)b.Tag, out sec) && HasRows(sec) ? Visibility.Visible : Visibility.Collapsed;
                if (b.Visibility != want) b.Visibility = want;
            }
        }

        // От чего зависит строка (Merged.Needs): состояние острова или ключ настроек с его значением по умолчанию
        bool NeedOn(string what)
        {
            switch (what)
            {
                case "eyes": return island.ShowEyes;
                case "lyrics": return island.LyricsEnabled;
                case "detached": return island.Detached;
                case "camera": return camInstalled;
                case "coreTray": case "coreTrayBug": return CoreHub.HideOwnTray;
            }
            return IslandWindow.Pref(what);
        }

        void RefreshDeps(bool animate)
        {
            foreach (var d in deps)
            {
                bool want;
                try { want = d.Value(); } catch { continue; }
                Reveal(d.Key, want, animate);
            }
        }

        // После любой перемены в окне зависимые строки появляются или прячутся сразу, а не через секунду
        void AfterChange() { if (built) RefreshDeps(true); }

        // ---- «Пока не трогали — не видно» (Merged.Used): строка стоит на своём месте в разделе, но спрятана, пока её значение
        // такое же, как по умолчанию. Поиск по настройкам её находит — так её можно и включить, и вернуть как было
        readonly Dictionary<Border, Func<bool>> quiet = new Dictionary<Border, Func<bool>>();

        void Quiet(Border row, Func<bool> used)
        {
            if (row == null) return;
            bool on;
            try { on = used(); } catch { on = true; }
            if (on) return;   // уже трогали — обычная строка, видна до закрытия окна, даже если её вернут как было
            row.Visibility = Visibility.Collapsed;
            quiet[row] = used;
        }

        // Последняя строка, добавленная в раздел, — по ключу её настройки
        void QuietLast(Panel p, string key)
        {
            Quiet(p.Children[p.Children.Count - 1] as Border, delegate { return Merged.Used(key, Store.Get(key), SystemParameters.ClientAreaAnimation); });
        }

        // В разделе есть что показать: спрятанные строки и пустые подзаголовки не в счёт
        static bool HasRows(Panel p)
        {
            foreach (UIElement k in p.Children) if (k.Visibility == Visibility.Visible && !IsHeader(k)) return true;
            return false;
        }

        // Строка появляется и прячется плавно: карточка раздвигается или сдвигается (высота), а содержимое строки проявляется
        // или тает, — за Tokens.Motion.BaseMs; при «Меньше движения» или когда раздел не на экране — сразу.
        // Карточка раздела (GroupRows) пересобирается, когда строка уже видна или уже спрятана
        void Reveal(Border row, bool show, bool animate)
        {
            bool shown = row.Visibility == Visibility.Visible && !leaving.Contains(row);
            if (shown == show || row.Parent == searchPage) return;   // найденная поиском строка стоит на странице поиска, пока его не сбросят
            var host = row.Parent as StackPanel;
            UIElement body = row.Child ?? row;   // тает содержимое, а фон карточки остаётся сплошным — без «дыры» посреди карточки
            int my = ++revealN;
            revealSeq[row] = my;
            leaving.Remove(row);
            row.BeginAnimation(FrameworkElement.HeightProperty, null);
            body.BeginAnimation(UIElement.OpacityProperty, null);
            row.Height = double.NaN; body.Opacity = 1;
            if (show) row.Visibility = Visibility.Visible;
            bool smooth = animate && !island.Still && host != null && host.IsVisible;
            if (!smooth)
            {
                row.ClipToBounds = false;
                if (!show) row.Visibility = Visibility.Collapsed;
                if (host != null) GroupRows(host);
                return;
            }
            double from = 0, to = 0;
            if (show)
            {
                GroupRows(host);   // новая строка уже в карточке: углы и линии сразу на местах
                row.Measure(new Size(host.ActualWidth, double.PositiveInfinity));
                to = Math.Max(0, row.DesiredSize.Height - row.Margin.Top - row.Margin.Bottom);
            }
            else { from = row.ActualHeight; leaving.Add(row); }
            row.ClipToBounds = true;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(Tokens.Motion.BaseMs);
            var grow = new DoubleAnimation(from, to, dur) { EasingFunction = ease };
            grow.Completed += delegate
            {
                int now;
                if (!revealSeq.TryGetValue(row, out now) || now != my) return;   // за это время строку снова показали или спрятали
                row.BeginAnimation(FrameworkElement.HeightProperty, null);
                body.BeginAnimation(UIElement.OpacityProperty, null);
                row.Height = double.NaN; body.Opacity = 1; row.ClipToBounds = false;
                if (show) return;
                leaving.Remove(row);
                row.Visibility = Visibility.Collapsed;
                var p = row.Parent as StackPanel;
                if (p != null) GroupRows(p);
            };
            row.BeginAnimation(FrameworkElement.HeightProperty, grow);
            body.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(show ? 0 : 1, show ? 1 : 0, dur) { EasingFunction = ease });
        }

        // Строка сводного выбора (Merged.cs): варианты — точные сочетания прежних ключей, выбор меняет только то, что и правда
        // другое. old — прежние названия строк: поиск находит новую строку и по ним
        FrameworkElement PairRow(string title, string desc, PrefPair p, string old)
        {
            Func<int> now = delegate { return Merged.Choice(p, IslandWindow.Pref(p.A), IslandWindow.Pref(p.B)); };
            Action<int> select;
            var chips = Chips(p.Labels, now(), delegate(int i) { island.SetPair(p, i); }, -1, now, out select);
            pairSync.Add(delegate { select(now()); });   // выбор поменяли не здесь (в core.txt) — подсветка встаёт на то, что есть
            return Words(Row(title, desc, chips, true), string.Join(" ", p.Labels) + " " + old);
        }

        // Дополнительные слова для поиска по строке: прежние названия, подписи вариантов
        FrameworkElement Words(FrameworkElement row, string more)
        {
            var b = row as Border;
            string t;
            if (b != null && rowText.TryGetValue(b, out t)) rowText[b] = t + " " + (more ?? "").ToLowerInvariant();
            return row;
        }

        // Подпись под названием строки (Row): её меняют на ходу — состояние подключения, итог нажатия
        static TextBlock DescOf(FrameworkElement row)
        {
            try { return ((StackPanel)((Panel)((Border)row).Child).Children[0]).Children[1] as TextBlock; } catch { return null; }
        }

        // core.txt установлен — пункты с section (games, startup, family) показывает он (PROTOCOL.md, «Семья»).
        // KAPSULA_TEST_NOCORE=1 — для проверочных снимков окна таким, каким его видят без core.txt
        static bool CoreInstalled { get { return Environment.GetEnvironmentVariable("KAPSULA_TEST_NOCORE") != "1" && DevTxt.CoreApp.Installed; } }
        static bool InCore(string key) { return Merged.ViaCore(CoreInstalled, key); }

        // Одна строка вместо пунктов, которые показывает core.txt (PROTOCOL.md: «Настраивается в core.txt»), — в подсказке что
        // и на какой странице, кнопка открывает эту страницу: у запущенного core.txt — через хаб, у незапущенного — ключом
        // --page (CoreHub.OpenCore). Строк три, по одной на группу: в разметке (Layout) они — под своими именами (key).
        // words — прежние названия строк: поиск находит, куда они переехали
        public const string CoreStartup = "core.txt: запуск и обновления", CoreGames = "core.txt: игры", CoreFamily = "core.txt: чем делиться";

        FrameworkElement CoreLine(string key, string desc, string page, string words)
        {
            var row = (Border)Row("Настраивается в core.txt", desc, PillBtn(DevTxt.CoreApp.Label(CoreHub.Online), false, delegate { CoreHub.OpenCore(page); }), false);
            rowsByTitle[key] = row;
            rowTitle[row] = key;
            return Words(row, words);
        }

        // ---- Поиск по настройкам: найденные строки на время поиска собираются на одну страницу
        TextBox searchBox;
        StackPanel searchPage = new StackPanel();
        readonly List<KeyValuePair<UIElement, KeyValuePair<Panel, int>>> borrowed = new List<KeyValuePair<UIElement, KeyValuePair<Panel, int>>>();

        void ReturnBorrowed()
        {
            for (int i = borrowed.Count - 1; i >= 0; i--)
            {
                var b = borrowed[i];
                searchPage.Children.Remove(b.Key);
                Panel home = b.Value.Key;
                home.Children.Insert(Math.Min(b.Value.Value, home.Children.Count), b.Key);
                // строка «пока не трогали»: включили её в поиске — теперь она обычная, иначе снова прячется
                var row = b.Key as Border;
                Func<bool> used;
                if (row == null || !quiet.TryGetValue(row, out used)) continue;
                bool on;
                try { on = used(); } catch { on = true; }
                if (on) quiet.Remove(row); else row.Visibility = Visibility.Collapsed;
            }
            borrowed.Clear();
            searchPage.Children.Clear();
            foreach (StackPanel sec in sections.Values) GroupRows(sec);
            if (navItems.Count > 0) RefreshNav();
        }

        readonly List<KeyValuePair<string, List<Border>>> lastFound = new List<KeyValuePair<string, List<Border>>>();   // разделы последнего поиска — для проверочных снимков

        void RunSearch(string q)
        {
            ReturnBorrowed();
            lastFound.Clear();
            q = (q ?? "").Trim().ToLowerInvariant();
            // одна буква — ещё не запрос: показываем раздел, но поле не трогаем (иначе первая же буква стиралась)
            if (q.Length < 2) { searchMuted = true; ShowSection(currentSection ?? "Общее"); searchMuted = false; return; }
            string[] words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            int found = 0;
            foreach (string name in SectionOrder)
            {
                StackPanel sec;
                if (!sections.TryGetValue(name, out sec)) continue;
                var hits = new List<Border>();
                var later = new List<Border>();   // спрятанные зависимые строки: сейчас ни на что не влияют — только когда появятся
                foreach (UIElement k in sec.Children)
                {
                    var b = k as Border; string txt;
                    if (b == null || !rowText.TryGetValue(b, out txt)) continue;
                    bool hidden = b.Visibility != Visibility.Visible && !quiet.ContainsKey(b);   // «пока не трогали» ищем как обычные
                    if (hidden && !depNote.ContainsKey(b)) continue;
                    bool all = true;
                    foreach (string w in words) if (!txt.Contains(w) && !name.ToLowerInvariant().Contains(w)) { all = false; break; }
                    if (all) (hidden ? later : hits).Add(b);
                }
                if (hits.Count == 0 && later.Count == 0) continue;
                var head = new TextBlock { Text = name, Foreground = Sub, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 12, 0, 8), Cursor = Cursors.Hand, ToolTip = "Открыть раздел" };
                string target = name;
                var opened = new List<Border>(hits);
                A11y.Press(head, delegate { OpenFound(target, opened); });   // и с клавиатуры: Tab до названия раздела, Enter
                lastFound.Add(new KeyValuePair<string, List<Border>>(target, opened));
                searchPage.Children.Add(head);
                foreach (Border b in hits)
                {
                    borrowed.Add(new KeyValuePair<UIElement, KeyValuePair<Panel, int>>(b, new KeyValuePair<Panel, int>(sec, sec.Children.IndexOf(b))));
                    sec.Children.Remove(b);
                    b.Visibility = Visibility.Visible;
                    searchPage.Children.Add(b);
                    found++;
                }
                foreach (Border b in later)
                {
                    string title;
                    searchPage.Children.Add(NoteRow(rowTitle.TryGetValue(b, out title) ? title : "", depNote[b]));
                    found++;
                }
            }
            if (found == 0) searchPage.Children.Add(new TextBlock { Text = "Ничего не нашлось. Попробуйте другое слово — например, «звук», «телефон» или «игры».", Foreground = Sub, FontSize = 14, Margin = new Thickness(4, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
            GroupRows(searchPage);
            paneTitle.Text = "Поиск";
            if (pvBox != null) pvBox.Visibility = Visibility.Visible;
            paneHint.Text = found > 0 ? "Найдено: " + found : "";
            scroller.Content = searchPage;
            scroller.ScrollToTop();
            foreach (Border b in navItems) { b.Background = Brushes.Transparent; b.BorderBrush = Brushes.Transparent; }
            foreach (Border p in navPills) p.Visibility = Visibility.Hidden;   // поиск — не раздел: полоски выбранного раздела нет
        }

        // Щелчок по названию раздела в найденном: раздел открывается, а найденные в нём строки «пока не трогали» остаются
        // видны до закрытия окна — их искали, чтобы поменять; первая найденная строка — перед глазами
        void OpenFound(string section, List<Border> found)
        {
            foreach (Border b in found)
            {
                if (!quiet.Remove(b)) continue;
                if (b == themeRow) themeSeen = true;   // «Тема как в Windows» ещё и зависимая строка: не прятать её снова через секунду
            }
            searchBox.Text = "";
            ShowSection(section);
            RefreshNav();
            if (found.Count == 0) return;
            Border first = found[0];
            Dispatcher.BeginInvoke(new Action(delegate { first.BringIntoView(); }), DispatcherPriority.Loaded);
        }

        // Найденная поиском, но сейчас спрятанная строка: только её название (бледно) и когда она появится
        Border NoteRow(string title, string note)
        {
            var col = new StackPanel();
            col.Children.Add(new TextBlock { Text = title, Foreground = Sub, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            col.Children.Add(new TextBlock { Text = note, Foreground = Sub, FontSize = 12, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            return new Border { Background = RowBg, CornerRadius = new CornerRadius(4), Padding = new Thickness(18, 13, 18, 14), Margin = new Thickness(0, 0, 0, 8), Child = col, Tag = "row" };
        }

        // Панель раздела по названию: строки настроек добавляются в неё
        StackPanel Sec(string name)
        {
            StackPanel p;
            if (!sections.TryGetValue(name, out p)) { p = new StackPanel(); sections[name] = p; }
            return p;
        }

        // Цвета значков разделов, в порядке SectionOrder
        static readonly Color[] SectionColors =
        {
            Ui.PetColor,
            Color.FromRgb(0x8E, 0x8E, 0x93), Color.FromRgb(0x5E, 0x5C, 0xE6), Tokens.Palette.Green, Color.FromRgb(0x64, 0xD2, 0xFF), Tokens.Palette.Pink, Tokens.Palette.Red,
            Tokens.Palette.Green, Color.FromRgb(0x30, 0xB0, 0xC7), Color.FromRgb(0xE0, 0x7B, 0x45), Tokens.Palette.Green, Color.FromRgb(0xAC, 0xAC, 0xB2), Tokens.Palette.Orange, Tokens.Palette.Blue, Color.FromRgb(0xAF, 0x52, 0xDE), Color.FromRgb(0x63, 0x63, 0x66)
        };
        static readonly Brush Divider = new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x1D));
        static readonly Brush RowHover = new SolidColorBrush(Color.FromRgb(0x32, 0x32, 0x32));

        static bool IsRow(UIElement u) { var b = u as Border; return b != null && (b.Tag as string) == "row"; }
        static bool IsHeader(UIElement u) { var t = u as TextBlock; return t != null && (t.Tag as string) == "hdr"; }

        // Строки настроек, идущие подряд, собираются в одну карточку: скруглены только её внешние углы,
        // между строками — тонкая линия. Так раздел читается как несколько понятных групп, а не россыпь плашек.
        // Спрятанные строки (Collapsed) не в счёт, а подзаголовок, под которым не осталось видимых строк, прячется тоже.
        static void GroupRows(StackPanel p)
        {
            var all = new List<UIElement>();
            foreach (UIElement k in p.Children) all.Add(k);
            for (int i = 0; i < all.Count; i++)
            {
                if (!IsHeader(all[i])) continue;
                bool any = false;
                for (int j = i + 1; j < all.Count && !IsHeader(all[j]); j++) if (all[j].Visibility == Visibility.Visible) { any = true; break; }
                all[i].Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            }
            var kids = all.FindAll(delegate(UIElement u) { return u.Visibility == Visibility.Visible; });
            for (int i = 0; i < kids.Count; i++)
            {
                var b = kids[i] as Border;
                if (!IsRow(b)) continue;
                bool first = i == 0 || !IsRow(kids[i - 1]);
                bool last = i == kids.Count - 1 || !IsRow(kids[i + 1]);
                b.CornerRadius = new CornerRadius(first ? Ui.BlockR : 0, first ? Ui.BlockR : 0, last ? Ui.BlockR : 0, last ? Ui.BlockR : 0);   // углы — как у блоков острова
                b.Margin = new Thickness(0, 0, 0, last ? 16 : 0);
                b.BorderBrush = Divider;
                b.BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1);
            }
        }

        // Раздел «Зверёк» открывается самим зверьком: большой, живой — моргает и поглядывает по сторонам,
        // рядом — кто он и сколько раз его гладили
        FrameworkElement PetHero()
        {
            var pet = new PetView(4.0, RowBg);
            pet.Context = "nav";
            pet.Root.VerticalAlignment = VerticalAlignment.Center;
            pet.Root.Margin = new Thickness(4, 0, 20, 0);
            int pets;
            int.TryParse(Store.Get("petPets"), out pets);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock { Text = "Зверёк — душа kapsula.txt", Foreground = Txt, FontSize = 20, FontWeight = FontWeights.SemiBold });
            texts.Children.Add(new TextBlock { Text = "Живёт в капсуле, переходит туда, куда вы смотрите, гуляет по окнам, приносит уведомления и получает наряды за привычки.", Foreground = Sub, FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            // «1 284 раза» — тысячи, как «Гладили 1 284 раза» на странице «Зверёк»; число не отрывается от «раза»,
            // а в узком окне строка переносится, а не обрезается краем
            texts.Children.Add(new TextBlock { Text = pets > 0 ? "Вы погладили его " + TextTools.Thousands(pets) + (char)0xA0 + Times(pets) + " — поводите по нему курсором ещё" : "Поводите по нему курсором туда-сюда — он это любит", Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            var row = new DockPanel();
            DockPanel.SetDock(pet.Root, Dock.Left);
            row.Children.Add(pet.Root); row.Children.Add(texts);
            return new Border { Background = RowBg, CornerRadius = new CornerRadius(Ui.BlockR), Padding = new Thickness(18, 16, 20, 16), Margin = new Thickness(0, 0, 0, 16), Child = row, Tag = "hero" };
        }

        // Текст ошибки для «Не работает: …» и «Не удалось: …»: сообщения Windows сами кончаются точкой, а мы ставим
        // свою — без этого выходило «…settings.json"..». Пустое — «неизвестная ошибка».
        static string Reason(string e)
        {
            e = (e ?? "").Trim().TrimEnd('.', ' ');
            return e.Length == 0 ? "неизвестная ошибка" : e;
        }

        // «1 раз», «2 раза», «5 раз», «11 раз», «22 раза»
        static string Times(int n)
        {
            int h = n % 100, d = n % 10;
            return h >= 11 && h <= 14 ? "раз" : d >= 2 && d <= 4 ? "раза" : "раз";
        }

        void BuildLayout()
        {
            foreach (StackPanel sec in sections.Values) GroupRows(sec);
            // Каркас как у всех окон dev.txt (kit.txt, NavShell): разделы слева на общем фоне, тёплое свечение
            // dev.txt в левом верхнем углу, у выбранного раздела — полоска цвета акцента
            var root = new Grid { Background = Bg };
            var glowFill = new RadialGradientBrush();
            glowFill.GradientStops.Add(new GradientStop(Color.FromArgb(0x33, Tokens.Palette.Brand.R, Tokens.Palette.Brand.G, Tokens.Palette.Brand.B), 0));
            glowFill.GradientStops.Add(new GradientStop(Color.FromArgb(0x12, Tokens.Palette.Brand.R, Tokens.Palette.Brand.G, Tokens.Palette.Brand.B), 0.5));
            glowFill.GradientStops.Add(new GradientStop(Color.FromArgb(0, Tokens.Palette.Brand.R, Tokens.Palette.Brand.G, Tokens.Palette.Brand.B), 1));
            var glowHost = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
            var glowDot = new System.Windows.Shapes.Ellipse { Width = 1100, Height = 900, Fill = glowFill };
            Canvas.SetLeft(glowDot, -520); Canvas.SetTop(glowDot, -520);
            glowHost.Children.Add(glowDot);
            Grid.SetColumnSpan(glowHost, 2);
            root.Children.Add(glowHost);
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // поля поскромнее: при окне в 700 точек все 16 разделов помещаются без прокрутки (а на экранах поменьше
            // список прокручивается, и ShowSection сама показывает выбранный раздел)
            var nav = new StackPanel { Margin = new Thickness(12, 14, 10, 12) };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 2, 0, 0) };
            var navPet = new PetView(2.0, RowBg);
            navPet.Context = "nav";   // зверёк рядом с названием: моргает и поглядывает по сторонам
            navPet.Root.Margin = new Thickness(0, 0, 2, 0);
            brand.Children.Add(navPet.Root);
            var brandName = new TextBlock { Foreground = Txt, FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            // имя продукта dev.txt: «kapsula» ярко, подпись «.txt™» приглушена — как во всех приложениях экосистемы
            brandName.Inlines.Add(new System.Windows.Documents.Run("kapsula"));
            brandName.Inlines.Add(new System.Windows.Documents.Run(".txt") { Foreground = Sub });
            brandName.Inlines.Add(new System.Windows.Documents.Run("™") { Foreground = Sub, FontSize = 9, FontWeight = FontWeights.Normal, BaselineAlignment = BaselineAlignment.TextTop });
            brand.Children.Add(brandName);
            nav.Children.Add(brand);
            nav.Children.Add(new TextBlock { Text = "версия " + Updater.CurrentText, Foreground = Sub, FontSize = 12, Margin = new Thickness(12, 1, 0, 8) });
            // поиск по всем настройкам
            var sGrid = new Grid { Margin = new Thickness(2, 0, 2, 12) };
            searchBox = new TextBox { Height = 32, Background = Brushes.Transparent, Foreground = Txt, CaretBrush = Txt, BorderThickness = new Thickness(0), Padding = new Thickness(30, 7, 10, 0), FontSize = 14 };
            var sIcon = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12, Foreground = Sub, Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            var sHint = new TextBlock { Text = "Поиск настроек", Foreground = Sub, FontSize = 14, Margin = new Thickness(32, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            var sClip = new Border { CornerRadius = new CornerRadius(4), Background = ChipBg, BorderBrush = Glass.DarkRim, BorderThickness = new Thickness(1), Child = searchBox, ClipToBounds = true };   // поле поиска — капсула, как поля острова
            sGrid.Children.Add(sClip); sGrid.Children.Add(sIcon); sGrid.Children.Add(sHint);
            searchBox.TextChanged += delegate { sHint.Visibility = searchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (!searchMuted) RunSearch(searchBox.Text); };
            searchBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { searchBox.Text = ""; e.Handled = true; } };
            AutomationProperties.SetName(searchBox, "Поиск настроек");
            nav.Children.Add(sGrid);
            // Список разделов — одна остановка Tab, как в параметрах Windows: попадаешь на открытый раздел, дальше — стрелками
            A11y.OneStop(navList, delegate { return navItems.Find(delegate(Border b) { return (string)b.Tag == currentSection; }); });
            nav.Children.Add(navList);
            for (int i = 0; i < SectionOrder.Length; i++)
            {
                string name = SectionOrder[i];
                if (!sections.ContainsKey(name)) continue;
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                // значок раздела — белый на цветном скруглённом квадрате, у каждого раздела свой цвет
                Color tint = SectionColors[i % SectionColors.Length];
                // как в настройках macOS: белый значок на цветной скруглённой плитке с бликом сверху
                // значок раздела — как во всех окнах dev.txt: значок Segoe Fluent Icons без плитки, у зверька — его лапка
                row.Children.Add(new Border
                {
                    Width = 20, Height = 20, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = name == "Зверёк" ? (UIElement)Ui.Paw(1.4, Txt) : new TextBlock { Text = SectionGlyphs[i], FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Foreground = Txt, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                });
                row.Children.Add(new TextBlock { Text = name, Foreground = Txt, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
                row.Margin = new Thickness(14, 0, 8, 0);
                var pill = new Border { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Background = new SolidColorBrush(Tokens.Palette.Brand), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden };
                navPills.Add(pill);
                var item = new Pressable { Height = 38, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 1, 0, 1), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(0), Child = new Grid { Children = { row, pill } }, Tag = name };
                // диктору — название раздела (а не значок перед ним) и что в нём
                AutomationProperties.SetName(item, name);
                AutomationProperties.SetHelpText(item, SectionHints[i]);
                A11y.Press(item, delegate { ShowSection(name); });
                item.KeyDown += NavKey;
                item.MouseEnter += delegate { if ((string)item.Tag != currentSection) item.Background = NavHover; };
                Fx.Press(item, 0.97);
                item.MouseLeave += delegate { if ((string)item.Tag != currentSection) item.Background = Brushes.Transparent; };
                navItems.Add(item);
                navList.Children.Add(item);
            }
            RefreshNav();   // раздел, где всё спрятано, в списке не нужен, пока в нём не появится строка
            var navDock = new DockPanel();
            var saved = new TextBlock { Text = "Изменения сохраняются сразу", Foreground = Sub, FontSize = 12, Margin = new Thickness(24, 8, 12, 14) };
            DockPanel.SetDock(saved, Dock.Bottom);
            navDock.Children.Add(saved);
            // колесо мыши листает, толстой полосы Windows 7 нет. Сама прокрутка — не остановка Tab: фокус — на пунктах внутри
            navDock.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = nav, IsTabStop = false, FocusVisualStyle = null });
            root.Children.Add(new Border { Background = Brushes.Transparent, Child = navDock });

            var pane = new DockPanel { Margin = new Thickness(28, 22, 10, 0) };
            var head = new StackPanel { Margin = new Thickness(4, 0, 0, 12) };
            paneTitle = new TextBlock { Foreground = Txt, FontSize = 28, FontWeight = FontWeights.SemiBold };
            paneHint = new TextBlock { Foreground = Sub, FontSize = 14, Margin = new Thickness(0, 3, 0, 0) };
            head.Children.Add(paneTitle); head.Children.Add(paneHint);
            DockPanel.SetDock(head, Dock.Top);
            pane.Children.Add(head);
            FrameworkElement pv = BuildPreview();
            DockPanel.SetDock(pv, Dock.Top);
            pane.Children.Add(pv);
            // Tab идёт по строкам, а не по самой прокрутке; щелчок по пустому месту по-прежнему даёт листать стрелками
            scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 16, 16), IsTabStop = false, FocusVisualStyle = null };
            pane.Children.Add(scroller);
            // правая часть — плотнее боковой панели, с тонкой линией-разделителем слева
            var paneBack = new Border { Background = Brushes.Transparent };
            Grid.SetColumn(paneBack, 1);
            root.Children.Add(paneBack);
            Grid.SetColumn(pane, 1);
            root.Children.Add(pane);
            Content = root;

            string last = SectionName(Store.Get("settingsTab"));
            ShowSection(sections.ContainsKey(last) && HasRows(sections[last]) ? last : "Зверёк");   // впервые — с раздела зверька
        }

        // Превью: живая копия острова прямо в окне настроек. В «Музыке» показывает мини-плеер, у строк про «Главную» —
        // главную панель, в остальных — сам остров как он сейчас выглядит на экране.
        const double PvH = 150, PvHomeH = 210;
        FrameworkElement pvIsland, pvHome, pvMini;
        Border pvHomeBox, pvBox;
        TextBlock pvCaption;
        DispatcherTimer pvTimer;

        FrameworkElement BuildPreview()
        {
            var bg = new LinearGradientBrush(Color.FromRgb(0x3A, 0x45, 0x63), Color.FromRgb(0x27, 0x2C, 0x40), 90);
            var grid = new Grid { ClipToBounds = true };

            // окно в остров шире прежних 520 точек: капсула во всю «Ширину капсулы» (до +240), панель (584) и строка команд
            // видны целиком; не влезает в рамку — уменьшается (Viewbox), а не обрезается по краям
            double pvW = Math.Max(520, IslandWindow.PreviewBaseW - 80);
            var mirror = new VisualBrush(island.PreviewRoot) { Stretch = Stretch.None, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(IslandWindow.PreviewBaseW / 2 - pvW / 2, 0, pvW, PvH) };
            pvIsland = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                Child = new Rectangle { Fill = mirror, Width = pvW, Height = PvH } };
            grid.Children.Add(pvIsland);

            pvHomeBox = new Border { Width = IslandWindow.PreviewEW, Height = island.PreviewHomeH, Background = island.PreviewInk, CornerRadius = new CornerRadius(IslandWindow.PreviewER), ClipToBounds = true,
                Child = new Rectangle { Width = IslandWindow.PreviewEW, Height = IslandWindow.PreviewEH + 60, VerticalAlignment = VerticalAlignment.Top, Fill = new VisualBrush(island.PreviewHome) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, IslandWindow.PreviewEW, IslandWindow.PreviewEH + 60) } } };
            pvHome = new Viewbox { Height = PvHomeH - 16, Child = pvHomeBox, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            grid.Children.Add(pvHome);

            var miniBox = new Border { Width = IslandWindow.PreviewMW, Height = IslandWindow.PreviewMH, Background = island.PreviewInk, CornerRadius = new CornerRadius(IslandWindow.PreviewMR), ClipToBounds = true,
                Child = new Rectangle { Fill = new VisualBrush(island.PreviewMini) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, IslandWindow.PreviewMW, IslandWindow.PreviewMH) } } };
            pvMini = new Viewbox { Height = PvH - 40, Child = miniBox, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            grid.Children.Add(pvMini);

            pvCaption = new TextBlock { Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), FontSize = 12, Margin = new Thickness(12, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
            grid.Children.Add(pvCaption);

            pvTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            pvTimer.Tick += delegate { UpdatePreview(); };
            pvTimer.Start();
            Closed += delegate { pvTimer.Stop(); };
            pvBox = new Border { Height = PvH, CornerRadius = new CornerRadius(8), Background = bg, Margin = new Thickness(0, 0, 16, 18), Child = grid, ClipToBounds = true, BorderBrush = Divider, BorderThickness = new Thickness(1) };
            return pvBox;
        }

        int hoverKind = -1, hoverSeq;

        // Какой пример показывает остров при наведении на строку
        static string DemoFor(string title)
        {
            switch (title)
            {
                case "Уведомления Windows": case "Скрывать текст уведомлений": return "notif";
                case "Напоминания о событиях": return "remind";   // карточка или отсчёт — по тому, что выбрано (Row)
                case "Смена раскладки": return "layout";
                case "Яркость на острове": return "bright";
                case "Зверёк гуляет по окнам": return "walk";
                case "Игровой режим": return "gamer";
                case "Новый трек поверх игр и видео": return "track";
                case "Счётчик непрочитанного": return "unread";
                case "Индикаторы камеры и микрофона": return "privacy";
                case "Зверёк в переходах": case "Блоки по очереди": return "motion";   // остров раскрывается и сворачивается сам
            }
            return null;
        }

        // Что показать в превью для строки настроек: 1 — главная панель, 2 — мини-плеер, 0 — сам остров, -1 — как у раздела
        static int PreviewKindFor(string title)
        {
            string t = title ?? "";
            if (t.Contains("Главн")) return 1;
            if (t.StartsWith("Мини-плеер") || t.StartsWith("Тексты песен") || t.Contains("текста песни")) return 2;   // только строки про текст песни, не «Скрывать текст уведомлений»
            if (t.StartsWith("Капсула") || t.Contains("край") || t.Contains("Край") || t.StartsWith("Новый трек") || t.StartsWith("Зверёк") || t.StartsWith("Секунды")) return 0;
            return -1;
        }

        void UpdatePreview()
        {
            if (pvIsland == null) return;
            int kind = hoverKind >= 0 ? hoverKind : currentSection == "Музыка" ? 2 : 0;
            if (kind == 2 && !island.PreviewHasMedia) kind = 0;   // ничего не играет — мини-плеер пуст, показываем сам остров
            pvIsland.Visibility = kind == 0 ? Visibility.Visible : Visibility.Collapsed;
            pvHome.Visibility = kind == 1 ? Visibility.Visible : Visibility.Collapsed;
            pvMini.Visibility = kind == 2 ? Visibility.Visible : Visibility.Collapsed;
            if (kind == 1) { island.PreviewRefresh(); pvHomeBox.Height = island.PreviewHomeH; }
            // Высота рамки зависит только от раздела: иначе при наведении на разные строки рамка прыгала, строки
            // уезжали из-под курсора, и превью начинало мигать.
            pvBox.Height = currentSection == "Музыка" ? PvHomeH : PvH;
            pvHome.Height = pvBox.Height - 16;   // «Главная» в низкой рамке — уменьшается целиком, а не срезается сверху и снизу
            pvCaption.Text = kind == 1 ? "Главная" : kind == 2 ? "Мини-плеер" : "Остров сейчас";
        }

        bool searchMuted;
        public void ShowSection(string name)
        {
            name = SectionName(name);
            if (!sections.ContainsKey(name)) return;
            if (borrowed.Count > 0 || scroller != null && scroller.Content == searchPage) ReturnBorrowed();
            if (currentSection != null && name != currentSection && !HasRows(sections[name])) return;   // в разделе сейчас нечего показать
            if (!searchMuted && searchBox != null && searchBox.Text.Length > 0) { searchMuted = true; searchBox.Text = ""; searchMuted = false; }   // переход по разделу сбрасывает поиск, а сам поиск — нет
            // где настройки ничего не меняют на самом острове, большое превью только мешает
            if (pvBox != null) pvBox.Visibility = name == "Нейросети" || name == "Телефон" || name == "Клавиши" ? Visibility.Collapsed : Visibility.Visible;
            currentSection = name;
            UpdatePreview();
            int idx = Array.IndexOf(SectionOrder, name);
            paneTitle.Text = name;
            paneHint.Text = idx >= 0 ? SectionHints[idx] : "";
            scroller.Content = sections[name];
            scroller.ScrollToTop();
            // выбранный раздел — плотное стекло с бликом, остальные — без подложки
            for (int k = 0; k < navItems.Count; k++)
            {
                Border b = navItems[k]; bool on = (string)b.Tag == name;
                b.Background = on ? NavSel : Brushes.Transparent;
                if (k < navPills.Count) navPills[k].Visibility = on ? Visibility.Visible : Visibility.Hidden;
                AutomationProperties.SetItemStatus(b, on ? "открыт" : "");
            }
            // на невысоком экране список разделов прокручивается: выбранный (из поиска, с прошлого раза, по ссылке с острова)
            // показываем целиком, а не спрятанным за краем или под надписью внизу
            foreach (Border b in navItems)
                if ((string)b.Tag == name)
                {
                    Border nb = b;
                    Dispatcher.BeginInvoke(new Action(delegate { nb.BringIntoView(); }), DispatcherPriority.Loaded);
                }
            // раздел появляется мягко: чуть всплывает и проявляется; при «Меньше движения» или выключенных анимациях
            // Windows — только проявляется, без сдвига (как страницы острова, RisePage)
            StackPanel sec = sections[name];
            var rise = sec.RenderTransform as TranslateTransform;
            if (rise == null) { rise = new TranslateTransform(); sec.RenderTransform = rise; }
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            rise.BeginAnimation(TranslateTransform.YProperty, island.Still ? null : new System.Windows.Media.Animation.DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            rise.Y = 0;
            sec.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            Store.Set("settingsTab", name);
        }

        // Стрелки в списке разделов, как в параметрах Windows: вверх и вниз — соседний раздел (сразу открывается), Home и
        // End — первый и последний. Спрятанные разделы (в них сейчас нечего показать) пропускаются
        void NavKey(object sender, KeyEventArgs e)
        {
            int dir = e.Key == Key.Down ? 1 : e.Key == Key.Up ? -1 : 0;
            int from = navItems.IndexOf(sender as Border);
            if (from < 0 || (dir == 0 && e.Key != Key.Home && e.Key != Key.End)) return;
            e.Handled = true;
            var shown = new bool[navItems.Count];
            for (int i = 0; i < shown.Length; i++) shown[i] = navItems[i].Visibility == Visibility.Visible;
            int to = e.Key == Key.Home ? A11y.Step(shown, -1, 1) : e.Key == Key.End ? A11y.Step(shown, shown.Length, -1) : A11y.Step(shown, from, dir);
            if (to < 0 || to >= navItems.Count || to == from) return;
            navItems[to].Focus();
            ShowSection((string)navItems[to].Tag);
        }

        // Окно настроек на разделе и строке в нём — для кнопок острова (IslandWindow.OpenSettingsFor): нужная строка
        // перед глазами, как после щелчка по разделу в поиске (OpenFound). Строки нет на этом компьютере или она сейчас
        // спрятана — просто раздел
        public void ShowRow(string section, string title)
        {
            Border r = FindRow(title);
            var found = new List<Border>();
            if (r != null && r.Visibility == Visibility.Visible) found.Add(r);
            OpenFound(section, found);
        }

        // Куда ведут кнопки острова: раздел и строка в нём (названия — как в Layout). what: key — «Свой ключ…» в пустом чате:
        // ключ нейросети, которая сейчас отвечает (provider — Ai.ProviderName; у Qwen ключа нет — его скачивание); chat —
        // «Настройки…», когда сайт чата не открылся; claudeCode — «Подключить в настройках» на вкладке Claude Code;
        // discord — «Подробнее» на карточке Discord
        public static string[] Place(string what, string provider)
        {
            switch (what)
            {
                case "key": return new[] { "Нейросети", provider == "Gemini" ? "Ключ Gemini API" : provider == "Qwen" ? "Скачать на компьютер" : "Ключ Claude API" };
                case "claudeCode": return new[] { "Нейросети", "Claude Code на острове" };
                case "discord": return new[] { "Steam и Discord", "Discord через Vencord" };
            }
            return new[] { "Нейросети", "Кто отвечает в чате" };
        }

        // Размер окна настроек по рабочей области экрана: ширина, высота, наименьшие ширина и высота. Обычно 840 × 700;
        // на небольшом экране окно не уходит за край, а растянуть его можно, сжать меньше 840 × 520 — нет
        public static double[] WindowSize(double workW, double workH)
        {
            double w = Math.Min(840, workW), h = Math.Min(700, workH - 16);
            return new[] { w, h, w, Math.Min(520, h) };
        }

        // Кнопка, открывающая страницу в браузере. Сама Kapsula ничего оттуда не скачивает и не ставит.
        FrameworkElement LinkButton(string text, string url)
        {
            var b = new Pressable { Role = AutomationControlType.Hyperlink, Background = ChipBg, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 6, 14, 7), Cursor = Cursors.Hand, Child = new TextBlock { Text = text, Foreground = Txt, FontSize = 14, FontWeight = FontWeights.SemiBold } };
            Glass.DarkButton(b);   // кнопки-ссылки — то же стекло, что и остальные
            A11y.Press(b, delegate { try { System.Diagnostics.Process.Start(url); } catch { } });
            return b;
        }

        // Под описанием строки мода Windhawk (Explorer.cs): строка состояния — спрятана, пока пуста, — и кнопка к исходнику
        // мода на GitHub. Переключатель строки остаётся справа, как был. Возвращает строку состояния
        TextBlock ModNote(FrameworkElement row, string url)
        {
            var texts = (StackPanel)((Grid)((Border)row).Child).Children[0];
            var status = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            texts.Children.Add(status);
            var link = LinkButton("Исходник мода", url);
            link.HorizontalAlignment = HorizontalAlignment.Left;
            link.Margin = new Thickness(0, 10, 0, 0);
            texts.Children.Add(link);
            return status;
        }

        FrameworkElement Header(string text)
        {
            return new TextBlock { Text = text, Foreground = Sub, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 12, 0, 8), Tag = "hdr" };
        }

        FrameworkElement Row(string title, string desc, FrameworkElement control, bool below)
        {
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            // «Название · бета» — оранжевая плашка «БЕТА»; «Название · альфа» — голубая «АЛЬФА»: совсем сырая функция, по умолчанию выключена
            const string betaMark = " · бета", alphaMark = " · альфа";
            bool alpha = title.EndsWith(alphaMark);
            // название — до двух строк (рядом бывает широкий элемент: сочетание « — занято», две кнопки), а не срез
            // посреди буквы; плашка «БЕТА» при нехватке места переходит на следующую строку
            if (title.EndsWith(betaMark) || alpha)
            {
                string mark = alpha ? alphaMark : betaMark;
                Color mc = alpha ? Color.FromRgb(0x40, 0xB4, 0xFF) : Tokens.Palette.Orange;
                var head = new WrapPanel();
                var headTb = new TextBlock { Text = title.Substring(0, title.Length - mark.Length), Foreground = Txt, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = title.Substring(0, title.Length - mark.Length) };
                Ui.Lines(headTb, 2);
                head.Children.Add(headTb);
                head.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0x33, mc.R, mc.G, mc.B)), CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(0, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = alpha ? "АЛЬФА" : "БЕТА", Foreground = new SolidColorBrush(mc), FontSize = 10.5, FontWeight = FontWeights.Bold }
                });
                texts.Children.Add(head);
            }
            else
            {
                var titleTb = new TextBlock { Text = title, Foreground = Txt, FontSize = 14, FontWeight = FontWeights.SemiBold, ToolTip = title };
                Ui.Lines(titleTb, 2);
                texts.Children.Add(titleTb);
            }
            if (!string.IsNullOrEmpty(desc)) texts.Children.Add(new TextBlock { Text = desc, Foreground = Sub, FontSize = 12, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            FrameworkElement body;
            if (below)
            {
                var col = new StackPanel();
                col.Children.Add(texts);
                control.Margin = new Thickness(0, 10, 0, 0);
                control.HorizontalAlignment = HorizontalAlignment.Left;
                col.Children.Add(control);
                body = col;
            }
            else
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(texts);
                control.VerticalAlignment = VerticalAlignment.Center;
                control.Margin = new Thickness(16, 0, 0, 0);
                Grid.SetColumn(control, 1);
                g.Children.Add(control);
                body = g;
            }
            var rowBox = new Border { Background = RowBg, CornerRadius = new CornerRadius(4), Padding = new Thickness(18, 13, 18, 14), Margin = new Thickness(0, 0, 0, 8), Child = body, Tag = "row" };
            string baseTitle = title.Replace(" · бета", "").Replace(" · альфа", "");
            if (!rowsByTitle.ContainsKey(baseTitle)) rowsByTitle[baseTitle] = rowBox;
            rowText[rowBox] = (baseTitle + " " + (desc ?? "")).ToLowerInvariant();
            rowTitle[rowBox] = baseTitle;
            NameParts(control, baseTitle);
            Switch rowSw;
            if (switchOf.TryGetValue(control, out rowSw)) rowSwitch[rowBox] = rowSw;   // переключатель строки — его сверяют с настройками (SwitchSource)
            // Наведение на строку — остров сам показывает пример: карточку, подсказку, напоминание
            string demo = DemoFor(baseTitle);
            if (demo != null)
            {
                var dt = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
                dt.Tick += delegate { dt.Stop(); island.ShowDemo(demo != "remind" ? demo : IslandWindow.Pref("soonPill") || !IslandWindow.Pref("calendar") ? "soon" : "calendar"); };
                rowBox.MouseEnter += delegate { dt.Stop(); dt.Start(); };
                rowBox.MouseLeave += delegate { dt.Stop(); };
            }
            rowBox.MouseEnter += delegate { rowBox.Background = RowHover; };
            rowBox.MouseLeave += delegate { rowBox.Background = RowBg; };
            // Превью показывает то, что меняет строка под курсором: главную панель, мини-плеер или сам остров.
            int kind = PreviewKindFor(title);
            if (kind >= 0)
            {
                rowBox.MouseEnter += delegate { hoverSeq++; hoverKind = kind; UpdatePreview(); };
                rowBox.MouseLeave += delegate
                {
                    // сбрасываем не сразу: при переходе на соседнюю строку превью не должно на миг возвращаться к общему виду
                    int seq = ++hoverSeq;
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
                    t.Tick += delegate { t.Stop(); if (seq == hoverSeq) { hoverKind = -1; UpdatePreview(); } };
                    t.Start();
                };
            }
            return rowBox;
        }

        // Диктору — по названию строки: переключатель, ползунок и поле ввода называются как строка («Автоскрытие»), а у
        // кнопок и вариантов с надписью («Сохранить», «Компактный») название строки звучит подсказкой — что сохранить,
        // из чего выбор. Кнопки, которые строка достраивает позже, остаются со своей надписью
        static void NameParts(DependencyObject d, string title)
        {
            var el = d as FrameworkElement;
            if (el is Pressable)
            {
                if (string.IsNullOrEmpty(AutomationProperties.GetName(el)) && A11y.FirstText(el) == null) AutomationProperties.SetName(el, title);
                else if (string.IsNullOrEmpty(AutomationProperties.GetHelpText(el))) AutomationProperties.SetHelpText(el, title);
                return;   // внутри кнопки — только её надпись
            }
            if ((el is TextBox || el is PasswordBox) && string.IsNullOrEmpty(AutomationProperties.GetName(el))) AutomationProperties.SetName(el, title);
            foreach (object c in LogicalTreeHelper.GetChildren(d))
            {
                var cd = c as DependencyObject;
                if (cd != null) NameParts(cd, title);
            }
        }

        // Переключатель, которым можно управлять снаружи: set ставит его в нужное положение без вызова changed.
        // Нужен там, где действие может не получиться (подключение плагина) и переключатель должен вернуться назад.
        // Тот же переключатель Windows 11, что и у остальных строк, а не свой зелёный: вид у всех строк один
        FrameworkElement ToggleSet(bool on, Action<bool> changed, out Action<bool> set)
        {
            Switch.Reduced = island.Still;
            var sw = new Switch(on, Tokens.Palette.Brand, Color.FromRgb(0x3A, 0x3A, 0x3F), delegate(bool v) { changed(v); AfterChange(); });
            set = delegate(bool v) { sw.Value = v; };
            switchOf[sw.Root] = sw;
            return sw.Root;
        }

        // Переключатель Windows 11 в цвете акцента. После каждого щелчка строки, которые от него зависят, появляются или прячутся
        FrameworkElement Toggle(bool on, Action<bool> changed)
        {
            Switch.Reduced = island.Still;
            var sw = new Switch(on, Tokens.Palette.Brand, Color.FromRgb(0x3A, 0x3A, 0x3F), delegate(bool v) { changed(v); AfterChange(); });
            switchOf[sw.Root] = sw;
            return sw.Root;
        }

        // Ползунок: live вызывается при каждом движении (без записи в настройки), done — когда отпустили.
        FrameworkElement SliderCtl(double min, double max, double step, double value, Func<double, string> fmt, Action<double> live, Action<double> done)
        {
            const double W = 300, T = 18;
            double cur = Math.Max(min, Math.Min(max, value));
            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = ChipBg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(T / 2, 0, T / 2, 0) };
            var fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = OnBg, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(T / 2, 0, 0, 0) };
            var thumb = new Ellipse { Width = T, Height = T, Fill = Brushes.White, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 5, ShadowDepth = 1, Direction = 270, Opacity = 0.35, Color = Colors.Black }, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            var area = new Grid { Width = W, Height = 28, Background = Brushes.Transparent };
            area.Children.Add(track); area.Children.Add(fill); area.Children.Add(thumb);
            // для клавиатуры и диктора ползунок — Pressable вокруг дорожки: имя ему даёт строка, значение — подпись справа
            var box = new Pressable { Role = AutomationControlType.Slider, CornerRadius = new CornerRadius(4), Child = area, Focusable = true, FocusVisualStyle = A11y.Ring(4) };
            // подпись — с запасом под «обычная» полужирным (около 58 точек в Segoe UI на Windows 10)
            var label = new TextBlock { Foreground = Txt, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 1), Width = 64 };
            Action paint = delegate
            {
                double f = (cur - min) / (max - min);
                fill.Width = f * (W - T);
                thumb.Margin = new Thickness(f * (W - T), 0, 0, 0);
                label.Text = fmt(cur);
                AutomationProperties.SetItemStatus(box, label.Text);
            };
            Action<MouseEventArgs> move = delegate(MouseEventArgs e)
            {
                double f = Math.Max(0, Math.Min(1, (e.GetPosition(area).X - T / 2) / (W - T)));
                double v = min + Math.Round(f * (max - min) / step) * step;
                v = Math.Max(min, Math.Min(max, v));
                if (Math.Abs(v - cur) < 1e-9) return;
                cur = v; paint(); live(cur);
            };
            area.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { area.CaptureMouse(); move(e); e.Handled = true; };
            area.MouseMove += delegate(object s, MouseEventArgs e) { if (area.IsMouseCaptured) move(e); };
            area.MouseLeftButtonUp += delegate { if (area.IsMouseCaptured) { area.ReleaseMouseCapture(); done(cur); } };
            // Стрелки — на шаг (вправо и вверх — больше), Home и End — к краям. Остров меняется сразу (live), а в настройки
            // значение записывается, когда перестали нажимать (done перестраивает остров — не на каждое нажатие)
            var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            settle.Tick += delegate { settle.Stop(); done(cur); };
            Action flush = delegate { if (settle.IsEnabled) { settle.Stop(); done(cur); } };
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                int dir = e.Key == Key.Right || e.Key == Key.Up ? 1 : e.Key == Key.Left || e.Key == Key.Down ? -1 : 0;
                if (dir == 0 && e.Key != Key.Home && e.Key != Key.End) return;
                e.Handled = true;
                double v = e.Key == Key.Home ? min : e.Key == Key.End ? max : SliderKey(cur, min, max, step, dir);
                if (Math.Abs(v - cur) < 1e-9) return;
                cur = v; paint(); live(cur);
                settle.Stop(); settle.Start();
            };
            box.LostKeyboardFocus += delegate { flush(); };
            Closed += delegate { flush(); };
            paint();
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(box); row.Children.Add(label);
            return row;
        }

        // Ползунок со стрелок: steps шагов от cur, по сетке шага (как при перетаскивании) и не за края
        public static double SliderKey(double cur, double min, double max, double step, int steps)
        {
            double v = min + (Math.Round((cur - min) / step) + steps) * step;
            return Math.Max(min, Math.Min(max, v));
        }

        // Выбор одного варианта из нескольких: варианты лежат в общей дорожке, подсветка выбранного
        // переезжает от одного к другому — так же, как вкладки на самом острове.
        FrameworkElement Chips(string[] labels, int selected, Action<int> pick) { Action<int> s; return Chips(labels, selected, pick, -1, null, out s); }
        FrameworkElement Chips(string[] labels, int selected, Action<int> pick, int again, Func<int> current) { Action<int> s; return Chips(labels, selected, pick, again, current, out s); }

        // again — вариант, который срабатывает и при повторном нажатии (открывает окно выбора, как «Другой…» у шрифта);
        // current — что выбрано на самом деле после pick: окно закрыли «Отменой» — подсветка возвращается туда;
        // select — поставить выбор снаружи, не вызывая pick: настройку поменяли не здесь (в core.txt, кнопкой на острове)
        FrameworkElement Chips(string[] labels, int selected, Action<int> pick, int again, Func<int> current, out Action<int> select)
        {
            // варианты переносятся на следующую строку, если не влезают в ширину строки настроек: «Другой…» у шрифта
            // и «Qwen на этом ПК» не уходят за край. Подсветка выбранного ездит по обеим осям.
            var row = new WrapPanel();
            var items = new List<Border>();
            var tx = new TranslateTransform();
            var thumb = new Border { Height = 28, CornerRadius = new CornerRadius(4), Background = Glass.DarkStrong, BorderBrush = Glass.DarkRim, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, RenderTransform = tx, Width = 0, IsHitTestVisible = false };
            int cur = selected;
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            Action<bool> move = delegate(bool animate)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    ((TextBlock)items[i].Child).Foreground = i == cur ? Txt : Sub;
                    AutomationProperties.SetItemStatus(items[i], i == cur ? "выбрано" : "");   // диктор слышит, какой вариант выбран
                }
                if (cur < 0 || cur >= items.Count) { thumb.Opacity = 0; return; }
                Border it = items[cur];
                double w = it.ActualWidth;
                if (w <= 0) return;
                Point pt = it.TranslatePoint(new Point(0, 0), row);
                thumb.Opacity = 1;
                if (animate && thumb.ActualWidth > 0)
                {
                    var dur = TimeSpan.FromMilliseconds(260);
                    tx.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(pt.X, dur) { EasingFunction = ease });
                    tx.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(pt.Y, dur) { EasingFunction = ease });
                    thumb.BeginAnimation(FrameworkElement.WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(thumb.ActualWidth, w, dur) { EasingFunction = ease });
                }
                else
                {
                    tx.BeginAnimation(TranslateTransform.XProperty, null); tx.BeginAnimation(TranslateTransform.YProperty, null); thumb.BeginAnimation(FrameworkElement.WidthProperty, null);
                    tx.X = pt.X; tx.Y = pt.Y; thumb.Width = w;
                }
            };
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var c = new Pressable { Height = 28, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 0, 14, 1), Background = Brushes.Transparent, Child = new TextBlock { Text = labels[i], FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center } };
                A11y.Press(c, delegate
                {
                    if (cur == idx && idx != again) return;
                    cur = idx; move(true); pick(idx);
                    if (current != null) { int actual = current(); if (actual != cur) { cur = actual; move(true); } }
                    AfterChange();
                });
                // стрелки влево и вправо ходят по вариантам, а выбирают Enter и пробел: выбор сразу меняет остров
                // («Другой…» у шрифта и вовсе открывает окно) — проходить мимо вариантов это не должно
                c.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    int dir = e.Key == Key.Right ? 1 : e.Key == Key.Left ? -1 : 0;
                    if (dir == 0) return;
                    e.Handled = true;
                    var shown = new bool[items.Count];
                    for (int k = 0; k < shown.Length; k++) shown[k] = items[k].Visibility == Visibility.Visible;
                    int to = A11y.Step(shown, idx, dir);
                    if (to != idx) items[to].Focus();
                };
                items.Add(c);
                row.Children.Add(c);
            }
            A11y.OneStop(row, delegate { return cur >= 0 && cur < items.Count ? items[cur] : null; });   // выбор — одна остановка Tab, на выбранном варианте
            var grid = new Grid();
            grid.Children.Add(thumb); grid.Children.Add(row);
            var track = new Border { Background = Glass.DarkFill, BorderBrush = Glass.DarkRim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, Child = grid };
            // в одну строку — капсула; перенеслось на вторую — скругление как у строк списка
            row.SizeChanged += delegate { track.CornerRadius = row.ActualHeight > 34 ? new CornerRadius(Ui.RowR) : new CornerRadius(4); move(false); };
            track.Loaded += delegate { move(false); };
            select = delegate(int i) { if (i == cur) return; cur = i; move(true); };
            return track;
        }
        // Гардероб зверька: «Сам», «По сезону», «Без наряда» и обновки за привычки. Ещё не полученные — бледные,
        // с тем, сколько осталось; выбрать их нельзя.
        FrameworkElement OutfitPicker()
        {
            var wrap = new WrapPanel { MaxWidth = 470 };
            var ids = new List<string> { "", "season", "none" };
            var labels = new List<string> { "Сам", "По сезону", "Без наряда" };
            var locked = new List<string> { null, null, null };
            for (int i = 0; i < IslandWindow.OutfitIds.Length; i++)
            {
                ids.Add(IslandWindow.OutfitIds[i]);
                bool have = island.OutfitHave(i);
                labels.Add(IslandWindow.OutfitNames[i] + (have ? "" : " · " + island.OutfitProgress(i)));
                locked.Add(have ? null : "Пока нет: нужно " + IslandWindow.OutfitFor(i) + " (сейчас " + island.OutfitProgress(i) + ")");
            }
            string cur = island.OutfitChoice();
            if (ids.IndexOf(cur) < 0) cur = "";
            var chips = new List<Border>();
            Action paint = delegate
            {
                for (int i = 0; i < chips.Count; i++)
                {
                    bool on = ids[i] == cur;
                    chips[i].Background = on ? OnBg : Brushes.Transparent;
                    chips[i].BorderBrush = on ? Brushes.Transparent : Divider;
                    ((TextBlock)chips[i].Child).Foreground = on ? OnTxt : Sub;
                    AutomationProperties.SetItemStatus(chips[i], on ? "выбрано" : "");
                }
            };
            for (int i = 0; i < ids.Count; i++)
            {
                int idx = i;
                var tb = new TextBlock { Text = labels[i], FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                var c = new Pressable { Height = 30, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 0, 14, 1), Margin = new Thickness(0, 0, 6, 6), BorderThickness = new Thickness(1), Child = tb };
                if (locked[i] != null) { c.Opacity = 0.45; c.ToolTip = locked[i]; }
                else A11y.Press(c, delegate { cur = ids[idx]; paint(); island.SetOutfit(cur); });
                chips.Add(c);
                wrap.Children.Add(c);
            }
            paint();
            return wrap;
        }

        // Список программ, в которых остров прячется: выбранные — плашками (клик убирает), «Добавить» — из открытых сейчас.
        FrameworkElement HideAppsEditor()
        {
            var wrap = new WrapPanel { MaxWidth = 470 };
            Action fill = null;
            fill = delegate
            {
                wrap.Children.Clear();
                List<string> apps = IslandWindow.HideApps();
                foreach (string a in apps)
                {
                    string name = a;
                    var tb = new TextBlock { Text = name + "  ✕", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = OnTxt, VerticalAlignment = VerticalAlignment.Center };
                    var c = new Pressable { Height = 30, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 0, 12, 1), Margin = new Thickness(0, 0, 6, 6), Background = OnBg, Child = tb, ToolTip = "Убрать из списка" };
                    AutomationProperties.SetName(c, "Убрать " + name + " из списка");   // диктору — не «✕», а что сделает кнопка
                    A11y.Press(c, delegate { List<string> cur = IslandWindow.HideApps(); cur.RemoveAll(delegate(string x) { return string.Equals(x, name, StringComparison.OrdinalIgnoreCase); }); IslandWindow.SetHideApps(cur); fill(); });
                    wrap.Children.Add(c);
                }
                var addText = new TextBlock { Text = "+ Добавить программу", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Txt, VerticalAlignment = VerticalAlignment.Center };
                var add = new Pressable { Height = 30, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 0, 14, 1), Margin = new Thickness(0, 0, 6, 6), Background = ChipBg, Child = addText };
                AutomationProperties.SetName(add, "Добавить программу");
                Glass.DarkButton(add);
                A11y.Press(add, delegate
                {
                    // Программы, у которых сейчас открыто окно. Названия окон никуда не сохраняются — только имя программы.
                    var menu = new System.Windows.Forms.ContextMenuStrip();
                    var seen = new List<string>(IslandWindow.HideApps());
                    seen.Add("Kapsula");
                    try
                    {
                        foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcesses())
                        {
                            string pn, title;
                            try { if (p.MainWindowHandle == IntPtr.Zero) continue; pn = p.ProcessName; title = p.MainWindowTitle ?? ""; } catch { continue; }
                            if (title.Length == 0 || seen.Exists(delegate(string x) { return string.Equals(x, pn, StringComparison.OrdinalIgnoreCase); })) continue;
                            seen.Add(pn);
                            // длинный заголовок окна — «…» в середине: видно и начало, и конец; целиком — в подсказке
                            string shown = Ui.MiddleEllipsis(title, 48);
                            string app = pn;
                            // одиночный «&» меню Windows приняло бы за подчёркнутую букву и съело («Tom & Jerry» → «Tom  Jerry»)
                            var mi = menu.Items.Add((pn + "  —  " + shown).Replace("&", "&&"), null, delegate { List<string> cur = IslandWindow.HideApps(); cur.Add(app); IslandWindow.SetHideApps(cur); fill(); });
                            if (shown != title) mi.ToolTipText = title;
                        }
                    }
                    catch { }
                    if (menu.Items.Count == 0) menu.Items.Add("Нет открытых программ").Enabled = false;
                    menu.ShowItemToolTips = true;
                    DarkMenuRenderer.Apply(menu, 420, false);   // строки растут под самую длинную подпись и под масштаб Windows
                    Point at = add.PointToScreen(new Point(0, add.ActualHeight + 6));
                    menu.Show(new System.Drawing.Point((int)at.X, (int)at.Y));
                });
                wrap.Children.Add(add);
            };
            fill();
            return wrap;
        }

        ScrollViewer scroller;
        public void ScrollTo(double y) { if (scroller != null) scroller.ScrollToVerticalOffset(y); }

        // ---- Проверочные снимки (ключ --settingsdump папка): каждый раздел — окно, как его видно на экране (NN-win.png),
        // и раздел целиком, во всю длину, без прокрутки (NN-full.png); в index.txt — названия и сколько строк видно.
        // Ничего не нажимается и не меняется; после последнего раздела вызывается done.
        public void DumpSections(string dir, Action done)
        {
            var names = new List<string>();
            foreach (string n in SectionOrder) if (sections.ContainsKey(n) && HasRows(sections[n])) names.Add(n);
            try { System.IO.Directory.CreateDirectory(dir); } catch { }
            var index = new StringBuilder();
            int i = -1;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };   // раздел успевает проявиться (ShowSection — 260 мс)
            t.Tick += delegate
            {
                if (i >= 0)
                {
                    string stem = System.IO.Path.Combine(dir, (i + 1).ToString("00"));
                    StackPanel sec = sections[names[i]];
                    int rows = 0;
                    foreach (UIElement k in sec.Children) if (k is Border && ((Border)k).Tag as string == "row" && k.Visibility == Visibility.Visible) rows++;
                    try { SavePng(Content as FrameworkElement, stem + "-win.png", null); SavePng(sec, stem + "-full.png", Bg); index.AppendLine((i + 1).ToString("00") + "\t" + names[i] + "\t" + rows); }
                    catch (Exception ex) { index.AppendLine((i + 1).ToString("00") + "\t" + names[i] + "\t" + ex.Message); }
                }
                i++;
                if (i < names.Count) { ShowSection(names[i]); return; }
                t.Stop();
                try { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "index.txt"), index.ToString(), Encoding.UTF8); } catch { }
                string flip = Environment.GetEnvironmentVariable("KAPSULA_TEST_REVEAL");
                Action next = flip != null && flip.Contains(":") ? (Action)delegate { RevealCheck(dir, flip.Substring(0, flip.IndexOf(':')), flip.Substring(flip.IndexOf(':') + 1), done); } : done;
                // KAPSULA_TEST_SEARCH=слово — ещё снимок страницы поиска: спрятанные «пока не трогали» строки поиск находит
                string q = Environment.GetEnvironmentVariable("KAPSULA_TEST_SEARCH");
                if (string.IsNullOrEmpty(q)) { next(); return; }
                searchBox.Text = q;
                var st = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                st.Tick += delegate
                {
                    st.Stop();
                    try { SavePng(Content as FrameworkElement, System.IO.Path.Combine(dir, "search-win.png"), null); SavePng(searchPage, System.IO.Path.Combine(dir, "search.png"), Bg); } catch { }
                    // KAPSULA_TEST_SEARCHOPEN=1 — ещё и щелчок по первому найденному разделу: он открывается с найденной строкой
                    if (Environment.GetEnvironmentVariable("KAPSULA_TEST_SEARCHOPEN") != "1" || lastFound.Count == 0) { searchBox.Text = ""; next(); return; }
                    OpenFound(lastFound[0].Key, lastFound[0].Value);
                    var ot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                    ot.Tick += delegate
                    {
                        ot.Stop();
                        try { SavePng(Content as FrameworkElement, System.IO.Path.Combine(dir, "search-open-win.png"), null); SavePng(sections[currentSection], System.IO.Path.Combine(dir, "search-open.png"), Bg); } catch { }
                        next();
                    };
                    ot.Start();
                };
                st.Start();
            };
            t.Start();
        }

        // Проверка зависимых строк (KAPSULA_TEST_REVEAL=раздел:ключ): ключ переключается так же, как его строкой, и раздел
        // снимается посреди появления (rN-mid.png) и после него (rN.png) — туда и обратно. Ключ потом стоит как был
        void RevealCheck(string dir, string section, string key, Action done)
        {
            ShowSection(section);
            var steps = new List<KeyValuePair<int, Action>>();
            Action<string> shot = delegate(string name) { try { SavePng(sections[SectionName(section)], System.IO.Path.Combine(dir, name + ".png"), Bg); } catch { } };
            Action flipIt = delegate { island.SetPref(key, !IslandWindow.Pref(key)); AfterChange(); };
            steps.Add(new KeyValuePair<int, Action>(700, flipIt));
            steps.Add(new KeyValuePair<int, Action>(Tokens.Motion.BaseMs / 2, delegate { shot("r1-mid"); }));
            steps.Add(new KeyValuePair<int, Action>(700, delegate { shot("r1"); flipIt(); }));
            steps.Add(new KeyValuePair<int, Action>(Tokens.Motion.BaseMs / 2, delegate { shot("r2-mid"); }));
            steps.Add(new KeyValuePair<int, Action>(700, delegate { shot("r2"); }));
            int at = 0;
            var t = new DispatcherTimer();
            t.Tick += delegate
            {
                t.Stop();
                if (at >= steps.Count) { done(); return; }
                steps[at].Value();
                at++;
                t.Interval = TimeSpan.FromMilliseconds(at < steps.Count ? steps[at].Key : 300);
                t.Start();
            };
            t.Interval = TimeSpan.FromMilliseconds(steps[0].Key);
            t.Start();
        }

        // Элемент — в PNG, как он нарисован сейчас (без прокрутки и обрезки родителем); back — подложка под прозрачным
        static void SavePng(FrameworkElement el, string file, Brush back)
        {
            if (el == null) return;
            int w = (int)Math.Ceiling(el.ActualWidth), h = (int)Math.Ceiling(el.ActualHeight);
            if (w <= 0 || h <= 0) return;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                if (back != null) dc.DrawRectangle(back, null, new Rect(0, 0, w, h));
                dc.DrawRectangle(new VisualBrush(el) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h), AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = System.IO.File.Create(file)) enc.Save(fs);
        }

        // ---- редактор горячих клавиш
        Hot capturing;
        TextBlock capturingLabel;
        Dictionary<Hot, TextBlock> hotLabels = new Dictionary<Hot, TextBlock>();
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x62));

        void PaintHot(Hot h)
        {
            TextBlock tb = hotLabels[h];
            tb.Text = IslandWindow.HotText(h.Mods, h.Vk) + (h.Ok ? "" : " — занято");
            tb.Foreground = h.Ok ? (h.Vk == 0 ? Sub : Txt) : Red;
        }

        FrameworkElement HotChip(Hot h)
        {
            var tb = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            hotLabels[h] = tb;
            // диктору — само сочетание (надпись на кнопке), а подсказкой — что оно делает (название строки, Row)
            var chip = new Pressable { Height = 30, MinWidth = 120, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 0, 14, 1), Background = ChipBg, Child = tb };
            Glass.DarkButton(chip);
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            A11y.Press(chip, delegate
            {
                if (capturing != null) PaintHot(capturing);
                capturing = h; capturingLabel = tb;
                tb.Text = "Нажмите сочетание…"; tb.Foreground = Sub;
                // На время ввода снимаем все сочетания острова, иначе нажатие сработало бы как команда.
                island.SuspendHotkeys(true);
                if (!chip.IsKeyboardFocused) Focus();   // с клавиатуры (Enter) фокус остаётся на кнопке — Tab потом идёт дальше
            });
            chip.MouseRightButtonDown += delegate
            {
                if (capturing != null) { capturing = null; island.SuspendHotkeys(false); }
                island.SetHotkey(h, h.DefMods, h.DefVk);
                PaintHot(h);
            };
            PaintHot(h);
            return chip;
        }

        void OnCaptureKey(object sender, KeyEventArgs e)
        {
            if (capturing == null) return;
            e.Handled = true;
            Key k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin) return;
            Hot h = capturing;
            if (k == Key.Escape) { capturing = null; island.SuspendHotkeys(false); PaintHot(h); return; }
            uint mods = 0;
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods |= 0x1;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods |= 0x2;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods |= 0x4;
            if ((Keyboard.Modifiers & ModifierKeys.Windows) != 0) mods |= 0x8;
            capturing = null;
            island.SuspendHotkeys(false);
            if (k == Key.Back || k == Key.Delete) island.SetHotkey(h, 0, 0);
            else if ((mods & 0xB) == 0) { capturingLabel.Text = "Нужен Ctrl, Alt или Win"; capturingLabel.Foreground = Red; return; }
            else island.SetHotkey(h, mods, (uint)KeyInterop.VirtualKeyFromKey(k));
            PaintHot(h);
        }

        // ---- «Приватность»: индикаторы камеры и микрофона, пароли в буфере, чем kapsula.txt делится с приложениями dev.txt
        void BuildSecuritySection(StackPanel sp)
        {
            // «Индикатор микрофона» и «Индикатор камеры» — один выбор (Merged.Dots), все четыре сочетания
            sp.Children.Add(PairRow("Индикаторы камеры и микрофона", "Точка в капсуле и короткое сообщение, когда какая-то программа включает микрофон (оранжевая точка) или веб-камеру (зелёная).", Merged.Dots, "индикатор микрофона индикатор камеры"));
            sp.Children.Add(Row("Не запоминать пароли из буфера", "Пароли, скопированные из менеджеров паролей, не попадают в историю буфера kapsula.txt. История буфера и так хранится только в памяти и стирается при выходе.", Toggle(Store.Get("clipSecrets") != "0", delegate(bool v) { Store.Set("clipSecrets", v ? "1" : "0"); }), false));
            // Чем kapsula.txt делится с остальными приложениями dev.txt через хаб core.txt (CoreHub.cs). Пока core.txt установлен,
            // это на его странице «Общие» (section «family»). Иначе — один переключатель на оба ключа, пока они совпадают;
            // разошлись (одно из двух раньше выключили) — два прежних, чтобы было видно как есть (Merged.ShareShown)
            bool share = CoreHub.ShareOn, unread = CoreHub.ShareUnreadOn;
            if (InCore("share")) sp.Children.Add(CoreLine(CoreFamily, "Чем kapsula.txt делится с другими приложениями dev.txt: музыка, погода, события и счётчик непрочитанного — на странице «Общие».", "general", "делиться с приложениями dev.txt показывать музыку погоду и события счётчик непрочитанного связь"));
            else if (Merged.ShareShown("share", share, unread))
                sp.Children.Add(Words(Row("Делиться с приложениями dev.txt", "Через core.txt другие приложения dev.txt узнают, что играет (с обложкой и текстом песни), какая погода, что в календаре (только название и время события) и сколько сообщений из Discord и Steam вы не открыли (только числа). Дальше этого компьютера ничего не уходит.",
                    Toggle(share, delegate(bool v) { island.SetFlag("hubShare", v); island.SetFlag("hubUnread", v); }), false), "показывать музыку погоду и события счётчик непрочитанного"));
            else
            {
                sp.Children.Add(Row("Показывать музыку, погоду и события другим приложениям dev.txt", "Через core.txt остальные приложения dev.txt узнают, какой трек сейчас играет (с обложкой и текстом песни), какая погода и что сегодня в календаре — только название и время события. Дальше этого компьютера ничего не уходит.", Toggle(share, delegate(bool v) { island.SetFlag("hubShare", v); }), false));
                sp.Children.Add(Row("Показывать счётчик непрочитанного", "Другие приложения dev.txt видят, сколько сообщений из Discord и Steam вы ещё не открывали — только числа, без текста и имён.", Toggle(unread, delegate(bool v) { island.SetFlag("hubUnread", v); }), false));
            }
            sp.Children.Add(Row("Показывать остров на скриншотах", "По умолчанию остров скрыт от снимков, записи экрана и трансляций. Если из-за этого программа записи не снимает рабочий стол (например, оверлей NVIDIA) — включите. Матовое стекло тогда не работает. Если подключены «Звонки Discord на острове», во время демонстрации экрана в Discord остров скрыт всё равно — личные сообщения не попадут в трансляцию.", Toggle(island.ShowInCapture, delegate(bool v) { island.SetFlag("showInCapture", v); }), false));
        }

        // ---- «Дополнительно» и то, что раскладывается отсюда по своим разделам (Layout): утро, игры, Twitch, телефон, MCP
        void BuildExtrasSection(StackPanel sp)
        {
            sp.Children.Add(Row("Утренняя карточка", "Раз в день, когда вы впервые садитесь за компьютер до полудня: сколько задач на сегодня, ближайшая из них и кнопка «Фокус».", Toggle(Store.Get("morningCard") != "0", delegate(bool v) { Store.Set("morningCard", v ? "1" : "0"); }), false));
            // «Скоро дождь» (IslandWindow.RainCheck, Weather.RainSoon); строка переезжает в «Уведомления» (Layout)
            sp.Children.Add(Words(Row("Предупреждать о дожде", "Карточка «Скоро дождь», когда после сухого часа в ближайший час осадки вероятны на 60% и больше. Не чаще раза в три часа и только с городом на вкладке «Погода»; при «Не беспокоить» — тихо в историю. При запасном прогнозе — без предупреждений.", Toggle(Store.Get("rainAlert") != "0", delegate(bool v) { Store.Set("rainAlert", v ? "1" : "0"); }), false), "погода дождь снег гроза осадки зонт"));
            // альфа: спрятана, пока её не включали (Merged.Used); поиск по настройкам её находит
            sp.Children.Add(Row("Режим звонка · альфа", "Сырая функция, по умолчанию выключена. kapsula.txt сама угадывает звонок: Discord, Zoom, Teams, Telegram или браузер держит микрофон и в разговоре кто-то говорит. Тогда капсула показывает длительность звонка, а «Главная» — большую кнопку микрофона и выбор устройств. Может ошибаться.", Toggle(Store.Get("callMode") == "1", delegate(bool v) { Store.Set("callMode", v ? "1" : "0"); }), false));
            QuietLast(sp, "callMode");
            sp.Children.Add(Row("Нагрузка в играх · бета", "В игре на весь экран в левом верхнем углу — маленькая полоска: процессор, видеокарта, память и время. Мышь проходит сквозь неё.", Toggle(Store.Get("gameStrip") == "1", delegate(bool v) { Store.Set("gameStrip", v ? "1" : "0"); }), false));
            // нагрузка в самой капсуле, без отдельного окна, — только когда остров остаётся поверх игры («Показывать в играх»).
            // Что остров делает в играх, при установленном core.txt настраивается на его странице «Игры» (section «games»)
            if (InCore("gameLoad")) Sec("Игры").Children.Add(CoreLine(CoreGames, "Показывать ли остров поверх игр и видео на весь экран, новый трек поверх них и нагрузку в капсуле — на странице «Игры».", "games", "показывать остров в играх новый трек поверх игр и видео нагрузка в капсуле во время игры"));
            else sp.Children.Add(Row("Нагрузка в капсуле во время игры", "Пока остров показан поверх игры на весь экран («Показывать остров в играх»), свёрнутая капсула вместо часов показывает одну строку: процессор, видеокарта и память. Обновляется раз в две секунды, без анимаций.", Toggle(Store.Get("gameLoad") == "1", delegate(bool v) { island.SetFlag("gameLoad", v); }), false));
            sp.Children.Add(Row("Чат Twitch поверх игры · бета","Сообщения чата выбранного канала справа поверх игры. Читаются анонимно — входить в Twitch не нужно, писать в чат отсюда нельзя. Чат YouTube так показать нельзя: YouTube требует ключ разработчика.", Toggle(Store.Get("twitchOverlay") == "1", delegate(bool v) { Store.Set("twitchOverlay", v ? "1" : "0"); island.TwitchSync(); }), false));
            var chan = new TextBox { Width = 220, Height = 30, Background = ChipBg, Foreground = Txt, BorderThickness = new Thickness(0), Padding = new Thickness(10, 5, 10, 0), CaretBrush = Txt, FontSize = 14, Text = Store.Get("twitchChannel") };
            chan.LostFocus += delegate { Store.Set("twitchChannel", chan.Text.Trim().TrimStart('#')); island.TwitchSync(); };
            chan.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { Store.Set("twitchChannel", chan.Text.Trim().TrimStart('#')); island.TwitchSync(); } };
            sp.Children.Add(Row("Канал Twitch", "Имя канала из адреса: twitch.tv/имя.", chan, false));
            sp.Children.Add(Row("Чат Twitch и вне игр", "Показывать окно чата всегда, а не только в играх на весь экран.", Toggle(Store.Get("twitchAlways") == "1", delegate(bool v) { Store.Set("twitchAlways", v ? "1" : "0"); }), false));

            sp = Sec("Телефон");
            sp.Children.Add(Header("Камера телефона"));
            var camRow = new StackPanel { Orientation = Orientation.Horizontal };
            var camStatus = new TextBlock { Foreground = Sub, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            var camCol = new StackPanel();
            camCol.Children.Add(camRow); camCol.Children.Add(camStatus);
            Action camPaint = null;
            // Установка и удаление ждут окно Windows и сам установщик до минуты — в фоне, чтобы окно настроек не замирало.
            // Пока идёт (PhoneCam.SetupBusy — один признак на всю программу, переживает и закрытие окна настроек), кнопки
            // камеры ничего не запускают, а только говорят, что надо подождать
            Action camWait = delegate { camStatus.Text = PhoneCam.SetupText(true, PhoneCam.SetupRunning); };
            Action<bool, int> camDone = delegate(bool install, int code)
            {
                // поставили — заставка в памяти кадров (порт для телефона откроет «Подключить телефон»); удалили —
                // закрываем сервер камеры для телефона и отпускаем память кадров
                if (code == PhoneCam.SetupOk) { if (install) PhoneCam.Prepare(island); else PhoneCam.Stop(); }
                camStatus.Text = PhoneCam.SetupText(install, code);
                camPaint();
            };
            Action<bool, string> camSetup = delegate(bool install, string wait)
            {
                if (PhoneCam.SetupBusy) { camWait(); return; }
                camStatus.Text = wait;
                var t = new Thread(delegate()
                {
                    // не уложилась в минуту — сейчас строка «идёт дольше минуты», а когда установщик закончит, второй вызов
                    // camDone поставит заставку и обновит кнопки (и в закрытом уже окне: заставка нужна всё равно)
                    bool ended = false;   // итог уже пришёл — запоздавшая строка «идёт дольше минуты» его не затирает
                    int code = PhoneCam.Setup(install, delegate(int last) { Dispatcher.BeginInvoke(new Action(delegate { ended = true; camDone(install, last); })); });
                    Dispatcher.BeginInvoke(new Action(delegate { if (!ended) camDone(install, code); }));
                }) { IsBackground = true, Name = "CamSetup" };
                t.SetApartmentState(ApartmentState.STA);   // окно Windows с запросом прав открывается так же, как раньше из потока окна
                t.Start();
            };
            camPaint = delegate
            {
                camRow.Children.Clear();
                bool inst = PhoneCam.Installed, fresh = inst && PhoneCam.UpToDate;
                camInstalled = inst;   // «Качество камеры» нужно, только пока камера установлена
                if (!inst || !fresh)
                    camRow.Children.Add(PillBtn(inst ? "Обновить драйвер" : "Установить камеру", true, delegate { camSetup(true, "Ставлю камеру — Windows спросит разрешение…"); }));
                if (inst)
                {
                    var conn = PillBtn("Подключить телефон", fresh, delegate { if (PhoneCam.SetupBusy) { camWait(); return; } PhoneCam.Start(island); PhoneCam.ShowQr(); });
                    conn.Margin = new Thickness(inst && !fresh ? 8 : 0, 0, 0, 0);
                    camRow.Children.Add(conn);
                    var rm = PillBtn("Удалить", false, delegate
                    {
                        if (PhoneCam.SetupBusy) { camWait(); return; }
                        if (MessageBox.Show(this, "Удалить камеру «Kapsula Camera» из Windows? Понадобятся права администратора.", "kapsula.txt", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                        camSetup(false, "Удаляю камеру — Windows спросит разрешение…");
                    });
                    rm.Margin = new Thickness(8, 0, 0, 0);
                    camRow.Children.Add(rm);
                }
                if (camStatus.Text.Length == 0)
                    camStatus.Text = !inst ? "Windows спросит разрешение администратора: драйвер камеры ставится для всего компьютера. Сам драйвер — часть kapsula.txt, ничего не скачивается."
                        : !fresh ? "Вышла новая версия драйвера — обновите, чтобы она заработала."
                        : "Установлена. Камера в программах называется «Kapsula Camera». Драйвер камеры загружают все программы, которые ищут камеры; редкие игры с камерой и строгим античитом могут не пустить его к себе — тогда будет вылет, а не бан. Не пользуетесь камерой — удалите её, поставить снова можно в один клик.";
                AfterChange();   // поставили или удалили камеру — «Качество камеры» появляется или прячется
            };
            camPaint();
            sp.Children.Add(Row("Телефон как веб-камера · бета", "Камера телефона становится обычной камерой Windows: её видят Discord, Zoom, Teams, браузеры и OBS. Телефон подключается по QR-коду через домашнюю сеть Wi-Fi. Связь с телефоном открывается, только когда вы его подключаете, и закрывается сама через 10 минут без него.", camCol, true));
            sp.Children.Add(Row("Качество камеры", "Что камера предлагает программам первым. С вариантами «· 60» программы и сайты получают только режимы на 60 кадров; Discord сам берёт не больше 30. Для 1080p · 60 и 4K нужны хороший телефон и быстрый Wi-Fi; если картинка дёргается, выберите качество пониже. После смены переоткройте программу с камерой.", Chips(PhoneCam.ModeNames, PhoneCam.Mode, delegate(int i) { PhoneCam.Mode = i; }), true));
            // окно с картинкой камеры (PhoneCam.ShowPreview); строка видна, только пока камера установлена (Merged.Needs)
            sp.Children.Add(Row("Проверка камеры", "Окно с картинкой «Kapsula Camera» — такой её видят Discord, Zoom и браузеры. Пока телефон не подключён, там заставка kapsula.txt. Камера работает, только пока окно открыто.",
                PillBtn("Проверить камеру", false, delegate { PhoneCam.ShowPreview(this); }), false));
            sp.Children.Add(Header("Телефон"));
            Action<bool> pSet;
            var pBtn = ToggleSet(Store.Get("phoneRemote") == "1", delegate(bool v)
            {
                Store.Set("phoneRemote", v ? "1" : "0");
                if (!v) { Phone.Stop(); return; }
                // в общественной сети, которую вы ещё не разрешали, — сначала вопрос; «Нет» — пульт не включается, и больше
                // ничего не говорим. Не запустился по другой причине (порт занят) — сразу говорим почему. Переключатель остаётся
                // включённым: из-за сети пульт включится сам, когда Windows сочтёт её частной
                if (Phone.Enable(island, this) && !Phone.Running && Phone.Error != null) MessageBox.Show(this, Phone.Error, "kapsula.txt");
            }, out pSet);
            // о брандмауэре — здесь: переключатель включает пульт через Phone.Enable, а он спрашивает только в общественной сети
            sp.Children.Add(Row("Пульт с телефона · бета", "Телефон в той же сети Wi-Fi открывает страницу по QR-коду: музыка и громкость, курсор, ввод текста, слайды, файлы с полки, блокировка и сон. Только в домашней сети и по секретной ссылке; в общественной сети спросит разрешения. Windows может спросить про брандмауэр — разрешите для частных сетей. Без дела выключается через 20 минут. В игре на весь экран и в игровом режиме курсор, клавиши и ввод текста с телефона отключены — чтобы античит не принял их за макрос.", pBtn, false));
            var pRow = new StackPanel { Orientation = Orientation.Horizontal };
            var qr = PillBtn("Показать QR-код", true, delegate { Phone.ShowQr(island, null); pSet(Store.Get("phoneRemote") == "1"); });
            pRow.Children.Add(qr);
            var renew = PillBtn("Новые ссылки", false, delegate { Phone.NewToken(); PhoneCam.NewKey(); MessageBox.Show(this, "Старые ссылки пульта и камеры больше не работают. Покажите телефону новый QR-код.", "kapsula.txt"); });
            renew.Margin = new Thickness(8, 0, 0, 0);
            pRow.Children.Add(renew);
            sp.Children.Add(Row("Подключить телефон", "У пульта и камеры — свои ссылки из QR-кодов. Если ссылка попала не туда — сделайте новые: старые сразу перестанут работать.", pRow, false));

            sp = Sec("Дополнительно");
            sp.Children.Add(Header("Другие ИИ-агенты (MCP)"));
            var mRow = new StackPanel { Orientation = Orientation.Horizontal };
            // Переключатель сервера для агентов: без него сервер, раз включённый кнопкой, слушал бы при каждом запуске
            Action<bool> mSet;
            var mBtn = ToggleSet(ClaudeBridge.McpOn, delegate(bool v)
            {
                Store.Set("mcp", v ? "1" : "0");
                if (v) ClaudeBridge.Start(); else if (!ClaudeBridge.Enabled) ClaudeBridge.Stop();   // «Claude Code на острове» сервер ещё нужен
            }, out mSet);
            mRow.Children.Add(mBtn);
            var copy = PillBtn("Скопировать настройку", true, delegate
            {
                string tok = ClaudeBridge.Token();   // сначала ключ, потом сервер: сервер читает ключ при запуске
                if (tok.Length == 0) { MessageBox.Show(this, "Не удалось создать секретный ключ в папке настроек kapsula.txt.", "kapsula.txt"); return; }
                Store.Set("mcp", "1"); ClaudeBridge.Start(); mSet(true);   // MCP-серверу не нужен «Claude Code на острове»
                if (!ClaudeBridge.Listening) { MessageBox.Show(this, "MCP-сервер не запустился: " + Reason(ClaudeBridge.Error) + ".", "kapsula.txt"); return; }
                string json = "{\n  \"mcpServers\": {\n    \"kapsula\": {\n      \"type\": \"http\",\n      \"url\": \"" + ClaudeBridge.McpUrl + "\",\n      \"headers\": { \"X-Kapsula-Token\": \"" + tok + "\", \"X-Kapsula-Agent\": \"Мой агент\" }\n    }\n  }\n}";
                try { Clipboard.SetText(json); } catch { }
                MessageBox.Show(this, "Настройка скопирована. Вставьте её в файл MCP-серверов вашего агента (Cursor, Codex, Claude Desktop и т. п.) и поменяйте «Мой агент» на его имя.\n\nВ настройке есть секретный ключ — не публикуйте её.", "kapsula.txt");
            });
            copy.Margin = new Thickness(12, 0, 0, 0);
            mRow.Children.Add(copy);
            sp.Children.Add(Row("Остров для любых агентов", "Агенты с поддержкой MCP могут показывать на острове уведомления (notify) и задавать вопросы с кнопками (ask). Сервер слушает только этот компьютер: " + ClaudeBridge.McpUrl + " и пускает только с ключом. Переключатель держит сервер включённым и без «Claude Code на острове».", mRow, true));
        }
        Border PillBtn(string text, bool main, Action click)
        {
            var b = new Pressable { Height = 30, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 0, 14, 1),
                Child = new TextBlock { Text = text, Foreground = main ? OnTxt : Txt, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center } };
            // обычная кнопка — стекло; главная — залита синим, как в iOS, с тем же бликом сверху
            Glass.DarkButton(b);
            if (main) b.Background = Glass.Tinted(Tokens.Palette.Blue);
            A11y.Press(b, click);   // Tab, Enter и пробел; мышью — при отпускании
            Fx.Press(b, 0.95);
            return b;
        }
        // Скачивание Qwen: кнопка, ход скачивания, удаление
        Action qwenRefresh;
        FrameworkElement BuildQwenEditor()
        {
            var col = new StackPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var status = new TextBlock { Foreground = Sub, FontSize = 12, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
            var bar = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = ChipBg, Margin = new Thickness(0, 8, 0, 0), Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
            var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = OnBg, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            bar.Child = fill;
            col.Children.Add(row); col.Children.Add(bar); col.Children.Add(status);
            string shown = null;
            Action paint = null;
            paint = delegate
            {
                var m = QwenLocal.Chosen;
                var ru = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");   // «6,2 ГБ» с запятой и при английском формате чисел в Windows
                string mode = QwenLocal.Busy ? "busy" : QwenLocal.Downloaded(m) && QwenLocal.EngineReady ? (QwenLocal.CanSpeedUp ? "ready-slow" : "ready") : "none";
                string key = mode + m.Id + QwenLocal.HasFiles(m) + Ai.Local;   // появилось или удалено недокачанное, сменился выбор в чате — перестроить кнопки
                if (key != shown)
                {
                    shown = key;
                    row.Children.Clear();
                    if (mode == "busy") row.Children.Add(PillBtn("Отменить", false, delegate { QwenLocal.Cancel(); }));
                    else if (mode.StartsWith("ready"))
                    {
                        var use = PillBtn(Ai.Local ? "Используется в чате" : "Отвечать в чате", !Ai.Local, delegate { Store.Set("aiProvider", "local"); shown = null; paint(); });
                        row.Children.Add(use);
                        var del = PillBtn("Удалить", false, delegate
                        {
                            if (MessageBox.Show(this, "Удалить Qwen " + m.Name + " с компьютера? Освободится около " + m.SizeGb.ToString("0.#", ru) + " ГБ.", "kapsula.txt", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                            QwenLocal.Delete(m); shown = null; paint();
                        });
                        del.Margin = new Thickness(6, 0, 0, 0); row.Children.Add(del);
                        if (QwenLocal.CanSpeedUp)
                        {
                            var fast = PillBtn("Ускорить на NVIDIA · 0,6 ГБ", true, delegate { QwenLocal.SpeedUp(); shown = null; paint(); });
                            fast.ToolTip = "Скачать сборку llama.cpp на CUDA: на видеокартах NVIDIA отвечает в разы быстрее";
                            fast.Margin = new Thickness(6, 0, 0, 0); row.Children.Add(fast);
                        }
                    }
                    else
                    {
                        row.Children.Add(PillBtn("Скачать Qwen " + m.Name + " · " + m.SizeGb.ToString("0.#", ru) + " ГБ", true, delegate { QwenLocal.Download(m); shown = null; paint(); }));
                        if (QwenLocal.HasFiles(m))
                        {
                            // недокачанная модель или оставшийся движок — их тоже убирает «Удалить»
                            var drop = PillBtn("Удалить", false, delegate
                            {
                                if (MessageBox.Show(this, "Удалить с компьютера то, что уже скачано для Qwen " + m.Name + "?", "kapsula.txt", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                                QwenLocal.Delete(m); shown = null; paint();
                            });
                            drop.Margin = new Thickness(6, 0, 0, 0); row.Children.Add(drop);
                        }
                    }
                }
                double partGb = mode == "none" ? QwenLocal.UsedGb() : 0;   // недокачанное тоже занимает место — показываем сколько
                string partNote = partGb > 0.05 ? " Занято " + partGb.ToString("0.#", ru) + " ГБ." : "";
                bar.Visibility = QwenLocal.Busy ? Visibility.Visible : Visibility.Collapsed;
                if (QwenLocal.Busy)
                {
                    long d = System.Threading.Interlocked.Read(ref QwenLocal.Done), tot = System.Threading.Interlocked.Read(ref QwenLocal.Total);
                    double p = tot > 0 ? Math.Min(1, (double)d / tot) : 0;
                    fill.Width = 320 * p;
                    // «2 854 из 6 349 МБ»: тысячи — через узкий неразрывный пробел, как во всём острове; «МБ» не отрывается от числа
                    status.Text = QwenLocal.Status + (tot > 0 ? " — " + Math.Round(p * 100) + "% · " + TextTools.Thousands((long)Math.Round(d / 1048576.0)) + " из " + TextTools.Thousands((long)Math.Round(tot / 1048576.0)) + (char)0xA0 + "МБ" : "");
                }
                else if (QwenLocal.Error != null) status.Text = (QwenLocal.Error == "Скачивание отменено" ? "Скачивание отменено." : "Не удалось скачать: " + Reason(QwenLocal.Error) + ".") + partNote;
                else if (mode.StartsWith("ready")) status.Text = (QwenLocal.EngineKind.StartsWith("cuda") ? "Скачана, работает через CUDA. " : "Скачана. ") + "Всего занято " + QwenLocal.UsedGb().ToString("0.#", ru) + " ГБ." + (Ai.Local ? " Отвечает в чате и в действиях с текстом." : "");
                else status.Text = (QwenLocal.EngineReady ? "llama.cpp уже скачан, осталась модель." : partGb > 0.05 ? "Скачано не до конца." : "Пока ничего не скачано.") + partNote;
            };
            qwenRefresh = delegate { shown = null; paint(); };
            paint();
            var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            tm.Tick += delegate { paint(); };
            tm.Start();
            Closed += delegate { tm.Stop(); };
            return col;
        }

        static readonly Brush Warn = new SolidColorBrush(Tokens.Palette.Orange);   // мягкое предупреждение: сделано, но проверьте

        // Ключ не похож на ключ этого сервиса (у Claude они начинаются с «sk-ant-», у Gemini — с «AIza»): мягкое предупреждение.
        // Ключ всё равно сохраняется — вид ключей у сервиса может смениться. Пусто — всё в порядке или сверять не с чем
        public static string KeyHint(string key, string service, string prefix)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0 || string.IsNullOrEmpty(prefix) || key.StartsWith(prefix, StringComparison.Ordinal)) return "";
            return "Похоже, это не ключ " + service + ": такие начинаются с «" + prefix + "».";
        }

        // Поле для секретного ключа: сохранить (кнопкой или Enter), удалить, состояние. Одно на все ключи: Cider, Gemini, Claude.
        // name и env — где ключ хранится и из какой переменной среды берётся, если не сохранён; service и prefix — для мягкой
        // проверки вида ключа (KeyHint); linkText и url — кнопка на страницу, где ключ создают (null — без неё); empty — подпись,
        // пока ключа нет; save — своё сохранение (ключ Claude ещё перерисовывает чат), null — просто Secrets.SetKey.
        // Не ключ, а ссылка (календарь по ссылке): isLink — «Ссылка сохранена.» вместо «Ключ сохранён.», hint — своя мягкая проверка
        FrameworkElement BuildSecretEditor(string name, string env, string service, string prefix, string linkText, string url, string empty, Action<string> save,
            bool isLink = false, Func<string, string> hint = null)
        {
            if (save == null) save = delegate(string k) { Secrets.SetKey(name, k); };
            var col = new StackPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var pw = new PasswordBox { Width = 250, Height = 30, Background = ChipBg, Foreground = Txt, BorderThickness = new Thickness(0), Padding = new Thickness(10, 5, 10, 0), CaretBrush = Txt, FontSize = 14 };
            row.Children.Add(pw);
            var status = new TextBlock { Foreground = Sub, FontSize = 12, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
            string warn = "";   // предупреждение к последнему сохранённому ключу
            Action paint = delegate
            {
                bool saved = Secrets.IsSaved(name);
                string st = saved ? (isLink ? "Ссылка сохранена." : "Ключ сохранён.") : Secrets.GetKey(name, env) != "" ? (isLink ? "Используется ссылка" : "Используется ключ") + " из переменной среды " + env + "." : empty;
                status.Text = saved && warn.Length > 0 ? st + " " + warn : st;
                status.Foreground = saved && warn.Length > 0 ? Warn : Sub;
            };
            Action doSave = delegate
            {
                string k = pw.Password.Trim();
                if (k.Length == 0) return;
                save(k);
                warn = hint != null ? hint(k) : KeyHint(k, service, prefix);
                pw.Clear();
                paint();
            };
            // Enter в поле — как «Сохранить»
            pw.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                doSave();
            };
            var saveBtn = PillBtn("Сохранить", true, doSave);
            saveBtn.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(saveBtn);
            var del = PillBtn("Удалить", false, delegate { save(""); warn = ""; pw.Clear(); paint(); });
            del.Margin = new Thickness(6, 0, 0, 0); row.Children.Add(del);
            col.Children.Add(row);
            col.Children.Add(status);
            if (url != null)
            {
                var link = LinkButton(linkText, url);
                link.Margin = new Thickness(0, 10, 0, 0); link.HorizontalAlignment = HorizontalAlignment.Left;
                col.Children.Add(link);
            }
            paint();
            return col;
        }

        void PaintSwatches()
        {
            foreach (Border r in swatches)
            {
                bool on = r.Tag is Color && (Color)r.Tag == island.IslandColor;
                r.BorderBrush = on ? Brushes.White : Brushes.Transparent;
                AutomationProperties.SetItemStatus(r, on ? "выбрано" : "");   // диктор слышит, какой цвет сейчас у острова
            }
        }

        FrameworkElement BuildSwatches()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < Palette.Length; i++)
            {
                Color c = Palette[i];
                var dot = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(c), BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x50)), BorderThickness = new Thickness(1) };
                var ring = new Pressable { Width = 36, Height = 36, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Child = dot, Margin = new Thickness(0, 0, 4, 0), Tag = c };
                AutomationProperties.SetName(ring, SwatchNames[i]);   // у цвета нет надписи — диктору его название
                // Наведение показывает цвет на самом острове, уход курсора возвращает сохранённый.
                ring.MouseEnter += delegate { island.ApplyTheme(c); };
                ring.MouseLeave += delegate { island.ApplyEffectiveTheme(); };
                A11y.Press(ring, delegate { island.SetColor(c); PaintSwatches(); AfterChange(); });   // светлый цвет — нужна «Тема как в Windows»
                swatches.Add(ring);
                row.Children.Add(ring);
            }
            var custom = new Pressable { Height = 30, CornerRadius = new CornerRadius(4), Padding = new Thickness(14, 0, 14, 1), Margin = new Thickness(8, 0, 0, 0), Background = ChipBg, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = "Свой…", Foreground = Txt, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center } };
            AutomationProperties.SetName(custom, "Свой цвет…");
            Glass.DarkButton(custom);
            A11y.Press(custom, delegate
            {
                using (var dlg = new WF.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(island.IslandColor.R, island.IslandColor.G, island.IslandColor.B) })
                {
                    if (dlg.ShowDialog() == WF.DialogResult.OK) { island.SetColor(Color.FromRgb(dlg.Color.R, dlg.Color.G, dlg.Color.B)); PaintSwatches(); AfterChange(); }
                }
            });
            row.Children.Add(custom);
            PaintSwatches();
            return row;
        }
    }

    // Хозяин для диалогов WinForms (выбор шрифта): окно настроек, чтобы диалог не прятался за ним
    class DialogOwner : System.Windows.Forms.IWin32Window { public IntPtr Handle { get; set; } }
}
