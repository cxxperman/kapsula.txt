// Kapsula — «остров» для Windows. Часть исходного кода: Design.cs
// Оформление Windows 11, как во всех приложениях dev.txt: ровные заливки чуть светлее фона, обводка в одну точку,
// скругления 8 у панелей и 4 у кнопок и строк; под курсором заливка светлеет, выбранное — плотнее остальных.
// Числа — в общих токенах dev.txt (Tokens.cs).
using DevTxt;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Kapsula
{
    // Единые правила оформления — один язык для острова, карточек, мини-плеера и настроек.
    // Сами числа (цвета, стекло, радиусы, шрифты, длительности) — в Tokens.cs: это общие токены dev.txt, файл
    // собирается в kit.txt и руками не правится. Здесь — как из них получается оформление Kapsula:
    //   • блок (плитка, плеер, громкость, календарь, прибор погоды, карточка) — стекло, углы 18;
    //   • строка списка (уведомление, задача, сеть Wi-Fi, строка буфера) — стекло, углы 14;
    //   • кнопка — стекло-капсула; главная — залита цветом; значок — без подложки, под курсором стекло;
    //   • выбранное (вкладка, раздел, режим) — плотное стекло с кромкой, одинаково во всех переключателях;
    //   • шрифты (по этой шкале — всё новое и переделанное): заголовок 17, заголовок блока 13.5, текст 12.5,
    //     подпись 11.5, мелкая подпись 10.5;
    //   • зверёк — главное: своя вкладка с лапкой сразу после «Главной», первый раздел настроек, пустые списки
    //     и подсказки — с ним; его цвет (PetColor) — только для того, что про него.
    static class Ui
    {
        public const double BlockR = Tokens.Radius.Block, RowR = Tokens.Radius.Row;
        public static readonly CornerRadius Block = new CornerRadius(BlockR), Row = new CornerRadius(RowR);

        // Переключатель из нескольких вариантов (вкладки, режимы): выбранный — плотное стекло с кромкой
        public static void Seg(Border b, bool on)
        {
            b.Background = on ? (Brush)Glass.Strong : Brushes.Transparent;
            b.BorderBrush = on ? (Brush)Glass.Rim : Brushes.Transparent;
            b.BorderThickness = new Thickness(1);
        }

        // Дорожка такого переключателя — стеклянная капсула
        public static void Track(Border b)
        {
            b.Background = Glass.Fill; b.BorderBrush = Glass.Rim; b.BorderThickness = new Thickness(1);
            if (!double.IsNaN(b.Height) && b.Height > 0) b.CornerRadius = new CornerRadius(b.Height / 2);
        }

        // Текст не больше n строк: переносится по словам (длинное слово без пробелов — по буквам), а то, что
        // не влезло, кончается «…» в последней строке. Высота строки — своя, если задана, иначе по размеру шрифта.
        public static void Lines(TextBlock tb, int n)
        {
            tb.TextWrapping = TextWrapping.Wrap;
            tb.TextTrimming = TextTrimming.CharacterEllipsis;
            double lh = !double.IsNaN(tb.LineHeight) && tb.LineHeight > 0 ? tb.LineHeight : Math.Ceiling(tb.FontSize * 1.32);
            tb.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            tb.LineHeight = lh;
            tb.MaxHeight = lh * n + 0.5;
        }

        // Короче, но по-человечески: середина уходит в «…», начало и расширение остаются
        // («Отчёт за третий кв….pdf» вместо «Отчёт за тр…»). max — сколько знаков всего.
        // Годится и для заголовков окон: расширение ищется без Path.GetExtension (он падает на «|», «<», «"»),
        // а эмодзи (пара половинок-суррогатов) пополам не режется.
        public static string MiddleEllipsis(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= max || max < 6) return s;
            int dot = s.LastIndexOf('.');
            string ext = dot > 0 && dot < s.Length - 1 && s.Length - dot <= 8 && s.IndexOfAny(new char[] { ' ', '\\', '/' }, dot) < 0 ? s.Substring(dot) : "";
            string name = s.Substring(0, s.Length - ext.Length);
            int keep = max - ext.Length - 1;
            if (keep < 4)
            {
                int n = max - 1;
                if (char.IsHighSurrogate(s[n - 1])) n--;
                return s.Substring(0, n) + "…";
            }
            int head = (int)Math.Ceiling(keep * 0.7), tail = keep - head;
            if (char.IsHighSurrogate(name[head - 1])) head--;
            int from = name.Length - tail;
            if (from < name.Length && char.IsLowSurrogate(name[from])) from++;
            return name.Substring(0, head).TrimEnd() + "…" + name.Substring(from).TrimStart() + ext;
        }

        // Цвет зверька — им же помечено всё, что про него (раздел настроек, вкладка)
        public static readonly Color PetColor = Tokens.Palette.Brand;

        // Пиксельная лапка — значок зверька во вкладке острова и в разделе настроек. Рисунок свой.
        static readonly string[] PawMap = { "..XX.XX..", "..XX.XX..", "XX.....XX", "XX.XXX.XX", "..XXXXX..", ".XXXXXXX.", ".XXXXXXX.", "..XX.XX.." };
        static Geometry pawGeo;
        public static Geometry PawGeometry
        {
            get
            {
                if (pawGeo != null) return pawGeo;
                var sb = new System.Text.StringBuilder("F1");
                for (int y = 0; y < PawMap.Length; y++)
                    for (int x = 0; x < PawMap[y].Length; x++)
                        if (PawMap[y][x] == 'X') sb.Append(" M" + x + "," + y + "h1v1h-1z");
                pawGeo = Geometry.Parse(sb.ToString());
                pawGeo.Freeze();
                return pawGeo;
            }
        }

        public static System.Windows.Shapes.Path Paw(double cell, Brush fill)
        {
            return new System.Windows.Shapes.Path
            {
                Data = PawGeometry, Fill = fill, Width = 9 * cell, Height = 8 * cell, Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
            };
        }
    }

    static class Glass
    {
        // Стекло острова: кисти общие, тема острова (тёмная или светлая) перекрашивает их разом — Theme()
        public static readonly LinearGradientBrush Fill = Vertical(), Hover = Vertical(), Strong = Vertical(), Rim = Diagonal();
        // Окно настроек всегда тёмное — у него своё стекло, не зависящее от цвета острова
        public static readonly Brush DarkFill = Frozen(Vertical(), false, 0), DarkHover = Frozen(Vertical(), false, 1), DarkStrong = Frozen(Vertical(), false, 2), DarkRim = FrozenRim(false);

        static Glass() { Theme(false); }

        static LinearGradientBrush Vertical()
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            b.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            b.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            return b;
        }

        static LinearGradientBrush Diagonal()
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.7, 1) };
            foreach (double o in Tokens.GlassDark.RimOffsets) b.GradientStops.Add(new GradientStop(Colors.Transparent, o));
            return b;
        }

        static Color A(Color c, double a) { return Color.FromArgb((byte)Math.Round(255 * Math.Max(0, Math.Min(1, a))), c.R, c.G, c.B); }

        // Насколько плотное стекло: 0 — обычная кнопка, 1 — под курсором, 2 — выбранное
        static void Paint(LinearGradientBrush b, bool light, int level)
        {
            double top, bottom;
            // Плотность стекла — из общих токенов (kit.txt): обычное, под курсором, выбранное
            if (light)
            {
                top = new double[] { Tokens.GlassLight.FillTop, Tokens.GlassLight.HoverTop, Tokens.GlassLight.StrongTop }[level];
                bottom = new double[] { Tokens.GlassLight.FillBottom, Tokens.GlassLight.HoverBottom, Tokens.GlassLight.StrongBottom }[level];
            }
            else
            {
                top = new double[] { Tokens.GlassDark.FillTop, Tokens.GlassDark.HoverTop, Tokens.GlassDark.StrongTop }[level];
                bottom = new double[] { Tokens.GlassDark.FillBottom, Tokens.GlassDark.HoverBottom, Tokens.GlassDark.StrongBottom }[level];
            }
            b.GradientStops[0].Color = A(Colors.White, top);
            b.GradientStops[1].Color = A(Colors.White, bottom);
        }

        static void PaintRim(LinearGradientBrush b, bool light)
        {
            Color[] rim = light ? Tokens.GlassLight.RimColors : Tokens.GlassDark.RimColors;
            for (int i = 0; i < rim.Length; i++) b.GradientStops[i].Color = rim[i];
        }

        static Brush Frozen(LinearGradientBrush b, bool light, int level) { Paint(b, light, level); b.Freeze(); return b; }
        static Brush FrozenRim(bool light) { var b = Diagonal(); PaintRim(b, light); b.Freeze(); return b; }

        public static void Theme(bool light)
        {
            Paint(Fill, light, 0); Paint(Hover, light, 1); Paint(Strong, light, 2);
            PaintRim(Rim, light);
        }

        // Кнопка или плитка из стекла острова: светлеет под курсором
        public static void Button(Border b)
        {
            b.Background = Fill; b.BorderBrush = Rim; b.BorderThickness = new Thickness(1);
            b.MouseEnter += delegate { if (b.Background == Fill) b.Background = Hover; };
            b.MouseLeave += delegate { if (b.Background == Hover) b.Background = Fill; };
        }

        // То же для тёмного окна настроек
        public static void DarkButton(Border b)
        {
            b.Background = DarkFill; b.BorderBrush = DarkRim; b.BorderThickness = new Thickness(1);
            b.MouseEnter += delegate { if (b.Background == DarkFill) b.Background = DarkHover; };
            b.MouseLeave += delegate { if (b.Background == DarkHover) b.Background = DarkFill; };
        }

        // Подсказки во всей программе — как в Windows 11: тёмная панель, углы 4, обводка в одну точку и лёгкая тень;
        // длинный текст переносится, а не тянется во всю ширину экрана.
        public static void Tooltips(ResourceDictionary res)
        {
            try
            {
                var style = (Style)System.Windows.Markup.XamlReader.Parse(
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ToolTip'>" +
                    "<Setter Property='OverridesDefaultStyle' Value='True'/><Setter Property='HasDropShadow' Value='False'/>" +
                    "<Setter Property='Foreground' Value='#F5F5F7'/><Setter Property='FontSize' Value='12'/>" +
                    "<Setter Property='FontFamily' Value='" + Tokens.Font.Text + "'/>" +
                    "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'><Grid Margin='8,4,8,12'>" +
                    "<Border CornerRadius='" + Tokens.Radius.Tip + "' Background='#FF2C2C2C'><Border.Effect><DropShadowEffect BlurRadius='8' ShadowDepth='2' Direction='270' Opacity='0.3' Color='Black'/></Border.Effect></Border>" +
                    "<Border CornerRadius='" + Tokens.Radius.Tip + "' BorderThickness='1' Padding='9,5,9,6' MaxWidth='300'><Border.BorderBrush><LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>" +
                    "<GradientStop Color='#18FFFFFF' Offset='0'/><GradientStop Color='#12FFFFFF' Offset='1'/></LinearGradientBrush></Border.BorderBrush>" +
                    "<ContentPresenter><ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/></Style></ContentPresenter.Resources></ContentPresenter>" +
                    "</Border></Grid></ControlTemplate></Setter.Value></Setter></Style>");
                res[typeof(ToolTip)] = style;
            }
            catch { }
        }

        // Главная кнопка, как в Windows 11: ровная заливка цветом акцента
        public static Brush Tinted(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }
    }

    // Переключатель Windows 11: 40×20. Выключен — пустая дорожка с обводкой и серым бегунком; включён — дорожка
    // цвета акцента (onC) и тёмный или белый бегунок по яркости цвета. Под курсором бегунок чуть крупнее.
    // offC оставлен для совместимости. При «Меньше движения» — сразу на месте.
    class Switch
    {
        public readonly Border Root;
        readonly Border knob;
        readonly TranslateTransform knobX = new TranslateTransform();
        readonly ScaleTransform knobScale = new ScaleTransform(1, 1);
        readonly Color onColor;
        bool on;
        public static bool Reduced;   // «Меньше движения»
        const double W = 40, H = 20, Knob = 12;
        static double Travel { get { return W - 2 - 6 - Knob; } }

        public Switch(bool state, Color onC, Color offC, Action<bool> changed)
        {
            on = state; onColor = onC;
            var move = new TransformGroup();
            move.Children.Add(knobScale);
            move.Children.Add(knobX);
            knob = new Border
            {
                Width = Knob, Height = Knob, CornerRadius = new CornerRadius(Knob / 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 0, 0), RenderTransform = move, RenderTransformOrigin = new Point(0.5, 0.5)
            };
            knobX.X = on ? Travel : 0;
            // Pressable — чтобы диктор его видел; имя ему даёт строка настроек (название строки)
            Root = new Pressable { Width = W, Height = H, CornerRadius = new CornerRadius(H / 2), BorderThickness = new Thickness(1), Child = knob, SnapsToDevicePixels = true };
            Paint();
            Action toggle = delegate { on = !on; Paint(); Move(); changed(on); };
            A11y.Press(Root, toggle);   // щелчок срабатывает при отпускании, с клавиатуры — пробел и Enter
            Root.MouseEnter += delegate { Grow(1.17); };
            Root.MouseLeave += delegate { Grow(1); };
        }

        // Положение переключателя. Поставить снаружи — без вызова changed: например, подключить плагин не вышло,
        // и переключатель возвращается к тому, что есть на самом деле
        public bool Value
        {
            get { return on; }
            set { if (on == value) return; on = value; Paint(); Move(); }
        }

        void Paint()
        {
            double l = (0.2126 * onColor.R + 0.7152 * onColor.G + 0.0722 * onColor.B) / 255;
            var dim = new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF));
            Root.Background = on ? new SolidColorBrush(onColor) : new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
            Root.BorderBrush = on ? new SolidColorBrush(onColor) : dim;
            knob.Background = on ? new SolidColorBrush(l > 0.55 ? Color.FromArgb(0xE4, 0, 0, 0) : Colors.White) : dim;
            AutomationProperties.SetItemStatus(Root, on ? "включено" : "выключено");   // диктор слышит, в каком положении переключатель
        }

        void Grow(double k)
        {
            if (Reduced) { knobScale.ScaleX = knobScale.ScaleY = k; return; }
            var a = new DoubleAnimation(k, TimeSpan.FromMilliseconds(Tokens.Motion.FastMs)) { EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 7 } };
            knobScale.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            knobScale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }

        void Move()
        {
            double to = on ? Travel : 0;
            if (Reduced) { knobX.BeginAnimation(TranslateTransform.XProperty, null); knobX.X = to; return; }
            knobX.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(Tokens.Motion.FastMs)) { EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 7 } });
        }
    }

    // Кнопка, переключатель или ползунок окна настроек и приветствия — Border, который видит экранный диктор. У простого
    // Border в этой сборке нет своего посредника для диктора (AutomationPeer): даже с именем диктор его не замечает.
    // Здесь он есть: роль (Role), имя — AutomationProperties.Name, а если его нет — надпись внутри. Содержимое отдельно
    // не читается: значок раздела или бегунок переключателя диктору ни к чему
    class Pressable : Border
    {
        public AutomationControlType Role = AutomationControlType.Button;

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }

        class Peer : FrameworkElementAutomationPeer
        {
            public Peer(Pressable owner) : base(owner) { }
            protected override AutomationControlType GetAutomationControlTypeCore() { return ((Pressable)Owner).Role; }
            protected override List<AutomationPeer> GetChildrenCore() { return null; }
            protected override string GetNameCore()
            {
                string n = AutomationProperties.GetName(Owner);
                if (!string.IsNullOrEmpty(n)) return n;
                TextBlock tb = A11y.FirstText(Owner);
                return tb != null ? tb.Text : "";
            }
        }
    }

    // Окно настроек и приветствие с клавиатуры, как в Windows 11: Tab доходит до каждой кнопки, рамка фокуса видна, только
    // пока работают с клавиатуры, Enter и пробел нажимают. Мышью кнопка срабатывает при отпускании и только если курсор
    // ещё над ней: увели в сторону — передумали
    static class A11y
    {
        public static void Press(FrameworkElement el, Action click)
        {
            el.Focusable = true;
            var b = el as Border;
            el.FocusVisualStyle = Ring(b != null ? b.CornerRadius.TopLeft : 4);
            el.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; el.CaptureMouse(); };
            el.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!el.IsMouseCaptured) return;
                e.Handled = true;
                Point p = e.GetPosition(el);
                el.ReleaseMouseCapture();
                if (Inside(p.X, p.Y, el.ActualWidth, el.ActualHeight)) click();
            };
            // зажатая клавиша не нажимает кнопку снова и снова
            el.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key != Key.Enter && e.Key != Key.Space) return;
                e.Handled = true;
                if (!e.IsRepeat) click();
            };
        }

        // Рамка фокуса Windows 11: белая в 2 точки снаружи, под ней тонкая тёмная — видна и на светлом, и на тёмном;
        // скругление — как у самой кнопки плюс отступ рамки. Шаблон собирается в коде (FrameworkElementFactory), без XAML
        static readonly Dictionary<double, Style> rings = new Dictionary<double, Style>();
        static readonly Brush RingDark = Frozen(Color.FromArgb(0xB3, 0, 0, 0));

        static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static Style Ring(double radius)
        {
            Style s;
            if (rings.TryGetValue(radius, out s)) return s;
            var outer = new FrameworkElementFactory(typeof(Border));
            outer.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
            outer.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius + 3));
            outer.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            outer.SetValue(Border.BorderBrushProperty, Brushes.White);
            outer.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            var inner = new FrameworkElementFactory(typeof(Border));
            inner.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius + 1));
            inner.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            inner.SetValue(Border.BorderBrushProperty, RingDark);
            outer.AppendChild(inner);
            s = new Style(typeof(Control));
            s.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = outer }));
            s.Seal();
            rings[radius] = s;
            return s;
        }

        // Точка отпускания (в координатах кнопки) — над самой кнопкой
        public static bool Inside(double x, double y, double w, double h)
        {
            return x >= 0 && y >= 0 && x <= w && y <= h;
        }

        // Стрелки в списке: следующий видимый элемент от from в сторону dir (+1 — вниз или вправо, −1 — вверх или влево).
        // За край не уходит: дальше видимых нет — остаётся from
        public static int Step(bool[] shown, int from, int dir)
        {
            for (int i = from + dir; i >= 0 && i < shown.Length; i += dir) if (shown[i]) return i;
            return from;
        }

        // Список (разделы, варианты выбора) — одна остановка Tab, как в параметрах Windows: Tab снаружи попадает на выбранное
        // (active), а не на первое; внутри списка ходят стрелками
        public static void OneStop(Panel list, Func<UIElement> active)
        {
            KeyboardNavigation.SetTabNavigation(list, KeyboardNavigationMode.Once);
            list.GotKeyboardFocus += delegate(object s, KeyboardFocusChangedEventArgs e)
            {
                var old = e.OldFocus as Visual;
                if (old != null && list.IsAncestorOf(old)) return;   // ходят стрелками внутри
                UIElement a = active();
                if (a != null && a != e.NewFocus && a.IsVisible && list.IsAncestorOf(a)) a.Focus();
            };
        }

        // Первая надпись внутри элемента — имя кнопки для диктора, если своего нет
        public static TextBlock FirstText(DependencyObject d)
        {
            foreach (object c in LogicalTreeHelper.GetChildren(d))
            {
                var tb = c as TextBlock;
                if (tb != null) return tb;
                var cd = c as DependencyObject;
                if (cd == null) continue;
                tb = FirstText(cd);
                if (tb != null) return tb;
            }
            return null;
        }
    }

    // Бегущая строка, как в плеерах Apple: если текст не влезает, после паузы он плавно уезжает влево до конца,
    // стоит, возвращается к началу и стоит снова; у правого края — мягкое затухание вместо обрезанной буквы,
    // а пока строка сдвинута, тает и левый край. Влезает — стоит на месте. При «Меньше движения» не едет,
    // остаётся затухание. Таймер идёт, только пока текст длиннее места, блок виден и строку не остановили (Paused).
    // Использование: var m = new Marquee(textBlock); кладётся m.Root.
    class Marquee
    {
        public readonly Grid Root;
        public readonly TextBlock Text;
        public static bool Reduced;   // «Меньше движения»
        readonly Canvas box = new Canvas { ClipToBounds = true };
        readonly TranslateTransform tx = new TranslateTransform();
        readonly System.Windows.Threading.DispatcherTimer timer = new System.Windows.Threading.DispatcherTimer();
        bool back, paused;
        double overflow;

        // Остановить эту строку (остров спрятан или стоит поверх игры): она встаёт к началу с затуханием и не едет,
        // пока её не отпустят, — каждый её шаг перерисовывает окно. Полный текст — в подсказке у того, кто её показывает.
        public bool Paused
        {
            get { return paused; }
            set { if (paused == value) return; paused = value; Restart(); }
        }

        // Затухание краёв — в точках самого окошка шириной w, как у текста песни (LyricView), а не в долях: маска в долях
        // ложилась на всю длинную строку, далеко за обрезом, и буква у края резалась пополам без всякого затухания.
        // Последние 10% ширины тают справа; left — пока строка сдвинута, тает и левый край (16 точек), чтобы
        // уезжающая буква не была срезана посередине.
        static Brush EdgeFade(double w, bool left)
        {
            w = Math.Max(1, w);
            var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(w, 0) };
            b.GradientStops.Add(new GradientStop(left ? Colors.Transparent : Colors.Black, 0));
            if (left) b.GradientStops.Add(new GradientStop(Colors.Black, Math.Min(0.1, 16 / w)));
            b.GradientStops.Add(new GradientStop(Colors.Black, 0.9));
            b.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            b.Freeze();
            return b;
        }

        public Marquee(TextBlock tb)
        {
            Text = tb;
            tb.TextTrimming = TextTrimming.None; tb.TextWrapping = TextWrapping.NoWrap; tb.RenderTransform = tx;
            box.Children.Add(tb);
            Root = new Grid { Children = { box } };
            tb.SizeChanged += delegate { box.Height = tb.ActualHeight; Restart(); };
            Root.SizeChanged += delegate { Restart(); };
            Root.IsVisibleChanged += delegate { Restart(); };
            timer.Tick += delegate { Step(); };
        }

        // Заново с начала: сменился текст или ширина, блок показали или спрятали
        public void Restart()
        {
            timer.Stop(); back = false;
            tx.BeginAnimation(TranslateTransform.XProperty, null); tx.X = 0;
            overflow = Text.ActualWidth - Root.ActualWidth;
            box.OpacityMask = overflow > 1 ? EdgeFade(Root.ActualWidth, false) : null;   // ширина сменилась — маска заново по ней
            if (overflow > 1 && !Reduced && !paused && Root.IsVisible) { timer.Interval = TimeSpan.FromMilliseconds(2500); timer.Start(); }
        }

        void Step()
        {
            timer.Stop();
            if (Reduced || paused) { Restart(); return; }   // «Меньше движения» включили (или строку остановили) на полпути — встаёт к началу и не едет
            if (!Root.IsVisible) return;
            double to = back ? 0 : -(overflow + Root.ActualWidth * 0.1 + 4);   // до конца, чтобы последняя буква вышла из затухания
            double ms = back ? 600 : Math.Max(900, -to / 32.0 * 1000);         // 32 точки в секунду — читать удобно
            var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            // Проезд длится секунды, и каждый его кадр — перерисовка всего прозрачного окна: на мониторе 144–180 Гц
            // хватает 60 кадров в секунду (по умолчанию анимации идут на частоте монитора, Program.cs)
            Timeline.SetDesiredFrameRate(anim, 60);
            // поехала — тает и левый край; вернулась к началу — снова только правый
            if (!back) box.OpacityMask = EdgeFade(Root.ActualWidth, true);
            else anim.Completed += delegate { if (overflow > 1) box.OpacityMask = EdgeFade(Root.ActualWidth, false); };
            tx.BeginAnimation(TranslateTransform.XProperty, anim);
            timer.Interval = TimeSpan.FromMilliseconds(ms + (back ? 3500 : 1800));
            back = !back;
            timer.Start();
        }
    }
}
