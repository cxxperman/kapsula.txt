// Kapsula — «остров» для Windows. Часть исходного кода: IslandWindow.cs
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

namespace Kapsula
{
    // ============================================================ Главное окно
    partial class IslandWindow : Window
    {
        // Размеры (в независимых от DPI пикселях)
        // Скругления как у панелей Windows 11: 8 у всего, что открывается; свёрнутый остров — тоже 8
        const double CH = 34, CR = 8, Ear = 8;
        const double MW = 440, MH = 162, MR = 8;
        const double EW = 584, EH = 370, ER = 8;
        const double CardW = 390, CardH = 80, CmdW = 580;
        const int PHome = 0, PClip = 1, PShelf = 2, PText = 3, PChat = 4, PNote = 5, PWeather = 6, PSystem = 7, PClaude = 8, PToday = 9, PNotif = 10, PPet = 11;

        // Экономный режим отрисовки жидкого края
        double liquidAt, appliedAt;
        bool liquidLive;

        // Доработки: сдвиг текста песен, автоскрытие, раскладка, глаза, уведомления, монитор
        public double LyricOffset;
        public bool AutoHide, ShowLayout = true, ShowEyes = true, ShowNotifications;
        public int MonitorIndex;
        int revealUntil;
        bool autoHidden;
        int lastLayout;
        int happyUntil;
        public string TestCharacter, TestMood;   // ключи --character и --mood: для снимков

        // Персонаж в капсуле один — пиксельный зверёк. Прежние (глаза, кот, робот и другие) убраны.
        public string Character { get { return "pet"; } }

        // Персонаж ненадолго радуется: глаза превращаются в дужки
        public void Happy(int ms) { happyUntil = Environment.TickCount + ms; if (happyUntil == 0) happyUntil = 1; }

        // ИИ-чат и диктовка
        List<ChatMsg> chatHistory = new List<ChatMsg>();
        string pendingImage;
        Border attachChip;
        StackPanel chatList, chatEmpty;
        ScrollViewer chatScroll;
        TextBox chatBox;
        TextBlock chatModelLabel;
        bool chatBusy, dictating;
        int chatGen;
        IntPtr prevFg = IntPtr.Zero;
        public bool TestChat, TestEyes, TestChatLong;
        const double Pitch = 22;
        static readonly Brush Amber = new SolidColorBrush(Color.FromRgb(0xFF, 0xC2, 0x3D));
        const double PageW = 548, PageH = 300;

        // Кисти темы общие для всего интерфейса: ApplyTheme меняет их цвет, и остров перекрашивается целиком.
        static readonly SolidColorBrush Ink = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2C));
        static readonly SolidColorBrush Fg = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));
        static readonly SolidColorBrush Dim = new SolidColorBrush(Color.FromRgb(0x8E, 0x8E, 0x96));
        static readonly SolidColorBrush Faint = new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x62));
        static readonly SolidColorBrush Card = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x17));
        static readonly SolidColorBrush Chip = new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1E));
        static readonly SolidColorBrush ChipHover = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2F));
        static readonly SolidColorBrush TabOn = new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2A));
        static readonly SolidColorBrush Line = Tile.Line;   // тонкая светлая обводка карточек: даёт слоям глубину

        // Настройки вида и поведения
        const double ChatGrowMax = 260;   // на сколько чат может вытянуть панель вниз под длинный разговор
        const double BaseW = EW + 120, BaseH = EH + 90 + ChatGrowMax;
        // Цвета панелей Windows 11: тёмная — как меню и всплывающие панели, светлая — как они же в светлой теме
        public static readonly Color LightIsland = Color.FromRgb(0xF9, 0xF9, 0xF9), WinDark = Color.FromRgb(0x2C, 0x2C, 0x2C);
        public Color IslandColor = WinDark, DarkColor = WinDark;
        public bool FollowWindows, PillTitle, HoverMini = true, LiquidOn = true, ShowSeconds, ShowInCapture;
        public int PillMode, PlayerStyle;
        string currentLyric = "";

        public void SetPillMode(int mode)
        {
            PillMode = mode; PillTitle = mode != 0;
            Store.Set("pillMode", mode.ToString());
            RenderCompact(); SetTargets();
        }

        public void SetPlayerStyle(int style)
        {
            PlayerStyle = style;
            Store.Set("playerStyle", style.ToString());
            ApplyPlayerStyle();
        }
        public double Scale = 1;
        public bool TestSettings, TestSettingsTop;
        public double TestSettingsScroll;   // ключ --settingsscroll N
        public string TestSettingsTab;   // ключ --settingstab «Раздел»
        public string TestSettingsDump;  // ключ --settingsdump папка: снимок каждого раздела настроек, потом Kapsula закрывается
        ScaleTransform scaleT = new ScaleTransform(1, 1);
        SettingsWindow settingsWin;
        bool lastWinDark;
        Color rawAccent = DefaultAccent;

        static bool TryHex(string s, out Color c)
        {
            c = Colors.Black;
            if (s == null) return false;
            s = s.Trim().TrimStart('#');
            int v;
            if (s.Length != 6 || !int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }

        static string Hex(Color c) { return c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        public static bool IsLight(Color c) { return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255 > 0.6; }
        static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }

        void LoadPrefs()
        {
            Color c;
            if (TryHex(Store.Get("color"), out c)) IslandColor = c;
            if (TryHex(Store.Get("darkColor"), out c)) DarkColor = c;
            FollowWindows = Store.Get("followWin") == "1";
            // Вид капсулы при музыке: 0 — часы и погода, 1 — название, 2 — строка песни, 3 — полоса трека
            int pm;
            PillMode = int.TryParse(Store.Get("pillMode"), out pm) && pm >= 0 && pm <= 3 ? pm : (Store.Get("pillTitle") == "1" ? 1 : 0);
            PillTitle = PillMode != 0;
            int ps;
            PlayerStyle = int.TryParse(Store.Get("playerStyle"), out ps) && ps >= 0 && ps <= 3 ? ps : 0;
            HoverMini = Store.Get("hoverMini") != "0";
            // Разовый перевод настроек на новый вид программы (выполняется один раз, дальше выбор человека не трогаем):
            // зверёк включается у всех, у кого персонаж был выключен, а постоянное автоскрытие выключается.
            // Скрытие в играх на весь экран и список «Прятаться в программах» остаются как были.
            if (Store.Get("petMigrated") != "1")
            {
                if (Store.Get("eyes") == "0") Store.Set("eyes", "1");
                if (Store.Get("autoHide") == "1") Store.Set("autoHide", "0");
                Store.Set("petMigrated", "1");
            }
            // Разовый переход на вид Windows 11 (один раз; дальше выбор человека не трогаем): тема как в Windows,
            // матовое стекло вместо сплошной заливки, спокойный край без всплесков, тонкая кромка и тень, как у панелей Windows.
            // Прежний чёрный по умолчанию становится цветом панелей Windows.
            if (Store.Get("win11Migrated") != "1")
            {
                Store.Set("followWin", "1");
                Store.Set("glass", "1");
                Store.Set("liquid", "0");
                Store.Set("rim", "1");
                Store.Set("shadow", "1");
                if (Store.Get("color") == "000000") Store.Set("color", Hex(WinDark));
                if (Store.Get("darkColor") == "000000") Store.Set("darkColor", Hex(WinDark));
                Store.Set("win11Migrated", "1");
                FollowWindows = true;
                if (Store.Get("color") == Hex(WinDark)) IslandColor = WinDark;
                if (DarkColor == Colors.Black) DarkColor = WinDark;
            }
            LiquidOn = Store.Get("liquid") != "0";
            ShowSeconds = Store.Get("seconds") == "1";
            AutoHide = Store.Get("autoHide") == "1";
            GlassOn = Store.Get("glass") == "1";
            ShowLayout = Store.Get("layout") != "0";
            ShowEyes = Store.Get("eyes") != "0";
            LoadMotion();   // характер анимаций, попутчик, кромка, тень
            LoadDetach();   // остров мог быть отцеплен и стоять в другом месте экрана
            WalkInit();     // зверёк иногда гуляет по краю окна, в котором вы работаете
            HabitsInit();   // наряды за привычки: что сейчас носит зверёк
            DiscordVoiceInit();   // звонки Discord напрямую — от плагина Kapsula в Discord
            ShotWatchStart();     // снимок экрана в папке «Снимки экрана» — зверёк щурится от вспышки
            NetWatchStart();      // пропал интернет — зверёк встревожен, вернулся — радуется
            { double pw, ph; if (double.TryParse(Store.Get("pillW"), out pw)) pillExtraW = Math.Max(0, Math.Min(240, pw)); if (double.TryParse(Store.Get("pillH"), out ph)) pillOwnH = Math.Max(CH, Math.Min(60, ph)); }
            ShowNotifications = Store.Get("notifications") == "1";
            MonitorIndex = ParseMonitor(Store.Get("monitor"));   // номер монитора или «active» — где активное окно (Follow.cs)
            double lo;
            if (double.TryParse(Store.Get("lyricOffset"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out lo)) LyricOffset = lo;
            ShowInCapture = Store.Get("showInCapture") == "1";
            double s;
            if (double.TryParse(Store.Get("scale"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out s) && s >= 0.8 && s <= 2) Scale = s;
        }

        // Все оттенки выводятся из цвета острова, поэтому подходит любой: светлый фон даёт тёмный текст и наоборот.
        public void ApplyTheme(Color island)
        {
            bool light = IsLight(island);
            // Текст и заливки — по правилам Windows 11: основной, вторичный (78%) и третичный (54%) текст,
            // карточки и кнопки чуть светлее фона, обводка в одну точку
            Color text = light ? Color.FromRgb(0x1B, 0x1B, 0x1B) : Colors.White;
            Ink.Color = island;
            Fg.Color = text;
            Dim.Color = Mix(text, island, light ? 0.38 : 0.214);
            Faint.Color = Mix(text, island, light ? 0.554 : 0.456);
            Card.Color = light ? Mix(island, Colors.White, 0.7) : Mix(island, Colors.White, 0.05);
            Glass.Theme(light);   // заливки кнопок, плиток и вкладок — под тему острова
            Chip.Color = light ? Mix(island, Colors.White, 0.7) : Mix(island, Colors.White, 0.0605);
            ChipHover.Color = light ? Mix(island, Colors.Black, 0.03) : Mix(island, Colors.White, 0.0837);
            TabOn.Color = light ? Colors.White : Mix(island, Colors.White, 0.0837);
            Bar.TrackBrush.Color = Mix(island, text, 0.5);
            Tile.Line.Color = light ? Color.FromArgb(0x0F, 0, 0, 0) : Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF);
            Tile.Badge.Color = Color.FromArgb((byte)(light ? 0x1A : 0x1F), text.R, text.G, text.B);
            Tile.Light.Color = text;
            if (glowTop != null) UpdateAccent(rawAccent);
            // Плеер «в цвет обложки» хранит копии цветов темы — обновляем их, иначе на светлом острове фон и подписи оставались от тёмного
            if (homePlayerCard != null) ApplyPlayerStyle();
        }

        public void ApplyEffectiveTheme()
        {
            ApplyTheme(FollowWindows ? (IsDarkTheme() ? DarkColor : LightIsland) : IslandColor);
        }

        public void SetColor(Color c)
        {
            IslandColor = c;
            if (!IsLight(c)) { DarkColor = c; Store.Set("darkColor", Hex(c)); }
            Store.Set("color", Hex(c));
            ApplyEffectiveTheme();
        }

        public void ToggleLightDark()
        {
            // Переключаем от того, что на экране: при «Теме как в Windows» остров окрашен по теме Windows, а не цветом из настроек
            Color shown = FollowWindows ? (IsDarkTheme() ? DarkColor : LightIsland) : IslandColor;
            bool toLight = !IsLight(shown);
            if (FollowWindows) SetFlag("followWin", false);
            SetColor(toLight ? LightIsland : DarkColor);
            Toast("", toLight ? "Светлая тема" : "Тёмная тема", null, -1, null);
        }

        public void ApplyScale(double s)
        {
            Scale = Math.Max(0.8, Math.Min(2, s));
            scaleT.ScaleX = Scale; scaleT.ScaleY = Scale;
            Width = BaseW * Scale;
            Height = BaseH * Scale;
            PlaceWindow();
            Store.Set("scale", Scale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        }

        // Прозрачность фона острова (сам текст и значки остаются плотными): от 0.5 до 1
        public double IslandOpacity = 1;
        public void ApplyOpacity(double v)
        {
            IslandOpacity = Math.Max(0.5, Math.Min(1, v));
            if (shape != null) shape.Opacity = IslandOpacity;
        }

        void ApplyCapture()
        {
            // glassHide: пока открыта панель с «матовым стеклом», остров в снимки экрана не попадает —
            // иначе он попадал бы и в собственный снимок фона, и размытие не могло бы быть живым
            captureDemo = DemoNow;
            if (hwnd != IntPtr.Zero) Native.SetWindowDisplayAffinity(hwnd, CaptureAffinity(Capturable, ShowInCapture, glassHide, captureDemo));
        }

        // Идёт демка Discord — ваш экран смотрят другие. Тогда остров скрыт от захвата и при «Показывать остров на скриншотах»:
        // в трансляцию не попадают карточки с личными сообщениями, а сами карточки и история работают как обычно
        bool DemoNow { get { return DiscordLive && (dvStream || dvStreamSeen); } }
        bool captureDemo;   // с какой демкой остров последний раз настроен для захвата (ExtrasTick, DiscordVoiceMessage)

        void DemoCaptureCheck() { if (DemoNow != captureDemo) ApplyCapture(); }

        // Как показывать остров программам захвата экрана: 0 — виден, 0x11 (WDA_EXCLUDEFROMCAPTURE) — скрыт.
        // capturable — проверочная копия, она снимает себя всегда
        public static uint CaptureAffinity(bool capturable, bool showInCapture, bool glassHide, bool demo)
        {
            return capturable || (showInCapture && !glassHide && !demo) ? 0u : 0x11u;
        }

        public void SetFlag(string key, bool v)
        {
            Store.Set(key, v ? "1" : "0");
            switch (key)
            {
                case "followWin": FollowWindows = v; lastWinDark = IsDarkTheme(); ApplyEffectiveTheme(); break;
                case "petSeason": ApplyOutfit(); break;   // сезонный наряд снимается и надевается сразу
                case "hoverMini": HoverMini = v; break;
                case "liquid": LiquidOn = v; Wake(); break;
                case "seconds": ShowSeconds = v; RenderCompact(); SetTargets(); break;
                case "showInCapture": ShowInCapture = v; ApplyCapture(); Wake(); break;   // Wake: стекло на открытой панели гаснет или возвращается сразу
                case "autoHide": AutoHide = v; revealUntil = Environment.TickCount + 2500; SetTargets(); break;
                case "layout": ShowLayout = v; break;
                case "eyes": ShowEyes = v; RenderCompact(); break;
                case "petRide": RideOn = v; if (!v) RiderReset(); else { RiderCapture(); RiderRetarget(); } break;
                case "cascade": CascadeOn = v; break;
                case "rim": RimOn = v; Wake(); break;
                case "shadow": ShadowOn = v; Wake(); break;
                case "brightHud": BrightHud = v; if (v) StartBrightnessWatch(); else StopBrightnessWatch(); break;
                case "detach": AllowDetach = v; if (!v && detached) Attach(true); break;
                case "walk": WalkOn = v; if (!v) WalkHome(); break;
                case "notifications": ShowNotifications = v; if (v) { notifDenied = false; notifFails = 0; notifPrimed = false; StartNotifications(); } else notifStop = true; break;
                case "lyrics": Store.Set("lyrics", v ? "on" : "off"); lyricsKey = null; SetLyrics(null); RenderMedia(); break;
                case "gameLoad": SystemTick(); RenderCompact(); SetTargets(); break;   // строка нагрузки в игре появляется и пропадает сразу
                case "hubShare": case "hubUnread": HubShareAll(); break;               // запретили показывать — состояния в хабе сразу пустеют
                case "explorerStart": case "explorerBadges": ExplorerBridge.Sync(); break;   // окно для мода «Пуска» и значки на панели задач (Explorer.cs)
            }
        }

        public bool LyricsEnabled { get { return LyricsOn(); } }

        // Проверочные режимы: цвет и размер только на этот запуск, в настройки не пишутся.
        public void PreviewOnly(string hex)
        {
            Color c;
            if (TryHex(hex, out c)) { FollowWindows = false; IslandColor = c; ApplyTheme(c); }
        }

        public void PreviewScale(string s)
        {
            double v;
            if (!double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return;
            Scale = Math.Max(0.8, Math.Min(2, v));
            scaleT.ScaleX = Scale; scaleT.ScaleY = Scale;
            Width = BaseW * Scale; Height = BaseH * Scale;
            PlaceWindow();
        }

        public void OpenSettings()
        {
            if (state != 0) SetState(0);
            // свёрнутое окно настроек Activate() не разворачивает — возвращаем его сами
            if (settingsWin != null) { if (settingsWin.WindowState == WindowState.Minimized) settingsWin.WindowState = WindowState.Normal; if (!TestSettings) settingsWin.Activate(); if (openSection != null) settingsWin.ShowSection(openSection); openSection = null; return; }   // проверочные снимки не отнимают фокус
            settingsWin = new SettingsWindow(this);
            settingsWin.Closed += delegate { settingsWin = null; ApplyEffectiveTheme(); };
            if (TestSettings) { settingsWin.ShowActivated = false; settingsWin.Topmost = true; settingsWin.WindowStartupLocation = WindowStartupLocation.Manual; settingsWin.Top = 60; settingsWin.Left = (SystemParameters.PrimaryScreenWidth - 840) / 2; if (TestSettingsTab != null) settingsWin.ShowSection(TestSettingsTab); if (TestSettingsScroll > 0) { var sw = settingsWin; double off = TestSettingsScroll; sw.Dispatcher.BeginInvoke(new Action(delegate { sw.ScrollTo(off); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle); } }
            // снимки разделов делаются с окна за краем экрана: на ваших окнах ничего не мелькает и фокус не уходит
            if (TestSettingsDump != null) { settingsWin.Topmost = false; settingsWin.Left = -20000; var sd = settingsWin; string dir = TestSettingsDump; TestSettingsDump = null; sd.Dispatcher.BeginInvoke(new Action(delegate { sd.DumpSections(dir, QuitForTest); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
            if (openSection != null) settingsWin.ShowSection(openSection);
            openSection = null;
            settingsWin.Show();
            if (!TestSettings) settingsWin.Activate();   // проверочные снимки не отнимают фокус у ваших окон
        }
        static readonly Color DefaultAccent = Color.FromRgb(0x4C, 0xD9, 0x7B);
        // значки — Segoe Fluent Icons Windows 11, как в окне настроек; на Windows 10 его нет — тогда Segoe MDL2 Assets
        static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly FontFamily Symbols = new FontFamily("Segoe UI Symbol");

        public bool Capturable, TestLyrics, TestCard, TestNote, TestRec;
        public bool Demo;   // ключ --demo: выдуманный трек и стандартные программы Windows вместо настоящих — для снимков в описание
        public string TestCmd;
        public int ForceOpen = -1; // проверочные режимы: 0..5 — вкладка, -2 — мини-плеер, -3 — капсула без реакции на курсор

        // Геометрия и физика
        Grid root, clipHost, compactHost, expandedHost;
        Path shape;
        TranslateTransform slide = new TranslateTransform();
        ScaleTransform expandScale = new ScaleTransform(1, 1);
        Spring sw = new Spring(190, 250, 23), sh = new Spring(CH, 250, 23), sr = new Spring(CR, 250, 26), sy = new Spring(0, 200, 26);
        bool frameOn, hiddenFs, snipActive, fsPeeking;
        bool gameLite;                 // остров показан поверх игры: экономим перерисовки
        public bool TestGameLite;      // ключ --gamelite
        int fsPeekUntil;
        public bool TestFs;   // ключ --fstest: в демо-режиме через 4 с «переключает трек»
        int state; // 0 — капсула, 1 — мини-плеер, 2 — панель, 3 — карточка события, 4 — командная строка, 5 — библиотека программ (Library.cs)
        bool expanded { get { return state == 2; } }
        Spring[] so = { new Spring(1, 340, 37), new Spring(0, 340, 37), new Spring(0, 340, 37), new Spring(0, 340, 37), new Spring(0, 340, 37), new Spring(0, 340, 37) };
        Grid[] layers;
        ScaleTransform[] layerScale;

        // Карточка события
        Grid cardHost;
        Border cardThumb;
        TextBlock cardGlyph, cardTitle, cardSub;
        StackPanel cardTexts;   // заголовок и текст карточки: по ним меряется высота, на них — подсказка с полным текстом
        Action cardAction;
        int cardUntil;

        // Командная строка
        Grid cmdHost;
        TextBox cmdBox;
        StackPanel cmdList;
        List<CmdItem> cmdItems = new List<CmdItem>();
        int cmdSel;
        List<KeyValuePair<string, string>> apps = new List<KeyValuePair<string, string>>();

        // Загрузки
        string dlDir, dlActive;
        Dictionary<string, long> dlSizes = new Dictionary<string, long>();
        long dlSize;
        double dlSpeed;
        int dlSeenAt, dlPollAt;

        // Запись экрана
        Tile recTile;
        bool recBusy;
        static readonly Brush RecRed = new SolidColorBrush(Tokens.Palette.Red);

        // Центр управления
        Tile netTile, btTile, vpnTile;
        ControlState control = new ControlState();
        bool controlBusy;
        StackPanel sysMain, btList;
        DockPanel btPanel;
        Border btSwitch;
        TextBlock btSwitchLabel;
        public bool TestBt;

        // Карточка: кнопка справа
        Border cardBtn;
        TextBlock cardBtnLabel;
        Action cardBtnAction;

        // Погода: новая раскладка
        Grid weatherGrid, wHours, wDays;
        GradientStop skyA, skyB;
        TextBlock wCity, wTemp, wDesc, wFeels, wHiLo, wWind, wWindSub, wHum, wPres, wUv, wUvSub, wRain, wSun;
        int weatherAnimAt;

        // Заметки, кольцо таймера, напоминания
        RichTextBox noteRich;
        Border[] folderChips;
        int noteFolder;
        bool noteLoading;
        Path ringArc;
        TextBlock ringText, startLabel;
        TimeSpan timerTotal = TimeSpan.FromMinutes(5);
        int timerPreset = 5;
        Border[] presetChips;
        TextBox remBox;
        StackPanel remList;
        List<Reminder> reminders = new List<Reminder>();

        // Полка и поиск по буферу
        List<string> shelf = new List<string>();
        WrapPanel shelfPanel;
        TextBlock shelfEmpty;
        Border shelfZipBtn, shelfAllBtn, shelfClearBtn, shelfPhoneBtn;   // на пустой полке первые три прячутся: им нечего делать
        bool selfDrag;
        string dragArmed;
        Point dragFrom;
        TextBox clipSearch;
        Border clipClearBtn;   // «Очистить» в «Буфере» — только когда есть что стирать (закреплённые она не трогает)
        ClipItem pendingSelf;
        int pendingSelfAt;
        string pendingSelfText;   // текст, который мы сами вернули в буфер кликом из истории
        int pendingSelfTextAt;

        TextBlock[] tabGlyphs;
        StackPanel launcherRow;
        Tile lyrTile, armedTile;
        string armedLabel;
        int armedAt;
        double lastFrame, dpi = 1;

        // Мини-плеер
        Grid miniHost;
        ScaleTransform miniScale = new ScaleTransform(1, 1);
        Border nCover;
        TextBlock nTitle, nArtist, nClock, nPos, nRem, nPlayGlyph;
        Marquee nTitleMarq, nArtistMarq;   // длинные название и исполнитель — бегущей строкой
        StackPanel miniNames;              // название и исполнитель: на них — подсказка с полным текстом
        Bar nProgress;

        // Тексты песен
        List<LyricLine> lyrics;
        string lyricsKey;
        LyricView miniLyrics, homeLyrics;
        double lyricsDur;
        int lyricsReq;

        // Жидкий край
        Path edge;
        Border bottomGlow, coverGlow;
        GradientStop glowTop, glowBottom, coverGlowA, coverGlowB;
        double[] amp = new double[81], noise = new double[81], nextRoll = new double[81];
        double level, gainMax = 0.05, liquidClock, glowAmt, edgeAmt;
        Random rnd = new Random();
        int enterAt, leaveAt;
        IntPtr hwnd;

        // Свёрнутый вид
        Ellipse micDot;
        Border cCover;
        TextBlock cGlyph, cText, cRight;
        Bar cBar;
        StackPanel eq;
        bool eqRunning;          // полоски эквалайзера качаются (SyncEq)
        bool compactRendering;   // идёт RenderCompactCore: видимость полосок может мигнуть, сверяем их один раз в конце
        string toastGlyph, toastText, toastRight;
        double toastValue = -1;
        Brush toastBrush;
        int toastUntil;
        bool toastOn;
        StackPanel cLeftPanel, cRightPanel;   // значки слева и справа: подпись по центру не должна заходить под них
        TextBlock cMarqText;                  // название, которое не влезло, — бегущей строкой на месте подписи
        Marquee cMarq, cDlMarq;               // cDlMarq — название игры, которую качает Steam
        bool cMarqOn;                         // в этой отрисовке подпись идёт бегущей строкой
        double compactW;                      // ширина капсулы под подпись: по длине надписи, встречи, звонка, строки песни
        string cTextTip, cRightTip;           // подсказки с полным текстом — к подписи и к значкам справа

        // Вкладки
        FrameworkElement[] pages;
        Border[] tabs;
        TextBlock[] tabLabels;
        int page;

        // Главная
        Grid playerBody;
        TextBlock playerEmpty, mTitle, mArtist, mPlayGlyph, mPos, mDur, volText;
        Border mCover;
        Bar mProgress, volBar;
        Grid progressRow;

        // Буфер и текст
        StackPanel clipList;
        List<ClipItem> clips = new List<ClipItem>();
        TextBlock textPreview;

        // Заметка, погода, управление
        TextBox cityBox;
        DispatcherTimer noteSave;
        StackPanel weatherBody;
        WeatherData weather;
        bool weatherBusy;
        int weatherAt;
        bool weatherNoLink;   // последняя загрузка прогноза сорвалась из-за связи: не ответил ни один сервис (WeatherEvery)
        TextBlock cpuText, ramText;
        Bar cpuBar, ramBar;
        Tile themeTile, micTile, autoTile, sleepTile;
        int sleepArmedAt;

        // Состояние
        MediaInfo media = new MediaInfo();

        // Пауза без скачков времени. Плееры на паузе часто отдают устаревшее время (откат назад), а угадывать
        // момент паузы самим — значит иногда убегать вперёд. Поэтому на паузе время остаётся ровно тем, что остров
        // показывал в этот момент; пока плеер не сообщит заметно другое время (перемотка) — держим его.
        string holdKey; double holdPos; DateTime holdRawAt; bool holding;
        void HoldPausePosition(MediaInfo m)
        {
            string key = m.Source + "|" + m.Title + "|" + m.Artist;
            bool sameTrack = media != null && media.Has && m.Has && key == media.Source + "|" + media.Title + "|" + media.Artist;
            if (!m.Has || m.Playing || !sameTrack) { holding = false; return; }
            if (media.Playing)
            {
                double shown = media.Now();   // где была полоса в момент паузы
                if (Math.Abs(m.Pos - shown) < 3) { holding = true; holdKey = key; holdPos = shown; holdRawAt = m.PosAt; }
                else holding = false;          // большая разница — перемотка, верим плееру
            }
            else if (holding && (key != holdKey || m.PosAt != holdRawAt && Math.Abs(m.Pos - holdPos) >= 3)) holding = false;
            if (holding) { m.Pos = holdPos; m.PosAt = DateTime.UtcNow; }
        }

        // После перемотки плееры ещё секунду-две присылают прежнюю позицию. 2,5 с после перемотки отчёт, который
        // расходится с показанным (а показано то, куда перемотали) больше чем на 3 с, полосу назад не откатывает
        string seekKey; int seekAt; bool seekHold;
        const int SeekHoldMs = 2500;
        static string SeekKey(MediaInfo m) { return m.Source + "|" + m.Title + "|" + m.Artist; }
        void HoldSeekPosition(MediaInfo m)
        {
            if (!seekHold) return;
            if (unchecked(Environment.TickCount - seekAt) > SeekHoldMs || !m.Has || !media.Has || SeekKey(m) != seekKey || SeekKey(media) != seekKey) { seekHold = false; return; }
            double shown = media.Now();
            if (Math.Abs(m.Now() - shown) > 3) { m.Pos = shown; m.PosAt = DateTime.UtcNow; }
        }

        // Перемотка удалась (с острова или командой хаба): полоса сразу стоит там, куда перемотали, не дожидаясь отчёта плеера
        void SeekDone(string key, double sec)
        {
            if (!media.Has || SeekKey(media) != key) return;   // пока плеер перематывал, трек сменился
            if (media.Dur > 0 && sec > media.Dur) sec = media.Dur;
            media.Pos = Math.Max(0, sec); media.PosAt = DateTime.UtcNow;
            holding = false;
            seekKey = key; seekAt = Environment.TickCount; seekHold = true;
            RenderMedia();
        }
        MediaWatcher watcher = new MediaWatcher();
        byte[] shownCover = new byte[0];   // не null: первый трек без обложки тоже проходит через SwapCover и получает ноту
        ImageBrush coverBrush;
        SolidColorBrush accent = new SolidColorBrush(DefaultAccent);
        DateTime timerEnd = DateTime.MinValue;
        bool timerRinging, micInUse, capsLast, firstPoll = true;
        double lastVol = -1, cpu;
        ulong lastIdle, lastTotal;
        int tick, pollN;
        WF.NotifyIcon tray;

        public IslandWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            LoadPrefs();
            scaleT.ScaleX = Scale; scaleT.ScaleY = Scale;
            Width = BaseW * Scale;
            Height = BaseH * Scale;
            PlaceWindow();
            Top = 0;
            SetIslandFont(Environment.GetEnvironmentVariable("KAPSULA_FONT") ?? Store.Get("font"));   // свой шрифт острова (по умолчанию — системный); KAPSULA_FONT — для проверок
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

            LoadShelf();
            BuildUi();
            lastWinDark = IsDarkTheme();
            ApplyEffectiveTheme();
            LoadNote();
            RenderShelf();
            AllowDrop = true;
            DragEnter += OnFileDragOver;
            DragOver += OnFileDragOver;
            Drop += OnFileDrop;

            SourceInitialized += OnSourceInitialized;
            Closed += OnClosed;
            // Закрыть окно просят снаружи (taskkill без /F, «Снять задачу», программа удаления) — выходим, как по
            // «Выходу»: иначе процесс остался бы без окна и без значка у часов. Alt+F4 сюда не доходит: он закрывает только
            // открытое (WndProc, UserCloseMessage). Выход через Application.Shutdown (Quit, QuitForTest, RestartForUpdate,
            // конец сеанса) отмену не слушает, а второй Shutdown ничего не делает
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = true; Quit(); };
            Deactivated += delegate { if (state == 4 && ForceOpen == -1) SetState(0); if (LibDeactivated()) return; SetNoActivate(true); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { if (state == 5) { CloseLibrary(true); e.Handled = true; return; } if (state == 4) SetState(0); Keyboard.ClearFocus(); SetNoActivate(true); } };
            IndexApps();
            PreviewMouseWheel += OnWheel;

            var poll = pollTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(33) };
            poll.Tick += delegate { long p0 = Prof.T(); OnPoll(); Prof.Add("опрос (OnPoll)", p0); };
            poll.Start();

            var slow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            slow.Tick += delegate { long p0 = Prof.T(); OnTick(); Prof.Add("такт (OnTick)", p0); };
            slow.Start();
            if (Prof.On)
            {
                // замер нагрузки (проверка): с 30-й по 60-ю секунду — в profile.txt
                Prof.UiThread = Prof.GetCurrentThreadId();
                ClaudeAfter(30000, delegate { Prof.Mark(); });
                ClaudeAfter(60000, delegate { try { System.IO.File.WriteAllText(System.IO.Path.Combine(Store.Dir, "profile.txt"), Prof.Report()); } catch { } });
            }

            watcher.Updated += delegate(MediaInfo m) { Dispatcher.BeginInvoke(new Action(delegate { if (Demo) return; HoldSeekPosition(m); HoldPausePosition(m); media = m; RenderMedia(); })); };
            watcher.Preferred = Store.Get("player");
            watcher.Start();
            DiscordBridge.Notified += delegate(string t, string x, byte[] i) { Dispatcher.BeginInvoke(new Action(delegate { DiscordNotify(t, x, i); })); };
            DiscordBridge.Start();
            ClaudeBridge.Asked += delegate(ClaudeBridge.Ask a) { Dispatcher.BeginInvoke(new Action(delegate { ClaudeAsk(a); })); };
            ClaudeBridge.Questioned += delegate(ClaudeBridge.Question q) { Dispatcher.BeginInvoke(new Action(delegate { ClaudeQuestion(q); })); };
            ClaudeBridge.Done += delegate(ClaudeBridge.Finished f) { Dispatcher.BeginInvoke(new Action(delegate { ClaudeDone(f); })); };
            ClaudeBridge.Working += delegate(string tool, string detail, string project) { Dispatcher.BeginInvoke(new Action(delegate { ClaudeWorking(tool, detail, project); })); };
            ClaudeBridge.Waiting += delegate(string project) { Dispatcher.BeginInvoke(new Action(delegate { ClaudeWaiting(project); })); };
            InitAgents();
            InitExtras();
            StartBrightnessWatch();   // у ноутбуков Windows сообщает о смене яркости — остров покажет её полоской
            ClaudeBridge.Start();
            Earbuds.Start();
            SteamBridge.Received += delegate(Dictionary<string, object> d)
            {
                object type;
                d.TryGetValue("type", out type);
                if ((type as string) == "hello")
                {
                    Dispatcher.BeginInvoke(new Action(delegate { if (StartingUp()) return; Toast("", "Steam подключён к kapsula.txt", null, -1, accent); }));
                    SteamBridge.SendConfig();
                    // Проверочный режим: просим Steam показать его собственные образцы уведомлений.
                    if (TestSteam) SteamBridge.Send("{\"cmd\":\"test\",\"names\":[\"TestFriendMessage\",\"TestFriendOnline\",\"TestFriendIngame\",\"TestAchievement:550\",\"TestDownloadComplete:570\",\"TestKapsulaInvite\"]}");
                }
                else if ((type as string) == "toast")
                {
                    Func<string, string> get = delegate(string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; };
                    string title = DiscordBridge.Clean(get("title"), 80), body = DiscordBridge.Clean(get("body"), 300), kind = SteamBridge.KindName(get("kind"));
                    string url = get("url");
                    // Уведомление приходит уже в фоновом потоке — значок можно скачать прямо здесь.
                    byte[] icon = SteamBridge.FetchIcon(get("icon"));
                    string game = DiscordBridge.Clean(get("game"), 80);
                    if (body == "" && game != "" && get("kind").ToLowerInvariant().Contains("game")) body = "Играет в " + game;
                    if (title == "" && game != "") title = game;   // «загрузка завершена», достижение без названия
                    if (title == "" && body == "") { title = "Steam"; body = kind; }
                    else if (title == "") title = kind;
                    else if (body == "") body = game != "" && game != title ? kind + " · " + game : kind;
                    object inv; bool invite = d.TryGetValue("invite", out inv) && inv is bool && (bool)inv && SteamBridge.InviteUrlAllowed(url);
                    string steamid = get("steamid"), appid = get("appid");
                    if (icon == null) icon = Steam.IconBytes(appid);   // «загрузка завершена» и подобные: значок игры с диска
                    bool hasFriend = System.Text.RegularExpressions.Regex.IsMatch(steamid, "^\\d{5,20}$");
                    bool message = hasFriend && !invite && get("kind").ToLowerInvariant() == "friend message";
                    bool achievement = !invite && get("kind").ToLowerInvariant().Contains("achievement");   // зверёк принесёт кубок
                    // Куда ведёт клик: чат с этим другом, страница игры в библиотеке, иначе — то, что предложил сам Steam.
                    Action open;
                    if (hasFriend) open = delegate { SteamBridge.Send("{\"cmd\":\"openChat\",\"steamid\":\"" + steamid + "\"}"); };
                    else if (System.Text.RegularExpressions.Regex.IsMatch(appid, "^\\d{1,10}$")) open = delegate { try { System.Diagnostics.Process.Start("steam://nav/games/details/" + appid); } catch { } };
                    else { string target = SteamBridge.SteamUrlAllowed(url) ? url : "steam://open/main"; open = delegate { try { System.Diagnostics.Process.Start(target); } catch { } }; }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (invite) SteamInvite(title, body, icon, url, steamid);
                        else { steamCupNext = achievement; SteamNotify(title, body, icon, open, message ? steamid : null); }
                    }));
                }
                else if ((type as string) == "download")
                {
                    Func<string, string> get = delegate(string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : ""; };
                    string appid = get("appid"), name = DiscordBridge.Clean(get("name"), 60);
                    double pct, rate;
                    double.TryParse(get("percent"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pct);
                    double.TryParse(get("rate"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out rate);
                    object pz; bool paused = d.TryGetValue("paused", out pz) && pz is bool && (bool)pz;
                    byte[] icon = appid != "" && appid != "0" && appid != steamDlApp ? Steam.IconBytes(appid) : null;
                    Dispatcher.BeginInvoke(new Action(delegate { SteamDownload(appid, name, pct, rate, paused, icon); }));
                }
                else if ((type as string) == "replied")
                {
                    object ok; bool sent = d.TryGetValue("ok", out ok) && ok is bool && (bool)ok;
                    Dispatcher.BeginInvoke(new Action(delegate { Toast("", sent ? "Отправлено" : "Не удалось отправить", null, -1, sent ? (Brush)accent : Dim); }));
                }
            };
            SteamBridge.Start();

            BuildTray();
            RenderMedia();
            RenderClips();
            OnTick();
            ApplyFrame();
            UpdateBar();   // в проверочном режиме KAPSULA_TEST_DOCKBAR полоса есть сразу, без хаба
            if (Store.Get("cityQuery") != "") RefreshWeather(Store.Get("cityQuery"));
        }

        // ------------------------------------------------------ каркас
        void BuildUi()
        {
            // Интерфейс рисуется в базовом размере и масштабируется целиком — так работает настройка «Размер».
            root = new Grid { RenderTransform = slide, Width = BaseW, Height = BaseH, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, LayoutTransform = scaleT };
            // только в проверочном режиме KAPSULA_TEST_DOCKBAR: сама полоса dock.txt — серая и полупрозрачная, чтобы на снимке
            // было видно, где её нижняя кромка
            if (TestDockBar)
            {
                testBar = new Rectangle { Height = CoreHub.BarH, VerticalAlignment = VerticalAlignment.Top, Fill = new SolidColorBrush(Color.FromArgb(0x90, 0x80, 0x80, 0x80)), IsHitTestVisible = false };
                root.Children.Add(testBar);
            }
            // слой «матового стекла» лежит под фоном острова и показывает размытый снимок того, что за панелью
            glassBrush = new ImageBrush { Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, BaseW, BaseH) };
            RenderOptions.SetBitmapScalingMode(glassBrush, BitmapScalingMode.HighQuality);
            glassLayer = new Path { Fill = glassBrush, SnapsToDevicePixels = false, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(glassLayer, BitmapScalingMode.HighQuality);
            root.Children.Add(glassLayer);
            shape = new Path { Fill = Ink, SnapsToDevicePixels = false, Opacity = IslandOpacity };
            root.Children.Add(shape);

            clipHost = new Grid();
            Color ac = accent.Color;
            glowTop = new GradientStop(Color.FromArgb(0, ac.R, ac.G, ac.B), 0);
            glowBottom = new GradientStop(Color.FromArgb(0x66, ac.R, ac.G, ac.B), 1);
            var gb = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            gb.GradientStops.Add(glowTop); gb.GradientStops.Add(glowBottom);
            bottomGlow = new Border { Height = 70, VerticalAlignment = VerticalAlignment.Top, Background = gb, IsHitTestVisible = false, Opacity = 0 };
            clipHost.Children.Add(bottomGlow);

            expandedHost = new Grid { Width = EW, Height = EH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, RenderTransform = expandScale, RenderTransformOrigin = new Point(0.5, 0), Opacity = 0, IsHitTestVisible = false };
            miniHost = new Grid { Width = MW, Height = MH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, RenderTransform = miniScale, RenderTransformOrigin = new Point(0.5, 0), Opacity = 0, IsHitTestVisible = false };
            compactHost = new Grid { Height = RestH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            var cardScale = new ScaleTransform(1, 1);
            var cmdScale = new ScaleTransform(1, 1);
            var cardTg = new TransformGroup(); cardTg.Children.Add(cardScale); cardTg.Children.Add(cardShift);   // сдвиг — карточка опускается в панель
            cardHost = new Grid { Width = CardW, Height = CardH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, RenderTransform = cardTg, RenderTransformOrigin = new Point(0.5, 0), Opacity = 0, IsHitTestVisible = false };
            cmdHost = new Grid { Width = CmdW, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, RenderTransform = cmdScale, RenderTransformOrigin = new Point(0.5, 0), Opacity = 0, IsHitTestVisible = false };
            BuildCompact();
            BuildMini();
            BuildExpanded();
            BuildCard();
            BuildCmd();
            BuildLibrary();
            // Содержимое панели и мини-плеера лежит во вложенной сетке: её рисует у себя превью в настройках
            // (сам слой для этого не годится — у свёрнутого острова он прозрачный).
            previewHome = Nest(expandedHost);
            previewMini = Nest(miniHost);
            clipHost.Children.Add(expandedHost);
            clipHost.Children.Add(miniHost);
            clipHost.Children.Add(cardHost);
            clipHost.Children.Add(cmdHost);
            clipHost.Children.Add(libHost);
            clipHost.Children.Add(compactHost);
            layers = new Grid[] { compactHost, miniHost, expandedHost, cardHost, cmdHost, libHost };
            layerScale = new ScaleTransform[] { null, miniScale, expandScale, cardScale, cmdScale, libScale };
            BuildHero();    // копии значка и текста карточки, которые улетают в историю уведомлений
            root.Children.Add(clipHost);
            edge = new Path { Stroke = accent, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false, Opacity = 0 };
            root.Children.Add(edge);
            BuildDecor();   // светлая кромка и тень
            BuildRider();   // зверёк-попутчик — поверх всего острова, чтобы лапки свисали за край
            BuildDrag();    // остров можно отцепить и перетащить за пустое место
            Content = root;
        }

        Border IconBtn(string glyph, double size, Action click)
        {
            var tb = new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 15, Foreground = Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(1), Child = tb, Cursor = Cursors.Hand };
            // значок без подложки; под курсором — кружок стекла. В Tag — подложка «включено» (карандаш в правке): после курсора возвращается она
            b.MouseEnter += delegate { b.Background = Glass.Hover; b.BorderBrush = Glass.Rim; };
            b.MouseLeave += delegate { b.Background = b.Tag as Brush ?? Brushes.Transparent; b.BorderBrush = Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; click(); };
            Fx.Press(b, 0.88);
            return b;
        }

        // Кнопки плеера в духе macOS: сплошные фигуры со скруглёнными углами, без подложки.
        // kind: play, pause, next, prev; рисуются в квадрате 24×24 и масштабируются
        static FrameworkElement MediaShape(string kind, double size, Brush fill)
        {
            var c = new Canvas { Width = 24, Height = 24 };
            Action<Point[]> tri = delegate(Point[] pts)
            {
                var fig = new PathFigure { StartPoint = pts[0], IsClosed = true };
                for (int i = 1; i < pts.Length; i++) fig.Segments.Add(new LineSegment(pts[i], true));
                var g = new PathGeometry(); g.Figures.Add(fig);
                c.Children.Add(new Path { Data = g, Fill = fill, Stroke = fill, StrokeThickness = 2.4, StrokeLineJoin = PenLineJoin.Round });
            };
            switch (kind)
            {
                case "play": tri(new[] { new Point(7.5, 4.8), new Point(19.6, 12), new Point(7.5, 19.2) }); break;
                case "pause":
                    foreach (double x in new double[] { 5.8, 13.8 })
                    {
                        var r = new Rectangle { Width = 4.4, Height = 15.6, RadiusX = 1.5, RadiusY = 1.5, Fill = fill };
                        Canvas.SetLeft(r, x); Canvas.SetTop(r, 4.2); c.Children.Add(r);
                    }
                    break;
                case "next": tri(new[] { new Point(3.2, 6.4), new Point(11.6, 12), new Point(3.2, 17.6) }); tri(new[] { new Point(12.4, 6.4), new Point(20.8, 12), new Point(12.4, 17.6) }); break;
                case "star":
                case "starfill":
                {
                    // пятиконечная звезда со скруглёнными углами: контурная или залитая
                    var fig = new PathFigure { IsClosed = true };
                    for (int i = 0; i < 10; i++)
                    {
                        double a = -Math.PI / 2 + i * Math.PI / 5, r = i % 2 == 0 ? 9.6 : 4.1;
                        var pt = new Point(12 + Math.Cos(a) * r, 12.8 + Math.Sin(a) * r);
                        if (i == 0) fig.StartPoint = pt; else fig.Segments.Add(new LineSegment(pt, true));
                    }
                    var sg = new PathGeometry(); sg.Figures.Add(fig);
                    c.Children.Add(new Path { Data = sg, Fill = kind == "starfill" ? fill : Brushes.Transparent, Stroke = fill, StrokeThickness = 1.9, StrokeLineJoin = PenLineJoin.Round });
                    break;
                }
                case "ban":
                {
                    // «не интересует»: перечёркнутый круг
                    var circle = new Ellipse { Width = 17, Height = 17, Stroke = fill, StrokeThickness = 2 };
                    Canvas.SetLeft(circle, 3.5); Canvas.SetTop(circle, 3.5); c.Children.Add(circle);
                    c.Children.Add(new Line { X1 = 6.6, Y1 = 17.4, X2 = 17.4, Y2 = 6.6, Stroke = fill, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    break;
                }
                default: tri(new[] { new Point(20.8, 6.4), new Point(12.4, 12), new Point(20.8, 17.6) }); tri(new[] { new Point(11.6, 6.4), new Point(3.2, 12), new Point(11.6, 17.6) }); break;
            }
            return new Viewbox { Width = size, Height = size, Child = c, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        // Подсветка и «нажатость» следуют за тем, есть ли курсор над кнопкой прямо сейчас (IsMouseOver ведёт сам WPF).
        // На событиях «вошёл/вышел» подсветка застревала, если остров сворачивался, пока курсор был на кнопке.
        static void HoverFollows(Border b)
        {
            Action sync = delegate
            {
                bool over = b.IsMouseOver && b.IsVisible;
                b.Background = over ? (Brush)Glass.Hover : Brushes.Transparent;
                if (!over) Fx.Scale(b, 1, 160);
            };
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(UIElement.IsMouseOverProperty, typeof(UIElement)).AddValueChanged(b, delegate { sync(); });
            b.IsVisibleChanged += delegate { sync(); };
        }

        // «Назад» и «Вперёд»
        Border MediaBtn(string kind, double size, Action click)
        {
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Brushes.Transparent, Child = MediaShape(kind, size * 0.5, Fg), Cursor = Cursors.Hand };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; click(); };
            Fx.Press(b, 0.86);
            HoverFollows(b);
            return b;
        }

        // Большая кнопка «играть/пауза». glyph — скрытая подпись: код по-прежнему пишет в неё знак паузы или игры,
        // а кнопка по нему показывает нужную фигуру
        int playClickAt; bool playClickWant;

        Border RoundPlay(double size, out TextBlock glyph)
        {
            var tb = new TextBlock { Text = ((char)0xE768).ToString(), Visibility = Visibility.Collapsed };
            var play = MediaShape("play", size * 0.62, Fg);
            var pause = MediaShape("pause", size * 0.62, Fg);
            pause.Visibility = Visibility.Collapsed;
            var g = new Grid();
            g.Children.Add(tb); g.Children.Add(play); g.Children.Add(pause);
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock)).AddValueChanged(tb, delegate
            {
                bool playing = tb.Text == ((char)0xE769).ToString();
                pause.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
                play.Visibility = playing ? Visibility.Collapsed : Visibility.Visible;
            });
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Brushes.Transparent, Child = g, Cursor = Cursors.Hand, Margin = new Thickness(12, 0, 12, 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                // значок меняем сразу, не дожидаясь ответа плеера; следующий опрос поправит, если плеер не послушался
                tb.Text = tb.Text == ((char)0xE769).ToString() ? ((char)0xE768).ToString() : ((char)0xE769).ToString();
                playClickWant = tb.Text == ((char)0xE769).ToString(); playClickAt = Environment.TickCount;
                watcher.Command(0xB3);
            };
            Fx.Press(b, 0.86);
            HoverFollows(b);
            glyph = tb;
            return b;
        }

        void BuildMini()
        {
            miniHost.Background = Brushes.Transparent;
            miniHost.Cursor = Cursors.Hand;
            miniHost.MouseLeftButtonDown += delegate { SetState(2); };

            // Колонка с текстом песни: появляется справа, когда текст найден
            miniLyrics = new LyricView(196, MH - 30, true, 0.3, Fg, 13, true);
            miniLyrics.Root.HorizontalAlignment = HorizontalAlignment.Right;
            miniLyrics.Root.VerticalAlignment = VerticalAlignment.Top;
            miniLyrics.Root.Margin = new Thickness(0, 8, 20, 0);
            miniLyrics.Root.Visibility = Visibility.Collapsed;
            miniHost.Children.Add(miniLyrics.Root);

            var g = new Grid { Margin = new Thickness(18, 12, 18, 16), Width = MW - 36, HorizontalAlignment = HorizontalAlignment.Left };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nCover = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(11), Background = Glass.Fill };
            CoverOpens(nCover);   // щелчок по обложке — окно плеера вперёд, а не раскрытие панели (PlayerGestures.cs)
            top.Children.Add(nCover);
            var names = miniNames = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            nTitle = new TextBlock { Foreground = Fg, FontSize = 14, FontWeight = FontWeights.SemiBold };
            nArtist = new TextBlock { Foreground = Dim, FontSize = 12 };
            // Название и исполнитель, которые не влезли, — бегущей строкой, как в плеерах Apple, а не «Очень длинное назв…»
            nTitleMarq = new Marquee(nTitle);
            nArtistMarq = new Marquee(nArtist);
            nArtistMarq.Root.Margin = new Thickness(0, 2, 0, 0);
            names.Children.Add(nTitleMarq.Root); names.Children.Add(nArtistMarq.Root);
            Grid.SetColumn(names, 2); top.Children.Add(names);
            nClock = new TextBlock { Foreground = Fg, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            Grid.SetColumn(nClock, 3); top.Children.Add(nClock);
            g.Children.Add(top);

            // колонки времени — не уже 38 точек; длинное время («−1:35:12») раздвигает их, а полоса становится короче (FitTimes)
            var pr = new Grid();
            pr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            pr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            nPos = new TextBlock { Foreground = Dim, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            nRem = new TextBlock { Foreground = Dim, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
            nProgress = new Bar(MW - 36 - 76, 4, accent, 16);
            nProgress.Root.HorizontalAlignment = HorizontalAlignment.Center;
            nProgress.Root.Margin = new Thickness(0, -3, 0, -3);   // попадать мышью легче, а место в разметке — прежние 10 точек
            SeekBar(nProgress);
            pr.Children.Add(nPos);
            Grid.SetColumn(nProgress.Root, 1); pr.Children.Add(nProgress.Root);
            Grid.SetColumn(nRem, 2); pr.Children.Add(nRem);
            Grid.SetRow(pr, 2);
            g.Children.Add(pr);

            var ctl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            ctl.Children.Add(BanButton(32));
            ctl.Children.Add(MediaBtn("prev", 36, delegate { trackDir = -1; trackDirAt = Environment.TickCount; watcher.Command(0xB1); }));
            ctl.Children.Add(RoundPlay(34, out nPlayGlyph));
            ctl.Children.Add(MediaBtn("next", 36, delegate { trackDir = 1; trackDirAt = Environment.TickCount; watcher.Command(0xB0); }));
            ctl.Children.Add(FavButton(32));
            Grid.SetRow(ctl, 4);
            g.Children.Add(ctl);

            // Громкость именно этого плеера (микшер Windows); если у плеера нет своего звука — общая
            var vr = new Grid();
            vr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            vr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            miniVolIcon = new TextBlock { FontFamily = Icons, FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Text = ((char)0xE767).ToString() };
            vr.Children.Add(miniVolIcon);
            miniVolBar = new Bar(MW - 36 - 72, 4, Fg, 18).Knob(13);
            miniVolBar.Root.Cursor = Cursors.Hand;
            miniVolBar.Root.HorizontalAlignment = HorizontalAlignment.Left;
            miniVolBar.Root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; miniVolBar.Root.CaptureMouse(); SetMiniVolume(miniVolBar.ValueAt(e.GetPosition(miniVolBar.Root))); };
            miniVolBar.Root.MouseMove += delegate(object s, MouseEventArgs e) { if (miniVolBar.Root.IsMouseCaptured) SetMiniVolume(miniVolBar.ValueAt(e.GetPosition(miniVolBar.Root))); };
            miniVolBar.Root.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; miniVolBar.Root.ReleaseMouseCapture(); };
            Grid.SetColumn(miniVolBar.Root, 1); vr.Children.Add(miniVolBar.Root);
            miniVolText = new TextBlock { Foreground = Dim, FontSize = 11, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(miniVolText, 2); vr.Children.Add(miniVolText);
            // клик по строке мимо ползунка не должен раскрывать панель
            vr.Background = Brushes.Transparent;
            vr.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            Grid.SetRow(vr, 6);
            g.Children.Add(vr);
            miniHost.Children.Add(g);
            miniPlayer = g;
            BuildStage();   // «только текст песни» — крупные строки во всю ширину
        }

        // ------------------------------------------------- карточка события
        void BuildCard()
        {
            cardHost.Background = Brushes.Transparent;
            cardHost.Cursor = Cursors.Hand;
            cardHost.MouseLeftButtonDown += delegate { var a = cardAction; hoverBlock = true; SetState(0); if (a != null) a(); };
            var g = new Grid { Margin = new Thickness(18, 12, 18, 16) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var thumb = cardThumbBox = new Grid { Width = 84, Height = 52 };
            cardThumb = new Border { CornerRadius = new CornerRadius(10), Background = Glass.Fill };
            cardGlyph = new TextBlock { FontFamily = Icons, FontSize = 20, Foreground = Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            thumb.Children.Add(cardThumb); thumb.Children.Add(cardGlyph);
            // Значок программы, приславшей уведомление, — по центру плитки вместо колокольчика
            cardLogo = new Image { Width = 34, Height = 34, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(cardLogo, BitmapScalingMode.HighQuality);
            thumb.Children.Add(cardLogo);
            // Без рамки: у круглых значков (Steam) она выглядела как лишнее кольцо.
            cardBadge = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -7, -7), Visibility = Visibility.Collapsed };
            thumb.Children.Add(cardBadge);
            // Зверёк вместо значка — на карточках Claude Code: он показывает, чего от вас ждут
            cardPet = new PetView(2.4, Ink);
            cardPet.Root.HorizontalAlignment = HorizontalAlignment.Center;
            cardPet.Root.Margin = new Thickness(7, 0, 0, 0);
            cardPet.Root.Visibility = Visibility.Collapsed;
            thumb.Children.Add(cardPet.Root);
            // превью снимка можно утащить мышью как файл
            thumb.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (shotDragPath == null || state != 3) return;
                shotDragDown = true; shotDragFrom = e.GetPosition(thumb); e.Handled = true;
            };
            thumb.PreviewMouseMove += delegate(object o, MouseEventArgs e)
            {
                if (!shotDragDown || e.LeftButton != MouseButtonState.Pressed || shotDragPath == null) return;
                Vector d = e.GetPosition(thumb) - shotDragFrom;
                if (Math.Abs(d.X) < 5 && Math.Abs(d.Y) < 5) return;
                shotDragDown = false;
                string file = shotDragPath;
                cardUntil = Environment.TickCount + 60000;
                try { DragDrop.DoDragDrop(thumb, new DataObject(DataFormats.FileDrop, new string[] { file }), DragDropEffects.Copy); } catch { }
                cardUntil = Environment.TickCount + 1500;
            };
            thumb.PreviewMouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e)
            {
                if (!shotDragDown) return;
                shotDragDown = false; e.Handled = true;
                var a = cardAction; hoverBlock = true; SetState(0); if (a != null) a();
            };
            g.Children.Add(thumb);
            // Заголовок — до двух строк, текст — до трёх: карточка растёт вниз под них (FitCard), а не режет сообщение на полуслове
            var texts = cardTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            cardTitle = new TextBlock { Foreground = Fg, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
            cardSub = new TextBlock { Foreground = Dim, FontSize = 12.5, Margin = new Thickness(0, 3, 0, 0) };
            Ui.Lines(cardTitle, 2);
            Ui.Lines(cardSub, 3);
            texts.Children.Add(cardTitle); texts.Children.Add(cardSub);
            Grid.SetColumn(texts, 2); g.Children.Add(texts);
            var open = new TextBlock { Text = "", FontFamily = Icons, FontSize = 15, Foreground = Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var openBtn = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Child = open, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            Glass.Button(openBtn);
            Grid.SetColumn(openBtn, 3); g.Children.Add(openBtn);
            cardBtn = openBtn; cardBtnLabel = open;
            // Вторая кнопка — «отклонить» (крестик): есть только у карточек с выбором, например у приглашения в игру.
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardNo = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed,
                Child = new TextBlock { Text = "", FontFamily = Icons, FontSize = 13, Foreground = Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            Glass.Button(cardNo);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(cardNo, 6); g.Children.Add(cardNo);
            // Ещё две кнопки с подписью — для карточек с несколькими вариантами (например, вопрос от Claude Code).
            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                var lbl = new TextBlock { Foreground = Fg, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, MaxWidth = CardLabelMax, TextTrimming = TextTrimming.CharacterEllipsis };
                var ab = new Border { Height = 36, CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 0, 12, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Child = lbl };
                Glass.Button(ab);
                ab.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    var a = cardAltAction[idx];
                    hoverBlock = true;
                    SetState(0);
                    if (a != null) a();
                };
                Grid.SetColumn(ab, 4 + i); g.Children.Add(ab);
                cardAlt[i] = ab; cardAltLabel[i] = lbl;
            }
            cardNo.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                var a = cardNoAction;
                hoverBlock = true;
                SetState(0);
                if (a != null) a();
            };
            // У карточки может быть своя кнопка с подписью (например «+10 мин» у напоминания).
            openBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (cardBtnAction == null) return;
                e.Handled = true;
                var a = cardBtnAction;
                hoverBlock = true;
                SetState(0);
                a();
            };
            cardHost.Children.Add(g);
            cardGrid = g;
            BuildBudsPanel();
            BuildCardGrab();   // «ручка» внизу: раскрыть карточку в панель
        }

        void ShowCard(ImageSource img, string glyph, string title, string sub, Action act) { ShowCardEx(img, glyph, title, sub, act, null, null, false); }

        Border cardNo;
        Action cardNoAction;
        PetView cardPet;

        // Показать на текущей карточке зверька вместо значка
        void CardPet(string mood)
        {
            if (cardPet == null || state != 3) return;
            cardGlyph.Text = "";
            cardThumb.Background = Brushes.Transparent;
            cardPet.Root.Visibility = Visibility.Visible;
            cardPet.Mood(mood);
            cardHost.UpdateLayout();
            RiderRetarget();   // у карточки свой зверёк — попутчик сразу летит на его место, а не на край
        }

        DispatcherTimer cardRingTimer;

        // ---- крупная карточка наушников: нарисованные наушники слева, модель, проценты и полоса заряда справа
        const double BudsH = 92, BudsW = 268, BudsBarW = 118;
        bool cardTall;
        double cardHeight = CardH;   // высота карточки сейчас: растёт под двухстрочный заголовок и длинный текст
        Grid cardGrid, budsPanel;
        StackPanel budsTexts;
        Canvas budsOver;                         // рисунок: накладные наушники
        ScaleTransform budsScale = new ScaleTransform(1, 1);
        TranslateTransform budsFloat = new TranslateTransform();
        TextBlock budsName, budsPct, budsNote;
        Image budsSpin, budsSpin2;
        BitmapSource[] budsFrames;
        bool budsFramesTried;

        // Картинки для крупной карточки наушников: только свои, из папки «headphones»; встроенных в программе нет
        BitmapSource[] BudsFrames()
        {
            if (budsFramesTried) return budsFrames;
            budsFramesTried = true;
            // Свои картинки наушников можно положить в папку «headphones» рядом с настройками (f_00.png, f_01.png…):
            // Kapsula покажет их в карточке, плавно переходя от одной к другой. В саму программу они не входят.
            try
            {
                string dir = System.IO.Path.Combine(Store.Dir, "headphones");
                if (System.IO.Directory.Exists(dir))
                {
                    string[] files = System.IO.Directory.GetFiles(dir, "*.png");
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    var own = new List<BitmapSource>();
                    foreach (string f in files)
                    {
                        if (own.Count >= 120 || new System.IO.FileInfo(f).Length > 4 * 1024 * 1024) continue;
                        var bi = new BitmapImage();
                        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.UriSource = new Uri(f); bi.DecodePixelWidth = 260; bi.EndInit(); bi.Freeze();
                        own.Add(bi);
                    }
                    if (own.Count > 0) { budsFrames = own.ToArray(); return budsFrames; }
                }
            }
            catch (Exception ex) { Store.LogError("свои картинки наушников", ex); }
            return budsFrames;
        }
        Border budsBarFill, budsBarTrack;

        static LinearGradientBrush Metal(byte a, byte b, double angle)
        {
            return new LinearGradientBrush(Color.FromRgb(a, a, (byte)Math.Min(255, a + 6)), Color.FromRgb(b, b, (byte)Math.Min(255, b + 8)), angle);
        }

        static void Put(Canvas c, UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); c.Children.Add(e); }

        // Накладные наушники спереди: дужка, стойки, две чашки с амбушюрами и бликом. Рисунок свой, из простых фигур.
        static Canvas DrawOverEar()
        {
            var c = new Canvas { Width = 100, Height = 104 };
            // дужка: тёмная основа и светлая полоса сверху, как сетчатое оголовье
            c.Children.Add(new Path { Data = Geometry.Parse("M 20,56 C 20,4 80,4 80,56"), Stroke = Metal(0x8E, 0x5E, 90), StrokeThickness = 9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(new Path { Data = Geometry.Parse("M 27,34 C 34,13 66,13 73,34"), Stroke = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), StrokeThickness = 2.2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            // стойки
            Put(c, new Rectangle { Width = 4.5, Height = 16, RadiusX = 2.2, RadiusY = 2.2, Fill = Metal(0xC8, 0x8A, 0) }, 17.8, 46);
            Put(c, new Rectangle { Width = 4.5, Height = 16, RadiusX = 2.2, RadiusY = 2.2, Fill = Metal(0xC8, 0x8A, 0) }, 77.7, 46);
            for (int i = 0; i < 2; i++)
            {
                double x = i == 0 ? 6 : 68;
                // амбушюр выглядывает с внутренней стороны
                Put(c, new Rectangle { Width = 12, Height = 40, RadiusX = 6, RadiusY = 6, Fill = Metal(0x4A, 0x2C, 90) }, i == 0 ? x + 20 : x - 6, 58);
                // чашка
                Put(c, new Rectangle { Width = 26, Height = 46, RadiusX = 12, RadiusY = 12, Fill = Metal(0xEE, 0xA6, i == 0 ? 25 : 155) }, x, 55);
                // блик по внешнему краю
                Put(c, new Rectangle { Width = 3.2, Height = 26, RadiusX = 1.6, RadiusY = 1.6, Fill = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)) }, i == 0 ? x + 4.5 : x + 18.3, 63);
            }
            return c;
        }

        void BuildBudsPanel()
        {
            budsPanel = new Grid { Margin = new Thickness(22, 6, 22, 12), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            budsPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            budsPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var stage = new Grid { Width = 70, Height = 72, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.6) };
            var tg = new TransformGroup(); tg.Children.Add(budsScale); tg.Children.Add(budsFloat);
            stage.RenderTransform = tg;
            budsOver = DrawOverEar();
            stage.Children.Add(budsOver);
            // Свои картинки наушников (папка «headphones») сменяются по кругу. Нет картинок — остаётся рисунок.
            budsSpin = new Image { Width = 74, Height = 74, Margin = new Thickness(-2, -1, -2, -1), Visibility = Visibility.Collapsed };
            RenderOptions.SetBitmapScalingMode(budsSpin, BitmapScalingMode.HighQuality);
            stage.Children.Add(budsSpin);
            // второй слой — следующий ракурс: он проявляется поверх текущего, и поворот выглядит плавным даже при четырёх картинках
            budsSpin2 = new Image { Width = 74, Height = 74, Margin = new Thickness(-2, -1, -2, -1), Visibility = Visibility.Collapsed, Opacity = 0 };
            RenderOptions.SetBitmapScalingMode(budsSpin2, BitmapScalingMode.HighQuality);
            stage.Children.Add(budsSpin2);
            budsPanel.Children.Add(stage);
            var right = budsTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            budsName = new TextBlock { Foreground = Fg, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
            Ui.Lines(budsName, 2);   // длинное имя модели («Наушники Sony WH-1000XM5») — второй строкой, а не «Наушники Sony WH-…»
            budsNote = new TextBlock { Foreground = Dim, FontSize = 11, Margin = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed, TextTrimming = TextTrimming.CharacterEllipsis };
            budsPct = new TextBlock { Foreground = Fg, FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 1, 0, 5), FontFamily = BigFont };   // крупное число — начертанием Display
            budsBarFill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            budsBarTrack = new Border { Height = 5, Width = BudsBarW, CornerRadius = new CornerRadius(2.5), Background = Glass.Fill, HorizontalAlignment = HorizontalAlignment.Left, Child = budsBarFill };
            right.Children.Add(budsName); right.Children.Add(budsNote); right.Children.Add(budsPct); right.Children.Add(budsBarTrack);
            Grid.SetColumn(right, 1);
            budsPanel.Children.Add(right);
            cardHost.Children.Add(budsPanel);
        }

        // Наушники появились: рисунок вырастает и слегка покачивается, проценты отсчитываются, полоса заряда заполняется.
        void ShowBudsCard(EarbudsState s)
        {
            ShowCardEx(null, BudsGlyph, s.Model, s.Text, delegate { }, null, null, false);
            if (state != 3) return;
            cardTall = true;
            cardGrid.Visibility = Visibility.Collapsed;
            budsPanel.Visibility = Visibility.Visible;
            // крупная карточка бывает только у накладных наушников (см. BudsAnnounce)
            BitmapSource[] spin = BudsFrames();
            budsSpin.Visibility = spin != null ? Visibility.Visible : Visibility.Collapsed;
            budsSpin2.Visibility = spin != null && spin.Length < 24 ? Visibility.Visible : Visibility.Collapsed;
            budsSpin.Opacity = 1; budsSpin2.Opacity = 0;
            budsOver.Visibility = spin == null ? Visibility.Visible : Visibility.Collapsed;
            if (spin != null) budsSpin.Source = spin[0];
            budsName.Text = s.Model;
            int level = s.Lowest;
            bool known = level >= 0;
            budsNote.Text = !known ? "Подключены" : s.Single >= 0 ? (s.Charging ? "Заряжаются" : "Подключены") : s.Text;
            budsPct.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
            budsBarTrack.Visibility = known ? Visibility.Visible : Visibility.Collapsed;
            budsBarFill.Background = level > 50 ? ClaudeGreen : level > 20 ? (Brush)Amber : RecRed;
            budsBarFill.Width = 0; budsPct.Text = "0%";
            // Ширина — под имя модели (до 340 точек); что не влезло и так — второй строкой, и карточка становится выше.
            // Поля панели: 22 + 22 по бокам, 6 + 12 сверху и снизу; колонка рисунка — 74, отступ текста — 12.
            double budsW = Math.Max(BudsW, Math.Min(340, Math.Ceiling(NaturalWidth(budsName)) + 132));
            budsTexts.Measure(new Size(budsW - 118, double.PositiveInfinity));
            cardHeight = Math.Max(BudsH, Math.Ceiling(budsTexts.DesiredSize.Height) + 18);
            cardHost.Height = cardHeight;
            cardExtra = budsW - CardW; cardHost.Width = budsW;
            SetTargets();
            cardUntil = Environment.TickCount + 7000;

            if (Still)
            {
                // «Меньше движения» или анимации Windows выключены: рисунок стоит, проценты и полоса — сразу итоговые
                if (cardRingTimer != null) cardRingTimer.Stop();
                budsScale.BeginAnimation(ScaleTransform.ScaleXProperty, null); budsScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                budsScale.ScaleX = budsScale.ScaleY = 1; budsFloat.Y = 0;
                budsPanel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
                if (known) { budsPct.Text = level + "%"; budsBarFill.Width = BudsBarW * level / 100.0; }
                return;
            }
            var pop = new DoubleAnimation(0.5, 1, TimeSpan.FromMilliseconds(Tokens.Motion.SlowMs)) { EasingFunction = new ExponentialEase { Exponent = 7, EasingMode = EasingMode.EaseOut } };   // быстрый вход Windows 11, без отскока
            budsScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            budsScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
            budsPanel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)));

            int started = Environment.TickCount;
            const double dur = 1300, delay = 380;
            if (cardRingTimer != null) cardRingTimer.Stop();
            cardRingTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            DispatcherTimer mine = cardRingTimer;
            mine.Tick += delegate
            {
                if (state != 3 || !cardTall) { mine.Stop(); return; }
                int el = unchecked(Environment.TickCount - started);
                if (spin != null && spin.Length == 1) { }   // одна картинка — стоит неподвижно
                else if (spin != null && spin.Length < 24)
                {
                    // Мало ракурсов: каждый держится около секунды, затем плавно перетекает в следующий
                    double per = 1500;
                    double pos = el / per;
                    int a = (int)pos % spin.Length, b = (a + 1) % spin.Length;
                    double f = pos - Math.Floor(pos);
                    double mix = f < 0.45 ? 0 : (f - 0.45) / 0.55;
                    mix = mix * mix * (3 - 2 * mix);
                    if (!ReferenceEquals(budsSpin.Source, spin[a])) budsSpin.Source = spin[a];
                    if (!ReferenceEquals(budsSpin2.Source, spin[b])) budsSpin2.Source = spin[b];
                    budsSpin.Opacity = 1 - mix; budsSpin2.Opacity = mix;
                    budsFloat.Y = Math.Sin(el / 620.0) * 1.2;
                }
                else if (spin != null)
                {
                    // Оборот: сначала быстрый разворот, потом ровное медленное вращение (круг примерно за пять секунд)
                    double turns = el / 5200.0 + 0.55 * (1 - Math.Exp(-el / 420.0));
                    int frame = (int)(turns * spin.Length) % spin.Length;
                    if (!ReferenceEquals(budsSpin.Source, spin[frame])) budsSpin.Source = spin[frame];
                }
                else budsFloat.Y = Math.Sin(el / 520.0) * 1.8;   // рисунок слегка «дышит», пока карточка на экране
                if (!known) return;
                double t = Math.Max(0, Math.Min(1, (el - delay) / dur));
                double k = 1 - Math.Pow(1 - t, 3);          // быстро в начале, мягко в конце
                budsPct.Text = Math.Round(level * k) + "%";
                budsBarFill.Width = BudsBarW * level / 100.0 * k;
            };
            mine.Start();
        }

        Border[] cardAlt = new Border[2];
        TextBlock[] cardAltLabel = new TextBlock[2];
        Action[] cardAltAction = new Action[2];

        // Карточка с несколькими вариантами: до трёх кнопок с подписью и крестик.
        void ShowCardOptions(string glyph, string title, string sub, string[] labels, Action[] acts, Action no, int holdMs)
        {
            ShowCardChoice(null, glyph, title, sub, labels[0], acts[0], no);
            if (state != 3) return;
            for (int i = 0; i < 2; i++)
            {
                bool on = i + 1 < labels.Length;
                cardAlt[i].Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                cardAltAction[i] = on ? acts[i + 1] : null;
                if (on) cardAltLabel[i].Text = labels[i + 1];
            }
            FitCard();
            cardUntil = Environment.TickCount + holdMs;
        }
        Grid cardThumbBox;
        Border cardBadge;        // значок программы, от которой пришло уведомление (Discord, Steam…), в углу картинки
        double cardExtra;        // карточки с кнопками шире обычных, чтобы текст не обрезался

        static readonly Dictionary<string, ImageSource> sourceIcons = new Dictionary<string, ImageSource>();

        // Значок программы-источника: берём у её собственного exe-файла на этом компьютере.
        static ImageSource SourceIcon(string source)
        {
            ImageSource hit;
            if (sourceIcons.TryGetValue(source, out hit)) return hit;
            ImageSource res = null;
            try
            {
                string exe = null;
                if (source == "steam") { string d = Steam.Dir(); if (d != null) exe = System.IO.Path.Combine(d, "steam.exe"); }
                else if (source == "discord")
                {
                    string root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord");
                    if (System.IO.Directory.Exists(root))
                    {
                        string[] apps = System.IO.Directory.GetDirectories(root, "app-*");
                        Array.Sort(apps, StringComparer.OrdinalIgnoreCase);
                        for (int i = apps.Length - 1; i >= 0 && exe == null; i--) { string f = System.IO.Path.Combine(apps[i], "Discord.exe"); if (System.IO.File.Exists(f)) exe = f; }
                    }
                }
                else if (source.EndsWith(".txt", StringComparison.Ordinal)) res = DevAppIcon(source.Substring(0, source.Length - 4));   // «metla.txt» — значок приложения dev.txt (CoreHub.cs)
                if (exe != null && System.IO.File.Exists(exe)) res = Shell.IconFor(exe);
            }
            catch { }
            // значок приложения dev.txt берётся у запущенного приложения: не нашёлся — в следующий раз ищется снова
            if (res != null || !source.EndsWith(".txt", StringComparison.Ordinal)) sourceIcons[source] = res;
            return res;
        }

        // Круглая кнопка со значком папки нужна карточкам про файлы (снимок, запись, загрузка). У уведомлений её убираем.
        void HideCardButton() { if (state == 3) { cardBtn.Visibility = Visibility.Collapsed; FitCard(); } }

        static double NaturalWidth(FrameworkElement e)
        {
            if (e == null || e.Visibility != Visibility.Visible) return 0;
            e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return e.DesiredSize.Width;
        }

        // Текст не влез в отведённые ему строки при ширине w (вместе с отступами)? Тогда ему нужна подсказка с полным текстом.
        // Однострочный — сравниваем ширину, переносимый — высоту без ограничения строк с его наибольшей высотой.
        static bool TextCut(TextBlock tb, double w)
        {
            if (tb == null || tb.Visibility != Visibility.Visible || string.IsNullOrEmpty(tb.Text)) return false;
            double maxW = tb.MaxWidth, maxH = tb.MaxHeight;
            Thickness m = tb.Margin;
            double room = Math.Max(1, Math.Min(w - m.Left - m.Right, maxW));
            bool wrap = tb.TextWrapping != TextWrapping.NoWrap;
            tb.MaxWidth = double.PositiveInfinity; tb.MaxHeight = double.PositiveInfinity;
            tb.Measure(new Size(wrap ? room + m.Left + m.Right : double.PositiveInfinity, double.PositiveInfinity));
            Size need = tb.DesiredSize;
            tb.MaxWidth = maxW; tb.MaxHeight = maxH;
            return wrap ? need.Height - m.Top - m.Bottom > maxH + 0.5 : need.Width - m.Left - m.Right > room + 0.5;
        }

        // Подсказка с полным текстом; распознанная страница целиком в подсказку не нужна — хватит начала
        static string TipText(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            if (s.Length <= 600) return s;
            int n = char.IsHighSurrogate(s[598]) ? 598 : 599;   // эмодзи на границе пополам не режем
            return s.Substring(0, n).TrimEnd() + "…";
        }

        const double CardLabelMax = 140;   // подпись кнопки на карточке не шире этого; длиннее — с «…» и подсказкой
        bool cardBtnText;                  // у главной кнопки карточки подпись, а не значок
        string cardTip;                    // своя подсказка к тексту карточки (полный путь, вся команда), иначе — по месту

        // Своя подсказка к тексту карточки — например, полный путь к файлу, когда в карточке он сокращён
        void CardTip(string tip)
        {
            if (state != 3 || cardTexts == null) return;
            cardTip = TipText(tip);
            cardTexts.ToolTip = cardTip;
        }

        double CardButtonsW() { return NaturalWidth(cardBtn) + NaturalWidth(cardNo) + NaturalWidth(cardAlt[0]) + NaturalWidth(cardAlt[1]); }   // вместе со своими отступами

        // Кнопок с подписями больше, чем помещается: ужимаем подписи поровну, чтобы все кнопки остались на карточке
        void FitCardLabels(double buttonsMax)
        {
            var labels = new List<TextBlock>();
            if (cardBtnText && cardBtn.Visibility == Visibility.Visible) labels.Add(cardBtnLabel);
            for (int i = 0; i < 2; i++) if (cardAlt[i].Visibility == Visibility.Visible) labels.Add(cardAltLabel[i]);
            if (labels.Count == 0) return;
            double frame = CardButtonsW();
            foreach (TextBlock l in labels) frame -= NaturalWidth(l);   // всё, кроме самих подписей: поля кнопок, отступы, крестик
            double each = Math.Max(36, Math.Floor((buttonsMax - frame) / labels.Count));
            foreach (TextBlock l in labels) l.MaxWidth = Math.Min(CardLabelMax, each);
        }

        // Влезут ли варианты кнопками на карточку целиком: тексту при этом остаётся не меньше 180 точек.
        // Не влезут — вопрос лучше задать списком в строке ввода (кнопка «Выбрать»), чем обрезать варианты.
        bool CardButtonsFit(string[] labels)
        {
            double w = 18 + 52 + 14 + 180 + 22 + 44;   // поля, картинка, текст и крестик
            foreach (string l in labels)
            {
                var tb = new TextBlock { Text = l ?? "", FontFamily = FontFamily, FontSize = 12, FontWeight = FontWeights.SemiBold };
                tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (tb.DesiredSize.Width > CardLabelMax) return false;
                w += tb.DesiredSize.Width + 36;   // поля кнопки 12 + 12, рамка, отступ до соседней
            }
            return w <= BaseW - 24;
        }

        // Размер карточки — по содержимому. Ширина: короткое уведомление не оставляет пустого места, длинное получает больше
        // (текст — до 330 точек), а кнопкам с подписями не дают отнять у текста всё: при нехватке ужимаются их подписи.
        // Высота: заголовок до двух строк, текст до трёх — карточка растёт вниз; что не влезло и так — в подсказке.
        void FitCard()
        {
            if (cardHost == null || state != 3) return;
            double text = Math.Max(NaturalWidth(cardTitle), NaturalWidth(cardSub));
            text = Math.Max(70, Math.Min(330, Math.Ceiling(text) + 2));
            double frame = 18 + cardThumbBox.Width + 14 + 22, room = BaseW - 24 - frame;   // место на текст и кнопки
            double buttons = CardButtonsW();
            if (buttons > room - 180) { FitCardLabels(room - 180); buttons = CardButtonsW(); }
            text = Math.Max(Math.Min(text, 160), Math.Min(text, room - buttons));
            double total = Math.Max(220, Math.Min(BaseW - 24, frame + text + buttons));
            cardExtra = total - CardW;
            cardHost.Width = total;
            // подпись кнопки, которой не хватило места, — целиком в подсказке
            if (cardBtnText) cardBtn.ToolTip = TextCut(cardBtnLabel, double.PositiveInfinity) ? cardBtnLabel.Text : null;
            for (int i = 0; i < 2; i++) cardAlt[i].ToolTip = cardAlt[i].Visibility == Visibility.Visible && TextCut(cardAltLabel[i], double.PositiveInfinity) ? cardAltLabel[i].Text : null;
            double textW = Math.Max(1, total - 36 - cardThumbBox.Width - 14 - buttons);   // колонка текста: без полей сетки, картинки и кнопок
            bool cut = TextCut(cardTitle, textW) || TextCut(cardSub, textW);
            string sub = cardSub.Text ?? "";
            cardTexts.ToolTip = cardTip ?? (cut ? TipText(cardTitle.Text + (sub.Trim().Length > 0 ? "\n" + sub : "")) : null);
            if (!cardTall)
            {
                cardTexts.Measure(new Size(textW, double.PositiveInfinity));
                cardHeight = Math.Max(CardH, Math.Ceiling(cardTexts.DesiredSize.Height) + 28);   // + поля сетки сверху и снизу
                cardHost.Height = cardHeight;
            }
            SetTargets();
        }

        // Вызывается сразу после показа карточки: ставит в угол картинки значок источника.
        Image cardLogo;
        void SetCardLogo(ImageSource icon)
        {
            if (cardLogo == null || state != 3 || icon == null) return;
            cardLogo.Source = icon;
            cardLogo.Visibility = Visibility.Visible;
            cardGlyph.Text = "";
        }

        void SetCardBadge(ImageSource icon)
        {
            if (cardBadge == null || state != 3 || icon == null) return;
            cardBadge.Background = new ImageBrush(icon) { Stretch = Stretch.UniformToFill };
            cardBadge.Visibility = Visibility.Visible;
        }

        // Карточка с выбором: кнопка с подписью и крестик. Висит дольше обычной.
        void ShowCardChoice(ImageSource img, string glyph, string title, string sub, string yesText, Action yes, Action no)
        {
            ShowCardEx(img, glyph, title, sub, delegate { }, yesText, yes, false);
            if (state != 3) return;   // панель открыта — показали короткую подсказку вместо карточки
            cardNoAction = no;
            cardNo.Visibility = Visibility.Visible;
            FitCard();
            cardUntil = Environment.TickCount + 15000;
        }

        void ShowCardEx(ImageSource img, string glyph, string title, string sub, Action act, string btnText, Action btnAct, bool force)
        {
            cardNoAction = null;
            remCardUp = false;   // карточку напоминания сменила другая — следующее напоминание её уже не ждёт
            cardPage = -1; cardNote = false;   // вкладку и «улёт в историю» назначает тот, кто показывает карточку
            cardCarry = cardCarryNext; cardCarryNext = "";   // что несёт зверёк-почтальон: письмо или колокольчик
            CardContentBack();
            shotDragPath = null; if (cardThumbBox != null) cardThumbBox.ToolTip = null;
            if (cardNo != null) cardNo.Visibility = Visibility.Collapsed;
            RingCardReset();   // после карточки звонка кнопки снова обычные
            for (int i = 0; i < 2; i++) if (cardAlt[i] != null) { cardAlt[i].Visibility = Visibility.Collapsed; cardAltAction[i] = null; cardAlt[i].ToolTip = null; cardAltLabel[i].MaxWidth = CardLabelMax; }
            if (cardPet != null) cardPet.Root.Visibility = Visibility.Collapsed;
            cardTip = null; if (cardTexts != null) cardTexts.ToolTip = null;   // подсказку новой карточке назначит FitCard
            if (budsPanel != null)
            {
                // обычная карточка: крупная панель наушников спрятана; высота — обычная, под длинный текст её прибавит FitCard
                cardTall = false;
                budsPanel.Visibility = Visibility.Collapsed;
                cardGrid.Visibility = Visibility.Visible;
                cardHeight = CardH;
                cardHost.Height = CardH;
            }
            if (cardRingTimer != null) cardRingTimer.Stop();   // анимация крупной карточки наушников обычной карточке не нужна
            if (cardBadge != null) cardBadge.Visibility = Visibility.Collapsed;
            if (cardLogo != null) { cardLogo.Visibility = Visibility.Collapsed; cardLogo.Source = null; }
            cardExtra = btnText != null ? 70 : 0;
            cardHost.Width = CardW + cardExtra;
            cardBtn.Visibility = Visibility.Visible;
            cardBtnAction = btnAct;
            cardBtnLabel.Text = btnText ?? "";
            cardBtnLabel.FontFamily = btnText != null ? FontFamily : Icons;
            cardBtnLabel.FontSize = btnText != null ? 12 : 15;
            cardBtnLabel.FontWeight = btnText != null ? FontWeights.SemiBold : FontWeights.Normal;
            cardBtn.Width = btnText != null ? double.NaN : 36;
            cardBtn.Padding = btnText != null ? new Thickness(12, 0, 12, 1) : new Thickness(0);
            // подпись главной кнопки — не шире подписей остальных; не влезла — «…», а целиком она в подсказке (FitCard)
            cardBtnText = btnText != null;
            cardBtnLabel.MaxWidth = btnText != null ? CardLabelMax : double.PositiveInfinity;
            if (force && (state == 2 || state == 4 || state == 5)) SetState(0);
            if (state == 2 || state == 4 || state == 5) { Toast(glyph ?? "", title, null, -1, accent); return; }
            // Аватар и значок достижения — квадратные, как в Steam: так тексту остаётся больше места. Снимки экрана — широкие.
            bool square = img == null;   // карточка со значком вместо картинки — тоже квадратная
            var bs = img as BitmapSource;
            if (bs != null && bs.PixelHeight > 0) { double ratio = (double)bs.PixelWidth / bs.PixelHeight; square = ratio > 0.8 && ratio < 1.25; }
            cardThumbBox.Width = square ? 52 : 84;
            cardThumb.Background = img != null ? (Brush)new ImageBrush(img) { Stretch = Stretch.UniformToFill } : Glass.Fill;
            cardGlyph.Text = img != null ? "" : (glyph ?? "");
            cardTitle.Text = title;
            // текста нет (картинка без подписи, пустое уведомление) — строки под заголовком нет вовсе: пустая строка
            // держала бы место, и имя стояло бы выше середины картинки
            string subText = string.IsNullOrWhiteSpace(sub) ? "" : sub;
            cardSub.Text = subText;
            cardSub.Visibility = subText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            cardAction = act;
            cardUntil = Environment.TickCount + 4200;
            if (state == 3) SetTargets(); else SetState(3);
            FitCard();
            RiderDeliver();   // зверёк уже сидит на карточке — отдаёт и это письмо
            Dispatcher.BeginInvoke(new Action(delegate { CardGrabShow(state == 3 && cardHost.IsMouseOver); }), System.Windows.Threading.DispatcherPriority.Background);   // кнопки уже расставлены
        }

        // Карточка — уведомление из истории: колёсиком вниз она раскрывается во вкладку «Уведомления» и улетает в её верхнюю строку
        void CardIsNote()
        {
            if (state != 3) return;
            cardNote = true; cardPage = PNotif;
        }

        // Новая версия уже лежит на месте старой. Kapsula перезапустится сама, когда это не помешает; кнопка — для нетерпеливых.
        public void UpdateInstalled(string version)
        {
            ShowCardEx(null, "", "kapsula.txt обновлена до " + version, "Перезапустится сама, когда вы отойдёте", RestartForUpdate, "Перезапустить", RestartForUpdate, false);
            cardUntil = Environment.TickCount + 12000;
        }

        // Проверочные снимки сделаны (--settingsdump): выйти, как по «Выходу» в меню значка, — без значка-призрака у часов
        public void QuitForTest()
        {
            trayGone = true;
            if (tray != null) tray.Visible = false;
            Application.Current.Shutdown();
        }

        public void RestartForUpdate()
        {
            trayGone = true;   // значок не вернётся и по сигналу от core.txt (ApplyTray)
            if (tray != null) tray.Visible = false;
            Updater.Restart();
        }

        // Перезапуск занимает секунду, но не должен обрывать запись экрана, таймер или открытую панель.
        public bool CanRestartNow(int idleMs)
        {
            if (state == 2 || state == 4 || state == 5) return false;
            // перезапуск обнулил бы секундомер — и идущий, и остановленный, на котором ещё время и круги (их, может быть,
            // сейчас читают); сброшенный не мешает. Перезапустить вручную можно всегда: «Перезапустить» в карточке обновления,
            // «Проверить обновления» в настройках и в меню значка
            if (Recorder.Active || timerRinging || timerEnd > DateTime.Now || !chrono.Zero) return false;
            return Native.IdleMs() >= idleMs;
        }

        public void UpdateToast(string text) { Toast("", text, null, -1, null); }

        static void RevealFile(string path)
        {
            try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { }
        }

        void Arm(Tile t, string label, Action act)
        {
            int now = Environment.TickCount;
            if (armedTile == t && unchecked(now - armedAt) < 3000) { armedTile = null; t.Label.Text = label; act(); return; }
            if (armedTile != null) armedTile.Label.Text = armedLabel;
            armedTile = t; armedLabel = label; armedAt = now;
            t.Label.Text = "Ещё раз";
        }

        // Обложка для демо-режима: рисуем сами, чтобы в снимках не было чужих картинок.
        static byte[] DemoCoverFlipped()
        {
            var src = new BitmapImage(); src.BeginInit(); src.StreamSource = new System.IO.MemoryStream(DemoCover()); src.CacheOption = BitmapCacheOption.OnLoad; src.EndInit();
            var tb = new TransformedBitmap(src, new ScaleTransform(1, -1));
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(tb));
            var ms = new System.IO.MemoryStream(); enc.Save(ms); return ms.ToArray();
        }

        static byte[] DemoCover()
        {
            using (var bmp = new System.Drawing.Bitmap(300, 300))
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var r = new System.Drawing.Rectangle(0, 0, 300, 300);
                using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(r, System.Drawing.Color.FromArgb(28, 22, 70), System.Drawing.Color.FromArgb(240, 110, 70), 60f)) g.FillRectangle(br, r);
                using (var sun = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 214, 140))) g.FillEllipse(sun, 150, 60, 110, 110);
                using (var hill = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(20, 16, 44)))
                {
                    g.FillEllipse(hill, -120, 190, 380, 240);
                    g.FillEllipse(hill, 120, 215, 320, 200);
                }
                using (var ms = new System.IO.MemoryStream()) { bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return ms.ToArray(); }
            }
        }

        // ---------------------------------------------------- ряд программ
        void LoadLauncher()
        {
            launcherRow.Children.Clear();
            List<string> items = Demo ? DemoLauncher() : LauncherItems();
            int n = 0;
            foreach (string it in items)
            {
                if (n >= 12) break;
                string path = it;
                // Одна битая запись не должна ломать ряд: раньше из-за неё пропадала кнопка «+», а при запуске падала вся Kapsula
                try
                {
                    bool url = path.StartsWith("http://") || path.StartsWith("https://");
                    FrameworkElement icon = null;
                    if (!url) { ImageSource src = null; try { src = Shell.IconFor(path); } catch { } if (src != null) { var img = new Image { Source = src, Width = 24, Height = 24 }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); icon = img; } }
                    if (icon == null) icon = new TextBlock { Text = ((char)(url ? 0xE774 : System.IO.Directory.Exists(path) ? 0xE8B7 : 0xE8A5)).ToString(), FontFamily = Icons, FontSize = 17, Foreground = Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    Uri uu;
                    string name = url ? (Uri.TryCreate(path, UriKind.Absolute, out uu) ? uu.Host.Replace("www.", "") : path) : System.IO.Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
                    if (name.Length == 0) name = path;
                    var b = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(11), Background = Brushes.Transparent, Child = icon, Cursor = Cursors.Hand, ToolTip = name + (Demo ? "" : " · правый клик — убрать") };
                    b.MouseEnter += delegate { b.Background = Glass.Hover; };
                    b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
                    b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); } catch { Toast(((char)0xE783).ToString(), "Не удалось открыть: " + name, null, -1, null); } };
                    if (!Demo) b.MouseRightButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; var l = LauncherItems(); l.Remove(path); SaveLauncher(l); LoadLauncher(); };
                    Fx.Press(b, 0.92);
                    launcherRow.Children.Add(b);
                    n++;
                }
                catch { }
            }
            if (Demo) return;
            if (n < 12)
            {
                var plus = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(11), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Закрепить программу, файл, папку или ссылку (можно просто перетащить сюда)",
                    Child = new TextBlock { Text = ((char)0xE710).ToString(), FontFamily = Icons, FontSize = 13, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                plus.MouseEnter += delegate { plus.Background = Glass.Hover; };
                plus.MouseLeave += delegate { plus.Background = Brushes.Transparent; };
                plus.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; LauncherAddMenu(plus); };
                launcherRow.Children.Add(plus);
            }
            if (n == 0) launcherRow.Children.Add(new TextBlock { Text = "Закрепите здесь что угодно: программу, файл, папку или ссылку", Foreground = Faint, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        }

        // Свой список ярлыков: пути и ссылки через «|»
        static List<string> LauncherItems()
        {
            var l = new List<string>();
            foreach (string p in Store.Get("launcher").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                // Битую ссылку (так сохранялся перетащенный текст вроде «https://example.com is down») пропускаем:
                // при следующем сохранении ряда она уйдёт и из настроек
                Uri u;
                if ((p.StartsWith("http://") || p.StartsWith("https://")) && !Uri.TryCreate(p, UriKind.Absolute, out u)) continue;
                if (!l.Contains(p)) l.Add(p);
            }
            return l;
        }

        void SaveLauncher(List<string> l) { Store.Set("launcher", string.Join("|", l.ToArray())); }

        void AddToLauncher(IEnumerable<string> paths)
        {
            var l = LauncherItems();
            foreach (string p in paths) { string v = (p ?? "").Trim().Replace("|", ""); if (v.Length > 0 && !l.Contains(v) && l.Count < 12) l.Add(v); }
            SaveLauncher(l); LoadLauncher();
        }

        // Ссылка из перетащенного текста: только первое слово и без знаков препинания в конце
        // («https://example.com is down», «https://example.com,»). Не ссылка — null.
        static string DroppedLink(string text)
        {
            string[] words = (text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return null;
            char[] tail = { ',', '.', ';', ':', '»', '"', '\'' };
            string u = words[0].TrimEnd(tail);
            // закрывающая скобка без открывающей — от текста вокруг («https://example.com/page).»), а у «…/Python_(язык)» она своя
            if (u.EndsWith(")") && u.IndexOf('(') < 0) u = u.TrimEnd(')').TrimEnd(tail);
            Uri uri;
            return (u.StartsWith("http://") || u.StartsWith("https://")) && Uri.TryCreate(u, UriKind.Absolute, out uri) ? u : null;
        }

        static List<string> DemoLauncher()
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var std = new List<string>();
            foreach (string f in new string[] { @"explorer.exe", @"System32\notepad.exe", @"System32\calc.exe", @"System32\mspaint.exe", @"System32\SnippingTool.exe", @"System32\cmd.exe" })
                if (System.IO.File.Exists(System.IO.Path.Combine(win, f))) std.Add(System.IO.Path.Combine(win, f));
            return std;
        }

        void LauncherAddMenu(FrameworkElement anchor)
        {
            var menu = new WF.ContextMenuStrip();
            menu.Items.Add("Программа или файл…", null, delegate
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Что закрепить", Multiselect = true, Filter = "Все файлы|*.*|Программы и ярлыки|*.exe;*.lnk;*.url" };
                if (dlg.ShowDialog() == true) AddToLauncher(dlg.FileNames);
            });
            menu.Items.Add("Папка…", null, delegate
            {
                using (var fb = new WF.FolderBrowserDialog { Description = "Какую папку закрепить" })
                    if (fb.ShowDialog() == WF.DialogResult.OK) AddToLauncher(new string[] { fb.SelectedPath });
            });
            menu.Items.Add("Ссылка…", null, delegate
            {
                string[] r = PromptFields("Закрепить ссылку", new string[] { "Адрес (https://…)" });
                if (r == null) return;
                string u = r[0].Trim();
                if (u.Length == 0) return;
                if (!u.StartsWith("http://") && !u.StartsWith("https://")) u = "https://" + u;
                Uri tmp; if (!Uri.TryCreate(u, UriKind.Absolute, out tmp)) return;
                AddToLauncher(new string[] { u });
            });
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("Взять с панели задач", null, delegate
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (System.IO.Directory.Exists(dir)) AddToLauncher(System.IO.Directory.GetFiles(dir, "*.lnk"));
            });
            DarkMenuRenderer.Apply(menu, 240, false);
            Point at = anchor.PointToScreen(new Point(0, anchor.ActualHeight + 4));
            menu.Show(new System.Drawing.Point((int)at.X, (int)at.Y));
        }
        // --------------------------------------------------------- загрузки
        static string DownloadsDir()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    string v = k == null ? null : k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
                    if (!string.IsNullOrEmpty(v)) return Environment.ExpandEnvironmentVariables(v);
                }
            }
            catch { }
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        // Временные файлы идущей загрузки: Chrome и Edge, Firefox, Opera, Safari
        static readonly string[] TempDownloadExts = { ".crdownload", ".part", ".opdownload", ".download" };

        static bool IsTempDownload(string f)
        {
            string e = System.IO.Path.GetExtension(f).ToLowerInvariant();
            return Array.IndexOf(TempDownloadExts, e) >= 0;
        }

        // Временные файлы загрузок в папке. Отбирает по маске сама система: полный список «Загрузок» (там бывают тысячи
        // файлов) раз в секунду не нужен. Маска сверяет и короткие имена 8.3 — поэтому расширение проверяется ещё раз
        public static List<string> TempDownloads(string dir)
        {
            var res = new List<string>();
            foreach (string ext in TempDownloadExts)
                foreach (string f in System.IO.Directory.EnumerateFiles(dir, "*" + ext))
                    if (IsTempDownload(f)) res.Add(f);
            return res;
        }

        static long FileLen(string f)
        {
            try { using (var fs = new System.IO.FileStream(f, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete)) return fs.Length; }
            catch { try { return new System.IO.FileInfo(f).Length; } catch { return -1; } }
        }

        static string SizeText(double b)
        {
            var ru = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");   // «1,5 ГБ» с запятой и в английской Windows
            // единица — по уже округлённому числу, как у скорости (Rate): не «1024 КБ» и не «1024,0 МБ», а «1,0 МБ» и «1,0 ГБ»
            double kb = Math.Round(b / 1024);
            if (kb < 1000) return Math.Max(1, kb) + " КБ";
            double mb = b / 1048576.0;
            if (Math.Round(mb, 1) < 1000) return mb.ToString("0.0", ru) + " МБ";
            return (b / 1073741824.0).ToString("0.0", ru) + " ГБ";
        }

        // Смотрим только на имена и размеры файлов в папке «Загрузки»: растущий временный файл браузера — это идущая загрузка.
        void PollDownloads()
        {
            try
            {
                if (dlDir == null) dlDir = DownloadsDir();
                if (!System.IO.Directory.Exists(dlDir)) return;
                int now = Environment.TickCount;
                double dt = dlPollAt == 0 ? 1 : Math.Max(0.2, unchecked(now - dlPollAt) / 1000.0);
                dlPollAt = now;
                string grow = null; long growSize = 0, growDelta = 0;
                var seen = new Dictionary<string, long>();
                foreach (string f in TempDownloads(dlDir))
                {
                    long len = FileLen(f);
                    if (len < 0) continue;
                    seen[f] = len;
                    long prev;
                    if (dlSizes.TryGetValue(f, out prev) && len > prev && len - prev >= growDelta) { grow = f; growSize = len; growDelta = len - prev; }
                }
                dlSizes = seen;
                if (grow != null)
                {
                    dlSpeed = dlActive == grow ? dlSpeed * 0.5 + (growDelta / dt) * 0.5 : growDelta / dt;
                    bool started = dlActive == null;
                    dlActive = grow; dlSize = growSize; dlSeenAt = now;
                    RenderCompact();
                    if (started) SetTargets();
                }
                else if (dlActive != null)
                {
                    if (!System.IO.File.Exists(dlActive))
                    {
                        dlActive = null;
                        string done = NewestFinished();
                        RenderCompact(); SetTargets();
                        if (done != null)
                        {
                            long len = FileLen(done);
                            ShowCard(null, "", Ui.MiddleEllipsis(System.IO.Path.GetFileName(done), 60), "Загружено" + (len > 0 ? " · " + SizeText(len) : ""), delegate { RevealFile(done); });
                            CardTip(done);   // имя — заголовком, сокращённое посередине (видны начало и расширение); полный путь — в подсказке
                        }
                    }
                    else if (unchecked(now - dlSeenAt) > 12000) { dlActive = null; RenderCompact(); SetTargets(); }
                }
            }
            catch (Exception ex) { LogOnce("загрузки", ex); }
        }

        // Повторяющуюся ошибку пишем в журнал один раз, а не каждую секунду.
        HashSet<string> loggedOnce = new HashSet<string>();
        void LogOnce(string where, Exception ex)
        {
            if (loggedOnce.Add(where + "|" + ex.GetType().Name)) Store.LogError(where, ex);
        }

        string NewestFinished()
        {
            string best = null; DateTime bestT = DateTime.MinValue;
            foreach (string f in System.IO.Directory.GetFiles(dlDir))
            {
                if (IsTempDownload(f)) continue;
                DateTime t = System.IO.File.GetLastWriteTimeUtc(f);
                DateTime c = System.IO.File.GetCreationTimeUtc(f);
                if (c > t) t = c;
                if (t > bestT) { bestT = t; best = f; }
            }
            return best != null && (DateTime.UtcNow - bestT).TotalSeconds < 25 ? best : null;
        }

        // -------------------------------------------------- командная строка
        void BuildCmd()
        {
            var g = new Grid { Margin = new Thickness(20, 8, 20, 0), VerticalAlignment = VerticalAlignment.Top };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });   // зверёк — в своей колонке: текст и подсказка под него не заезжают
            top.Children.Add(new TextBlock { Text = "", FontFamily = Icons, FontSize = 18, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center });
            var hint = cmdHint = new TextBlock { Text = CmdHintDefault, Foreground = Faint, FontSize = 19, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, 1), TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(hint, 1); top.Children.Add(hint);
            cmdGlyph = top.Children[0] as TextBlock;   // лупа; в режиме ответа другу заменяется значком сообщения
            cmdGlyphDefault = cmdGlyph.Text;
            cmdBox = MakeTextBox(false);
            cmdBox.FontSize = 19; cmdBox.FontWeight = FontWeights.Light;
            cmdBox.TextChanged += delegate { hint.Visibility = cmdBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; UpdateCmd(); };
            cmdBox.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Down) { cmdSel = Math.Min(cmdItems.Count - 1, cmdSel + 1); RenderCmd(); e.Handled = true; }
                else if (e.Key == Key.Up) { cmdSel = Math.Max(0, cmdSel - 1); RenderCmd(); e.Handled = true; }
                else if (e.Key == Key.Enter) { RunCmd(cmdSel); e.Handled = true; }
            };
            Grid.SetColumn(cmdBox, 1); top.Children.Add(cmdBox);
            // Зверёк справа в строке: ждёт, пока вы печатаете, радуется, когда нашлось, и огорчается, когда нет
            cmdPet = new PetView(1.6, Ink);
            cmdPet.Context = "cmd";
            cmdPet.Root.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(cmdPet.Root, 2); top.Children.Add(cmdPet.Root);
            g.Children.Add(top);
            cmdList = new StackPanel { Margin = new Thickness(-8, 6, -8, 0) };
            Grid.SetRow(cmdList, 1);
            g.Children.Add(cmdList);
            cmdHost.Children.Add(g);
        }

        void IndexApps()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                var list = new List<KeyValuePair<string, string>>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Environment.SpecialFolder sf in new Environment.SpecialFolder[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
                {
                    var files = new List<string>();
                    WalkLnk(Environment.GetFolderPath(sf), files, 0);
                    foreach (string f in files)
                    {
                        string name = System.IO.Path.GetFileNameWithoutExtension(f);
                        if (NotApp(name) || !seen.Add(name)) continue;
                        list.Add(new KeyValuePair<string, string>(name, f));
                    }
                }
                Dispatcher.BeginInvoke(new Action(delegate { apps = list; }));
            });
        }

        // Ярлык в «Пуске» — не программа: удаление программы («Uninstall …», «Удалить …», «Деинсталлировать …» —
        // так их называют установщики) и «прочти меня». «удал» где угодно не годится: «Удалённый помощник» — программа
        static readonly System.Text.RegularExpressions.Regex NotAppRx = new System.Text.RegularExpressions.Regex(
            @"uninstall|readme|деинсталл|(^|\s)удал(ить|ение)(\s|$)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        public static bool NotApp(string name) { return NotAppRx.IsMatch(name ?? ""); }

        // Набранное — начало какого-нибудь слова названия: «а» находит «Microsoft Access», «paint» — «Paint 3D»,
        // но не любое название с буквой «а» в середине слова
        public static bool WordStart(string low, string ql)
        {
            for (int i = low.IndexOf(ql, StringComparison.Ordinal); i >= 0; i = low.IndexOf(ql, i + 1, StringComparison.Ordinal))
                if (i == 0 || !char.IsLetterOrDigit(low[i - 1])) return true;
            return false;
        }

        // Обход папок по одной: служебные ссылки-папки с запретом доступа пропускаются, а не обрывают весь поиск.
        static void WalkLnk(string dir, List<string> files, int depth)
        {
            if (depth > 6 || string.IsNullOrEmpty(dir)) return;
            try { files.AddRange(System.IO.Directory.GetFiles(dir, "*.lnk")); } catch { return; }
            string[] subs;
            try { subs = System.IO.Directory.GetDirectories(dir); } catch { return; }
            foreach (string s in subs)
            {
                try { if ((System.IO.File.GetAttributes(s) & System.IO.FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                WalkLnk(s, files, depth + 1);
            }
        }

        const string CmdHintDefault = "Программа, 2400 * 15%, 5 миль в км, таймер 10 мин…";
        TextBlock cmdHint, cmdGlyph;
        string cmdGlyphDefault;
        string replySteamId, replyName;   // строка ввода работает как поле ответа другу в Steam
        bool hoverBlock;                  // после клика по карточке остров не раскрывается, пока курсор с него не уйдёт

        // Ответ на сообщение Steam прямо на острове: та же строка ввода, Enter отправляет.
        void StartReply(string steamid, string name)
        {
            if (state == 4) SetState(0);
            replySteamId = steamid; replyName = name;
            // без «для»: имя по падежам не склонить («для Саша»). Длинное имя сокращается «…» в середине — по ширине
            // в шрифте острова, чтобы «Enter отправит» всегда было видно (на подсказку не наведёшь: она не ловит мышь)
            string who = (name ?? "").Trim();
            double room = CmdW - 40 - 36 - 38 - 2;   // поля строки, лупа, зверёк и отступ подсказки
            for (int max = Math.Max(6, who.Length); ; max--)
            {
                cmdHint.Text = who.Length > 0 ? "Ответ · " + Ui.MiddleEllipsis(who, max) + " — Enter отправит" : "Ответ — Enter отправит";
                var probe = new TextBlock { Text = cmdHint.Text, FontFamily = cmdHint.FontFamily, FontSize = cmdHint.FontSize, FontWeight = cmdHint.FontWeight };
                probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));   // сама подсказка может быть спрятана — меряем копию
                if (max <= 6 || Math.Ceiling(probe.DesiredSize.Width) <= room) break;
            }
            cmdGlyph.Text = ""; cmdGlyph.Foreground = accent;
            ToggleCommand();
        }

        // Та же строка ввода служит и для ответа Claude Code: по ключу «claude:…» находим, куда отправить текст.
        Dictionary<string, Action<string>> replySends = new Dictionary<string, Action<string>>();
        Dictionary<string, Action> replyCancels = new Dictionary<string, Action>();

        void StartReplyTo(string key, string name, Action<string> send, Action cancel)
        {
            replySends[key] = send; replyCancels[key] = cancel;
            StartReply(key, name);
        }

        // Строку ввода закрыли. Если ответ так и не отправили — сообщаем об отмене (чуть позже: отправка идёт первой).
        void ReplyClosed(string key)
        {
            if (!replyCancels.ContainsKey(key)) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                Action c;
                if (!replyCancels.TryGetValue(key, out c)) return;
                replyCancels.Remove(key); replySends.Remove(key);
                if (c != null) c();
            }), DispatcherPriority.Background);
        }

        void SendSteamReply(string steamid, string text)
        {
            Action<string> custom;
            if (replySends.TryGetValue(steamid, out custom))
            {
                replySends.Remove(steamid); replyCancels.Remove(steamid);
                custom(text);
                return;
            }
            string json = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(text);
            SteamBridge.Send("{\"cmd\":\"reply\",\"steamid\":\"" + steamid + "\",\"text\":" + json + "}");
        }

        void ToggleCommand()
        {
            if (state == 4) { SetState(0); return; }
            // Запоминаем окно, в котором вы работали, чтобы вернуть ему фокус после закрытия строки.
            prevFg = Native.GetForegroundWindow();
            if (prevFg == hwnd) prevFg = IntPtr.Zero;
            cmdBox.Text = "";
            cmdItems.Clear(); cmdTips.Clear();
            RenderCmd();
            SetState(4);
            SetNoActivate(false);
            Activate();
            cmdBox.Focus();
            Keyboard.Focus(cmdBox);
        }

        List<string> fileHits = new List<string>();
        string fileHitsFor;
        int fileReq;

        // «C:\Users\имя\Documents\Отчёты\file.docx» → «Documents\Отчёты»: только две последние папки
        static string ShortFolder(string path)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(path) ?? "";
                string[] parts = dir.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length <= 2) return dir;
                return parts[parts.Length - 2] + "\\" + parts[parts.Length - 1];
            }
            catch { return "Файл"; }
        }

        void AddCmd(string title, string sub, string glyph, string iconPath, Action run)
        {
            if (cmdItems.Count >= 6) return;
            cmdItems.Add(new CmdItem { Title = title, Sub = sub, Glyph = glyph, IconPath = iconPath, Run = run });
        }

        // Подсказки к строкам списка, где показано не всё (у найденного файла — полный путь); живут до следующего списка
        Dictionary<CmdItem, string> cmdTips = new Dictionary<CmdItem, string>();

        void CopyResult(string text)
        {
            try { Clipboard.SetText(text); } catch { }
            Toast("", "Скопировано: " + text, null, -1, accent);
        }

        void UpdateCmd()
        {
            string q = cmdBox.Text.Trim();
            cmdItems.Clear();
            cmdTips.Clear();
            if (choice != null)
            {
                // Режим выбора: варианты ответа на вопрос Claude Code
                if (cmdSel < 0) cmdSel = 0;
                FillChoice(q);
                if (cmdSel >= cmdItems.Count) cmdSel = cmdItems.Count - 1;
                RenderCmd();
                if (state == 4) SetTargets();
                return;
            }
            cmdSel = 0;
            if (replySteamId != null)
            {
                // Режим ответа: единственный пункт — отправить набранное
                if (q.Length > 0)
                {
                    string id = replySteamId, text = q;
                    AddCmd("Отправить: " + q, replyName, "", null, delegate { SendSteamReply(id, text); });
                }
                RenderCmd();
                if (state == 4) SetTargets();
                return;
            }
            // При диктовке набранное — это надиктованный текст, а не команда: слова-команды и Claude Code в нём не ищем,
            // и первым пунктом остаётся «Вставить в активное окно» (ниже)
            string pq = q.ToLowerInvariant();
            // «dnd» и «баг» короче четырёх букв — проверяем их до порога, иначе они не срабатывали бы никогда
            if (!dictating && pq == "dnd") { FillQuiet(); RenderCmd(); if (state == 4) SetTargets(); return; }
            if (!dictating && pq == "баг") AddCmd("Сообщить об ошибке", "сведения скопируются, откроется страница на GitHub", "", null, delegate { ReportBug(); });
            if (q.Length >= 4 && !dictating)
            {
                if (CmdRoute(pq, new string[] { "календ", "событи", "calend" }, new string[] { "календарь", "события", "событие", "calendar" }, FillCalendar)) return;
                if (CmdRoute(pq, new string[] { "наушн", "airpods", "аирпод", "эирпод" }, new string[] { "наушники", "airpods", "аирподс", "эирподс" }, FillEarbuds)) return;
                if (CmdRoute(pq, new string[] { "не бесп", "тихо", "тишин" }, new string[] { "не беспокоить", "тихо", "тишина" }, FillQuiet)) return;
                if (CmdRoute(pq, new string[] { "уведомл", "истори" }, new string[] { "уведомления", "история" }, FillHistory)) return;
                // выйти можно и отсюда: пока значок у часов держит core.txt, своего меню с «Выходом» нет
                if (QuitWord(pq)) AddCmd("Выйти из kapsula.txt", "остров закроется до следующего запуска", "", null, delegate { Quit(); });
                if (TaskListWord(pq)) { FillTaskList(); RenderCmd(); if (state == 4) SetTargets(); return; }   // «задачи» — на сегодня, с отметкой
                if (pq.StartsWith("ошибк") || pq.StartsWith("сообщить") || pq.StartsWith("баг")) AddCmd("Сообщить об ошибке", "сведения скопируются, откроется страница на GitHub", "", null, delegate { ReportBug(); });
                // Закреплённые в буфере фразы находятся по любому слову из них и вставляются одним нажатием
                foreach (ClipItem ci in clips)
                {
                    if (!ci.Pinned || ci.Image != null || string.IsNullOrEmpty(ci.Text) || ci.Text.ToLowerInvariant().IndexOf(pq, StringComparison.Ordinal) < 0) continue;
                    ClipItem pin = ci;
                    string one = pin.Text.Replace("\r", " ").Replace("\n", " ").Trim();
                    AddCmd("Вставить: " + one, "закреплено в буфере", "", null, delegate { PasteText(pin.Text); });
                    if (cmdItems.Count >= 3) break;
                }
                FillAgentCmd(q, pq);
                FillTaskCmd(q, pq);    // «задача в пятницу отчёт» — видно, на какой день ляжет
                FillFocusCmd(q, pq);
                FillAwakeCmd(q);       // «не засыпать», «кофе 30 мин»
                foreach (string askWord in new string[] { "спроси ", "спросить ", "ask " })
                    if (pq.StartsWith(askWord) && q.Length > askWord.Length + 1)
                    {
                        string ask = q.Substring(askWord.Length).Trim();
                        AddCmd("Спросить: " + ask, Ai.Duck ? "вопрос вставится в Duck.ai, останется нажать Enter" : "ответит " + Ai.ProviderName + " во вкладке «Чат»", ((char)0xE8BD).ToString(), null, delegate { AskInChat(ask); });
                        break;
                    }
                if (pq.StartsWith("помод") || pq.StartsWith("pomod"))
                {
                    if (pomoPhase != 0) AddCmd("Остановить помодоро", "кругов сделано: " + pomoRounds, "", null, delegate { PomodoroStop(); });
                    else AddCmd("Помодоро: 25 минут работы, 5 отдыха", "отсчёт в капсуле", "", null, delegate { PomodoroStart(); });
                }
                FillChronoCmd(pq);     // «секундомер» — запустить, круг, стоп, сброс (Chrono.cs)
            }
            if (q.Length > 0 && ClaudeBridge.Enabled && !dictating)
            {
                // «стоп claude» — остановить Claude Code, не переключаясь в его окно
                string ql = q.ToLowerInvariant();
                bool named = ql.Contains("claude") || ql.Contains("клод");
                if (named && (ql.Contains("стоп") || ql.Contains("stop") || ql.Contains("останов")))
                    AddCmd("Остановить Claude Code", ClaudeBridge.Busy ? "все работающие сессии, перед следующим действием" : "Сейчас он, похоже, ничего не делает", ClaudeGlyph, null, delegate { ClaudeStop(null, null); });
                else if (ql == "claude" || ql == "клод" || ql == "claude code") { FillClaudeSessions(); RenderCmd(); if (state == 4) SetTargets(); return; }
            }
            if (q.Length > 0)
            {
                string r; TimeSpan ts;
                if (dictating)
                {
                    // Режим диктовки: первым пунктом — вставить надиктованное туда, где вы печатали.
                    string spoken = q;
                    AddCmd("Вставить в активное окно", "Enter", "", null, delegate { PasteText(spoken); });
                    AddCmd("Только скопировать", "Буфер", "", null, delegate { CopyResult(spoken); });
                }
                // Надиктованное или набранное после слова «заметка» можно одним нажатием дописать в заметку
                string noteText = dictating ? q : NoteCommandText(q);
                // что именно запишется — в самой строке, целиком (длинное — второй строкой), а не обрезком в подписи
                if (noteText.Length > 0) { string nt = noteText; AddCmd(dictating ? "Сохранить в заметку" : "В заметку: " + nt, dictating ? "допишется в конец" : "Enter — сохранить", "", null, delegate { AppendNote(nt); }); }
                // для глаз — «= 18 000», «= −5» (тысячи через пробел, настоящий минус); копируется число как есть: 18000, -5
                if (Calc.TryCalc(q, out r)) { string v = r; AddCmd("= " + Calc.Grouped(v).Replace('-', '−'), "Enter — скопировать", "", null, delegate { CopyResult(v); }); }
                if (Calc.TryConvert(q, out r)) { string v = r; AddCmd(v, "Enter — скопировать", "", null, delegate { CopyResult(v); }); }
                // словами и в нужном падеже: «на 1 минуту», «на 21 минуту», «на 2 часа»; идёт таймер — AddTimerSpan его продлит, так и пишем
                if (Calc.TryTimer(q, out ts)) { TimeSpan t = ts; AddCmd((timerEnd > DateTime.Now ? "Добавить к таймеру " : "Запустить таймер на ") + SpanWords(t), "Таймер", "", null, delegate { AddTimerSpan(t); }); }
                // «напомни через 15 минут позвонить», «напомни завтра в 9 врач» — напоминание, как в поле под таймером на «Заметке»
                DateTime remAt; string remText; bool remDaily;
                if (q.StartsWith("напомни", StringComparison.OrdinalIgnoreCase) && Calc.TryReminder(q, DateTime.Now, out remAt, out remText, out remDaily))
                {
                    string phrase = q;
                    AddCmd("Напомнить: " + remText, RemindWhen(remAt, remDaily) + " · Enter — добавить", ((char)0xEA8F).ToString(), null, delegate
                    {
                        // «через 15 минут» — от нажатия Enter, а не от набора: время в надписи считаем заново
                        DateTime at; string tx; bool daily;
                        if (!Calc.TryReminder(phrase, DateTime.Now, out at, out tx, out daily)) return;
                        AddReminderPhrase(phrase);
                        Toast(((char)0xEA8F).ToString(), "Напомню " + RemindWhen(at, daily), null, -1, null);
                    });
                }

                string ql = q.ToLowerInvariant();
                // Набранное — начало названия программы или игры Steam («блок» → «Блокнот»): команды системы встают после них,
                // иначе Enter вместо запуска программы блокировал бы компьютер или включал запись экрана
                bool appFirst = false;
                if (ql.Length >= 2)
                {
                    foreach (var ap in apps) if (ap.Key.ToLowerInvariant().StartsWith(ql)) { appFirst = true; break; }
                    if (!appFirst && Steam.Enabled) foreach (SteamGame sgm in steamGames) if (sgm.Name.ToLowerInvariant().StartsWith(ql)) { appFirst = true; break; }
                }
                // В списках — слова целиком: команду даёт их начало или само слово, а не любое слово с тем же началом
                Action sysCmds = delegate
                {
                    // команды — из общей таблицы Lib.IslandCmds (её же показывает библиотека программ), в том же порядке
                    foreach (IslandCmd c in Lib.IslandCmds)
                    {
                        if (c.Id == "dictate" && dictating || !HasKey(ql, c.Keys)) continue;
                        string id = c.Id;
                        AddCmd(IslandCmdTitle(c), IslandCmdSub(c), c.Glyph, null, delegate { RunIslandCmd(id); });
                    }
                    if (HasKey(ql, "программы", "библиотека", "библиотека программ")) AddCmd("Библиотека программ", "все программы и поиск", ((char)0xE71D).ToString(), null, delegate { OpenLibrary(""); });
                };
                if (ql.Length >= 2 && !appFirst) sysCmds();

                // Игры Steam: набрали название — запустили
                if (ql.Length >= 2 && Steam.Enabled)
                {
                    int games = 0;
                    for (int pass = 0; pass < 2 && games < 3; pass++)
                        foreach (SteamGame sg in steamGames)
                        {
                            if (games >= 3) break;
                            string low = sg.Name.ToLowerInvariant();
                            bool starts = low.StartsWith(ql);
                            if (pass == 0 ? !starts : (starts || !(ql.Length >= 3 ? low.Contains(ql) : WordStart(low, ql)))) continue;
                            string id = sg.Id;
                            AddCmd(sg.Name, sg.Ready ? "Игра Steam" : "Игра Steam · скачивается", "", null, delegate { Steam.Launch(id); });
                            games++;
                        }
                }

                // сначала названия, которые с набранного начинаются, потом — где с него начинается другое слово;
                // с трёх букв — и середина слова («note» → «OneNote»). Одна-две буквы посреди слова — случайные совпадения
                int found = 0;
                for (int pass = 0; pass < 2 && found < 4; pass++)
                    foreach (var a in apps)
                    {
                        if (found >= 4) break;
                        string low = a.Key.ToLowerInvariant();
                        bool starts = low.StartsWith(ql);
                        if (pass == 0 ? !starts : (starts || !(ql.Length >= 3 ? low.Contains(ql) : WordStart(low, ql)))) continue;
                        string path = a.Value;
                        AddCmd(a.Key, "Программа", null, path, delegate { try { System.Diagnostics.Process.Start(path); } catch { } });
                        found++;
                    }
                if (appFirst) sysCmds();   // программа или игра с таким началом названия — уже выше

                // Файлы по имени: ищем в фоне через индекс Windows, а когда ответ пришёл — перерисовываем список.
                if (ql.Length >= 3 && !dictating)
                {
                    if (fileHitsFor == q)
                    {
                        int files = 0;
                        foreach (string f in fileHits)
                        {
                            if (files >= 3 || cmdItems.Count >= 5) break;
                            string path = f;
                            // длинное имя — сокращаем посередине, чтобы расширение осталось; папка справа — коротко, полный путь — в подсказке
                            int at = cmdItems.Count;
                            AddCmd(Ui.MiddleEllipsis(System.IO.Path.GetFileName(path), 80), Ui.MiddleEllipsis(ShortFolder(path), 28), null, path, delegate { try { System.Diagnostics.Process.Start(path); } catch { } });
                            if (cmdItems.Count > at) cmdTips[cmdItems[at]] = path;
                            files++;
                        }
                    }
                    else
                    {
                        int req = ++fileReq;
                        string asked = q;
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            List<string> hits = FileSearch.Find(asked, 6);
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (req != fileReq || state != 4 || cmdBox.Text.Trim() != asked) return;
                                fileHitsFor = asked; fileHits = hits;
                                if (hits.Count > 0) { int keep = cmdSel; UpdateCmd(); cmdSel = Math.Min(keep, Math.Max(0, cmdItems.Count - 1)); RenderCmd(); }
                            }));
                        });
                    }
                }

                string query = q;
                AddCmd("Искать в интернете: " + q, "Браузер", "", null, delegate { try { System.Diagnostics.Process.Start("https://www.google.com/search?q=" + Uri.EscapeDataString(query)); } catch { } });
            }
            RenderCmd();
            if (state == 4) SetTargets();
        }

        // Слово команды: набрано его начало («забл» → «заблокировать»), само слово или слово и текст после пробела
        // («запись экрана сейчас»). Другое слово с тем же началом («блокнот», «светлана», «записки») командой не считается.
        static bool HasKey(string q, params string[] keys)
        {
            foreach (string k in keys) if (k.StartsWith(q) || q == k || q.StartsWith(k + " ")) return true;
            return false;
        }

        // Команда со своим списком (календарь, наушники, «Не беспокоить», история). Набрано её слово целиком или его начало —
        // показываем только этот список. Запрос длиннее («наушники jbl», «история болезни») — её пункты идут первыми,
        // но не больше трёх, а программы, файлы и поиск в интернете остаются.
        bool CmdRoute(string pq, string[] stems, string[] words, Action fill)
        {
            bool stem = false, whole = false;
            foreach (string s in stems) if (pq.StartsWith(s)) stem = true;
            if (!stem) return false;
            foreach (string w in words) if (w.StartsWith(pq)) whole = true;
            int before = cmdItems.Count;
            fill();
            if (!whole)
            {
                if (cmdItems.Count > before + 3) cmdItems.RemoveRange(before + 3, cmdItems.Count - before - 3);
                return false;
            }
            RenderCmd();
            if (state == 4) SetTargets();
            return true;
        }

        void RunCmd(int i)
        {
            if (i < 0 || i >= cmdItems.Count) return;
            Action run = cmdItems[i].Run;
            if (cmdItems[i].Stay)
            {
                // Отметка в списке: строка остаётся открытой, список перерисовывается
                if (run != null) run();
                int keep = cmdSel;
                UpdateCmd();
                cmdSel = Math.Min(keep, cmdItems.Count - 1);
                RenderCmd();
                return;
            }
            SetState(0);
            if (run != null) run();
        }

        PetView cmdPet;

        void RenderCmd()
        {
            if (cmdPet != null)
            {
                bool typed = cmdBox != null && cmdBox.Text.Trim().Length > 0;
                cmdPet.Mood(choice != null ? "ask" : !typed ? "idle" : cmdItems.Count > 0 ? "happy" : "think");
            }
            cmdList.Children.Clear();
            for (int i = 0; i < cmdItems.Count; i++)
            {
                int idx = i;
                CmdItem it = cmdItems[i];
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ImageSource icon = it.IconPath != null ? Shell.IconFor(it.IconPath) : null;
                if (icon != null)
                {
                    var img = new Image { Source = icon, Width = 22, Height = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    row.Children.Add(img);
                }
                else row.Children.Add(new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Background = i == cmdSel ? new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)) : (Brush)Tile.Badge, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = it.Glyph ?? "", FontFamily = Icons, FontSize = 14, Foreground = i == cmdSel ? Brushes.White : (Brush)Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
                // Название — до двух строк (сам вопрос Claude Code в списке вариантов — до четырёх), а не «Задача: подготовит…»
                // шрифт задан сразу: строку меряют до того, как она попадёт в список (а там он унаследовался бы от острова)
                var title = new TextBlock { Text = it.Title, FontFamily = FontFamily, Foreground = i == cmdSel ? Brushes.White : (Brush)Fg, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 1) };
                Ui.Lines(title, choice != null && i == 0 ? 4 : 2);
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                texts.Children.Add(title);
                Grid.SetColumn(texts, 1); row.Children.Add(texts);
                // Короткая пометка («Программа», «Ctrl+Alt+D») — справа, не шире 200 точек. Длинное пояснение (пояснение к варианту,
                // «вопрос вставится в Duck.ai…», день задачи) — тусклой второй строкой под названием: справа оно отнимало место у названия.
                var sub = new TextBlock { Text = it.Sub ?? "", FontFamily = FontFamily, Foreground = i == cmdSel ? new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF)) : (Brush)Faint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
                bool below = sub.Text.Length > 0 && (choice != null || NaturalWidth(sub) - 14 > 200);
                double side = 0;
                if (below)
                {
                    sub.Margin = new Thickness(0, 1, 10, 1);
                    Ui.Lines(sub, 2);
                    texts.Children.Add(sub);
                }
                else if (sub.Text.Length > 0)
                {
                    sub.MaxWidth = 200; sub.TextTrimming = TextTrimming.CharacterEllipsis;
                    Grid.SetColumn(sub, 2); row.Children.Add(sub);
                    side = NaturalWidth(sub);
                }
                // что не влезло и так — целиком в подсказке (у найденного файла — полный путь)
                double textW = CmdW - 40 + 16 - 46 - side;   // строка списка шире поля на 8 с каждой стороны
                string tip;
                if (!cmdTips.TryGetValue(it, out tip) && (TextCut(title, textW) || below && TextCut(sub, textW)))
                    tip = TipText(it.Title + (sub.Text.Length > 0 ? "\n" + sub.Text : ""));
                var b = new Border { MinHeight = 40, Padding = new Thickness(0, 4, 0, 4), CornerRadius = Ui.Row, Margin = new Thickness(0, 0, 0, 4), Background = i == cmdSel ? (Brush)Tile.Accent : Brushes.Transparent, Child = row, Cursor = Cursors.Hand, ToolTip = tip };
                row.ColumnDefinitions[0].Width = new GridLength(46);
                b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; RunCmd(idx); };
                cmdList.Children.Add(b);
            }
        }

        double MiniW() { if (LyricsStage()) return StageW; return lyrics != null || lyricsPending ? MW + 212 : MW; }
        bool lyricsPending;   // трек сменился, текст нового ещё ищем — место под текст держим, чтобы плеер не прыгал
        int lyricsHoldSeq;

        static bool SameLyrics(List<LyricLine> a, List<LyricLine> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i].Text != b[i].Text || Math.Abs(a[i].T - b[i].T) > 0.05) return false;
            return true;
        }

        static void FadeTo(UIElement e, double to, int ms, EventHandler done)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (done != null) a.Completed += done;
            e.BeginAnimation(UIElement.OpacityProperty, a);
        }

        // Смена трека: старый текст плавно гаснет, а место под него остаётся до ответа поиска (не дольше 5 с)
        void HoldLyrics()
        {
            if (!LyricsOn()) { SetLyrics(null); return; }
            if (lyrics == null && !lyricsPending) return;   // текста и так не было — держать нечего
            bool already = lyricsPending;   // название ещё уточняется (сначала трек, потом исполнитель) — продолжаем ждать
            lyricsPending = true;
            int seq = ++lyricsHoldSeq;
            if (!already)
            {
                lyrics = null;
                if (currentLyric != "") { currentLyric = ""; if (state == 0 && PillMode == 2) RenderCompact(); }
                EventHandler clear = delegate { if (seq == lyricsHoldSeq && lyricsPending) { miniLyrics.SetLines(null); homeLyrics.SetLines(null); if (stageLyrics != null) stageLyrics.SetLines(null); } };
                FadeTo(miniLyrics.Root, 0, 160, clear);
                FadeTo(homeLyrics.Root, 0, 160, null);
                if (stageLyrics != null) FadeTo(stageLyrics.Root, 0, 160, null);
            }
            var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            tm.Tick += delegate { tm.Stop(); if (seq == lyricsHoldSeq && lyricsPending) SetLyrics(null); };
            tm.Start();
            HubShareLyrics();   // прежний текст другим приложениям больше не показываем (CoreHub.cs)
        }

        static bool LyricsOn() { return Store.Get("lyrics") != "off"; }

        void SetLyrics(List<LyricLine> list)
        {
            bool wasPending = lyricsPending;
            lyricsPending = false; lyricsHoldSeq++;
            if (list != null && lyrics != null && SameLyrics(list, lyrics)) return;   // тот же текст (уточнилась длительность) — не перестраиваем
            lyrics = list;
            if (list == null && currentLyric != "") { currentLyric = ""; if (state == 0 && PillMode == 2) RenderCompact(); }
            miniLyrics.SetLines(list);
            homeLyrics.SetLines(list);
            stageLyrics.SetLines(list);
            miniLyrics.Root.Visibility = list != null ? Visibility.Visible : Visibility.Collapsed;
            homeLyrics.Root.Visibility = list != null && homeLyricsShown ? Visibility.Visible : Visibility.Collapsed;
            FitHomeTitle();   // название поднялось над строками песни или опустилось — под кнопкой плеера оно не должно оказаться
            miniLyrics.Root.BeginAnimation(UIElement.OpacityProperty, null); homeLyrics.Root.BeginAnimation(UIElement.OpacityProperty, null); stageLyrics.Root.BeginAnimation(UIElement.OpacityProperty, null);
            miniLyrics.Root.Opacity = homeLyrics.Root.Opacity = stageLyrics.Root.Opacity = list != null ? 0 : 1;
            double w = MiniW();
            bool resized = Math.Abs(miniHost.Width - w) > 0.5;
            ApplyMiniMode(false);   // «только текст песни»: показать крупные строки или вернуть обычный мини-плеер
            miniHost.Width = w;
            if (list != null)
            {
                // Сначала раскладываем строки и ставим ленту на текущую строку, и только потом проявляем —
                // иначе первый кадр показывал начало песни, а через такт лента прыгала на нужное место
                try { miniLyrics.Root.UpdateLayout(); homeLyrics.Root.UpdateLayout(); stageLyrics.Root.UpdateLayout(); } catch { }
                UpdateLyrics();
                FadeTo(miniLyrics.Root, 1, 320, null); FadeTo(homeLyrics.Root, 1, 320, null); FadeTo(stageLyrics.Root, 1, 320, null);
            }
            if (state == 1 && (resized || !wasPending)) SetTargets();
            HubShareLyrics();   // текст нашёлся, пропал или тексты выключили — другие приложения узнают сразу (CoreHub.cs)
        }

        void FetchLyrics(string key, string title, string artist, double dur)
        {
            int req = ++lyricsReq;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<LyricLine> l = Lyrics.Fetch(title, artist, dur);
                // Применяем только ответ на самый свежий запрос — старый мог искать с неверной длительностью.
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (req != lyricsReq || key != lyricsKey || !media.Has) return;
                    LyricsArrived(l);
                }));
            });
        }

        void LyricsArrived(List<LyricLine> l)
        {
                    if (l == null && lyrics != null) return;   // повторный поиск не нашёл, а текст уже есть — оставляем
                    if (l == null && lyricsPending)
                    {
                        // Не нашли — возможно, плеер ещё отдаёт длительность прошлого трека и поиск повторится.
                        // Сужаемся, только если за 2,5 с так ничего и не нашлось.
                        int s = lyricsHoldSeq;
                        ClaudeAfter(2500, delegate { if (s == lyricsHoldSeq && lyricsPending) SetLyrics(null); });
                        return;
                    }
                    SetLyrics(l);
        }

        void UpdateLyrics()
        {
            if (lyrics == null) return;
            // Начинаем движение чуть раньше, чтобы строка доехала к моменту, когда её поют.
            double pos = media.Now() + 0.3 + LyricOffset;
            int idx = -1;
            for (int i = 0; i < lyrics.Count; i++) { if (lyrics[i].T <= pos) idx = i; else break; }
            string line = idx >= 0 && idx < lyrics.Count ? lyrics[idx].Text : "";
            if (line != currentLyric)
            {
                currentLyric = line;
                if (state == 0 && PillMode == 2 && !toastOn) { RenderCompact(); SetTargets(); }   // капсула «С текстом» показывает новую строку — и растёт под неё
            }
            miniLyrics.Tick(idx);
            homeLyrics.Tick(idx);
            if (stageLyrics != null) stageLyrics.Tick(idx);
        }

        void SetClock(TextBlock tb)
        {
            tb.Inlines.Clear();
            tb.Inlines.Add(new System.Windows.Documents.Run(DateTime.Now.ToString(ShowSeconds ? "HH:mm:ss" : "HH:mm")));
            if (weather != null && weather.Error == null)
            {
                tb.Inlines.Add(new System.Windows.Documents.Run("   " + Weather.Symbol(weather.Code) + " ") { FontFamily = Symbols, Foreground = Amber });
                tb.Inlines.Add(new System.Windows.Documents.Run(Weather.Temp(weather.Temp)));
            }
        }

        void UpdateAccent(Color c)
        {
            rawAccent = c;
            // На светлом острове подсветку затемняем, иначе она теряется на белом.
            if (IsLight(Ink.Color)) c = Mix(c, Colors.Black, 0.42);
            accent.Color = c;
            glowTop.Color = Color.FromArgb(0, c.R, c.G, c.B);
            glowBottom.Color = Color.FromArgb(0x66, c.R, c.G, c.B);
            coverGlowA.Color = Color.FromArgb(0x70, c.R, c.G, c.B);
            coverGlowB.Color = Color.FromArgb(0, c.R, c.G, c.B);
            if (playerTint != null) playerTint.Color = Color.FromArgb(0xB0, c.R, c.G, c.B);
        }

        // ---- вид плеера на «Главной»: 0 — компактный, 1 — крупная обложка по центру, 2 — в цвет обложки
        GradientStop playerTint, playerTintEnd;
        LinearGradientBrush playerTintBrush;
        Grid homeTop;
        StackPanel homeNames;
        Marquee titleRun, artistRun;   // название и исполнитель на «Главной»: не влезли — бегущей строкой, а не «Очень длинное назв…»

        Rectangle mirrorImg;
        Border mirrorShade;

        void ApplyPlayerStyle()
        {
            if (homePlayerCard == null || homeTop == null) return;
            bool mirror = PlayerStyle == 3;
            bool centered = PlayerStyle == 1 || mirror, tinted = PlayerStyle == 2;
            if (mirrorImg != null)
            {
                bool show = mirror && coverBrush != null;
                mirrorImg.Fill = coverBrush;
                mirrorImg.Visibility = mirrorShade.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            }
            if (playerTintBrush == null)
            {
                playerTint = new GradientStop(Color.FromArgb(0xB0, accent.Color.R, accent.Color.G, accent.Color.B), 0);
                playerTintEnd = new GradientStop(Card.Color, 1);
                playerTintBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1.1) };
                playerTintBrush.GradientStops.Add(playerTint); playerTintBrush.GradientStops.Add(playerTintEnd);
            }
            playerTintEnd.Color = Card.Color;
            homePlayerCard.Background = tinted ? (Brush)playerTintBrush : Card;
            coverGlow.Opacity = tinted || mirror ? 0 : 1;   // в залитом плеере и в «зеркале» отдельное свечение лишнее
            // На цветном фоне серые подписи теряются — делаем их светлее
            Brush soft = tinted ? (Brush)new SolidColorBrush(Color.FromArgb(0xD0, Fg.Color.R, Fg.Color.G, Fg.Color.B)) : Dim;
            mArtist.Foreground = soft; mPos.Foreground = soft; mDur.Foreground = soft;

            // Крупная обложка: она по центру, название и исполнитель под ней. Обычный вид — ряд по содержимому, но не ниже
            // обложки (84): название, исполнитель и две строки песни крупным шрифтом («Рукописный») выше 84 — им не срезает
            // ни верх названия, ни низ песни; полоса прогресса под ними ужимается в оставшееся место
            playerBody.RowDefinitions[0].Height = centered ? new GridLength(110) : GridLength.Auto;
            mCover.Width = mCover.Height = centered ? 66 : 84;
            mCover.HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            mCover.VerticalAlignment = centered ? VerticalAlignment.Top : VerticalAlignment.Center;
            Grid.SetColumnSpan(mCover, centered ? 3 : 1);
            Grid.SetColumn(homeNames, centered ? 0 : 2);
            Grid.SetColumnSpan(homeNames, centered ? 3 : 1);
            homeNames.VerticalAlignment = centered ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            // всегда во всю ширину: бегущей строке нужна ширина места, а «по центру» сжало бы её в ноль и название пропало бы
            homeNames.HorizontalAlignment = HorizontalAlignment.Stretch;
            mTitle.FontSize = centered ? 14.5 : 16;
            artistRun.Root.Margin = new Thickness(0, centered ? 1 : 3, 0, 0);
            homeLyricsShown = !centered;
            homeLyrics.Root.Visibility = homeLyricsShown && lyrics != null ? Visibility.Visible : Visibility.Collapsed;
            coverGlow.HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            coverGlow.Margin = centered ? new Thickness(0, -52, 0, 0) : new Thickness(-43, -43, 0, 0);
            CenterHomeNames();
            FitHomeTitle();
        }
        bool homeLyricsShown = true;

        // В стилях с крупной обложкой короткие название и исполнитель стоят по центру. Бегущая строка держит текст
        // на холсте, где выравнивание текста не действует, — сдвигаем сам текст. Длинный стоит у левого края и едет.
        void CenterHomeNames()
        {
            if (titleRun == null) return;
            bool centered = PlayerStyle == 1 || PlayerStyle == 3;
            foreach (Marquee m in new Marquee[] { titleRun, artistRun })
                Canvas.SetLeft(m.Text, centered ? Math.Max(0, Math.Floor((m.Root.ActualWidth - m.Text.ActualWidth) / 2)) : 0);
        }

        // Кнопка выбора плеера лежит поверх правого верхнего угла карточки. Когда под названием строки песни, оно
        // поднято к самому верху — тогда бегущая строка кончается левее кнопки, а не уходит под неё.
        void FitHomeTitle()
        {
            if (titleRun == null || srcBtn == null || homeLyrics == null) return;
            bool centered = PlayerStyle == 1 || PlayerStyle == 3;
            bool under = !centered && srcBtn.Visibility == Visibility.Visible && homeLyrics.Root.Visibility == Visibility.Visible;
            double right = under ? srcBtn.ActualWidth : 0;
            if (titleRun.Root.Margin.Right != right) titleRun.Root.Margin = new Thickness(0, 0, right, 0);
        }

        void BuildCompact()
        {
            var left = cLeftPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Ear + 12, 0, 0, 0) };
            micDot = new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Tokens.Palette.Orange), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, ToolTip = "Микрофон используется" };
            cCover = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(6), Background = Glass.Fill, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            cGlyph = new TextBlock { FontFamily = Icons, FontSize = 14, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            left.Children.Add(micDot);
            camDot = new Ellipse { Width = 7, Height = 7, Fill = ClaudeGreen, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Margin = new Thickness(4, 0, 0, 0), ToolTip = "Камера включена" };
            left.Children.Add(camDot);
            left.Children.Add(BuildAwakeDot());   // «Не засыпать» включено — чашка с паром
            claudeDot = BuildClaudePet();
            // Свой стикер вместо зверька (картинка из настроек); пока Claude Code чем-то занят, показывается зверёк — он это обозначает
            stickerImg = new Image { Height = 26, MaxWidth = 44, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 6, 0), Visibility = Visibility.Collapsed };
            RenderOptions.SetBitmapScalingMode(stickerImg, BitmapScalingMode.HighQuality);
            LoadSticker();
            left.Children.Add(claudeDot);
            left.Children.Add(stickerImg);
            unreadText = new TextBlock { Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            unreadBadge = new Border { MinWidth = 16, Height = 16, CornerRadius = new CornerRadius(8), Padding = new Thickness(4, 0, 4, 1), Background = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0), Visibility = Visibility.Collapsed, Child = unreadText };
            left.Children.Add(unreadBadge);
            cDlIcon =new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(5), Background = Glass.Fill, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            left.Children.Add(cDlIcon);
            // Название скачиваемой игры: до 150 точек; длиннее («S.T.A.L.K.E.R. 2: Heart of Chornobyl») — бегущей строкой, загрузка-то долгая
            cDlName = new TextBlock { Foreground = Fg, FontSize = 13, FontWeight = FontWeights.SemiBold };
            cDlMarq = new Marquee(cDlName);
            cDlMarq.Root.VerticalAlignment = VerticalAlignment.Center;
            cDlMarq.Root.Margin = new Thickness(8, 0, 0, 0);
            cDlMarq.Root.Visibility = Visibility.Collapsed;
            left.Children.Add(cDlMarq.Root);
            left.Children.Add(cCover);
            left.Children.Add(cGlyph);
            compactHost.Children.Add(left);
            compactHost.Background = Brushes.Transparent;
            compactHost.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (state == 0 && Recorder.Active && !recBusy) { e.Handled = true; ToggleRecord(false); }
            };

            cText = new TextBlock { Foreground = Fg, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            compactHost.Children.Add(cText);
            // Название, которое не влезает между значками (трек, встреча, звонок), — бегущей строкой на месте подписи
            cMarqText = new TextBlock { Foreground = Fg, FontSize = 13, FontWeight = FontWeights.SemiBold };
            cMarq = new Marquee(cMarqText);
            cMarq.Root.HorizontalAlignment = HorizontalAlignment.Center;
            cMarq.Root.VerticalAlignment = VerticalAlignment.Center;
            cMarq.Root.Visibility = Visibility.Collapsed;
            compactHost.Children.Add(cMarq.Root);
            cBar = new Bar(130, 5, Fg, 12);
            cBar.Root.HorizontalAlignment = HorizontalAlignment.Center;
            cBar.Root.Visibility = Visibility.Collapsed;
            compactHost.Children.Add(cBar.Root);
            // Дорожка «курьера»: пока Steam качает игру, зверёк носит коробки по полосе загрузки
            dlLane = new Canvas { Width = 130, Height = CH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            BuildCourier();
            compactHost.Children.Add(dlLane);

            var right = cRightPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Ear + 13, 0) };
            cRight = new TextBlock { Foreground = Dim, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            right.Children.Add(cRight);
            eq = new StackPanel { Orientation = Orientation.Horizontal, Height = 14, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            for (int i = 0; i < 4; i++)
                eq.Children.Add(new Rectangle { Width = 2.5, Height = 14, RadiusX = 1.25, RadiusY = 1.25, Fill = accent, Margin = new Thickness(1.25, 0, 1.25, 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 0.25) });
            // капсулу спрятали под панелью или карточкой, окно показали — полоски сразу встают или снова качаются
            eq.IsVisibleChanged += delegate { if (!compactRendering) SyncEq(); };
            right.Children.Add(eq);
            compactHost.Children.Add(right);
        }

        void BuildExpanded()
        {
            var g = new Grid { Margin = new Thickness(18, 12, 18, 16) };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            gapRow = new RowDefinition { Height = new GridLength(12) };
            g.RowDefinitions.Add(gapRow);
            pageRow = new RowDefinition { Height = new GridLength(PageH) };
            g.RowDefinitions.Add(pageRow);
            // Строка разделов открытой группы — под значками
            subRow = new StackPanel { Orientation = Orientation.Horizontal };
            subTrack = new Border { CornerRadius = new CornerRadius(15), Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 9, 0, 0), Child = subRow, Visibility = Visibility.Collapsed };
            Grid.SetRow(subTrack, 1);
            g.Children.Add(subTrack);

            var tabRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            string[] names = { "Главная", "Буфер", "Полка", "Текст", "Чат", "Заметка", "Погода", "Система", "Claude Code", "Сегодня", "Уведомления", "Зверёк" };
            // Вкладки — значки; подпись видна только у активной.
            string[] glyphs = { "", "", "", "", "", "", "", "", ClaudeGlyph, ((char)0xE787).ToString(), ((char)0xEA8F).ToString(), ((char)0xE76E).ToString() };
            tabs = new Border[names.Length];
            tabLabels = new TextBlock[names.Length];
            tabGlyphs = new TextBlock[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var gl = new TextBlock { Text = glyphs[i], FontFamily = Icons, FontSize = 14, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center };
                var tb = new TextBlock { Text = names[i], FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 1), Visibility = Visibility.Collapsed };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(gl); row.Children.Add(tb);
                var b = new Border { Child = row, Padding = new Thickness(12, 0, 12, 0), Height = 30, CornerRadius = new CornerRadius(15), Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(2, 0, 2, 0), ToolTip = names[i] };
                b.MouseLeftButtonDown += delegate { ShowPage(TabTarget(idx)); };
                tabs[i] = b; tabLabels[i] = tb; tabGlyphs[i] = gl;
                if (i == PClip)
                {
                    // сколько файлов лежит на полке — кружок рядом со значком
                    shelfBadgeText = new TextBlock { FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    shelfBadge = new Border { MinWidth = 16, Height = 16, CornerRadius = new CornerRadius(8), Padding = new Thickness(4, 0, 4, 1), Background = Tile.Accent, Margin = new Thickness(5, 0, -4, 0), VerticalAlignment = VerticalAlignment.Center, Child = shelfBadgeText, Visibility = Visibility.Collapsed };
                    row.Children.Add(shelfBadge);
                }
            }
            // В строке вкладки идут по группам; у закрытой группы виден один значок
            foreach (int i in TabOrder) tabRow.Children.Add(tabs[i]);
            tabs[PClip].ToolTip = "Буфер, полка и текст";
            tabs[PChat].ToolTip = "Чат и Claude Code";
            tabs[PWeather].ToolTip = "Погода и система";
            tabs[PToday].ToolTip = "Сегодня, заметки и уведомления";
            tabs[PPet].ToolTip = "Уголок зверька";
            {
                // у зверька в строке вкладок — своя пиксельная лапка; цвет она берёт у значка, как остальные вкладки
                TextBlock pg = tabGlyphs[PPet];
                pg.Text = "";
                var paw = Ui.Paw(1.75, null);
                paw.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding("Foreground") { Source = pg });
                ((StackPanel)tabs[PPet].Child).Children.Insert(0, paw);
            }
            // Подсветка активной вкладки — отдельная плашка под значками: она скользит между ними, а не перескакивает.
            // плашка выбранной вкладки — плотное стекло с бликом, как у плавающей строки вкладок в iOS
            tabGlow = new Border { Height = 30, CornerRadius = new CornerRadius(15), Background = Glass.Strong, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RenderTransform = tabGlowX, IsHitTestVisible = false };
            tabHost = new Grid { HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent };
            tabRow.HorizontalAlignment = HorizontalAlignment.Left;
            // Значки вкладок лежат в общей дорожке, подсветка активной ездит внутри неё
            tabHost.Children.Add(new Border { CornerRadius = new CornerRadius(18), Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), Margin = new Thickness(-3, -3, -3, -3), IsHitTestVisible = false });   // строка вкладок — стеклянная капсула
            tabHost.Children.Add(tabGlow); tabHost.Children.Add(tabRow);
            // Колёсико мыши над вкладками листает их
            tabHost.MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; StepPage(e.Delta < 0 ? 1 : -1); };
            g.Children.Add(tabHost);
            // Заряд подключённых Bluetooth-наушников — справа в строке вкладок
            // Без плашки, в одном стиле со значками вкладок и шестерёнкой: картинка наушников и процент.
            budsChipText = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 1) };
            var budsRow = new StackPanel { Orientation = Orientation.Horizontal };
            // свой значок полноразмерных наушников анфас — вместо фото и общего значка
            budsChipIcon = HeadphonesIcon(Dim, 18);
            budsRow.Children.Add(budsChipIcon);
            budsRow.Children.Add(budsChipText);
            budsChip = new Border { Height = 30, Margin = new Thickness(6, 0, 0, 0), Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Child = budsRow, Visibility = Visibility.Collapsed };
            // Слева в строке вкладок: кнопка «телефон как веб-камера» (подключается на время, поэтому под рукой) и заряд наушников
            camBtn = IconBtn(((char)0xE714).ToString(), 30, delegate { OpenPhoneCam(); });
            camBtn.VerticalAlignment = VerticalAlignment.Center;
            camBtn.ToolTip = "Телефон как веб-камера";
            var leftBar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            leftBar.Children.Add(camBtn); leftBar.Children.Add(budsChip);
            g.Children.Add(leftBar);
            // Настройки — отдельной кнопкой в правом углу, на любой вкладке
            // Булавка: панель не закрывается, когда курсор уходит (пока её не открепят или не нажмут Esc)
            pinBtn = IconBtn(((char)0xE718).ToString(), 30, delegate { SetPinned(!pinned); });
            pinBtn.HorizontalAlignment = HorizontalAlignment.Right; pinBtn.VerticalAlignment = VerticalAlignment.Center;
            pinBtn.Margin = new Thickness(0, 0, 34, 0);
            pinBtn.ToolTip = "Не закрывать панель";
            g.Children.Add(pinBtn);
            // Карандаш: конструктор вкладки (есть не у всех вкладок)
            pencilBtn = IconBtn(((char)0xE70F).ToString(), 30, delegate { Board b = BoardFor(page); if (b != null) EditPage(page, !b.Editing); });
            pencilBtn.HorizontalAlignment = HorizontalAlignment.Right; pencilBtn.VerticalAlignment = VerticalAlignment.Center;
            pencilBtn.Margin = new Thickness(0, 0, 68, 0);
            pencilBtn.ToolTip = "Изменить вкладку: перетаскивайте блоки, прячьте лишнее";
            pencilBtn.Visibility = Visibility.Collapsed;
            g.Children.Add(pencilBtn);
            var gear = IconBtn(((char)0xE713).ToString(), 30, delegate { OpenSettings(); });
            gear.HorizontalAlignment = HorizontalAlignment.Right; gear.VerticalAlignment = VerticalAlignment.Center;
            gear.ToolTip = "Настройки";
            g.Children.Add(gear);

            // Все вкладки строятся сразу: замер (0.7) — вместе около 0,1 с и 1,5 МБ, откладывать их нет смысла
            pages = new FrameworkElement[] { BuildHome(), BuildClipPage(), BuildShelfPage(), BuildTextPage(), BuildChatPage(), BuildNotePage(), BuildWeatherPage(), BuildSystemPage(), BuildClaudePage(), BuildTodayPage(), BuildNotifPage(), BuildPetPage() };
            foreach (var p in pages) { Grid.SetRow(p, 2); g.Children.Add(p); }
            BuildDropZones(g);   // «На полку», «В ярлыки», «В чат» — поверх страницы, пока над островом тащат файл
            expandedHost.Children.Add(g);
            ShowPage(0);
            UpdateShelfBadge();
        }

        // ---- чат растёт вниз вместе с разговором, чтобы длинные ответы было удобно читать
        RowDefinition pageRow;
        double chatExtra;

        // На «Погоде» строка поиска города (32 + отступ 8) встаёт над прогнозом — панель растёт на неё, а не срезает низ плиток
        double PageExtra()
        {
            bool citySearch = page == PWeather && weatherSearch != null && weatherGrid != null && weatherSearch.Visibility == Visibility.Visible && weatherGrid.Visibility == Visibility.Visible;
            Board eb = EditingBoard();
            // полоска правки в два ряда (длинные названия блоков) — остров ниже, а не срезает её нижний ряд
            return (page == PChat ? chatExtra : 0) + (eb != null ? Math.Max(56, eb.TrayHeight + 14) : 0) + (citySearch ? 40 : 0);
        }

        // ---- Конструктор вкладок (доски): «Погода», «Система»
        readonly Dictionary<int, Board> pageBoards = new Dictionary<int, Board>();
        Board BoardFor(int p) { Board b; return pageBoards.TryGetValue(p, out b) ? b : null; }
        Board EditingBoard() { Board b = BoardFor(page); return b != null && b.Editing ? b : null; }

        void WireBoard(Board b)
        {
            b.Accent = accent;
            b.Say = delegate(string s) { Toast(((char)0xE70F).ToString(), s, null, -1, null); };
            b.Done = delegate { if (b == homeBoard) ApplyHomeLayout(); SetTargets(); RefreshPencil(); };
            b.Changed = delegate { if (b == homeBoard) ApplyHomeLayout(); else if (state == 2) SetTargets(); };
            b.Event = delegate(string ev) { RiderBoardEvent(ev); };   // зверёк-прораб радуется или огорчается
        }

        // Карандаш в углу панели: включает правку вкладки, если у неё есть конструктор
        public void EditPage(int p, bool on)
        {
            Board b = BoardFor(p);
            if (b == null) return;
            if (on && page != p) ShowPage(p);
            if (on && p == PToday && todayWeek) { todayWeek = false; Store.Set("todayView", ""); RenderToday(); ApplyTodayMode(false); }   // правят раскладку «месяц и день», а не неделю
            if (on && p == PHome) ShowMixer(false);   // правят блоки «Главной» — микшер, что лежал поверх, закрывается
            b.SetEditing(on);
            if (b == homeBoard) ApplyHomeLayout();
            SetTargets(); RefreshPencil();
        }
        // для настроек: вкладки с конструктором по имени
        int BoardPage(string name) { foreach (var kv in pageBoards) if (kv.Value.Key == name) return kv.Key; return -1; }
        // доска на всю вкладку: регистрируется, связывается с островом и читает сохранённую раскладку
        Board PageBoard(int p, string key, int cols, int rows, double gap) { var b = new Board(key, PageW, PageH, cols, rows, gap); pageBoards[p] = b; return b; }
        FrameworkElement FinishBoard(Board b) { WireBoard(b); b.Load(); return b.Root; }
        public void OpenEditor(string name)
        {
            int p = BoardPage(name); if (p < 0) return;
            if (state != 2) SetState(2);
            ShowPage(p);
            EditPage(p, true);
        }
        public void ResetBoard(string name) { Board b = BoardFor(BoardPage(name)); if (b != null) b.Reset(); }
        Border pencilBtn;
        void RefreshPencil()
        {
            if (pencilBtn == null) return;
            Board b = BoardFor(page);
            pencilBtn.Visibility = b != null ? Visibility.Visible : Visibility.Collapsed;
            // подложка правки хранится в Tag: IconBtn возвращает её, когда курсор уходит с карандаша
            Brush on = b != null && b.Editing ? (Brush)accent : null;
            pencilBtn.Tag = on;
            pencilBtn.Background = on ?? (pencilBtn.IsMouseOver ? (Brush)Glass.Hover : Brushes.Transparent);
        }

        void ApplyPageExtra()
        {
            double ex = PageExtra(), sub = SubExtra();
            pageRow.Height = new GridLength(PageH + ex);
            if (gapRow != null) gapRow.Height = new GridLength(12 + sub);
            expandedHost.Height = EH + ex + sub;
            if (state == 2) SetTargets();
        }

        // Пересчитать высоту чата и прокрутить к последнему сообщению
        void ChatGrow()
        {
            chatScroll.ScrollToEnd();
            Dispatcher.BeginInvoke(new Action(delegate
            {
                // 220 — высота списка сообщений в обычной панели; расти можно, пока панель помещается на экране
                double room = SystemParameters.WorkArea.Height / Scale - EH - 40;
                double want = Math.Max(0, Math.Min(Math.Min(ChatGrowMax, room), Ai.Duck ? ChatGrowMax : chatList.ActualHeight - 220));
                if (Math.Abs(want - chatExtra) >= 1) { chatExtra = want; ApplyPageExtra(); }
                chatScroll.ScrollToEnd();
            }), DispatcherPriority.Loaded);
        }

        // ---- плавная смена вкладок: страницы съезжают вбок, подсветка скользит от значка к значку
        Border tabGlow;
        TranslateTransform tabGlowX = new TranslateTransform();
        Grid tabHost;

        static readonly IEasingFunction SlideEase = new CubicEase { EasingMode = EasingMode.EaseOut };

        // Подсветка переезжает под активную вкладку и растягивается до её ширины
        void MoveTabGlow(bool animate)
        {
            if (tabGlow == null || tabHost == null) return;
            tabHost.UpdateLayout();
            Border t = tabs[TabGroups[GroupOf(page)][0]];
            if (t.ActualWidth <= 0) return;
            double x = t.TranslatePoint(new Point(0, 0), tabHost).X, w = t.ActualWidth;
            if (!animate || Still || tabGlow.ActualWidth <= 0 || state != 2)
            {
                tabGlowX.BeginAnimation(TranslateTransform.XProperty, null); tabGlow.BeginAnimation(FrameworkElement.WidthProperty, null);
                tabGlowX.X = x; tabGlow.Width = w;
                return;
            }
            var dur = TimeSpan.FromMilliseconds(260);
            tabGlowX.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, dur) { EasingFunction = SlideEase });
            tabGlow.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(w, dur) { EasingFunction = SlideEase });
        }

        // ---- вкладки собраны в группы, чтобы в строке было пять значков, а не девять:
        // Главная · Зверёк · Буфер (буфер, полка, текст) · Сегодня (сегодня, заметка, уведомления) · ИИ (чат, Claude) · Сводка (погода, система)
        static readonly int[][] TabGroups = { new int[] { PHome }, new int[] { PPet }, new int[] { PClip, PShelf, PText }, new int[] { PToday, PNote, PNotif }, new int[] { PChat, PClaude }, new int[] { PWeather, PSystem } };
        static readonly int[] TabOrder = { PHome, PPet, PClip, PShelf, PText, PToday, PNote, PNotif, PChat, PClaude, PWeather, PSystem };
        int[] lastInGroup = { PHome, PPet, PClip, PToday, PChat, PWeather };   // на какой вкладке группы были в прошлый раз

        static int GroupOf(int p) { for (int g = 0; g < TabGroups.Length; g++) if (Array.IndexOf(TabGroups[g], p) >= 0) return g; return 0; }

        bool TabAvailable(int p) { return p != PClaude || ClaudeBridge.Enabled; }   // вкладка Claude есть только у тех, кто его подключил

        // Клик по значку закрытой группы открывает ту её вкладку, на которой были в прошлый раз
        int TabTarget(int p)
        {
            int g = GroupOf(p);
            if (g == GroupOf(page)) return p;
            int last = lastInGroup[g];
            return TabAvailable(last) ? last : p;
        }

        // Сколько места занимает строка разделов (она есть только у групп из нескольких вкладок)
        const double SubRowH = 30;
        RowDefinition gapRow;
        StackPanel subRow;

        int GroupSize(int g) { int n = 0; foreach (int m in TabGroups[g]) if (TabAvailable(m)) n++; return n; }

        double SubExtra() { return GroupSize(GroupOf(page)) > 1 ? SubRowH : 0; }

        // Строка разделов открытой группы: «Буфер · Полка · Текст»
        Border subTrack;

        void RenderSubTabs(int idx)
        {
            if (subRow == null) return;
            subRow.Children.Clear();
            int g = GroupOf(idx);
            subTrack.Visibility = GroupSize(g) < 2 ? Visibility.Collapsed : Visibility.Visible;
            if (GroupSize(g) < 2) return;
            foreach (int m in TabGroups[g])
            {
                if (!TabAvailable(m)) continue;
                int target = m;
                bool on = m == idx;
                var chip = new Border { Height = 24, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 0, 14, 1), Background = on ? (Brush)Glass.Strong : Brushes.Transparent, Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = tabLabels[m].Text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = on ? Fg : Dim, VerticalAlignment = VerticalAlignment.Center } };
                Ui.Seg(chip, on);   // выбранный раздел — как подсветка вкладки
                chip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ShowPage(target); };
                subRow.Children.Add(chip);
            }
        }

        // Соседняя вкладка в порядке строки (для колёсика мыши)
        void StepPage(int dir)
        {
            int at = Array.IndexOf(TabOrder, page);
            for (int n = 0; n < TabOrder.Length; n++)
            {
                at += dir;
                if (at < 0 || at >= TabOrder.Length) return;
                if (TabAvailable(TabOrder[at])) { ShowPage(TabOrder[at]); return; }
            }
        }

        void ShowPage(int idx)
        {
            int prev = page;
            RiderCapture();   // зверёк сидел на месте зверька прежней страницы — прыгнет оттуда
            if (prev != idx) { Board ob = BoardFor(prev); if (ob != null && ob.Editing) ob.SetEditing(false); }   // ушли с вкладки — правка закончена
            page = idx;
            if (idx != PHome) ShowMixer(false);   // открытый микшер не остаётся на «Главной» за спиной
            RefreshPencil();
            ApplyPageExtra();
            if (state == 2) SetTargets();   // у «Главной» своя высота
            bool moving = prev != idx && state == 2 && prev >= 0 && prev < pages.Length;
            double dir = idx > prev ? 1 : -1;
            for (int i = 0; i < pages.Length; i++)
            {
                bool on = i == idx;
                pages[i].Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                // В верхней строке — по одному значку на группу, они всегда стоят на своих местах.
                // Разделы открытой группы — отдельной строкой ниже (RenderSubTabs).
                int grp = GroupOf(i);
                tabs[i].Visibility = TabGroups[grp][0] == i ? Visibility.Visible : Visibility.Collapsed;
                tabLabels[i].Visibility = Visibility.Collapsed;
                tabGlyphs[i].Foreground = grp == GroupOf(idx) ? Fg : Dim;
            }
            lastInGroup[GroupOf(idx)] = idx;
            RenderSubTabs(idx);
            MoveTabGlow(true);
            {
                // Спокойный переход: прежняя страница исчезает сразу (две страницы друг на друге не видны),
                // новая проявляется с коротким сдвигом на несколько точек.
                FrameworkElement cur = pages[idx];
                var curT = cur.RenderTransform as TranslateTransform;
                if (curT == null) { curT = new TranslateTransform(); cur.RenderTransform = curT; }
                cur.IsHitTestVisible = true;
                cur.Visibility = Visibility.Visible;
                if (moving && !Still) curT.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dir * 14, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = SlideEase });   // при «Меньше движения» — сразу на месте
                else { curT.BeginAnimation(TranslateTransform.XProperty, null); curT.X = 0; }
            }
            if (idx != PClip && idx != PNote && idx != PWeather && idx != PChat && idx != PToday) { Keyboard.ClearFocus(); }
            if (idx == PChat) { RenderChatEmpty(); ChatGrow(); }
            DuckTick();
            if (idx == PClaude) { RenderClaudePage(); ClaudeUsage.Refresh(); }
            if (idx == PShelf) RenderShelf();
            if (idx == PToday) RenderToday();
            if (idx == PNotif) RenderNotifPage();
            if (idx == PPet) RenderPetPage();
            pages[idx].Opacity = 0;
            var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(moving ? 280 : 180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            pages[idx].BeginAnimation(UIElement.OpacityProperty, a);
            if (moving) CascadeBlocks(idx, 20);
            if (idx == PText) RenderTextPreview();
            if (idx == PSystem) { RenderSystem(); ShowWifi(false); ShowBt(TestBt); RefreshControl(); }   // открытые раньше списки Wi-Fi и Bluetooth не остаются поверх плиток
            if (idx == PNote) { ChronoPick(); UpdateRing(); }   // карточка таймера — на том, что идёт: таймер или секундомер
            if (idx == PWeather && weather != null && weather.Error == null) { weatherAnimAt = Environment.TickCount | 1; AnimateWeather(); }
            if (rider != null && state == 2 && RideOn) pages[idx].UpdateLayout();   // зверьки страницы уже на местах — прыгать сразу к ним
            RiderRetarget();   // перескочить к новой вкладке или на место её зверька
        }

        Border Btn(string text, bool glyph, double w, double h, Action click)
        {
            var tb = new TextBlock { Text = text, Foreground = Fg, FontSize = glyph ? 14 : 12, FontWeight = glyph ? FontWeights.Normal : FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (glyph) tb.FontFamily = Icons;
            var b = new Border { Height = h, CornerRadius = new CornerRadius(h / 2), Child = tb, Cursor = Cursors.Hand };
            if (w > 0) b.Width = w; else b.Padding = new Thickness(13, 0, 13, 1);
            Glass.Button(b);   // стеклянная кнопка: светлеет под курсором
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; click(); };
            Fx.Press(b, 0.95);
            return b;
        }

        Border srcBtn;
        TextBlock srcLabel;

        // Чип «Наушники ⌄» — по длине имени устройства, но не шире 165 точек (имя до 116 точек, длиннее — «…» и полное
        // имя в подсказке); ползунок громкости берёт всё, что осталось. OutChipW — ширина, пока чип ещё не разложен.
        const double OutChipW = 134;
        Border outChip;
        TextBlock outLabel;

        void UpdateOutLabel()
        {
            if (outLabel == null) return;
            foreach (AudioOutDevice d in AudioOut.List()) if (d.Default) { outLabel.Text = AudioOut.Short(d.Name); outChip.ToolTip = "Звук идёт в: " + d.Name; return; }
            outLabel.Text = "Звук";
            outChip.ToolTip = "Устройство вывода не найдено";   // а не прежнее «Звук идёт в: …» про устройство, которого уже нет
        }

        // Ползунок громкости — на место между чипом режима и чипом устройства вывода, какой бы ширины тот ни был
        void FitVolBar()
        {
            if (volBar == null || homeBoard == null) return;
            double chip = outChip != null && outChip.ActualWidth > 0 ? outChip.ActualWidth : OutChipW;
            volBar.Resize(Math.Max(48, homeBoard.Find("volume").El.Width - 32 - VolChipW - 40 - chip));   // не короче 48: с кнопкой микшера и длинным именем устройства места меньше, а налезать на проценты ползунку нельзя
        }

        void ShowOutMenu()
        {
            var menu = new WF.ContextMenuStrip();
            foreach (AudioOutDevice dev in AudioOut.List())
            {
                AudioOutDevice d = dev;
                var it = new WF.ToolStripMenuItem((d.Name ?? "").Replace("&", "&&")) { Checked = d.Default };   // «&» в меню WinForms — подчёркнутая буква: «Bang & Olufsen» без удвоения потеряло бы его
                it.Click += delegate
                {
                    if (!AudioOut.SetDefault(d.Id)) Toast(((char)0xE7F5).ToString(), "Не удалось переключить звук", null, -1, null);
                    else Toast(((char)0xE7F5).ToString(), "Звук: " + AudioOut.ToastName(d.Name), null, -1, accent);
                    UpdateOutLabel();
                };
                menu.Items.Add(it);
            }
            if (menu.Items.Count == 0) menu.Items.Add("Устройств вывода нет").Enabled = false;
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("Параметры звука…", null, delegate { try { System.Diagnostics.Process.Start("ms-settings:sound"); } catch { } });
            DarkMenuRenderer.Apply(menu, 300, true);
            Point at = outChip.PointToScreen(new Point(0, outChip.ActualHeight + 6));
            menu.Show(new System.Drawing.Point((int)at.X, (int)at.Y));
        }

        // Если играют несколько программ — список с галочкой у той, что показана
        void ShowPlayerMenu()
        {
            string[] ids = media.Sources;
            if (ids == null || ids.Length < 2) return;
            var menu = new WF.ContextMenuStrip();
            foreach (string sid in ids)
            {
                string id = sid;
                var it = new WF.ToolStripMenuItem(MediaWatcher.DisplayName(id).Replace("&", "&&")) { Checked = id == media.Source };   // «&» — не подчёркнутая буква, а сам знак
                it.Click += delegate
                {
                    watcher.Preferred = id;
                    Store.Set("player", id);
                    SetSrcLabel(id);
                };
                menu.Items.Add(it);
            }
            DarkMenuRenderer.Apply(menu, 220, true);
            Point at = srcBtn.PointToScreen(new Point(0, srcBtn.ActualHeight + 6));
            menu.Show(new System.Drawing.Point((int)at.X, (int)at.Y));
        }

        // Кнопка выбора плеера: на ней — имя плеера («…» в середине, если длинное), в подсказке — что она делает
        void SetSrcLabel(string id)
        {
            string name = MediaWatcher.DisplayName(id);
            srcLabel.Text = name;
            SetTip(srcBtn, "Какой плеер показывать · сейчас: " + name);
        }

        // ------------------------------------------------------ Главная
        // ---- «Главная» под себя: какие части показывать. Остров перестраивается и уменьшается под то, что осталось.
        Grid homeGrid;
        Border homePlayerCard, homeClipCard;
        Grid homeClipRow;
        public bool TestHomeClips;   // ключ --homeclips
        Tile[] homeTileList;
        TextBlock homeEmpty;
        public static readonly string[] HomeTileIds = { "area", "full", "ocr", "qr", "pipette", "rec" };
        public static readonly string[] HomeTileNames = { "Область", "Весь экран", "Текст с экрана", "QR-код", "Пипетка", "Запись экрана" };

        const int HomeRows = 8;
        const double HomeCellH = 34;
        Grid homeMain;
        Board homeBoard;

        // Что показывать в блоке «Плеер» и какой высоты панель: по нижнему видимому блоку
        public void ApplyHomeLayout()
        {
            if (homeBoard == null) return;
            bool clipOn = TestHomeClips || Store.Get("homeClips") != "0";
            // в блоке «Плеер»: плеер, пока играет музыка; без музыки — недавно скопированное (если включено); в звонке — звонок
            bool showPlayer = (media.Has || !clipOn) && !TestHomeClips;
            bool showClips = clipOn && !showPlayer;
            bool showCall = CallVisible();
            if (showCall && media.Has && media.Playing && !DiscordCall) showCall = false;   // догадка уступает музыке; звонок по словам Discord — нет
            if (showCall) { showPlayer = false; showClips = false; }
            if (homeCallCard != null) homeCallCard.Visibility = showCall ? Visibility.Visible : Visibility.Collapsed;
            homePlayerCard.Visibility = showPlayer ? Visibility.Visible : Visibility.Collapsed;
            homeClipCard.Visibility = showClips ? Visibility.Visible : Visibility.Collapsed;
            if (mProgress != null) FitTimes(mPos, mDur, mProgress, 36, 258 + 72);   // полоса 258 точек, а длинное время («1:35:12») берёт своё у неё
            FitVolBar();
            bool nothing = homeBoard.UsedHeight() <= 0 && !homeBoard.Editing;
            homeEmpty.Visibility = nothing ? Visibility.Visible : Visibility.Collapsed;
            if (showClips && homeBoard.IsShown("main")) RenderHomeClips();
            if (state == 2) SetTargets();
        }
        double HomeHeight() { if (homeBoard == null || mixerOpen) return PageH; double h = homeBoard.UsedHeight(); return h <= 0 && !homeBoard.Editing ? 46 : h; }        bool homeHadMedia;
        // Высота раскрытого острова: «Главная» может быть ниже остальных вкладок
        // Панель подстраивается под содержимое: у «Главной» и «Текста» его меньше, чем у остальных вкладок
        double PageCut() { return page == 0 ? PageH - HomeHeight() : 0; }

        double ExpandedH() { return EH - PageCut() + PageExtra() + SubExtra(); }

        // Для окна настроек: оно рисует у себя живую копию острова, главной панели и мини-плеера.
        public Visual PreviewRoot { get { return root; } }
        Grid previewHome, previewMini;
        static Grid Nest(Grid host)
        {
            var inner = new Grid();
            var kids = new List<UIElement>();
            foreach (UIElement k in host.Children) kids.Add(k);
            host.Children.Clear();
            foreach (UIElement k in kids) inner.Children.Add(k);
            host.Children.Add(inner);
            return inner;
        }
        public Visual PreviewHome { get { return previewHome; } }
        public Visual PreviewMini { get { return previewMini; } }
        public static readonly double PreviewEH = EH;
        public Brush PreviewInk { get { return Ink; } }
        public double PreviewHomeH { get { return EH - (PageH - HomeHeight()); } }
        public bool PreviewHasMedia { get { return media.Has; } }
        public static readonly double PreviewBaseW = BaseW, PreviewEW = EW, PreviewER = ER, PreviewMW = MW, PreviewMH = MH, PreviewMR = MR;
        public void PreviewRefresh() { if (state == 0) { if (page != 0) ShowPage(0); RenderHomeLive(); } }

        FrameworkElement BuildHome()
        {
            homeEmpty = new TextBlock { Text = "«Главная» пуста — включите что-нибудь в настройках", Foreground = Dim, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };

            // Недавно скопированное (по умолчанию выключено)
            homeClipRow = new Grid { Margin = new Thickness(12, 34, 12, 8), VerticalAlignment = VerticalAlignment.Top };
            var clipBody = new Grid();
            // заголовок со стрелкой: клик открывает весь буфер
            var clipHead = new Grid { Margin = new Thickness(16, 12, 12, 0), Height = 20, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            clipHead.Children.Add(new TextBlock { Text = "НЕДАВНО СКОПИРОВАНО", Foreground = Faint, FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            clipHead.Children.Add(new TextBlock { Text = ((char)0xE76C).ToString(), FontFamily = Icons, FontSize = 10, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center });
            clipHead.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; ShowPage(PClip); };
            clipBody.Children.Add(clipHead);
            clipBody.Children.Add(homeClipRow);
            homeClipCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Block, Child = clipBody };

            // Ряд программ, закреплённых на панели задач
            launcherRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
            launcherRow.AllowDrop = true;
            var launchCard = new Border { AllowDrop = true,  Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Block, Child = launcherRow };
            // перетащили файл, папку или ссылку на ряд ярлыков — закрепляем
            DragEventHandler over = delegate(object o, DragEventArgs e) { e.Handled = true; e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Text) ? DragDropEffects.Link : DragDropEffects.None; };
            launchCard.DragEnter += over; launchCard.DragOver += over;
            launchCard.Drop += delegate(object o, DragEventArgs e)
            {
                e.Handled = true;
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) AddToLauncher((string[])e.Data.GetData(DataFormats.FileDrop));
                else if (e.Data.GetDataPresent(DataFormats.Text)) { string u = DroppedLink((string)e.Data.GetData(DataFormats.Text)); if (u != null) AddToLauncher(new string[] { u }); }
            };
            LoadLauncher();

            // Плеер
            var card = homePlayerCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Block, Padding = new Thickness(16) };
            var cardGrid = new Grid();
            // Мягкое свечение в цвет обложки
            coverGlowA = new GradientStop(Color.FromArgb(0x70, DefaultAccent.R, DefaultAccent.G, DefaultAccent.B), 0);
            coverGlowB = new GradientStop(Color.FromArgb(0, DefaultAccent.R, DefaultAccent.G, DefaultAccent.B), 1);
            var rg = new RadialGradientBrush();
            rg.GradientStops.Add(coverGlowA); rg.GradientStops.Add(coverGlowB);
            coverGlow = new Border { Width = 170, Height = 170, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-43, -43, 0, 0), Background = rg, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            cardGrid.Children.Add(coverGlow);
            playerEmpty =new TextBlock { Text = "Сейчас ничего не играет", Foreground = Dim, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            cardGrid.Children.Add(playerEmpty);

            playerBody = new Grid();
            playerBody.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // по обложке (84) или выше — см. ApplyPlayerStyle
            playerBody.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            playerBody.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });

            var top = homeTop = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(84) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mCover = new Border { Width = 84, Height = 84, CornerRadius = new CornerRadius(16), Background = Glass.Fill };
            CoverOpens(mCover);   // щелчок по обложке — окно плеера вперёд (PlayerGestures.cs)
            top.Children.Add(mCover);
            var names = homeNames = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            mTitle = new TextBlock { Foreground = Fg, FontSize = 16, FontWeight = FontWeights.SemiBold };
            mArtist = new TextBlock { Foreground = Dim, FontSize = 13 };
            // Название и исполнитель, которые не влезли, — бегущей строкой, как в мини-плеере; отступ — у строки, а не у
            // текста: на её холсте отступ текста срезался бы
            titleRun = new Marquee(mTitle);
            artistRun = new Marquee(mArtist);
            artistRun.Root.Margin = new Thickness(0, 3, 0, 0);
            SizeChangedEventHandler recenter = delegate { CenterHomeNames(); };
            mTitle.SizeChanged += recenter; mArtist.SizeChanged += recenter;
            titleRun.Root.SizeChanged += recenter; artistRun.Root.SizeChanged += recenter;
            // строка песни — во всю ширину колонки и до двух строк: длинная строка песни не обрывается «…» на середине
            homeLyrics = new LyricView(232, 32, false, 0, accent, 12.5, false);
            homeLyrics.Root.HorizontalAlignment = HorizontalAlignment.Left;
            homeLyrics.Root.Margin = new Thickness(0, 7, 0, 0);
            homeLyrics.Root.Visibility = Visibility.Collapsed;
            names.Children.Add(titleRun.Root);
            names.Children.Add(artistRun.Root);
            names.Children.Add(homeLyrics.Root);
            Grid.SetColumn(names, 2);
            top.Children.Add(names);
            playerBody.Children.Add(top);

            progressRow = new Grid { VerticalAlignment = VerticalAlignment.Center };
            progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            mPos = new TextBlock { Foreground = Dim, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            mDur = new TextBlock { Foreground = Dim, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
            mProgress = new Bar(244, 4, accent, 16);
            mProgress.Root.HorizontalAlignment = HorizontalAlignment.Center;
            mProgress.Root.Margin = new Thickness(0, -3, 0, -3);   // попадать мышью легче, а место в разметке — прежние 10 точек
            SeekBar(mProgress);
            progressRow.Children.Add(mPos);
            Grid.SetColumn(mProgress.Root, 1); progressRow.Children.Add(mProgress.Root);
            Grid.SetColumn(mDur, 2); progressRow.Children.Add(mDur);
            Grid.SetRow(progressRow, 1);
            playerBody.Children.Add(progressRow);

            var ctl = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var prev = MediaBtn("prev", 38, delegate { trackDir = -1; trackDirAt = Environment.TickCount; watcher.Command(0xB1); });
            var play = RoundPlay(42, out mPlayGlyph);
            var next = MediaBtn("next", 38, delegate { trackDir = 1; trackDirAt = Environment.TickCount; watcher.Command(0xB0); });
            prev.VerticalAlignment = VerticalAlignment.Center; next.VerticalAlignment = VerticalAlignment.Center;
            ctl.Children.Add(BanButton(34)); ctl.Children.Add(prev); ctl.Children.Add(play); ctl.Children.Add(next); ctl.Children.Add(FavButton(34));
            Grid.SetRow(ctl, 2);
            playerBody.Children.Add(ctl);
            cardGrid.Children.Add(playerBody);
            // Если играют сразу несколько программ — кнопка с названием плеера: клик открывает список плееров.
            srcBtn = Btn("", false, 0, 22, delegate { ShowPlayerMenu(); });
            srcBtn.HorizontalAlignment = HorizontalAlignment.Right; srcBtn.VerticalAlignment = VerticalAlignment.Top;
            srcBtn.Margin = new Thickness(0, -6, -6, 0); srcBtn.Padding = new Thickness(9, 0, 9, 1);
            srcBtn.Visibility = Visibility.Collapsed;
            srcBtn.ToolTip = "Какой плеер показывать";
            srcLabel = (TextBlock)srcBtn.Child; srcLabel.FontSize = 10.5;
            srcLabel.MaxWidth = 112; srcLabel.TextTrimming = TextTrimming.CharacterEllipsis;   // имя плеера и так не длиннее 19 знаков
            srcBtn.SizeChanged += delegate { FitHomeTitle(); };
            cardGrid.Children.Add(srcBtn);
            mirrorImg = new Rectangle { Margin = new Thickness(-40), Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 46, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance }, Opacity = 0.75, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            mirrorShade = new Border { Background = new LinearGradientBrush(Color.FromArgb(0x40, 0, 0, 0), Color.FromArgb(0xB8, 0, 0, 0), 90), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            var cardHolder = new Grid();
            cardHolder.Children.Add(mirrorImg); cardHolder.Children.Add(mirrorShade); cardHolder.Children.Add(cardGrid);
            card.Child = cardHolder;
            card.SizeChanged += delegate { card.Clip = new RectangleGeometry(new Rect(0, 0, card.ActualWidth, card.ActualHeight), Ui.BlockR, Ui.BlockR); };

            // Быстрые действия
            recTile = new Tile("", "Запись экрана", delegate { ToggleRecord(false); }).Shortcut(Tokens.Palette.Red, "Запись экрана", "Запись экрана · правый клик — выбрать область");   // подписи — полным названием, в две строки
            recTile.Root.MouseRightButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (!Recorder.Active) ToggleRecord(true); };
            Tile[] ts = {
                new Tile("", "Область", delegate { StartSnip(false); }).Shortcut(Tokens.Palette.Blue, "Область", "Снимок области экрана"),
                new Tile("", "Весь экран", delegate { FullShot(); }).Shortcut(Color.FromRgb(0x5E, 0x5C, 0xE6), "Весь экран", "Снимок всего экрана"),
                new Tile("", "Текст с экрана", delegate { StartOcr(); }).Shortcut(Color.FromRgb(0x30, 0xB0, 0x5A), "Текст с\u00A0экрана", "Распознать текст с экрана"),   // «Текст» / «с экрана»: предлог не висит в конце строки
                new Tile("", "QR-код", delegate { ScanQr(); }).Shortcut(Tokens.Palette.Orange, "QR-код", "Прочитать QR-код с экрана"),
                new Tile("", "Пипетка", delegate { StartSnip(true); }).Shortcut(Color.FromRgb(0xE0, 0x4E, 0x9A), "Пипетка", "Взять цвет с экрана"),
                recTile
            };
            homeTileList = ts;

            // Громкость
            var volCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Block };
            var vol = new Grid { Margin = new Thickness(16, 0, 16, 0) };
            vol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(VolChipW) });
            vol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            vol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            vol.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });   // чип устройства — по длине имени
            vol.Children.Add(new TextBlock { Text = "", FontFamily = Icons, FontSize = 15, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center });
            volBar = new Bar(PageW - 12 - 188 - 32 - VolChipW - 40 - OutChipW, 5, Fg, 22).Knob(17);
            volBar.Root.Cursor = Cursors.Hand;
            volBar.Root.HorizontalAlignment = HorizontalAlignment.Left;
            volBar.Root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { volBar.Root.CaptureMouse(); SetVolumeFrom(e.GetPosition(volBar.Root)); };
            volBar.Root.MouseMove += delegate(object s, MouseEventArgs e) { if (volBar.Root.IsMouseCaptured) SetVolumeFrom(e.GetPosition(volBar.Root)); };
            volBar.Root.MouseLeftButtonUp += delegate { volBar.Root.ReleaseMouseCapture(); };
            Grid.SetColumn(volBar.Root, 1); vol.Children.Add(volBar.Root);
            volText = new TextBlock { Foreground = Dim, FontSize = 12, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            Grid.SetColumn(volText, 2); vol.Children.Add(volText);
            // Куда идёт звук: «Динамики ⌄» — клик открывает список устройств
            outLabel = new TextBlock { Foreground = Fg, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 116, TextTrimming = TextTrimming.CharacterEllipsis };   // «Динамики/наушники» целиком
            var outRow = new StackPanel { Orientation = Orientation.Horizontal };
            outRow.Children.Add(new TextBlock { Text = ((char)0xE7F5).ToString(), FontFamily = Icons, FontSize = 12, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            outRow.Children.Add(outLabel);
            outRow.Children.Add(new TextBlock { Text = ((char)0xE70D).ToString(), FontFamily = Icons, FontSize = 8, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 1, 0, 0) });
            outChip = new Border { Background = Glass.Fill, CornerRadius = new CornerRadius(13), Height = 26, Padding = new Thickness(9, 0, 9, 1), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, Child = outRow, ToolTip = "Куда идёт звук" };
            Glass.Button(outChip);
            outChip.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; ShowOutMenu(); };
            Fx.Press(outChip, 0.95);
            outChip.SizeChanged += delegate { FitVolBar(); };   // сменилось устройство — ползунок под новую ширину чипа
            Grid.SetColumn(outChip, 3); vol.Children.Add(outChip);
            UpdateOutLabel();
            volCard.Child = vol;
            // Значок слева от ползунка переключает, чем он управляет: всей системой или только плеером
            // Это заметная кнопка с подписью: «Весь звук» или название плеера.
            volIcon = vol.Children[0] as TextBlock;
            volIconDefault = volIcon.Text;
            vol.Children.RemoveAt(0);
            volIcon.FontSize = 13; volIcon.Margin = new Thickness(0, 0, 6, 0);
            volLabel = new TextBlock { Foreground = Fg, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, MaxWidth = VolChipW - 50, TextTrimming = TextTrimming.CharacterEllipsis };
            var chipRow = new StackPanel { Orientation = Orientation.Horizontal };
            chipRow.Children.Add(volIcon); chipRow.Children.Add(volLabel);
            volSysSeg = VolSeg(((char)0xE7F4).ToString(), "Громкость всей системы", false);
            volPlySeg = VolSeg(((char)0xE8D6).ToString(), "Громкость только плеера", true);
            volMixSeg = MixerSeg();   // третья — не режим, а микшер: громкость каждой программы (Mixer.cs)
            var segRow = new StackPanel { Orientation = Orientation.Horizontal };
            segRow.Children.Add(volSysSeg); segRow.Children.Add(volPlySeg); segRow.Children.Add(volMixSeg);
            volChip = new Border { Background = Glass.Fill, CornerRadius = new CornerRadius(12), Height = 26, Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = segRow };
            Ui.Track(volChip);   // дорожка режимов — стеклянная капсула, как у вкладок
            vol.Children.Add(volChip);
            SetVolMode(false);
            // Конструктор «Главной»: плеер (на его месте без музыки — недавно скопированное, в звонке — звонок),
            // шесть плиток, громкость и ярлыки лежат на сетке 12×8 — их можно переставлять и прятать.
            homeMain = new Grid();
            homeMain.Children.Add(homeClipCard); homeMain.Children.Add(card);
            homeGrid = homeMain;   // сюда же встаёт карточка звонка
            var tilesOff = new HashSet<string>(Store.Get("homeTilesOff").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            var hb = homeBoard = new Board("home", PageW, HomeRows * HomeCellH + (HomeRows - 1) * 8, 12, HomeRows, 8); pageBoards[0] = hb;
            hb.Add("main", "Плеер", homeMain, 0, 0, 8, 5, Store.Get("homePlayer") == "0" && Store.Get("homeClips") == "0");
            for (int i = 0; i < homeTileList.Length; i++)
                hb.Add(HomeTileIds[i], HomeTileNames[i], homeTileList[i].Root, 8 + (i % 2) * 2, (i / 2) * 2, 2, 2, tilesOff.Contains(HomeTileIds[i]));
            hb.Add("volume", "Громкость", volCard, 0, 5, 8, 1, Store.Get("homeVolume") == "0");
            hb.Add("launcher", "Ярлыки", launchCard, 0, 6, 12, 2, Store.Get("homeLauncher") != "1");
            AddHomeBlocks(hb);   // на выбор: календарь, сеть, батарея (по умолчанию спрятаны)
            WireBoard(hb);
            hb.Load();
            ApplyHomeLayout();
            ApplyPlayerStyle();
            var cv = new Canvas();
            cv.Children.Add(hb.Root);
            homeEmpty.Width = PageW; homeEmpty.Height = 46;
            cv.Children.Add(homeEmpty);
            cv.Children.Add(BuildMixer());   // микшер открывается на месте блоков (Mixer.cs)
            return cv;
        }

        // ------------------------------------------------------ Буфер
        FrameworkElement BuildClipPage()
        {
            var dock = new DockPanel();
            var foot = new Grid { Margin = new Thickness(0, 8, 0, 0), Height = 28 };
            // подсказка и «Очистить» — в своих колонках, как счётчик и подсказка «Текста»: широким шрифтом подсказка
            // кончается «…» перед кнопкой (целиком — во всплывающей подсказке), а не уходит под неё
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var footHint = new TextBlock { Text = "Клик — вставить · Shift+клик — только скопировать · хранится только в памяти", Foreground = Faint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            footHint.ToolTip = footHint.Text;
            footHint.ToolTipOpening += delegate(object o, ToolTipEventArgs e) { if (!TextCut(footHint, footHint.ActualWidth + footHint.Margin.Left + footHint.Margin.Right)) e.Handled = true; };   // влезла целиком — подсказка не нужна
            foot.Children.Add(footHint);
            // картинки, что ещё готовятся в фоне (ClipCook), тоже стираются: скопированы до «Очистить»
            var clear = clipClearBtn = Btn("Очистить", false, 0, 26, delegate { clips.RemoveAll(delegate(ClipItem c) { return !c.Pinned; }); foreach (ClipJob j in clipJobs) j.Dropped = true; RenderClips(); });   // ряд конструктора — 26 точек: кнопка выше срезалась бы снизу
            clear.HorizontalAlignment = HorizontalAlignment.Right;
            clear.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(clear, 1);
            foot.Children.Add(clear);
            DockPanel.SetDock(foot, Dock.Bottom);
            dock.Children.Add(foot);

            // Поиск по истории: высота — по ряду конструктора (26 точек), подсказка и текст по центру поля
            var search = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            search.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            search.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            search.Children.Add(new TextBlock { Text = "", FontFamily = Icons, FontSize = 13, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center });
            var searchHint = new TextBlock { Text = "Поиск по истории", Foreground = Faint, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, 1) };
            Grid.SetColumn(searchHint, 1); search.Children.Add(searchHint);
            clipSearch = MakeTextBox(false);
            clipSearch.TextChanged += delegate { searchHint.Visibility = clipSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; RenderClips(); };
            Grid.SetColumn(clipSearch, 1); search.Children.Add(clipSearch);
            var searchCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 0, 14, 0), Child = search, Margin = new Thickness(0, 0, 0, 6), Height = 32 };
            clipFilterRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6), Height = 24 };
            DockPanel.SetDock(clipFilterRow, Dock.Top);
            search.Margin = new Thickness(0);
            DockPanel.SetDock(searchCard, Dock.Top);
            dock.Children.Add(searchCard);
            dock.Children.Add(clipFilterRow);

            clipList = new StackPanel();
            var clipScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = clipList };
            // записей больше, чем помещается, — край мягко тает: видно, что список листается, и строка не срезана по живому
            clipScroll.ScrollChanged += delegate { FadeScrollEdges(clipScroll, true, 16); };
            // конструктор: поиск, фильтры, список и нижняя строка — по рядам
            var cb = PageBoard(PClip, "clip", 1, 9, 8);
            cb.Add("search", "Поиск", searchCard, 0, 0, 1, 1, false);
            cb.Add("filters", "Фильтры", clipFilterRow, 0, 1, 1, 1, false);
            cb.Add("list", "История", clipScroll, 0, 2, 1, 6, false);
            cb.Add("foot", "Подсказка и «Очистить»", foot, 0, 8, 1, 1, false);
            return FinishBoard(cb);
        }

        // «Недавно скопированное» на «Главной»: три последние текстовые записи, клик вставляет.
        void RenderHomeClips()
        {
            if (homeClipRow == null) return;
            homeClipRow.Children.Clear();
            homeClipRow.ColumnDefinitions.Clear();
            var list = new StackPanel();
            IEnumerable<ClipItem> source = clips;
            if (TestHomeClips)   // для снимков: выдуманные записи вместо настоящего буфера
                source = new ClipItem[] { new ClipItem { Text = "Встреча в 15:00, переговорная 2", Source = "Заметки", At = DateTime.Now }, new ClipItem { Text = "kapsula-0.1.9.zip", Source = "Проводник", At = DateTime.Now.AddMinutes(-4) }, new ClipItem { Text = "#34C759", Source = "Figma", At = DateTime.Now.AddMinutes(-20) } };
            int shown = 0;
            foreach (ClipItem it in source)
            {
                ClipItem item = it;
                if (item.Pinned) continue;   // закреплённые всегда стоят в начале буфера — здесь нужны последние копии, а не они
                // переносы, табуляции и отступы кода — одним пробелом: две строки записи не уходят на пустоту
                string one = System.Text.RegularExpressions.Regex.Replace(item.Text ?? "", @"\s+", " ").Trim();
                if (one.Length == 0) continue;
                var row = new Grid { Height = 44 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                FrameworkElement icon;
                if (item.Image != null) icon = new Border { Width = 34, Height = 26, CornerRadius = new CornerRadius(6), Background = new ImageBrush(item.Image) { Stretch = Stretch.UniformToFill } };
                else icon = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Background = Glass.Fill, Child = new TextBlock { Text = "T", Foreground = Dim, FontSize = 13, FontFamily = new FontFamily("Georgia"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                icon.HorizontalAlignment = HorizontalAlignment.Left; icon.VerticalAlignment = VerticalAlignment.Center; icon.Margin = new Thickness(4, 0, 0, 0);
                row.Children.Add(icon);
                // до двух строк (строка записи высотой 44 — две строки по 17 влезают); всё целиком — в подсказке
                var txt = new TextBlock { Text = one.Length > 400 ? one.Substring(0, 400) : one, Foreground = Fg, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 1) };
                Ui.Lines(txt, 2);
                Grid.SetColumn(txt, 1); row.Children.Add(txt);
                string when = item.At == DateTime.MinValue ? "" : ClipMeta(new ClipItem { At = item.At });
                var tm = new TextBlock { Text = when, Foreground = Faint, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                Grid.SetColumn(tm, 2); row.Children.Add(tm);
                var tipText = new TextBlock { Text = TipText(one) };
                Ui.Lines(tipText, 12);
                var tip = new StackPanel();
                tip.Children.Add(tipText);
                tip.Children.Add(new TextBlock { Text = "Клик — вставить · Shift+клик — только скопировать", Opacity = 0.65, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
                var b = new Border { CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = row, ToolTip = tip };
                b.MouseEnter += delegate { b.Background = Glass.Hover; };
                b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
                b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    try
                    {
                        if (item.Image != null && item.Png != null) { var bi = new BitmapImage(); bi.BeginInit(); bi.StreamSource = new System.IO.MemoryStream(item.Png); bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); Clipboard.SetImage(bi); }
                        else { pendingSelfText = item.Text; pendingSelfTextAt = Environment.TickCount; Clipboard.SetText(item.Text); }
                    }
                    catch { return; }
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { Toast("", "Скопировано", null, -1, accent); return; }
                    if (!IsActive) Native.PasteIntoActiveWindow();
                };
                list.Children.Add(b);
                if (++shown == 3) break;
            }
            if (shown == 0) list.Children.Add(new TextBlock { Text = "Скопируйте что-нибудь — появится здесь", Foreground = Dim, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 50, 0, 0) });
            homeClipRow.Children.Add(list);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
        static extern bool QueryFullProcessImageName(IntPtr proc, uint flags, StringBuilder path, ref uint size);

        // Путь к exe процесса — у самой системы, без перечисления модулей (MainModule) и без снимка всех процессов
        // (Process.ProcessName). Хватает «ограниченного» доступа: путь виден и у программ от имени администратора. null — не вышло
        public static string ProcessExe(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                uint size = (uint)sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) && size > 0 ? sb.ToString(0, (int)size) : null;
            }
            finally { CloseHandle(h); }
        }

        // Источник записей, скопированных из самого острова. До 0.9.8 он назывался «Kapsula» — такие записи в истории
        // показываются под новым именем (ClipMeta)
        const string SelfClipSource = "kapsula.txt";

        // Из какой программы скопировано: название программы владельца буфера (или активного окна), без заголовков окон
        static string ClipSource()
        {
            try
            {
                IntPtr h = GetClipboardOwner();
                if (h == IntPtr.Zero) h = Native.GetForegroundWindow();
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return null;
                if (pid == GetCurrentProcessId()) return SelfClipSource;
                string path = ProcessExe(pid), name = null;
                if (path != null) try { name = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
                if (string.IsNullOrWhiteSpace(name) || name.Length > 32)
                {
                    if (path != null) name = System.IO.Path.GetFileNameWithoutExtension(path);
                    else using (var pr = System.Diagnostics.Process.GetProcessById((int)pid)) name = pr.ProcessName;
                }
                return name.Trim();
            }
            catch { return null; }
        }

        // «Браузер · 5 мин назад», «Word · вчера, 21:59» — время теми же словами, что и в «Уведомлениях»
        static string ClipMeta(ClipItem it)
        {
            string src = it.Source == "Kapsula" ? SelfClipSource : it.Source;
            if (it.At == DateTime.MinValue) return src ?? "";
            string when = NotifAgo(it.At);
            return string.IsNullOrEmpty(src) ? when : src + " · " + when;
        }

        void RenderClips()
        {
            RenderHomeClips();
            RenderClipFilters();
            clipList.Children.Clear();
            // стирать нечего (пусто или всё закреплено) — кнопки «Очистить» нет, а не кнопка, которая ничего не делает
            if (clipClearBtn != null) clipClearBtn.Visibility = clips.Exists(delegate(ClipItem c) { return !c.Pinned; }) ? Visibility.Visible : Visibility.Collapsed;
            if (clips.Count == 0)
            {
                clipList.Children.Add(PetSpot("sleep", 58, 12, "clips"));
                clipList.Children.Add(new TextBlock { Text = "Скопируйте что-нибудь — появится здесь", Foreground = Dim, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center });
                return;
            }
            string filter = clipSearch == null ? "" : clipSearch.Text.Trim().ToLowerInvariant();
            string filterAlt = TextTools.FixLayout(filter).ToLowerInvariant();
            foreach (ClipItem it in clips)
            {
                ClipItem item = it;
                if (filter.Length > 0)
                {
                    // Ищем и по запросу как есть, и по нему же в другой раскладке («лфз» → «kap»).
                    string low = item.Text.ToLowerInvariant();
                    if (low.IndexOf(filter, StringComparison.Ordinal) < 0 && low.IndexOf(filterAlt, StringComparison.Ordinal) < 0) continue;
                }
                if (!ClipPasses(item)) continue;
                if (item.Image != null) { clipList.Children.Add(ClipImageRow(item)); continue; }
                // переносы, табуляции и отступы кода — одним пробелом; 400 знаков хватает на две строки, а «…» ставит сама
                // надпись там, где текст перестал влезать (обрезка на 140-м знаке обрывала слово без «…»)
                string one = System.Text.RegularExpressions.Regex.Replace(item.Text, @"\s+", " ").Trim();
                if (one.Length > 400) one = one.Substring(0, 400);
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                // текст записи (до двух строк), а под ним — откуда и когда скопировано; строка растёт под две строки текста
                var texts = new StackPanel { Margin = new Thickness(14, 4, 6, 4), VerticalAlignment = VerticalAlignment.Center };
                TextBlock titleTb;
                texts.Children.Add(ClipTitle(item, one, out titleTb));
                string meta = ClipMeta(item);
                // знаки — как их видно (по тому же правилу, что и счётчик «Текста»): эмодзи — один знак, а не две половинки,
                // перенос строки CR+LF — тоже один
                meta = (meta.Length > 0 ? meta + " · " : "") + Plural(TextTools.Chars(item.Text), "символ", "символа", "символов");
                if (meta != "") texts.Children.Add(new TextBlock { Text = meta, Foreground = Faint, FontSize = 10.5, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(texts);
                var pin = new TextBlock { Text = "", FontFamily = Icons, FontSize = 12, Foreground = item.Pinned ? accent : Faint, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var pinHit = new Border { Background = Brushes.Transparent, Child = pin, ToolTip = item.Pinned ? "Открепить" : "Закрепить" };
                pinHit.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; item.Pinned = !item.Pinned; SortClips(); RenderClips(); };
                Grid.SetColumn(pinHit, 1);
                row.Children.Add(pinHit);
                var b = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Row, MinHeight = meta != "" ? 42 : 34, Margin = new Thickness(0, 0, 0, 5), Child = row, Cursor = Cursors.Hand };
                // вся запись (с её переносами строк) — в подсказке, но только когда в строке видно не всё: текст не влез
                // в две строки или его переносы и отступы сжались в пробелы. «#F08A4B» подсказкой не повторяется
                var tipText = new TextBlock { Text = TipText(item.Text.Trim()) };
                Ui.Lines(tipText, 12);
                b.ToolTip = tipText;
                bool whole = one == item.Text.Trim();
                b.ToolTipOpening += delegate(object s, ToolTipEventArgs e) { if (whole && !TextCut(titleTb, titleTb.ActualWidth)) e.Handled = true; };
                b.MouseEnter += delegate { b.Background = Glass.Hover; };
                b.MouseLeave += delegate { b.Background = Glass.Fill; };
                b.MouseLeftButtonDown += delegate
                {
                    pendingSelfText = item.Text; pendingSelfTextAt = Environment.TickCount;
                    try { Clipboard.SetText(item.Text); } catch { return; }
                    // Shift+клик — только скопировать, без вставки
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { Toast("", "Скопировано", null, -1, accent); return; }
                    if (!IsActive) Native.PasteIntoActiveWindow();
                };
                clipList.Children.Add(b);
            }
            if (clipList.Children.Count == 0)
                clipList.Children.Add(new TextBlock { Text = "Ничего не найдено", Foreground = Dim, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 70, 0, 0) });
        }

        Border ClipImageRow(ClipItem item)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            var thumbBrush = new ImageBrush(item.Image) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(thumbBrush, BitmapScalingMode.HighQuality);
            row.Children.Add(new Border { Width = 84, Height = 46, CornerRadius = new CornerRadius(8), Background = thumbBrush, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(new TextBlock { Text = item.Text, Foreground = Fg, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
            string imeta = ClipMeta(item);
            if (imeta != "") label.Children.Add(new TextBlock { Text = imeta, Foreground = Faint, FontSize = 10.5, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(label, 1); row.Children.Add(label);
            var pin = new TextBlock { Text = "", FontFamily = Icons, FontSize = 12, Foreground = item.Pinned ? accent : Faint, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var pinHit = new Border { Background = Brushes.Transparent, Child = pin, ToolTip = item.Pinned ? "Открепить" : "Закрепить" };
            pinHit.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; item.Pinned = !item.Pinned; SortClips(); RenderClips(); };
            Grid.SetColumn(pinHit, 2); row.Children.Add(pinHit);
            var b = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Row, Height = 62, Margin = new Thickness(0, 0, 0, 5), Child = row, Cursor = Cursors.Hand };
            b.MouseEnter += delegate { b.Background = Glass.Hover; };
            b.MouseLeave += delegate { b.Background = Glass.Fill; };
            b.MouseLeftButtonDown += delegate
            {
                pendingSelf = item; pendingSelfAt = Environment.TickCount;
                try
                {
                    BitmapSource full = item.Image;
                    if (item.Png != null)
                    {
                        var dec = BitmapDecoder.Create(new System.IO.MemoryStream(item.Png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        full = dec.Frames[0];
                    }
                    Clipboard.SetImage(full);
                }
                catch (Exception ex) { Store.LogError("вставка картинки из буфера", ex); pendingSelf = null; return; }
                // Shift+клик — только скопировать, без вставки (как у текста)
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { Toast("", "Скопировано", null, -1, accent); return; }
                if (!IsActive) Native.PasteIntoActiveWindow();
            };
            return b;
        }

        // Картинка из буфера, которая ещё готовится в фоне. Under — запись, над которой она ляжет в историю: самая свежая
        // в момент копирования (или картинка, что готовится перед ней). Dropped — историю очистили, пока она готовилась:
        // в историю она не ляжет
        class ClipJob { public ClipItem Item, Under; public BitmapSource Img; public bool Dropped; }
        List<ClipJob> clipJobs = new List<ClipJob>();   // по очереди, [0] — та, что готовится сейчас

        void OnClipboardImage()
        {
            // Картинку положили мы сами по клику из истории — просто поднимаем её наверх.
            if (pendingSelf != null && unchecked(Environment.TickCount - pendingSelfAt) < 1500)
            {
                ClipItem p = pendingSelf; pendingSelf = null;
                clips.Remove(p); clips.Insert(0, p); SortClips(); RenderClips();
                return;
            }
            pendingSelf = null;
            BitmapSource img = Clipboard.GetImage();
            if (img == null || (long)img.PixelWidth * img.PixelHeight > 40000000) return;
            // картинку читает фоновый поток — замораживаем (то, что заморозить нельзя, — копией)
            if (!img.IsFrozen)
            {
                if (img.CanFreeze) img.Freeze();
                else { var own = new WriteableBitmap(img); own.Freeze(); img = own; }
            }
            if (ShotLike(img.PixelWidth, img.PixelHeight)) ShotSeen();   // снимок экрана — зверёк щурится от вспышки
            // Windows сообщает об одной скопированной картинке несколько раз — сверяем по отпечатку и не плодим дубли.
            uint hash = ClipHash(img);
            string label = "Изображение " + img.PixelWidth + " × " + img.PixelHeight;
            ClipItem same = clips.Find(delegate(ClipItem c) { return c.Image != null && c.Hash == hash && c.Text == label; });
            if (same != null) { clips.Remove(same); clips.Insert(0, same); SortClips(); RenderClips(); return; }
            // та же картинка ещё готовится — она и появится, второй раз её не готовим
            if (clipJobs.Exists(delegate(ClipJob j) { return !j.Dropped && j.Item.Hash == hash && j.Item.Text == label; })) return;
            // PNG и миниатюра готовятся в фоне: снимок 4K кодируется сотни миллисекунд, и остров всё это время стоял бы.
            // Откуда и когда скопировано — запоминаем сейчас, а в историю запись ляжет туда, где легла бы сразу
            var job = new ClipJob { Img = img, Item = new ClipItem { Text = label, Hash = hash, At = DateTime.Now, Source = ClipSource() } };
            job.Under = clipJobs.Count > 0 ? clipJobs[clipJobs.Count - 1].Item : clips.Find(delegate(ClipItem c) { return !c.Pinned; });
            clipJobs.Add(job);
            if (clipJobs.Count == 1) ClipCook(job);
        }

        // Отпечаток картинки для поиска дублей: размер и до 192 строк, равномерно по высоте, каждая — целиком. Весь кадр
        // не читается (снимок 4K — это 25 МБ), а строк достаточно часто, чтобы два снимка с разной строкой текста не сошлись.
        // Строки — без альфа-канала, как и сама запись: одна картинка в разных форматах буфера даёт один отпечаток
        public static uint ClipHash(BitmapSource img)
        {
            var bgr = new FormatConvertedBitmap(img, PixelFormats.Bgr24, null, 0);
            int w = bgr.PixelWidth, h = bgr.PixelHeight, stride = w * 3;
            uint hash = 2166136261;
            hash = (hash ^ (uint)w) * 16777619;
            hash = (hash ^ (uint)h) * 16777619;
            int rows = Math.Min(h, 192);
            var line = new byte[stride];
            for (int i = 0; i < rows; i++)
            {
                int y = (int)(((long)i * 2 + 1) * h / (2 * rows));
                bgr.CopyPixels(new Int32Rect(0, y, w, 1), line, stride, 0);
                for (int j = 0; j < line.Length; j++) hash = (hash ^ line[j]) * 16777619;
            }
            return hash;
        }

        // Фоновый поток: PNG и миниатюра одной картинки из буфера. Готовая запись уходит в интерфейс (ClipCooked)
        void ClipCook(ClipJob job)
        {
            var t = new Thread(delegate()
            {
                BitmapSource thumb = null;
                byte[] png = null;
                try
                {
                    // Копия без альфа-канала: у картинок из буфера он часто пустой, и они выходят прозрачными.
                    var bgr = new FormatConvertedBitmap(job.Img, PixelFormats.Bgr24, null, 0);
                    // В истории держим сжатый PNG и маленькую миниатюру, а не несжатую картинку: скриншот 4K — это десятки мегабайт.
                    using (var ms = new System.IO.MemoryStream())
                    {
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(bgr));
                        enc.Save(ms);
                        png = ms.ToArray();
                    }
                    double k = Math.Min(1, 200.0 / bgr.PixelWidth);
                    var small = new WriteableBitmap(new TransformedBitmap(bgr, new ScaleTransform(k, k)));
                    small.Freeze();
                    thumb = small;
                }
                catch { png = null; thumb = null; }   // как и раньше: не вышло — картинки в истории просто нет
                finally
                {
                    Dispatcher.BeginInvoke(new Action(delegate { ClipCooked(job, thumb, png); }));
                    EndOwnDispatcher();
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        // В конце короткого фонового потока. Растры WPF (BitmapSource, RenderTargetBitmap, DrawingVisual…) заводят в потоке
        // свой диспетчер со скрытым служебным окном; поток кончается — гасим его, иначе окно и память остаются на каждый
        // такой поток. Свой, а не острова: просто Dispatcher в окне — островной. Нет своего диспетчера — ничего не делает
        static void EndOwnDispatcher()
        {
            System.Windows.Threading.Dispatcher own = System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread);
            if (own != null) own.InvokeShutdown();
        }

        void ClipCooked(ClipJob job, BitmapSource thumb, byte[] png)
        {
            clipJobs.Remove(job);
            if (clipJobs.Count > 0) ClipCook(clipJobs[0]);   // следующая в очереди
            if (thumb == null || png == null || job.Dropped) return;   // не вышло или историю уже очистили
            ClipItem item = job.Item;
            item.Image = thumb; item.Png = png;
            // Над записью, что была самой свежей при копировании: скопированное за это время остаётся выше. Свежих записей
            // тогда не было — под всеми, что появились с тех пор; её саму уже убрали — наверх
            int at = job.Under == null ? clips.Count : clips.IndexOf(job.Under);
            clips.Insert(at < 0 ? 0 : at, item);
            SortClips();
            int imgs = 0;
            for (int i = 0; i < clips.Count; i++)
                if (clips[i].Image != null && !clips[i].Pinned && ++imgs > 8) { clips.RemoveAt(i); i--; }
            RenderClips();
        }

        // ------------------------------------------------------ Чат
        FrameworkElement BuildChatPage()
        {
            var dock = new DockPanel();
            var top = new Grid { Height = 28, Margin = new Thickness(0, 0, 0, 16) };
            chatTopRow = top;
            chatModelLabel =new TextBlock { Foreground = Faint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            top.Children.Add(chatModelLabel);
            var fresh = Btn("Очистить", false, 0, 28, delegate { chatGen++; chatBusy = false; chatHistory.Clear(); chatList.Children.Clear(); RenderChatEmpty(); ChatGrow(); if (Ai.Local) QwenLocal.Forget(); });
            fresh.HorizontalAlignment = HorizontalAlignment.Right;
            top.Children.Add(fresh);
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);

            var input = new Grid { Height = 36, Margin = new Thickness(0, 8, 0, 0) };
            input.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            input.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            input.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            input.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            attachChip = IconBtn("", 36, delegate { AttachFromClipboard(); });
            attachChip.Background = Glass.Fill; attachChip.HorizontalAlignment = HorizontalAlignment.Right;
            attachChip.ToolTip = "Прикрепить картинку из буфера обмена";
            attachChip.BorderBrush = Glass.Rim; attachChip.MouseLeave += delegate { attachChip.Background = pendingImage != null ? Glass.Strong : Glass.Fill; attachChip.BorderBrush = Glass.Rim; };
            Grid.SetColumn(attachChip, 3); input.Children.Add(attachChip);
            var field = new Grid();
            var hint = new TextBlock { Text = "Спросите что-нибудь…", Foreground = Faint, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, 1) };
            chatBox = MakeTextBox(false);
            chatBox.TextChanged += delegate { hint.Visibility = chatBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            chatBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { SendChat(); e.Handled = true; } };
            field.Children.Add(hint); field.Children.Add(chatBox);
            input.Children.Add(new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 0, 14, 0), Child = field });
            var mic = IconBtn("", 36, delegate { DictateInto(chatBox); });
            mic.Background = Glass.Fill; mic.HorizontalAlignment = HorizontalAlignment.Right; mic.ToolTip = "Диктовка Windows (Win+H)";
            mic.BorderBrush = Glass.Rim; mic.MouseLeave += delegate { mic.Background = Glass.Fill; mic.BorderBrush = Glass.Rim; };
            Grid.SetColumn(mic, 1); input.Children.Add(mic);
            var send = IconBtn("", 36, delegate { SendChat(); });
            send.Background = Glass.Fill; send.HorizontalAlignment = HorizontalAlignment.Right; send.ToolTip = "Отправить (Enter)";
            send.BorderBrush = Glass.Rim; send.MouseLeave += delegate { send.Background = Glass.Fill; send.BorderBrush = Glass.Rim; };
            Grid.SetColumn(send, 2); input.Children.Add(send);
            DockPanel.SetDock(input, Dock.Bottom);
            dock.Children.Add(input);
            chatInputRow = input;

            // Строка сайтов (режим «без ключа»): Duck.ai, DeepSeek, Gemini и «В окне»
            // Дорожка сайтов и «В окне» — в своих колонках: своих сайтов бывает много, тогда дорожка листается колёсиком
            // вбок, а не заезжает под «В окне» и за край острова
            webRow = new Grid { Height = 30, Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
            webRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            webRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            webChips = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            var chipScroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = webChips };
            chipScroll.ScrollChanged += delegate { FadeScrollEdges(chipScroll, false, 24); };   // не влезает — край тает, а не режет сайт посреди букв
            chipScroll.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) { e.Handled = true; chipScroll.ScrollToHorizontalOffset(chipScroll.HorizontalOffset - e.Delta / 3.0); };
            webRow.Children.Add(chipScroll);
            var detach = Btn("↗  В окне", false, 0, 28, delegate { OpenWebInWindow(); });
            detach.HorizontalAlignment = HorizontalAlignment.Right;
            detach.Margin = new Thickness(8, 0, 0, 0);
            detach.ToolTip = "Открыть этот чат отдельным окном";
            Grid.SetColumn(detach, 1);
            webRow.Children.Add(detach);
            DockPanel.SetDock(webRow, Dock.Top);
            dock.Children.Add(webRow);

            var body = new Grid();
            chatBody = body;
            chatEmpty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            body.Children.Add(chatEmpty);
            chatList = new StackPanel();
            chatScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = chatList };
            chatScroll.ScrollChanged += delegate { FadeScrollEdges(chatScroll, true, 16); };   // не влезает — край тает, а не режет строку посреди букв
            body.Children.Add(chatScroll);
            dock.Children.Add(body);
            return dock;
        }

        // Зверёк для пустых мест интерфейса: стоит по центру над подписью, настроение — по ситуации
        FrameworkElement PetSpot(string mood, double top, double bottom) { return PetSpot(mood, top, bottom, "spot"); }

        FrameworkElement PetSpot(string mood, double top, double bottom, string context)
        {
            var pet = new PetView(2.6, Ink);
            pet.Mood(mood);
            pet.Context = context;   // своё поведение и свои случайные сценки в каждом месте
            pet.Root.HorizontalAlignment = HorizontalAlignment.Center;
            pet.Root.Margin = new Thickness(pet.Root.Children.Count > 1 ? 14 : 0, top, 0, bottom);   // сдвиг вправо уравновешивает место под значок
            return pet.Root;
        }

        // Duck.ai открывается окном без адресной строки (так умеет Edge); не вышло — обычной вкладкой браузера.
        // Kapsula только открывает сайт: переписка идёт в нём и хранится в браузере.
        void OpenDuckAi()
        {
            try { System.Diagnostics.Process.Start("msedge.exe", "--app=https://duck.ai"); }
            catch { try { System.Diagnostics.Process.Start("https://duck.ai"); } catch { } }
            SetState(0);
        }

        // ---- Duck.ai во встроенном браузере. Окно браузера лежит поверх страницы «Чат» и появляется, когда панель
        // раскрылась и остановилась; при любом движении панели оно прячется.
        FrameworkElement chatTopRow, chatInputRow, chatBody;
        Grid webRow;
        StackPanel webChips;
        MiniBrowser duck;

        // Сайты нейросетей, которые открываются прямо во вкладке без ключа. Входить в аккаунт (где он нужен) — на самом сайте.
        // Свои сайты добавляются кнопкой «+» и хранятся как «имя~адрес¦…»; правый клик по своему сайту — убрать
        static string[] WebNames { get { return WebSites(0); } }
        static string[] WebUrls { get { return WebSites(1); } }
        static string[] WebSites(int part)
        {
            var res = new List<string>(part == 0 ? new string[] { "Duck.ai", "DeepSeek", "Gemini" } : new string[] { "https://duck.ai/", "https://chat.deepseek.com/", "https://gemini.google.com/app" });
            foreach (string s in Store.Get("webSites").Split(new char[] { '¦' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = s.Split('~');
                if (p.Length == 2) res.Add(p[part]);
            }
            return res.ToArray();
        }
        static int WebIndex() { int i; return int.TryParse(Store.Get("webChat"), out i) && i >= 0 && i < WebUrls.Length ? i : 0; }

        void RenderWebRow()
        {
            webChips.Children.Clear();
            int cur = WebIndex();
            var track = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < WebNames.Length; i++)
            {
                int idx = i;
                bool on = i == cur;
                // длинное имя своего сайта — не шире 120 точек, с «…»; целиком — в подсказке
                var chip = new Border { Height = 24, CornerRadius = new CornerRadius(12), Padding = new Thickness(13, 0, 13, 1), Background = on ? (Brush)Glass.Strong : Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = WebNames[i],
                    Child = new TextBlock { Text = WebNames[i], FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = on ? Fg : Dim, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 120, TextTrimming = TextTrimming.CharacterEllipsis } };
                Ui.Seg(chip, on);
                chip.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    Store.Set("webChat", idx.ToString());
                    if (duck != null) duck.Go(WebUrls[idx]);
                    RenderWebRow();
                };
                if (i >= 3)
                {
                    chip.ToolTip = WebNames[i] + " · " + WebUrls[i] + " · правый клик — убрать";
                    chip.MouseRightButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; RemoveWebSite(idx - 3); };
                }
                track.Children.Add(chip);
            }
            var plus = new Border { Height = 24, Width = 28, CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Добавить свой сайт",
                Child = new TextBlock { Text = ((char)0xE710).ToString(), FontFamily = Icons, FontSize = 10, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            plus.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; AddWebSite(); };
            track.Children.Add(plus);
            webChips.Children.Add(new Border { CornerRadius = new CornerRadius(14), Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), Padding = new Thickness(2), Child = track });
        }

        // Тот же сайт — отдельным окном Edge без адресной строки; вход в аккаунт там общий с Edge
        void OpenWebInWindow()
        {
            string url = duck != null && duck.Url != null ? duck.Url : WebUrls[WebIndex()];
            try { System.Diagnostics.Process.Start("msedge.exe", "--app=" + url); }
            catch { try { System.Diagnostics.Process.Start(url); } catch { } }
            SetPinned(false);
            SetState(0);
        }

        // «спроси …» из командной строки: открыть «Чат» и передать туда вопрос
        int holdOpenUntil;
        string duckAsk;

        void AskInChat(string text)
        {
            holdOpenUntil = Environment.TickCount + 20000;   // курсор не над островом — не закрываться сразу
            SetState(2);
            ShowPage(PChat);
            if (Ai.Duck) { duckAsk = text; return; }
            chatBox.Text = text;
            SendChat();
        }

        void NewDuck()
        {
            duck = new MiniBrowser(this, WebUrls[WebIndex()]);
            duck.Changed = delegate { if (page == PChat) RenderChatEmpty(); };
        }

        void DuckTick()
        {
            if (Demo) return;   // в демо сайт чата не открываем
            bool want = Ai.Duck && state == 2 && page == PChat && !hiddenFs && !autoHidden
                && so[2].X > 0.55 && Math.Abs(sw.X - sw.Target) < 24 && Math.Abs(sy.X - sy.Target) < 3;
            if (!want)
            {
                if (duck != null) duck.Hide();
                // Чатом уже пользовались — грузим страницу заранее, как только открылась панель: вкладка откроется без ожидания
                else if (Ai.Duck && state == 2 && Store.Get("duckUsed") == "1") { NewDuck(); duck.Warm(Ink.Color); }
                return;
            }
            FrameworkElement pg = chatBody ?? pages[PChat];   // браузер лежит под строкой сайтов
            if (pg.ActualWidth < 50 || pg.ActualHeight < 50 || PresentationSource.FromVisual(pg) == null) return;
            if (duck == null) NewDuck();
            if (duck.Error != null) return;
            if (Store.Get("duckUsed") != "1") Store.Set("duckUsed", "1");
            Point a = pg.PointToScreen(new Point(0, 0)), b = pg.PointToScreen(new Point(pg.ActualWidth, pg.ActualHeight));
            if (duckAsk != null && duck.Visible) { duck.Ask(duckAsk); duckAsk = null; }
            if (TestDuckAsk != null && duck.Visible && duck.Loaded) { duck.Ask(TestDuckAsk, true); TestDuckAsk = null; }
            // Пока панель ещё раскрывается, окно браузера показываем сразу, но не ниже её нынешнего края: страница
            // «выезжает» вместе с панелью, а не появляется после паузы.
            double edge = (Top + (sy.X + sh.X - 16) * Scale) * dpi;
            int bh = (int)Math.Round(Math.Min(b.Y, edge) - a.Y);
            duck.Place((int)Math.Round(a.X), (int)Math.Round(a.Y), (int)Math.Round(b.X - a.X), (int)Math.Round(b.Y - a.Y), bh, (int)Math.Round(18 * Scale * dpi), Ink.Color);
        }

        void RenderChatEmpty()
        {
            if (Ai.Duck)
            {
                // Вся страница отдана браузеру; под ним — подпись на случай, если он ещё грузится или не запустился
                chatTopRow.Visibility = chatInputRow.Visibility = chatScroll.Visibility = Visibility.Collapsed;
                webRow.Visibility = Visibility.Visible;
                RenderWebRow();
                chatEmpty.Children.Clear();
                chatEmpty.Visibility = Visibility.Visible;
                if (Demo)
                {
                    // демо: сайт не открываем — вместо него зверёк и что здесь будет
                    chatEmpty.Children.Add(PetSpot("idle", 0, 12, "chat"));
                    chatEmpty.Children.Add(new TextBlock { Text = "Здесь откроется " + WebNames[WebIndex()] + " — без ключа и без входа", Foreground = Dim, FontSize = 13, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 });
                    return;
                }
                bool bad = duck != null && duck.Error != null;
                // страница уже загружена — под окном браузера ничего не пишем, иначе при каждом открытии мелькает «Открываю…»
                if (!bad && duck != null && duck.Loaded) return;
                chatEmpty.Children.Add(PetSpot(bad ? "sad" : "think", 0, 12));
                chatEmpty.Children.Add(new TextBlock { Text = bad ? duck.Error : "Открываю " + WebNames[WebIndex()] + "…", Foreground = Dim, FontSize = 13, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 });
                if (bad)
                {
                    // отдельным окном выбранный сайт открывает «↗ В окне» в строке сайтов — второй такой кнопки здесь не нужно
                    chatEmpty.Children.Add(new TextBlock { Text = WebNames[WebIndex()] + " можно открыть отдельным окном кнопкой «↗ В окне» или выбрать в настройках Claude либо Gemini со своим ключом.", Foreground = Faint, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 440, Margin = new Thickness(0, 6, 0, 12) });
                    var row2 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                    row2.Children.Add(Btn("Настройки…", false, 0, 30, delegate { OpenSettingsFor("chat"); }));   // сразу на «Кто отвечает в чате»
                    chatEmpty.Children.Add(row2);
                }
                return;
            }
            chatTopRow.Visibility = chatInputRow.Visibility = chatScroll.Visibility = Visibility.Visible;
            webRow.Visibility = Visibility.Collapsed;
            bool key = Ai.Key() != "";
            chatModelLabel.Text = key ? Ai.Label : "Duck.ai · без ключа";
            chatEmpty.Children.Clear();
            chatEmpty.Visibility = chatHistory.Count == 0 && chatList.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            chatEmpty.Children.Add(PetSpot(key ? "idle" : "sleep", 0, 12));
            if (key)
            {
                chatEmpty.Children.Add(new TextBlock { Text = "Спросите о чём угодно — ответит " + Ai.ProviderName + ".", Foreground = Dim, FontSize = 13, TextAlignment = TextAlignment.Center });
                chatEmpty.Children.Add(new TextBlock { Text = "Разговор хранится только в памяти и стирается кнопкой «Очистить».", Foreground = Faint, FontSize = 11.5, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
            }
            else
            {
                chatEmpty.Children.Add(new TextBlock { Text = "Без ключа — Duck.ai: бесплатно, без входа, нейросеть выбирается там же.", Foreground = Dim, FontSize = 13, TextAlignment = TextAlignment.Center });
                chatEmpty.Children.Add(new TextBlock { Text = "Откроется отдельным окном. Чтобы отвечать прямо здесь, добавьте свой ключ " + Ai.ProviderName + " API.", Foreground = Faint, FontSize = 11.5, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 12) });
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                row.Children.Add(Btn("Открыть Duck.ai", false, 0, 30, delegate { OpenDuckAi(); }));
                var open = Btn("Свой ключ…", false, 0, 30, delegate { OpenSettingsFor("key"); });   // сразу на строку ключа этой нейросети
                open.Margin = new Thickness(8, 0, 0, 0);
                row.Children.Add(open);
                chatEmpty.Children.Add(row);
            }
        }

        TextBlock AddBubble(bool user, string text)
        {
            var tb = new TextBlock { Text = text, Foreground = Fg, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 18 };
            var b = new Border
            {
                Background = user ? Glass.Strong : Glass.Fill, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 7, 12, 8), Child = tb,
                HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Left, MaxWidth = user ? 400 : 480,
                Margin = new Thickness(user ? 60 : 0, 0, 0, 8), Cursor = Cursors.Hand, ToolTip = "Нажмите, чтобы скопировать"
            };
            b.MouseLeftButtonDown += delegate { try { Clipboard.SetText(tb.Text); Toast("", "Скопировано", null, -1, accent); } catch { } };
            chatList.Children.Add(b);
            // сообщение появляется мягко: проявляется и чуть подъезжает снизу
            var rise = new TranslateTransform(0, 10);
            b.RenderTransform = rise;
            b.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            chatEmpty.Visibility = Visibility.Collapsed;
            ChatGrow();
            return tb;
        }

        // Вложение: картинка из буфера обмена (например, только что сделанный снимок области).
        void AttachFromClipboard()
        {
            try
            {
                if (pendingImage != null) { SetAttachment(null); return; }
                if (!Clipboard.ContainsImage()) { Toast("", "Сначала скопируйте картинку или сделайте снимок", null, -1, null); return; }
                BitmapSource img = Clipboard.GetImage();
                if (img == null) return;
                BitmapSource src = new FormatConvertedBitmap(img, PixelFormats.Bgr24, null, 0);
                // Длинная сторона не больше 1568 точек: больше модели не нужно, а запрос выходит заметно дороже.
                double k = Math.Min(1, 1568.0 / Math.Max(src.PixelWidth, src.PixelHeight));
                if (k < 1) src = new TransformedBitmap(src, new ScaleTransform(k, k));
                using (var ms = new System.IO.MemoryStream())
                {
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(src));
                    enc.Save(ms);
                    SetAttachment(Convert.ToBase64String(ms.ToArray()));
                }
            }
            catch (Exception ex) { Store.LogError("вложение в чат", ex); Toast("", "Не удалось прикрепить картинку", null, -1, null); }
        }

        void SetAttachment(string b64)
        {
            pendingImage = b64;
            attachChip.Background = b64 != null ? Glass.Strong : Glass.Fill;
            attachChip.ToolTip = b64 != null ? "Картинка прикреплена — нажмите, чтобы убрать" : "Прикрепить картинку из буфера обмена";
            ((TextBlock)attachChip.Child).Foreground = b64 != null ? accent : Fg;
        }

        // Действие ИИ над текстом из буфера: результат кладётся обратно в буфер.
        void AiText(string task)
        {
            if (chatBusy) return;
            string key = Ai.Key();
            if (key == "") { TextSay(Ai.Local ? "Qwen ещё не скачан — скачайте модель в настройках" : "Нужен ключ нейросети — добавьте в настройках"); return; }
            string text;
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { return; }
            if (text.Trim().Length == 0) { TextSay("В буфере нет текста"); return; }
            if (text.Length > 60000) { TextSay("Текст слишком длинный для одного запроса"); return; }
            chatBusy = true;
            if (textSayTimer != null) textSayTimer.Stop();   // прежняя подпись не должна через миг сменить «работает…» на текст буфера
            textPreview.ToolTip = null;
            textPreview.Text = Ai.ProviderName + " работает…";
            textPreview.Foreground = Dim;
            string model = Ai.Model();
            var msgs = new List<ChatMsg> { new ChatMsg { Role = "user", Text = "Задача: " + task + "\n\nТекст:\n" + text } };
            const string sys = "Ты выполняешь одно преобразование текста. Верни только результат — без пояснений, вступлений, кавычек и разметки. Сохраняй абзацы и переносы строк исходного текста.";
            var sb = new StringBuilder();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = Ai.Send(key, model, msgs, sys, delegate(string piece) { lock (sb) sb.Append(piece); });
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    chatBusy = false;
                    string result;
                    lock (sb) result = sb.ToString().Trim();
                    if (err != null || result.Length == 0) { TextSay(err ?? "Пустой ответ"); return; }   // ошибка видна в карточке, а не «работает…» молча сменяется старым текстом
                    try { Clipboard.SetText(result); } catch { }
                    RenderTextPreview();
                    Toast("", "Готово — результат в буфере", null, -1, accent);
                }));
            });
        }

        void SendChat()
        {
            string q = chatBox.Text.Trim();
            if (q.Length == 0 || chatBusy) return;
            string key = Ai.Key();
            if (key == "") { RenderChatEmpty(); Toast("", "Сначала добавьте ключ нейросети", null, -1, null); return; }
            chatBox.Text = "";
            string image = pendingImage;
            SetAttachment(null);
            chatHistory.Add(new ChatMsg { Role = "user", Text = q, ImageB64 = image });
            AddBubble(true, image != null ? "[картинка] " + q : q);
            TextBlock answer = AddBubble(false, "Думаю");
            answer.Foreground = Dim;
            chatBusy = true;
            int gen = chatGen;
            string model = Ai.Model();
            var snapshot = new List<ChatMsg>(chatHistory);
            var sb = new StringBuilder();
            // Ответ появляется плавно, как будто его печатают, — даже если нейросеть прислала весь текст одним куском.
            // Пока ответа нет, после «Думаю» бегут точки.
            int shown = 0;
            bool finished = false;
            // Зверёк сидит в сообщении и думает, пока нейросеть не начала отвечать
            var thinker = new PetView(1.5, Ink);
            thinker.Context = "chat";
            thinker.Mood("think");
            thinker.Root.Margin = new Thickness(0, 0, 4, 0);
            var bubble = answer.Parent as Border;
            if (bubble != null)
            {
                // DockPanel, а не StackPanel в строку: тот даёт тексту бесконечную ширину, и ответ не переносился, а
                // обрезался краем сообщения. Здесь ответ получает оставшуюся ширину и переносится по словам.
                var waitRow = new DockPanel();
                bubble.Child = null;
                DockPanel.SetDock(thinker.Root, Dock.Left);
                thinker.Root.VerticalAlignment = VerticalAlignment.Top;
                waitRow.Children.Add(thinker.Root); waitRow.Children.Add(answer);
                bubble.Child = waitRow;
            }
            var type = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            type.Tick += delegate
            {
                if (gen != chatGen) { type.Stop(); return; }
                if (sb.Length == 0) { if (finished) type.Stop(); return; }   // пока ответа нет, в сообщении думает зверёк
                if (thinker.Root.Visibility == Visibility.Visible) thinker.Root.Visibility = Visibility.Collapsed;
                if (shown >= sb.Length) { if (finished) type.Stop(); return; }
                // чем больше текста ждёт показа, тем быстрее печатаем: короткий ответ идёт по буквам, длинный не тянется
                int left = sb.Length - shown;
                shown += Math.Max(1, Math.Min(left, left / 14 + 1));
                answer.Foreground = Fg;
                answer.Text = sb.ToString(0, shown);
                ChatGrow();
            };
            type.Start();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err = Ai.Send(key, model, snapshot, null, delegate(string piece)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { if (gen == chatGen) sb.Append(piece); }));
                });
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (gen != chatGen) return;
                    chatBusy = false;
                    finished = true;
                    if (err == null && sb.Length > 0) { chatHistory.Add(new ChatMsg { Role = "assistant", Text = sb.ToString() }); return; }
                    // Неудача: убираем вопрос из истории, чтобы следующий запрос не начинался с двух сообщений пользователя подряд.
                    type.Stop();
                    chatHistory.RemoveAt(chatHistory.Count - 1);
                    thinker.Root.Visibility = Visibility.Visible;
                    thinker.Mood("sad");   // не получилось — зверёк огорчён
                    thinker.Root.Margin = new Thickness(0, 0, 8, 0);
                    answer.Foreground = Dim;
                    answer.Text = (sb.Length > 0 ? sb + "\n\n" : "") + (err ?? "Пустой ответ.");
                    ChatGrow();
                }));
            });
        }

        // ----------------------------------------------------- голосовой ввод
        // Используется встроенная диктовка Windows (Win+H): она понимает русский и не требует стороннего ключа.
        static void PressWinH()
        {
            Native.Key(0x5B, false); Native.Key(0x48, false); Native.Key(0x48, true); Native.Key(0x5B, true);
        }

        void DictateInto(TextBox box)
        {
            SetNoActivate(false);
            Activate();
            box.Focus();
            Keyboard.Focus(box);
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            t.Tick += delegate { t.Stop(); PressWinH(); };
            t.Start();
        }

        // Диктовка «в никуда»: открывается строка ввода, после Enter текст вставляется в окно, где вы работали.
        void Dictate()
        {
            if (state != 4) ToggleCommand();
            dictating = true;
            UpdateCmd();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            t.Tick += delegate { t.Stop(); if (state == 4) PressWinH(); };
            t.Start();
        }

        void OpenChat()
        {
            ShowPage(PChat);
            if (state != 2) SetState(2);
            SetNoActivate(false);
            Activate();
            chatBox.Focus();
            Keyboard.Focus(chatBox);
        }

        public void SaveClaudeKey(string key)
        {
            Secrets.SetKey(key);
            RenderChatEmpty();
        }

        public void SetClaudeModel(string id)
        {
            Store.Set("claudeModel", id);
            RenderChatEmpty();
        }

        void PasteText(string text)
        {
            try { Clipboard.SetText(text); } catch { return; }
            // Вставляем чуть позже: фокус должен успеть вернуться в прежнее окно.
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            t.Tick += delegate { t.Stop(); Native.PasteIntoActiveWindow(); };
            t.Start();
        }

        // ------------------------------------------------------ Полка
        FrameworkElement BuildShelfPage()
        {
            var top = new Grid { Height = 30, Margin = new Thickness(0, 0, 0, 10) };
            // «Готово: архив в «Загрузках»…» не обрывается на полуслове: мелкая подпись в две строки по 13 точек (26,5) —
            // по высоте ряда конструктора (26); целиком она и в подсказке (ShelfSay)
            shelfHint = new TextBlock { Text = ShelfHintDefault, Foreground = Faint, FontSize = 10.5, LineHeight = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 300, 0) };
            Ui.Lines(shelfHint, 2);
            top.Children.Add(shelfHint);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            // кнопки по 26 точек — по высоте ряда конструктора, иначе низ капсул срезался бы
            var zipAll = shelfZipBtn = Btn("В архив", false, 0, 26, delegate { if (shelf.Count > 0) { string[] all2 = shelf.ToArray(); ShelfJob("Архив в «Загрузках»", delegate { return ZipAll(all2); }); } });
            zipAll.Margin = new Thickness(0, 0, 6, 0);
            zipAll.ToolTip = "Сложить все файлы полки в один ZIP в папку «Загрузки»";
            btns.Children.Add(zipAll);
            var all = shelfAllBtn = Btn("Перетащить все", false, 0, 26, delegate { if (shelf.Count > 0) DragOut(shelf.ToArray()); });
            all.Margin = new Thickness(0, 0, 6, 0);
            all.ToolTip = "Зажмите и тяните в нужное окно";
            btns.Children.Add(all);
            var toPhone = shelfPhoneBtn = Btn("На телефон", false, 0, 26, delegate { if (shelf.Count > 0) Phone.Share(this, shelf.ToArray()); else Phone.ShowQr(this, null); });
            toPhone.Margin = new Thickness(0, 0, 6, 0);
            toPhone.ToolTip = "Открыть файлы с полки на телефоне по QR-коду (та же сеть Wi-Fi)";   // на пустой полке — про пульт (RenderShelf)
            btns.Children.Add(toPhone);
            shelfClearBtn = Btn("Очистить", false, 0, 26, delegate { shelf.Clear(); SaveShelf(); RenderShelf(); });
            btns.Children.Add(shelfClearBtn);
            top.Children.Add(btns);
            btns.SizeChanged += delegate { shelfHint.Margin = new Thickness(4, 0, btns.ActualWidth + 8, 0); };   // подпись не заезжает под кнопки

            var body = new Grid();
            shelfEmpty = new TextBlock { Text = "Перетащите файлы на остров — они лягут на полку", Foreground = Dim, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 40, 0, 0) };
            // над подписью пустой полки — зверёк; виден вместе с ней
            var shelfPet = PetSpot("idle", 0, 44, "shelf");
            shelfPet.VerticalAlignment = VerticalAlignment.Center;
            shelfEmpty.IsVisibleChanged += delegate { shelfPet.Visibility = shelfEmpty.Visibility; };
            var zone = new Rectangle { Stroke = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x40)), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection(new double[] { 5, 4 }), RadiusX = 18, RadiusY = 18, Fill = Brushes.Transparent };
            body.Children.Add(zone);
            body.Children.Add(shelfEmpty);
            body.Children.Add(shelfPet);
            shelfPanel = new WrapPanel { Margin = new Thickness(10, 10, 2, 2) };
            var shelfScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = shelfPanel };
            shelfScroll.ScrollChanged += delegate { FadeScrollEdges(shelfScroll, true, 16); };   // не влезает — край тает, а не режет плитку посреди букв
            body.Children.Add(shelfScroll);
            var shb = PageBoard(PShelf, "shelf", 1, 9, 8);
            shb.Add("top", "Кнопки полки", top, 0, 0, 1, 1, false);
            shb.Add("files", "Файлы", body, 0, 1, 1, 8, false);
            return FinishBoard(shb);
        }

        void LoadShelf()
        {
            foreach (string p in Store.Get("shelf").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                if (System.IO.File.Exists(p) || System.IO.Directory.Exists(p)) shelf.Add(p);
        }

        void SaveShelf() {
            UpdateShelfBadge(); Store.Set("shelf", string.Join("|", shelf.ToArray())); }

        Border shelfBadge;
        TextBlock shelfBadgeText;

        void UpdateShelfBadge()
        {
            if (shelfBadge == null) return;
            shelfBadge.Visibility = shelf.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            shelfBadgeText.Text = shelf.Count > 99 ? "99+" : shelf.Count.ToString();
            shelfBadge.ToolTip = "Файлов на полке: " + shelf.Count;
            if (state == 2) Dispatcher.BeginInvoke(new Action(delegate { MoveTabGlow(false); }), DispatcherPriority.Loaded);
        }

        void RenderShelf()
        {
            shelfPanel.Children.Clear();
            // удалённые и перенесённые файлы с полки убираем и сразу запоминаем это; число на вкладке — по тому, что осталось
            if (shelf.RemoveAll(delegate(string p) { return !System.IO.File.Exists(p) && !System.IO.Directory.Exists(p); }) > 0) SaveShelf(); else UpdateShelfBadge();
            shelfEmpty.Visibility = shelf.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            // на пустой полке «В архив», «Перетащить все» и «Очистить» ничего бы не сделали — их нет, и подсказки
            // про действия с файлами тоже; «На телефон» остаётся: открывает пульт по QR-коду
            bool any = shelf.Count > 0;
            var v = any ? Visibility.Visible : Visibility.Collapsed;
            if (shelfZipBtn != null) { shelfZipBtn.Visibility = v; shelfAllBtn.Visibility = v; shelfClearBtn.Visibility = v; }
            if (shelfPhoneBtn != null)
            {
                shelfPhoneBtn.ToolTip = any ? "Открыть файлы с полки на телефоне по QR-коду (та же сеть Wi-Fi)" : "Открыть пульт на телефоне по QR-коду (та же сеть Wi-Fi)";
                shelfPhoneBtn.Margin = new Thickness(0, 0, any ? 6 : 0, 0);   // оставшись одна, кнопка стоит вровень с правым краем, как «Очистить»
            }
            if (shelfHint != null && (shelfHintTimer == null || !shelfHintTimer.IsEnabled)) shelfHint.Text = any ? ShelfHintDefault : "";
            foreach (string sp in shelf)
            {
                string path = sp;
                var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                ImageSource icon = Shell.IconFor(path);
                if (icon != null)
                {
                    var img = new Image { Source = icon, Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Center };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    col.Children.Add(img);
                }
                else col.Children.Add(new TextBlock { Text = "", FontFamily = Icons, FontSize = 28, Foreground = Amber, HorizontalAlignment = HorizontalAlignment.Center });
                // Имя — в две строки; длинное сокращается «…» в середине: остаются начало и расширение («Очень длинно…» /
                // «нная).pdf»). Невидимый пробел за «…» даёт перенос прямо там — хвост с расширением уходит во вторую
                // строку целиком, а не по буквам. У корня диска («D:\») имени нет — показываем сам путь.
                string fname = System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar, '/'));
                if (fname.Length == 0) fname = path;
                var nameTb = new TextBlock { Text = Ui.MiddleEllipsis(fname, 22).Replace("…", "…" + (char)0x200B), Foreground = Fg, FontSize = 11.5, TextAlignment = TextAlignment.Center, Margin = new Thickness(4, 6, 4, 0) };
                Ui.Lines(nameTb, 2);
                col.Children.Add(nameTb);
                var cell = new Grid();
                cell.Children.Add(col);
                var x = new TextBlock { Text = "", FontFamily = Icons, FontSize = 9, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var xHit = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Brushes.Transparent, Child = x, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 3, 0), ToolTip = "Убрать с полки" };
                xHit.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; shelf.Remove(path); SaveShelf(); RenderShelf(); };
                cell.Children.Add(xHit);
                var b = new Border { Width = 98, Height = 96, CornerRadius = Ui.Row, Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 8), Child = cell, Cursor = Cursors.Hand,
                    ToolTip = path + "\n" + (ShelfIsImage(path) && !System.IO.Directory.Exists(path) ? "Правый клик — сжать в ZIP, сохранить как JPG или PNG, уменьшить, распознать текст" : "Правый клик — открыть, показать в папке, сжать в ZIP") };   // «клик», как в подписи над полкой
                b.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ShelfMenu(path); };
                b.MouseEnter += delegate { b.Background = Glass.Hover; };
                b.MouseLeave += delegate { b.Background = Glass.Fill; };
                b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; dragArmed = path; dragFrom = e.GetPosition(this); };   // файл тянут с полки, а не весь остров
                b.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (e.LeftButton != MouseButtonState.Pressed || dragArmed != path) return;
                    Point p = e.GetPosition(this);
                    if (Math.Abs(p.X - dragFrom.X) + Math.Abs(p.Y - dragFrom.Y) < 6) return;
                    dragArmed = null;
                    DragOut(new string[] { path });
                };
                shelfPanel.Children.Add(b);
            }
        }

        // Вытаскивание файлов с полки в другое окно. После удачного переноса файл с полки уходит.
        void DragOut(string[] paths)
        {
            selfDrag = true;
            try
            {
                var data = new DataObject(DataFormats.FileDrop, paths);
                DragDropEffects eff = DragDrop.DoDragDrop(this, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link);
                if (eff != DragDropEffects.None)
                {
                    foreach (string p in paths) shelf.Remove(p);
                    SaveShelf();
                    RenderShelf();
                }
            }
            catch { }
            finally { selfDrag = false; }
        }

        void OnFileDragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (selfDrag || !e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.None; return; }
            e.Effects = DragDropEffects.Copy;
            if (page != PShelf) ShowPage(PShelf);
            if (state != 2) SetState(2);
            DropOver(e);   // зоны «На полку», «В ярлыки», «В чат»
        }

        void OnFileDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (selfDrag) return;
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) { DropHide(); return; }
            DropDone(files);
        }

        // Значение отметки CanIncludeInClipboardHistory: DWORD, 0 — «в журнал не класть», 1 — «можно». WPF отдаёт такой
        // формат потоком (MemoryStream), бывает — массивом байтов или числом. Прочитать не вышло — не запоминаем: сама
        // отметка есть, а пароль в истории хуже пропущенной записи
        public static bool ClipNoHistory(object v)
        {
            try
            {
                if (v is int) return (int)v == 0;
                if (v is uint) return (uint)v == 0;
                byte[] b = v as byte[];
                var s = v as System.IO.Stream;
                if (s != null)
                {
                    if (s.CanSeek) s.Position = 0;
                    b = new byte[4];
                    int got = 0, n;
                    while (got < 4 && (n = s.Read(b, got, 4 - got)) > 0) got += n;
                    if (got < 4) return true;
                }
                return b == null || b.Length < 4 || BitConverter.ToInt32(b, 0) == 0;
            }
            catch { return true; }
        }

        void SortClips()
        {
            var pinned = clips.FindAll(delegate(ClipItem c) { return c.Pinned; });
            var rest = clips.FindAll(delegate(ClipItem c) { return !c.Pinned; });
            clips.Clear(); clips.AddRange(pinned); clips.AddRange(rest);
        }

        void OnClipboard()
        {
            try
            {
                // Менеджеры паролей помечают так секреты — их не запоминаем. CanIncludeInClipboardHistory = 0 — отметка Windows
                // «не класть в журнал буфера» (Win+V): её ставят и браузеры для паролей, а история острова — такой же журнал
                if (Store.Get("clipSecrets") != "0" && (Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing") || Clipboard.ContainsData("Clipboard Viewer Ignore")
                    || Clipboard.ContainsData("CanIncludeInClipboardHistory") && ClipNoHistory(Clipboard.GetData("CanIncludeInClipboardHistory")))) return;   // пароли из менеджеров паролей
                if (!Clipboard.ContainsText())
                {
                    if (Clipboard.ContainsImage()) OnClipboardImage();
                    return;
                }
                string t = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(t) || t.Length > 20000) return;
                ClipItem existing = clips.Find(delegate(ClipItem c) { return c.Image == null && c.Text == t; });
                // Запись вернули в буфер мы сами кликом из истории — откуда она скопирована, не меняем (как у картинок)
                bool self = existing != null && t == pendingSelfText && unchecked(Environment.TickCount - pendingSelfTextAt) < 1500;
                if (existing != null) clips.Remove(existing); else existing = new ClipItem { Text = t };
                existing.At = DateTime.Now;
                string src = self ? null : ClipSource();
                // Владелец буфера — сама kapsula.txt: прежний источник записи не перебиваем, «kapsula.txt» — только у новых
                if (src != null && (src != SelfClipSource || string.IsNullOrEmpty(existing.Source))) existing.Source = src;
                clips.Insert(0, existing);
                SortClips();
                while (clips.Count > 40) { int last = clips.FindLastIndex(delegate(ClipItem c) { return !c.Pinned; }); if (last < 0) break; clips.RemoveAt(last); }
                RenderClips();
                if (page == PText) RenderTextPreview();
            }
            catch { }
        }

        // ------------------------------------------------------ Текст
        FrameworkElement BuildTextPage()
        {
            // две строки и «…»; весь текст из буфера — в подсказке карточки (RenderTextPreview)
            textPreview = new TextBlock { Foreground = Fg, FontSize = 12.5, LineHeight = 17 };
            Ui.Lines(textPreview, 2);
            textCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 8, 14, 8), Height = 52, Child = textPreview };
            // счётчик под текстом и подсказка, что делают кнопки, — одной строкой, в своих колонках: длинный счётчик
            // («12 345 символов · …») не заезжает на подсказку, а сокращается с «…» (целиком — в подсказке, RenderTextPreview)
            var info = new Grid { Margin = new Thickness(4, 5, 4, 7) };
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            textStats = new TextBlock { Foreground = Faint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            info.Children.Add(textStats);
            var infoHint = new TextBlock { Text = "Кнопка преобразует и кладёт обратно в буфер", Foreground = Faint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            Grid.SetColumn(infoHint, 1);
            info.Children.Add(infoHint);
            var wrap = new WrapPanel();
            AddTool(wrap, "Раскладка RU⇄EN", TextTools.FixLayout);
            AddTool(wrap, "ВЕРХНИЙ", delegate(string s) { return s.ToUpper(); });
            AddTool(wrap, "нижний", delegate(string s) { return s.ToLower(); });
            AddTool(wrap, "Как В Заголовке", TextTools.Title);
            AddTool(wrap, "Как в предложении", TextTools.Sentence);
            AddTool(wrap, "Транслит", TextTools.Translit);
            AddTool(wrap, "Без форматирования", delegate(string s) { return s.Trim(); });
            AddTool(wrap, "Убрать переносы", TextTools.JoinLines);
            AddTool(wrap, "Лишние пробелы", TextTools.Spaces);
            AddTool(wrap, "JSON с отступами", delegate(string s) { return TextTools.Json(s, true); });
            AddTool(wrap, "JSON в строку", delegate(string s) { return TextTools.Json(s, false); });
            // по одной стрелке не понять, что кодирует, а что раскодирует, — подсказка говорит это словами
            AddTool(wrap, "Base64 →", TextTools.B64Enc, "Закодировать в Base64");
            AddTool(wrap, "Base64 ←", TextTools.B64Dec, "Раскодировать из Base64");
            AddTool(wrap, "URL →", Uri.EscapeDataString, "Закодировать для адреса (URL)");
            AddTool(wrap, "URL ←", Uri.UnescapeDataString, "Раскодировать из адреса (URL)");
            // Действия ИИ: работают, когда задан ключ Claude API
            AddAi(wrap, "Перевести", "переведи текст: если он на русском — на английский, иначе на русский");
            AddAi(wrap, "Исправить", "исправь орфографию, пунктуацию и опечатки, не меняя смысл и стиль");
            AddAi(wrap, "Сократить", "сократи текст примерно вдвое, сохранив главное");
            AddAi(wrap, "Объяснить", "объясни простыми словами, о чём этот текст, в двух-четырёх предложениях");
            var tb = PageBoard(PText, "text", 1, 9, 6);
            tb.Add("preview", "Текст из буфера", textCard, 0, 0, 1, 2, false);
            tb.Add("info", "Счётчик", info, 0, 2, 1, 1, false);
            tb.Add("tools", "Кнопки", wrap, 0, 3, 1, 6, false);
            return FinishBoard(tb);
        }

        void AddAi(WrapPanel wrap, string name, string task)
        {
            var b = Btn("✦ " + name, false, 0, 28, delegate { AiText(task); });
            b.Margin = new Thickness(0, 0, 5, 5);
            b.ToolTip = "Выполнит нейросеть; результат попадёт в буфер обмена";
            ((TextBlock)b.Child).Foreground = accent;
            wrap.Children.Add(b);
        }

        void AddTool(WrapPanel wrap, string name, Func<string, string> f) { AddTool(wrap, name, f, null); }

        void AddTool(WrapPanel wrap, string name, Func<string, string> f, string tip)
        {
            var b = Btn(name, false, 0, 28, delegate
            {
                try
                {
                    if (!Clipboard.ContainsText()) { TextSay("В буфере нет текста"); return; }
                    string r = f(Clipboard.GetText());
                    Clipboard.SetText(r);
                    RenderTextPreview();
                }
                catch { TextSay("Не получилось преобразовать"); }
            });
            b.Margin = new Thickness(0, 0, 5, 5);
            if (tip != null) b.ToolTip = tip;
            wrap.Children.Add(b);
        }

        TextBlock textStats;
        TextBlock wSummary, wCredit;

        // «Сутки без осадков» или «Дождь около 15:00». Ночную температуру не повторяем — она строкой выше («Днём … · ночью …»),
        // и сводка помещается в одну строку
        static string WeatherSummary(WeatherData w)
        {
            string wet = null;
            for (int i = 0; i < w.Hours.Count; i++)
            {
                string[] h = w.Hours[i];
                if (h.Length < 2) continue;
                string kind = h[1] == "☂" ? "Дождь" : h[1] == "❄" ? "Снег" : h[1] == "⚡" ? "Гроза" : null;
                if (kind != null) { wet = i == 0 ? "Сейчас " + kind.ToLower() : kind + " около " + h[0]; break; }
            }
            return wet ?? "Сутки без осадков";
        }

        // Таймер дошёл до нуля: карточка «Ещё раз» / закрыть. Пока её не закрыли, капсула продолжает «ощетиниваться».
        void TimerDoneCard()
        {
            TimeSpan total = timerTotal;
            // «Таймер · 2 ч», «… 1 ч 30 мин», «… 5 мин»; не целые минуты — «1:30», а не округлённые «2 мин» вместо полутора
            int secs = (int)Math.Round(total.TotalSeconds);
            string sub = "Таймер · " + (secs < 60 ? secs + " с" : secs % 60 == 0 ? LeftText(secs / 60) : Fmt(TimeSpan.FromSeconds(secs)));
            ShowCardChoice(null, ((char)0xE916).ToString(), "Время вышло", sub, "Ещё раз",
                delegate { timerRinging = false; timerTotal = total; timerEnd = DateTime.Now + total; RenderCompact(); SetTargets(); },
                delegate { timerRinging = false; RenderCompact(); SetTargets(); });
            CardPet("alarm");
            // Панель была открыта — вместо карточки вышла подсказка, и закрыть «Время вышло» нечем: звук и подсказка уже сказали своё
            if (state != 3) { timerRinging = false; if (ringArc != null) UpdateRing(); RenderCompact(); SetTargets(); }
        }

        void RenderTextPreview()
        {
            try
            {
                string full = Demo ? DemoText : Clipboard.ContainsText() ? Clipboard.GetText() : "";   // в демо — выдуманный текст, буфер не читаем
                // в буфере одни пробелы и переводы строк (пустая ячейка Excel, пустая строка из редактора) — это тоже «пусто»;
                // пустые строки в начале не съедают две строки карточки. Счётчик и подсказка — по полному тексту
                string t = full.Trim();
                if (t.Length > 400) t = t.Substring(0, char.IsHighSurrogate(t[399]) ? 399 : 400);
                bool blank = t.Length == 0;
                if (textStats != null) textStats.Text = blank ? "" : TextTools.Stats(full);
                if (textStats != null) textStats.ToolTip = textStats.Text.Length > 0 ? textStats.Text : null;   // сократился с «…» — целиком здесь
                textPreview.Text = blank ? "Пусто — скопируйте текст" : t;
                textPreview.Foreground = blank ? Dim : Fg;
                textPreview.ToolTip = null;   // подпись TextSay ушла — снова подсказка карточки
                if (textCard != null) SetTip(textCard, blank ? null : full);   // в карточке две строки, а весь текст — здесь
            }
            catch { }
        }

        Border textCard;
        DispatcherTimer textSayTimer;

        // Ответ кнопок «Текста» («нет текста», «нет ключа», ошибка нейросети) — прямо в карточке текста: надпись на
        // капсуле под открытой панелью не видна. Через 4 секунды карточка снова показывает буфер. Длинная ошибка —
        // двумя строками с «…», целиком в подсказке. Панель уже закрыта (ответ нейросети пришёл позже) — надпись на капсуле.
        void TextSay(string msg)
        {
            if (state != 2 || page != PText || textPreview == null) { Toast(((char)0xE783).ToString(), msg, null, -1, null); return; }
            textPreview.Text = msg;
            textPreview.Foreground = Dim;
            textPreview.ToolTip = msg;
            if (textSayTimer == null)
            {
                textSayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                textSayTimer.Tick += delegate { textSayTimer.Stop(); RenderTextPreview(); };
            }
            textSayTimer.Stop(); textSayTimer.Start();
        }

        // ------------------------------------------------------ Заметка
        TextBox MakeTextBox(bool multiline)
        {
            var tb = new TextBox
            {
                Background = Brushes.Transparent, Foreground = Fg, CaretBrush = Fg, BorderThickness = new Thickness(0),
                FontSize = 13, SelectionBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x6F, 0xD8)),
                AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center
            };
            tb.FocusVisualStyle = null;
            // Окно не забирает фокус, пока вы не кликнули в поле ввода.
            tb.PreviewMouseLeftButtonDown += delegate { SetNoActivate(false); Activate(); tb.Focus(); };
            return tb;
        }

        FrameworkElement BuildNotePage()
        {
            // ---- слева: папки, редактор, панель форматирования
            // ряд вкладок — в одной клетке доски (около 26 точек): вкладки высотой 26, иначе их низ с кромкой срезан
            noteFolderRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 26 };
            var folders = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = noteFolderRow, Margin = new Thickness(0, 0, 0, 8) };
            folders.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) { e.Handled = true; folders.ScrollToHorizontalOffset(folders.HorizontalOffset - e.Delta / 3.0); };
            // вкладки не влезли — край ряда тает, а не режет вкладку посреди буквы: видно, что ряд листается колесом
            folders.ScrollChanged += delegate { FadeScrollEdges(folders, false, 24); };
            RenderFolders();

            noteRich = new RichTextBox
            {
                Background = Brushes.Transparent, Foreground = Fg, CaretBrush = Fg, BorderThickness = new Thickness(0), FontSize = 13, Padding = new Thickness(0),
                SelectionBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x6F, 0xD8)), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, AcceptsTab = false
            };
            noteRich.FocusVisualStyle = null;
            var doc = new System.Windows.Documents.FlowDocument { PagePadding = new Thickness(0), FontSize = 13, FontFamily = FontFamily, Foreground = Fg };
            var ps = new Style(typeof(System.Windows.Documents.Paragraph));
            ps.Setters.Add(new Setter(System.Windows.Documents.Block.MarginProperty, new Thickness(0, 0, 0, 4)));
            doc.Resources.Add(typeof(System.Windows.Documents.Paragraph), ps);
            var ls = new Style(typeof(System.Windows.Documents.List));
            ls.Setters.Add(new Setter(System.Windows.Documents.Block.MarginProperty, new Thickness(0, 0, 0, 4)));
            ls.Setters.Add(new Setter(System.Windows.Documents.Block.PaddingProperty, new Thickness(20, 0, 0, 0)));
            doc.Resources.Add(typeof(System.Windows.Documents.List), ls);
            noteRich.Document = doc;
            // Окно не забирает фокус, пока вы не кликнули в заметку.
            noteRich.PreviewMouseLeftButtonDown += delegate { SetNoActivate(false); Activate(); noteRich.Focus(); };
            noteRich.PreviewMouseLeftButtonUp += ToggleCheckAt;
            noteSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            noteSave.Tick += delegate { noteSave.Stop(); SaveNote(); };
            noteRich.TextChanged += delegate { if (!noteLoading) { noteSave.Stop(); noteSave.Start(); } };

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Height = 28, Margin = new Thickness(-4, 6, 0, 0) };
            tools.Children.Add(NoteTool("Ж", false, FontWeights.Bold, FontStyles.Normal, "Жирный (Ctrl+B)", delegate { System.Windows.Documents.EditingCommands.ToggleBold.Execute(null, noteRich); }));
            tools.Children.Add(NoteTool("К", false, FontWeights.Normal, FontStyles.Italic, "Курсив (Ctrl+I)", delegate { System.Windows.Documents.EditingCommands.ToggleItalic.Execute(null, noteRich); }));
            var strike = NoteTool("З", false, FontWeights.Normal, FontStyles.Normal, "Зачёркнутый", delegate
            {
                object cur = noteRich.Selection.GetPropertyValue(System.Windows.Documents.Inline.TextDecorationsProperty);
                bool has = cur is TextDecorationCollection && ((TextDecorationCollection)cur).Count > 0;
                noteRich.Selection.ApplyPropertyValue(System.Windows.Documents.Inline.TextDecorationsProperty, has ? new TextDecorationCollection() : TextDecorations.Strikethrough);
            });
            ((TextBlock)strike.Child).TextDecorations = TextDecorations.Strikethrough;
            tools.Children.Add(strike);
            tools.Children.Add(NoteTool("", true, FontWeights.Normal, FontStyles.Normal, "Выделить цветом", delegate
            {
                object cur = noteRich.Selection.GetPropertyValue(System.Windows.Documents.TextElement.BackgroundProperty);
                noteRich.Selection.ApplyPropertyValue(System.Windows.Documents.TextElement.BackgroundProperty, cur is SolidColorBrush ? null : new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xD6, 0x0A)));
            }));
            tools.Children.Add(NoteTool("", true, FontWeights.Normal, FontStyles.Normal, "Маркированный список", delegate { System.Windows.Documents.EditingCommands.ToggleBullets.Execute(null, noteRich); }));
            tools.Children.Add(NoteTool("1.", false, FontWeights.SemiBold, FontStyles.Normal, "Нумерованный список", delegate { System.Windows.Documents.EditingCommands.ToggleNumbering.Execute(null, noteRich); }));
            tools.Children.Add(NoteTool("☑", false, FontWeights.Normal, FontStyles.Normal, "Задача с галочкой — клик по квадрату отмечает", delegate
            {
                var p = noteRich.CaretPosition.GetLineStartPosition(0) ?? noteRich.CaretPosition;
                p.InsertTextInRun("☐ ");
            }));

            var editor = new DockPanel();
            DockPanel.SetDock(tools, Dock.Bottom);
            editor.Children.Add(tools);
            editor.Children.Add(noteRich);
            var noteCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 12, 12, 8), Child = editor };

            // ---- справа: таймер одной карточкой — заголовок со зверьком, кольцо, минуты, «Старт», напоминание
            var right = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 9, 12, 12) };
            var col = new DockPanel();
            right.Child = col;
            // «Таймер · Секундомер» слева (Chrono.cs), зверёк справа — в своей колонке: широкий шрифт не заводит подписи под него
            var head = new Grid { Height = 20 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(TimerTabs());
            ringPet = new PetView(1.3, Ink);   // бежит, пока идёт таймер или секундомер; на перерыве пьёт чай
            ringPet.Context = "timer";
            ringPet.Root.HorizontalAlignment = HorizontalAlignment.Right;
            ringPet.Root.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ringPet.Root, 1);
            head.Children.Add(ringPet.Root);
            DockPanel.SetDock(head, Dock.Top); col.Children.Add(head);

            var ring = new Grid { Width = RingSize, Height = RingSize, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            ring.Children.Add(new Ellipse { Stroke = Bar.TrackBrush, StrokeThickness = 6, Margin = new Thickness(3) });
            ringArc = new Path { Stroke = accent, StrokeThickness = 6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            ring.Children.Add(ringArc);
            ringText = new TextBlock { Foreground = Fg, FontSize = 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            ring.Children.Add(ringText);
            DockPanel.SetDock(ring, Dock.Top); col.Children.Add(ring);

            var presets = new UniformGrid { Rows = 1, Columns = 5, Margin = new Thickness(-2, 9, -2, 0), Height = 24, ToolTip = "Сколько минут" };
            int[] mins = { 1, 5, 10, 15, 25 };
            presetChips = new Border[mins.Length];
            for (int i = 0; i < mins.Length; i++)
            {
                int m = mins[i];
                var pc = Btn(m.ToString(), false, double.NaN, 24, delegate { timerPreset = m; UpdateRing(); });
                pc.Padding = new Thickness(0); pc.Margin = new Thickness(2, 0, 2, 0); pc.Tag = m;
                presetChips[i] = pc;
                presets.Children.Add(pc);
            }
            DockPanel.SetDock(presets, Dock.Top); col.Children.Add(presets);
            timerPresets = presets;
            var laps = ChronoLapRow();   // в режиме секундомера — на месте минут
            DockPanel.SetDock(laps, Dock.Top); col.Children.Add(laps);

            var start = Btn("Старт", false, double.NaN, 30, delegate
            {
                // «Стоп» во время помодоро останавливает и его: иначе конец следующего обычного таймера засчитался бы кругом
                if (timerEnd > DateTime.Now && pomoPhase != 0) { PomodoroStop(); UpdateRing(); return; }
                if (timerEnd > DateTime.Now) { timerEnd = DateTime.MinValue; timerRinging = false; }
                else { timerRinging = false; pomoPhase = 0; timerTotal = TimeSpan.FromMinutes(timerPreset); timerEnd = DateTime.Now + timerTotal; }
                RenderCompact(); UpdateRing(); SetTargets();
            });
            startLabel = (TextBlock)start.Child;
            start.HorizontalAlignment = HorizontalAlignment.Stretch;
            start.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(start, Dock.Top); col.Children.Add(start);
            timerStart = start;
            var chronoBtns = ChronoButtons();   // в режиме секундомера — на месте «Старта»
            DockPanel.SetDock(chronoBtns, Dock.Top); col.Children.Add(chronoBtns);
            if (chronoMode) SetChronoMode(true);   // вкладку строят заново на ходу — карточка остаётся на секундомере

            var remGrid = new Grid();
            // Подсказка — колокольчик и пример, который понимает Calc.TryReminder («через …»): «10 мин чай» без «через» он не берёт
            var remHint = new TextBlock { ToolTip = "Например: «через 10 мин чай», «в 18:30 позвонить»", Foreground = Faint, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, 1), TextTrimming = TextTrimming.CharacterEllipsis };
            remHint.Inlines.Add(new System.Windows.Documents.Run(((char)0xEA8F).ToString()) { FontFamily = Icons, FontSize = 10.5 });
            remHint.Inlines.Add(new System.Windows.Documents.Run("  через 10 мин чай"));
            remBox = MakeTextBox(false);
            remBox.FontSize = 12;
            remBox.TextChanged += delegate { remHint.Visibility = remBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            remBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { AddReminderPhrase(remBox.Text); e.Handled = true; } };
            remGrid.Children.Add(remHint); remGrid.Children.Add(remBox);
            var remCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(15), Padding = new Thickness(12, 0, 12, 0), Height = 30, Margin = new Thickness(0, 8, 0, 0), Child = remGrid, ToolTip = "Примеры: «через 10 мин чай», «в 18:30 созвон», «завтра в 9 позвонить», «каждый день в 23:00 таблетки»" };
            remCard.Background = Ink;   // поле внутри карточки — чуть темнее неё
            DockPanel.SetDock(remCard, Dock.Top); col.Children.Add(remCard);
            remList = new StackPanel();
            var remScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = remList, Margin = new Thickness(0, 4, 0, 0) };
            // напоминаний больше, чем помещается под полем, — нижний край мягко тает: видно, что список листается
            remScroll.ScrollChanged += delegate { FadeScrollEdges(remScroll, true, 16); };
            col.Children.Add(remScroll);
            // конструктор: папки, заметка и таймер
            var nb = PageBoard(PNote, "note", 11, 9, 8);
            nb.Add("folders", "Папки", folders, 0, 0, 7, 1, false);
            nb.Add("note", "Заметка", noteCard, 0, 1, 7, 8, false);
            nb.Add("timer", "Таймер", right, 7, 0, 4, 9, false);
            return FinishBoard(nb);
        }

        Border NoteTool(string text, bool mdl2, FontWeight weight, FontStyle style, string tip, Action act)
        {
            var tb = new TextBlock { Text = text, Foreground = Fg, FontSize = mdl2 ? 13 : 13.5, FontWeight = weight, FontStyle = style, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (mdl2) tb.FontFamily = Icons;
            var b = new Border { Width = 30, Height = 28, CornerRadius = new CornerRadius(9), Background = Brushes.Transparent, Child = tb, Cursor = Cursors.Hand, ToolTip = tip, Margin = new Thickness(0, 0, 2, 0) };
            b.MouseEnter += delegate { b.Background = Glass.Hover; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            // Кнопка не забирает фокус, поэтому выделение в заметке сохраняется.
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; try { act(); } catch { } };
            return b;
        }

        // Клик по квадратику задачи ставит или снимает галочку.
        void ToggleCheckAt(object sender, MouseButtonEventArgs e)
        {
            try
            {
                var tp = noteRich.GetPositionFromPoint(e.GetPosition(noteRich), true);
                if (tp == null) return;
                System.Windows.Documents.TextPointer a = null, b = null;
                string f = tp.GetTextInRun(System.Windows.Documents.LogicalDirection.Forward);
                string k = tp.GetTextInRun(System.Windows.Documents.LogicalDirection.Backward);
                char c = '\0';
                if (f.Length > 0 && (f[0] == '☐' || f[0] == '☑')) { a = tp; b = tp.GetPositionAtOffset(1); c = f[0]; }
                else if (k.Length > 0 && (k[k.Length - 1] == '☐' || k[k.Length - 1] == '☑')) { a = tp.GetPositionAtOffset(-1); b = tp; c = k[k.Length - 1]; }
                if (a == null || b == null) return;
                new System.Windows.Documents.TextRange(a, b).Text = c == '☐' ? "☑" : "☐";
            }
            catch { }
        }

        // «заметка купить молоко» → «купить молоко»; для остальных запросов — пусто
        public static string NoteCommandText(string q)
        {
            foreach (string k in new string[] { "заметка ", "в заметку ", "запиши ", "note " })
                if (q.StartsWith(k, StringComparison.OrdinalIgnoreCase) && q.Length > k.Length) return q.Substring(k.Length).Trim();
            return "";
        }

        // Дописать строку в конец текущей заметки (с временем) и сразу сохранить
        void AppendNote(string text)
        {
            try
            {
                // «16 ноября, 14:05 — …»: месяц словом, как в уведомлениях и календаре (короткий .NET — «16 ноя», «16 май»)
                var p = new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run(DateTime.Now.ToString("d MMMM, H:mm", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + " — " + text.Trim()));
                p.Margin = new Thickness(0, 0, 0, 4);
                noteRich.Document.Blocks.Add(p);
                SaveNote();
                Toast("", "Сохранено в заметку", null, -1, accent);
            }
            catch (Exception ex) { Store.LogError("запись в заметку", ex); Toast("", "Не удалось сохранить заметку", null, -1, null); }
        }

        // Вкладки заметок: «Заметки», «Задачи», «Идеи» и свои. Каждая — «имя~номер файла»; номер не переиспользуется,
        // поэтому удаление вкладки не путает файлы остальных.
        StackPanel noteFolderRow;
        class NoteFolder { public string Name; public int Id; }

        List<NoteFolder> NoteFolders()
        {
            var list = new List<NoteFolder>();
            foreach (string part in Store.Get("noteFolders").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int t = part.LastIndexOf('~'), id;
                if (t > 0 && int.TryParse(part.Substring(t + 1), out id)) list.Add(new NoteFolder { Name = part.Substring(0, t), Id = id });
            }
            if (list.Count == 0) { list.Add(new NoteFolder { Name = "Заметки", Id = 0 }); list.Add(new NoteFolder { Name = "Задачи", Id = 1 }); list.Add(new NoteFolder { Name = "Идеи", Id = 2 }); }
            return list;
        }

        void SaveFolders(List<NoteFolder> list)
        {
            var parts = new List<string>();
            foreach (NoteFolder f in list) parts.Add(f.Name.Replace("|", " ").Replace("~", " ") + "~" + f.Id);
            Store.Set("noteFolders", string.Join("|", parts.ToArray()));
        }

        int FolderId(int idx) { List<NoteFolder> l = NoteFolders(); return idx >= 0 && idx < l.Count ? l[idx].Id : 0; }

        // Ряд или список без полосы прокрутки: с той стороны, где есть ещё, край мягко тает на len точек (как у бегущей
        // строки) — видно, что дальше что-то есть, и вкладка или строка не срезана посреди буквы. Звать из ScrollChanged:
        // он приходит и при прокрутке, и когда меняется содержимое или размер.
        static void FadeScrollEdges(ScrollViewer sv, bool vertical, double len)
        {
            double off = vertical ? sv.VerticalOffset : sv.HorizontalOffset;
            double max = vertical ? sv.ScrollableHeight : sv.ScrollableWidth;
            double size = vertical ? sv.ViewportHeight : sv.ViewportWidth;
            bool before = off > 0.5, after = off < max - 0.5;
            if (size < 1 || (!before && !after)) { sv.OpacityMask = null; return; }
            double f = Math.Min(0.4, len / size);
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = vertical ? new Point(0, 1) : new Point(1, 0) };
            b.GradientStops.Add(new GradientStop(before ? Colors.Transparent : Colors.Black, 0));
            b.GradientStops.Add(new GradientStop(Colors.Black, before ? f : 0));
            b.GradientStops.Add(new GradientStop(Colors.Black, after ? 1 - f : 1));
            b.GradientStops.Add(new GradientStop(after ? Colors.Transparent : Colors.Black, 1));
            b.Freeze();
            sv.OpacityMask = b;
        }

        void RenderFolders()
        {
            List<NoteFolder> list = NoteFolders();
            noteFolderRow.Children.Clear();
            folderChips = new Border[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                int idx = i;
                // длинное имя (до 24 знаков) не растягивает вкладку на весь ряд и не выталкивает «+»: не шире 140, дальше «…»,
                // целиком — в подсказке
                var chip = new Border { Height = 26, CornerRadius = new CornerRadius(13), Padding = new Thickness(13, 0, 13, 1), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, Background = i == noteFolder ? (Brush)Glass.Strong : Brushes.Transparent,
                    Child = new TextBlock { Text = list[i].Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = i == noteFolder ? Fg : Dim, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis } };
                Ui.Seg(chip, i == noteFolder);
                chip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (e.ClickCount == 2) RenameFolder(idx); else SelectFolder(idx); };
                chip.MouseRightButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; FolderMenu(idx, chip); };
                chip.ToolTip = list[i].Name + "\nДвойной клик — переименовать, правый клик — меню";
                folderChips[i] = chip;
                noteFolderRow.Children.Add(chip);
            }
            var add = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = "Новая вкладка заметок",
                Child = new TextBlock { Text = ((char)0xE710).ToString(), FontFamily = Icons, FontSize = 11, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            add.MouseEnter += delegate { add.Background = Glass.Hover; };
            add.MouseLeave += delegate { add.Background = Brushes.Transparent; };
            add.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                List<NoteFolder> l = NoteFolders();
                int next = 0;
                foreach (NoteFolder f in l) next = Math.Max(next, f.Id + 1);
                l.Add(new NoteFolder { Name = "Новая", Id = next });
                SaveFolders(l);
                RenderFolders();
                SelectFolder(l.Count - 1);
                RenameFolder(l.Count - 1);
            };
            noteFolderRow.Children.Add(add);
        }

        // Переименование прямо в строке вкладок: поле на месте названия, Enter или клик мимо сохраняет
        void RenameFolder(int idx)
        {
            if (folderChips == null || idx < 0 || idx >= folderChips.Length) return;
            List<NoteFolder> l = NoteFolders();
            var box = MakeTextBox(false);
            box.Text = l[idx].Name; box.FontSize = 12.5; box.MinWidth = 60; box.MaxLength = 24;
            folderChips[idx].Child = box;
            Ui.Seg(folderChips[idx], true);
            bool done = false;
            Action commit = delegate
            {
                if (done) return; done = true;
                List<NoteFolder> cur = NoteFolders();
                string name = box.Text.Trim();
                if (name.Length > 0 && idx < cur.Count) { cur[idx].Name = name; SaveFolders(cur); }
                RenderFolders();
            };
            box.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter || e.Key == Key.Escape) { e.Handled = true; if (e.Key == Key.Escape) box.Text = ""; commit(); } };
            box.LostKeyboardFocus += delegate { commit(); };
            SetNoActivate(false); Activate();
            // новая вкладка встаёт в конец ряда, часто за краем — ряд доезжает до поля ввода
            Dispatcher.BeginInvoke(new Action(delegate { box.Focus(); box.SelectAll(); box.BringIntoView(); }), DispatcherPriority.Input);
        }

        void FolderMenu(int idx, Border chip)
        {
            List<NoteFolder> l = NoteFolders();
            var menu = new WF.ContextMenuStrip();
            menu.Items.Add("Переименовать", null, delegate { RenameFolder(idx); });
            var del = menu.Items.Add("Удалить вкладку и её заметку", null, delegate
            {
                List<NoteFolder> cur = NoteFolders();
                if (cur.Count <= 1 || idx >= cur.Count) return;
                noteSave.Stop();
                SaveNote();
                int id = cur[idx].Id;
                cur.RemoveAt(idx);
                SaveFolders(cur);
                // заметку не стираем насовсем — переименовываем файл, его можно вернуть вручную
                try { string f = NoteFile(id); if (System.IO.File.Exists(f)) System.IO.File.Move(f, f + ".deleted-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")); } catch { }
                noteFolder = noteFolder == idx ? 0 : noteFolder > idx ? noteFolder - 1 : noteFolder;
                noteFolder = Math.Max(0, Math.Min(noteFolder, cur.Count - 1));
                Store.Set("noteFolder", noteFolder.ToString());
                RenderFolders();
                LoadNoteDoc();
            });
            del.Enabled = l.Count > 1;
            DarkMenuRenderer.Apply(menu, 260, false);
            Point at = chip.PointToScreen(new Point(0, chip.ActualHeight + 6));
            menu.Show(new System.Drawing.Point((int)at.X, (int)at.Y));
        }

        string NoteFile(int folder) { return System.IO.Path.Combine(Store.Dir, "note-" + folder + ".xamlpkg"); }

        void SaveNote()
        {
            try
            {
                var range = new System.Windows.Documents.TextRange(noteRich.Document.ContentStart, noteRich.Document.ContentEnd);
                // сначала в память, потом через временный файл (Store.WriteSafe): File.Create обнулял заметку до записи,
                // и сбой посреди записи оставлял её пустой
                var ms = new System.IO.MemoryStream();
                range.Save(ms, DataFormats.XamlPackage);
                Store.WriteSafe(NoteFile(FolderId(noteFolder)), ms.ToArray());
            }
            catch (Exception ex) { Store.LogError("сохранение заметки", ex); }
        }

        // Заметка пишется через Store.WriteSafe и читается, как настройки (Store.Read): файл не читается (испорчен, пуст
        // после сбоя питания) — прежняя копия .bak; файла нет — копия, только если подмену оборвали (Store.Interrupted).
        // Иначе файла нет нарочно: вкладку удалили (её заметка переименована) или она новая — копия не возвращается
        void LoadNoteDoc()
        {
            noteLoading = true;
            try
            {
                string f = NoteFile(FolderId(noteFolder));
                bool have = System.IO.File.Exists(f);
                if (have && LoadNoteFrom(f))
                {
                    // файл цел, а рядом остался .tmp (WriteSafe не дали его убрать) — убираем: с .bak он выглядел бы оборванной подменой
                    if (System.IO.File.Exists(f + ".tmp")) { try { System.IO.File.Delete(f + ".tmp"); } catch { } }
                }
                else if ((have || Store.Interrupted(f)) && LoadNoteFrom(f + ".bak")) { }
                else if (!have && FolderId(noteFolder) == 0 && System.IO.File.Exists(Store.NotePath)) NoteRange().Text = System.IO.File.ReadAllText(Store.NotePath, Encoding.UTF8); // заметка из прежней версии
                else NoteRange().Text = "";
            }
            catch (Exception ex) { Store.LogError("загрузка заметки", ex); }
            noteLoading = false;
            noteSave.Stop();
            for (int i = 0; i < folderChips.Length; i++)
            {
                Ui.Seg(folderChips[i], i == noteFolder);
                var ft = folderChips[i].Child as TextBlock;   // во время переименования там поле ввода
                if (ft != null) ft.Foreground = i == noteFolder ? Fg : Dim;
            }
        }

        System.Windows.Documents.TextRange NoteRange() { return new System.Windows.Documents.TextRange(noteRich.Document.ContentStart, noteRich.Document.ContentEnd); }

        // Заметка из файла; false — файла нет или он не читается (ошибка — в журнал). Файл открывается, даже если его держат
        // другие (антивирус, резервное копирование)
        bool LoadNoteFrom(string path)
        {
            try
            {
                if (!System.IO.File.Exists(path)) return false;
                using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete))
                    NoteRange().Load(fs, DataFormats.XamlPackage);
                return true;
            }
            catch (Exception ex) { Store.LogError("загрузка заметки", ex); return false; }
        }

        void SelectFolder(int idx)
        {
            if (idx == noteFolder) return;
            noteSave.Stop();
            SaveNote();
            noteFolder = idx;
            Store.Set("noteFolder", idx.ToString());
            LoadNoteDoc();
        }

        void LoadNote()
        {
            int f;
            if (int.TryParse(Store.Get("noteFolder"), out f) && f >= 0 && f < folderChips.Length) noteFolder = f;
            LoadNoteDoc();
            LoadReminders();
            RenderReminders();
            UpdateRing();
        }

        // ---------------------------------------------------- кольцо таймера
        PetView ringPet, wPet;

        const double RingSize = 84;
        void UpdateRing()
        {
            if (chronoMode) { UpdateChronoRing(); return; }   // карточка показывает секундомер (Chrono.cs)
            bool running = timerEnd > DateTime.Now;
            if (ringPet != null) ringPet.Mood(timerRinging ? "alarm" : running ? (pomoPhase == 2 ? "tea" : "run") : "idle");
            double frac = running && timerTotal.TotalSeconds > 0 ? Math.Max(0, Math.Min(1, (timerEnd - DateTime.Now).TotalSeconds / timerTotal.TotalSeconds)) : 1;
            ringText.Text = running ? Fmt(timerEnd - DateTime.Now) : timerPreset + ":00";
            ringText.FontSize = ringText.Text.Length > 5 ? 14 : 18;   // с часа «1:59:59» и «10:00:00» мельче: в отверстии кольца (около 66) не ложатся на дугу
            startLabel.Text = running ? "Стоп" : "Старт";
            ringArc.Opacity = running ? 1 : 0.35;
            DrawRingArc(frac);
            foreach (Border pc in presetChips) pc.Background = (int)pc.Tag == timerPreset && !running ? Glass.Strong : Glass.Fill;
        }

        // Дуга кольца от верха по часовой стрелке: frac — доля круга (0…1)
        void DrawRingArc(double frac)
        {
            // дуга лежит ровно на серой дорожке: центр круга и её радиус (отступ 3 + половина толщины 3)
            double ang = Math.Min(359.9, 360 * frac) * Math.PI / 180, c = RingSize / 2, r = RingSize / 2 - 6;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(c, c - r), false, false);
                ctx.ArcTo(new Point(c + r * Math.Sin(ang), c - r * Math.Cos(ang)), new Size(r, r), 0, ang > Math.PI, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            ringArc.Data = g;
        }

        // ------------------------------------------------------ напоминания
        void LoadReminders()
        {
            foreach (string item in Store.Get("reminders").Split(new char[] { '¦' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] p = item.Split('~');
                long ticks;
                if (p.Length < 3 || !long.TryParse(p[0], out ticks)) continue;
                reminders.Add(new Reminder { At = new DateTime(ticks), Daily = p[1] == "D", Text = p[2] });
            }
        }

        void SaveReminders()
        {
            var parts = new List<string>();
            foreach (Reminder r in reminders) parts.Add(r.At.Ticks + "~" + (r.Daily ? "D" : "0") + "~" + r.Text.Replace("~", "-").Replace("¦", "|"));
            Store.Set("reminders", string.Join("¦", parts.ToArray()));
        }

        // Когда сработает напоминание — для строки команд и надписи «Напомню …»: «в 3:40», «завтра в 9:00»,
        // «18 ноября в 9:00», «каждый день в 23:00»
        public static string RemindWhen(DateTime at, bool daily)
        {
            var ru = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
            string clock = at.ToString("H:mm", ru);
            if (daily) return "каждый день в " + clock;
            if (at.Date == DateTime.Today) return "в " + clock;
            if (at.Date == DateTime.Today.AddDays(1)) return "завтра в " + clock;
            return at.ToString("d MMMM", ru) + " в " + clock;
        }

        void AddReminderPhrase(string phrase)
        {
            DateTime at; string text; bool daily;
            if (!Calc.TryReminder(phrase, DateTime.Now, out at, out text, out daily))
            {
                Toast("", "Не понял время: «через 10 мин …»", null, -1, null);
                return;
            }
            reminders.Add(new Reminder { At = at, Text = text, Daily = daily });
            reminders.Sort(delegate(Reminder a, Reminder b) { return a.At.CompareTo(b.At); });
            SaveReminders();
            RenderReminders();
            remBox.Text = "";
        }

        void RenderReminders()
        {
            remList.Children.Clear();
            var ru = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
            foreach (Reminder rr in reminders)
            {
                Reminder r = rr;
                // Время и текст — одним абзацем до двух строк: в узкой карточке отдельная колонка времени забирала
                // половину ширины, и текст обрывался через десяток букв. Строка растёт под вторую строку текста.
                var row = new Grid { MinHeight = 30 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                // время как на всём острове: «9:00», «завтра, 9:00», «16 ноября, 9:00»; ежедневное — значок повтора и время
                string clock = r.At.ToString("H:mm", ru);
                bool today = r.At.Date == DateTime.Today, tomorrow = r.At.Date == DateTime.Today.AddDays(1);
                string when = r.Daily || today ? clock : tomorrow ? "завтра, " + clock : r.At.ToString("d MMMM, H:mm", ru);
                string whenFull = r.Daily ? "Каждый день в " + clock : today ? "Сегодня в " + clock : tomorrow ? "Завтра в " + clock : r.At.ToString("d MMMM", ru) + " в " + clock;
                var t = new TextBlock { Foreground = Fg, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 6, 0, 6) };
                if (r.Daily) t.Inlines.Add(new System.Windows.Documents.Run(((char)0xE8EE).ToString()) { FontFamily = Icons, FontSize = 9.5, Foreground = accent });
                // неразрывные пробелы: дата и время не расходятся по разным строкам
                string nbsp = ((char)0xA0).ToString();
                t.Inlines.Add(new System.Windows.Documents.Run((r.Daily ? nbsp : "") + when.Replace(" ", nbsp)) { Foreground = accent, FontWeight = FontWeights.SemiBold });
                t.Inlines.Add(new System.Windows.Documents.Run(" " + r.Text));
                Ui.Lines(t, 2);
                row.Children.Add(t);
                var x = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Удалить", Child = new TextBlock { Text = "", FontFamily = Icons, FontSize = 8.5, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                x.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; reminders.Remove(r); SaveReminders(); RenderReminders(); };
                Grid.SetColumn(x, 1); row.Children.Add(x);
                remList.Children.Add(new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Row, Margin = new Thickness(0, 0, 0, 4), Child = row, ToolTip = whenFull + " — " + r.Text });
            }
        }

        bool remCardUp;   // на острове карточка напоминания: следующее ждёт, пока её не закроют, а не заменяет её

        void CheckReminders()
        {
            if (ClaudeCardUp()) return;            // Claude Code ждёт ответа — напоминание придёт сразу после
            if (state == 3 && remCardUp) return;   // прошлое напоминание ещё на экране
            DateTime now = DateTime.Now;
            // Все, чей срок настал (в одну минуту, после сна или запуска), — одной карточкой: иначе каждое следующее
            // через секунду заменяло бы предыдущее, а то уже удалено из списка
            List<Reminder> dueList = reminders.FindAll(delegate(Reminder r) { return r.At <= now; });
            if (dueList.Count == 0) return;
            var texts = new List<string>();
            DateTime firstAt = now;
            foreach (Reminder due in dueList)
            {
                if (texts.Count == 0) firstAt = due.At;   // на какое время было назначено (до переноса ежедневного на завтра)
                if (due.Daily) { while (due.At <= now) due.At = due.At.AddDays(1); }
                else reminders.Remove(due);
                texts.Add(due.Text);
            }
            reminders.Sort(delegate(Reminder a, Reminder b) { return a.At.CompareTo(b.At); });
            SaveReminders();
            RenderReminders();
            if (CoreHub.RemindRoute("reminder", QuietNow) == "card") PlayCue();   // при «Не беспокоить» — карточка без звука
            cardCarryNext = "bell";   // напоминание зверёк приносит с колокольчиком и звонит в него
            // Само напоминание — заголовком (до двух строк), а не тусклой подписью под общим «Напоминание»;
            // несколько — каждое своей строкой, что не влезло — в подсказке. Без текста («через 10 мин») заголовок
            // и так «Напоминание» — под ним только время, а не «Напоминание · 14:05» второй раз
            string remOne = texts.Count == 1 && !string.IsNullOrWhiteSpace(texts[0]) ? texts[0] : "Напоминание";
            string remAt = firstAt.ToString("H:mm", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
            ShowCardEx(null, "", texts.Count == 1 ? remOne : "Напоминания: " + texts.Count,
                texts.Count == 1 ? (remOne == "Напоминание" ? remAt : "Напоминание · " + remAt) : string.Join("\n", texts.ToArray()), delegate { }, "+10 мин", delegate
            {
                foreach (string tx in texts) reminders.Add(new Reminder { At = DateTime.Now.AddMinutes(10), Text = tx });
                reminders.Sort(delegate(Reminder a, Reminder b) { return a.At.CompareTo(b.At); });
                SaveReminders();
                RenderReminders();
            }, true);
            remCardUp = state == 3;
            cardUntil = Environment.TickCount + 60000; // ждёт ответа, а не исчезает через пару секунд
        }

        // ------------------------------------------------------ Погода
        FrameworkElement BuildWeatherPage()
        {
            var dock = new DockPanel();
            var top = weatherSearch = new Grid { Height = 32, Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cityBox = MakeTextBox(false);
            cityBox.Text = Store.Get("cityQuery");
            cityBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) RefreshWeather(cityBox.Text.Trim()); };
            top.Children.Add(new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), Padding = new Thickness(14, 0, 14, 0), Child = cityBox });
            var go = Btn("Показать", false, 0, 32, delegate { RefreshWeather(cityBox.Text.Trim()); });
            Grid.SetColumn(go, 2);
            top.Children.Add(go);
            DockPanel.SetDock(top, Dock.Top);
            dock.Children.Add(top);
            var body = new Grid();
            weatherBody = new StackPanel();
            body.Children.Add(weatherBody);

            // Раскладка: слева высокая карточка неба, справа прогноз («Часы / Неделя») и шесть приборов
            weatherGrid = new Grid { Visibility = Visibility.Collapsed };
            weatherGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            weatherGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            weatherGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ---- небо
            skyA = new GradientStop(Color.FromRgb(0x2A, 0x7D, 0xE8), 0);
            skyB = new GradientStop(Color.FromRgb(0x6C, 0xC4, 0xF2), 1);
            var skyBrush = new LinearGradientBrush { StartPoint = new Point(0.2, 0), EndPoint = new Point(0.8, 1) };
            skyBrush.GradientStops.Add(skyA); skyBrush.GradientStops.Add(skyB);
            // Две строки: сверху город, значок, температура и описание, снизу — сводка и источник. Низ — в своей строке
            // и не ложится на текст, даже когда город или описание переносятся на вторую строку.
            var sky = new Grid { Margin = new Thickness(16, 14, 14, 12) };
            sky.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sky.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var skyTop = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            // Город — до двух строк («Петропавловск-» / «Камчатский»), а не «Санкт-Петерб…»; булавка и стрелка стоят
            // у первой строки, полное название — в подсказке (FillWeather)
            wCity = new TextBlock { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold };
            Ui.Lines(wCity, 2);
            var cityRow = new Grid { Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = "Сменить город", HorizontalAlignment = HorizontalAlignment.Left };
            cityRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cityRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cityRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cityRow.Children.Add(new Border { Height = wCity.LineHeight, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = ((char)0xE81D).ToString(), FontFamily = Icons, FontSize = 11, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 5, 0) } });
            Grid.SetColumn(wCity, 1); cityRow.Children.Add(wCity);
            var cityChevron = new Border { Height = wCity.LineHeight, VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = ((char)0xE70D).ToString(), FontFamily = Icons, FontSize = 8, Foreground = Brushes.White, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 2, 0, 0) } };
            Grid.SetColumn(cityChevron, 2); cityRow.Children.Add(cityChevron);
            cityRow.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                e.Handled = true;
                weatherSearchOpen = !weatherSearchOpen;
                RenderWeather();
                if (weatherSearchOpen) { SetNoActivate(false); Activate(); Dispatcher.BeginInvoke(new Action(delegate { cityBox.Focus(); cityBox.SelectAll(); }), DispatcherPriority.Input); }
            };
            skyTop.Children.Add(cityRow);
            // крупный значок погоды, справа от него — зверёк (на строке города он заслонял бы название)
            var iconRow = new Grid { Margin = new Thickness(0, 6, 0, 0), Height = 48 };
            wIconHost = new Border { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-4, 0, 0, 0), Height = 48 };
            iconRow.Children.Add(wIconHost);
            skyTop.Children.Add(iconRow);
            // строка высотой 60 вместо 69 у шрифта 52: цифры те же, а под город и описание в две строки остаётся место
            wTemp = new TextBlock { Foreground = Brushes.White, FontSize = 52, FontWeight = FontWeights.Light, Margin = new Thickness(-3, -2, 0, -6), LineStackingStrategy = LineStackingStrategy.BlockLineHeight, LineHeight = 60, FontFamily = BigFont };   // градусы — начертанием Display
            wDesc = new TextBlock { Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold, LineHeight = 17 };
            Ui.Lines(wDesc, 2);   // «Переменная облачность» — в две строки, а не обрезком
            wFeels = new TextBlock { Foreground = Brushes.White, Opacity = 0.85, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0) };
            wHiLo = new TextBlock { Foreground = Brushes.White, Opacity = 0.85, FontSize = 11.5 };
            Ui.Lines(wFeels, 2); Ui.Lines(wHiLo, 2);   // «Днём −12° · ночью −21°» широким шрифтом — второй строкой, а не за край карточки (если есть место — см. fitSky)
            skyTop.Children.Add(wTemp); skyTop.Children.Add(wDesc); skyTop.Children.Add(wFeels); skyTop.Children.Add(wHiLo);
            sky.Children.Add(skyTop);
            wPet = new PetView(2.2, new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1E)));
            wPet.Context = "weather";
            wPet.Root.HorizontalAlignment = HorizontalAlignment.Right; wPet.Root.VerticalAlignment = VerticalAlignment.Center;
            wPet.Root.Margin = new Thickness(0, 0, -2, 0);
            iconRow.Children.Add(wPet.Root);
            var skyBottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(skyBottom, 1);
            wSummary = new TextBlock { Foreground = Brushes.White, FontSize = 11.5, LineHeight = 15 };
            Ui.Lines(wSummary, 2);
            // поля по бокам 7: «Сутки без осадков» и «Дождь около 15:00» и моноширинным, и рукописным шрифтом — одной строкой
            skyBottom.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x2E, 0, 0, 0)), CornerRadius = new CornerRadius(11), Padding = new Thickness(7, 6, 7, 6), Child = wSummary });
            // внизу: источник данных и круглая кнопка «обновить» (крутится, пока погода загружается)
            var foot = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            wCredit = new TextBlock { Text = "Данные Open-Meteo", Foreground = Brushes.White, Opacity = 0.55, FontSize = 9.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) };
            foot.Children.Add(wCredit);
            var refreshGlyph = new TextBlock { Text = ((char)0xE72C).ToString(), FontFamily = Icons, FontSize = 9.5, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform() };
            SolidColorBrush refreshIdle = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)), refreshHover = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
            var refresh = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = refreshIdle, Cursor = Cursors.Hand, ToolTip = "Обновить погоду", HorizontalAlignment = HorizontalAlignment.Right, Child = refreshGlyph };
            refresh.MouseEnter += delegate { refresh.Background = refreshHover; };
            refresh.MouseLeave += delegate { refresh.Background = refreshIdle; };
            refresh.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                e.Handled = true;
                var spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(700)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
                ((RotateTransform)refreshGlyph.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, spin);
                weatherAt = 0; RefreshWeather(Store.Get("cityQuery"));
            };
            Fx.Press(refresh, 0.9);
            foot.Children.Add(refresh);
            skyBottom.Children.Add(foot);
            sky.Children.Add(skyBottom);
            // Небо — блок постоянной высоты (шесть клеток сетки). «Ощущается», «днём · ночью» и сводка переносятся на вторую
            // строку, пока всё помещается; широкий шрифт или длинный город — и вторые строки по одной уходят (сначала у сводки,
            // потом у «днём · ночью», потом у «ощущается»): такая строка кончается «…», целиком она в подсказке. Все три
            // в одну строку помещаются при любом шрифте (высота строк задана), поэтому посреди букв ничего не срезается.
            TextBlock[] skyFit = { wSummary, wHiLo, wFeels };
            SizeChangedEventHandler fitSky = delegate
            {
                if (sky.ActualHeight < 1) return;
                // oneLine — сколько первых строк из skyFit ужато в одну; 0 — все до двух
                for (int oneLine = 0; oneLine <= skyFit.Length; oneLine++)
                {
                    for (int k = 0; k < skyFit.Length; k++)
                    {
                        Ui.Lines(skyFit[k], k < oneLine ? 1 : 2);
                        // мерить заново всю цепочку от строки до неба: иначе Measure с тем же местом вернул бы прежний размер
                        for (DependencyObject d = skyFit[k]; d != null && d != sky; d = VisualTreeHelper.GetParent(d))
                        {
                            UIElement u = d as UIElement;
                            if (u != null) u.InvalidateMeasure();
                        }
                    }
                    if (oneLine == skyFit.Length) break;   // все три в одну строку помещаются всегда
                    skyTop.Measure(new Size(sky.ActualWidth, double.PositiveInfinity));
                    skyBottom.Measure(new Size(sky.ActualWidth, double.PositiveInfinity));
                    if (skyTop.DesiredSize.Height + skyBottom.DesiredSize.Height <= sky.ActualHeight + 0.5) break;
                }
            };
            // сменились текст, шрифт острова или размер — строки подбираются заново
            sky.SizeChanged += fitSky; skyTop.SizeChanged += fitSky; skyBottom.SizeChanged += fitSky;
            foreach (TextBlock tipSrc in skyFit)
            {
                TextBlock tipTb = tipSrc;
                // подсказка с полным текстом — только у строки, которая не влезла
                tipTb.ToolTipOpening += delegate(object o, ToolTipEventArgs e) { if (!TextCut(tipTb, tipTb.ActualWidth + tipTb.Margin.Left + tipTb.Margin.Right)) e.Handled = true; };
            }
            var skyCard = new Border { Background = skyBrush, CornerRadius = new CornerRadius(22), Child = sky };

            // ---- справа: прогноз и приборы
            var right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(80) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var fc = new Grid();
            fc.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fc.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            wHours = new Grid { Margin = new Thickness(6, 6, 0, 6) };
            wDays = new Grid { Margin = new Thickness(6, 6, 0, 6), Visibility = Visibility.Collapsed };
            fc.Children.Add(wHours); fc.Children.Add(wDays);
            wfcSwitch = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
            Grid.SetColumn(wfcSwitch, 1); fc.Children.Add(wfcSwitch);
            var fcCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Child = fc };
            var tiles = new UniformGrid { Rows = 2, Columns = 3, Margin = new Thickness(-3, -3, -3, -3) };
            BuildWeatherGauges();
            tiles.Children.Add(WTileBig("Ветер", out wWind, out wWindSub, gCompass));
            tiles.Children.Add(WTileBig("Влажность", out wHum, out wHumSub, gHum.Root));
            tiles.Children.Add(WTileBig("Давление", out wPres, out wPresSub, gPressure));
            tiles.Children.Add(WTileBig("УФ-индекс", out wUv, out wUvSub, gUv));
            tiles.Children.Add(WTileBig("Осадки", out wRain, out wRainSub, gRain.Root));
            tiles.Children.Add(WTileBig("Солнце", out wSun, out wSunSub, gSun));
            // Конструктор: небо, прогноз и шесть приборов лежат на сетке 13×6 — их можно переставлять и прятать
            var wb = PageBoard(PWeather, "weather", 13, 6, 6);
            wb.Add("sky", "Небо", skyCard, 0, 0, 4, 6, false);
            wb.Add("forecast", "Прогноз", fcCard, 4, 0, 9, 2, false);
            string[] wIds = { "wind", "hum", "pres", "uv", "rain", "sun" }, wNames = { "Ветер", "Влажность", "Давление", "УФ-индекс", "Осадки", "Солнце" };
            var wTiles = new List<FrameworkElement>();
            foreach (UIElement u in tiles.Children) wTiles.Add((FrameworkElement)u);
            for (int i = 0; i < wTiles.Count && i < wIds.Length; i++) wb.Add(wIds[i], wNames[i], wTiles[i], 4 + (i % 3) * 3, 2 + (i / 3) * 2, 3, 2, false);
            WireBoard(wb);
            wb.Load();
            weatherGrid.Children.Add(wb.Root);
            body.Children.Add(weatherGrid);
            dock.Children.Add(body);
            RenderWeather();
            return dock;
        }

        // ---- «живая» погода: маленькие приборы на плитках, которые оживают вместе с цифрами
        class Ring
        {
            public Grid Root;
            Path arc;
            public Ring(Brush color)
            {
                Root = new Grid { Width = 30, Height = 30 };
                Root.Children.Add(new Ellipse { Stroke = Bar.TrackBrush, StrokeThickness = 3.5, Margin = new Thickness(1.75) });
                arc = new Path { Stroke = color, StrokeThickness = 3.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                Root.Children.Add(arc);
            }
            public void Set(double f)
            {
                if (double.IsNaN(f) || f < 0) f = 0; if (f > 0.999) f = 0.999;
                arc.Data = f < 0.004 ? null : ArcGeometry(15, 15, 13.25, 0, f * 360);
            }
        }

        // Дуга окружности: углы в градусах по часовой стрелке от «12 часов»
        static Geometry ArcGeometry(double cx, double cy, double r, double startDeg, double sweepDeg)
        {
            double a0 = (startDeg - 90) * Math.PI / 180, a1 = (startDeg + sweepDeg - 90) * Math.PI / 180;
            var fig = new PathFigure { StartPoint = new Point(cx + r * Math.Cos(a0), cy + r * Math.Sin(a0)), IsClosed = false };
            fig.Segments.Add(new ArcSegment(new Point(cx + r * Math.Cos(a1), cy + r * Math.Sin(a1)), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true));
            var g = new PathGeometry();
            g.Figures.Add(fig);
            return g;
        }

        Ring gHum, gRain;
        Canvas gCompass, gPressure, gUv, gSun;
        RotateTransform gNeedle = new RotateTransform(0, 15, 15), gPresNeedle = new RotateTransform(0, 15, 17);
        Ellipse gUvDot, gSunDot;

        void BuildWeatherGauges()
        {
            gHum = new Ring(accent);
            gRain = new Ring(new SolidColorBrush(Color.FromRgb(0x4D, 0xA3, 0xFF)));

            // Компас: стрелка показывает, куда дует ветер
            gCompass = new Canvas { Width = 30, Height = 30 };
            var rim = new Ellipse { Width = 28, Height = 28, Stroke = Bar.TrackBrush, StrokeThickness = 2 };
            Canvas.SetLeft(rim, 1); Canvas.SetTop(rim, 1);
            gCompass.Children.Add(rim);
            // буквы сторон света
            string[] sides = { "С", "В", "Ю", "З" };
            for (int si = 0; si < 4; si++)
            {
                var lt = new TextBlock { Text = sides[si], FontSize = 4.6, FontWeight = FontWeights.Bold, Foreground = Faint, Width = 6, TextAlignment = TextAlignment.Center };
                double ang = si * Math.PI / 2;
                Canvas.SetLeft(lt, 15 + Math.Sin(ang) * 9.6 - 3); Canvas.SetTop(lt, 15 - Math.Cos(ang) * 9.6 - 3.4);
                gCompass.Children.Add(lt);
            }
            gCompass.Children.Add(new Polygon { Fill = accent, Points = new PointCollection { new Point(15, 4), new Point(18.5, 17), new Point(15, 15), new Point(11.5, 17) }, RenderTransform = gNeedle });
            gCompass.Children.Add(new Polygon { Fill = Faint, Points = new PointCollection { new Point(15, 26), new Point(17.5, 17), new Point(15, 15), new Point(12.5, 17) }, RenderTransform = gNeedle });

            // Барометр: дуга-шкала и стрелка
            gPressure = new Canvas { Width = 30, Height = 30 };
            gPressure.Children.Add(new Path { Stroke = Bar.TrackBrush, StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Data = ArcGeometry(15, 17, 12.5, -110, 220) });
            gPressure.Children.Add(new Line { X1 = 15, Y1 = 17, X2 = 15, Y2 = 7, Stroke = accent, StrokeThickness = 2, StrokeEndLineCap = PenLineCap.Round, RenderTransform = gPresNeedle });
            var hub = new Ellipse { Width = 5, Height = 5, Fill = Fg };
            Canvas.SetLeft(hub, 12.5); Canvas.SetTop(hub, 14.5);
            gPressure.Children.Add(hub);

            // УФ-индекс: цветная шкала от спокойного к опасному и ползунок
            gUv = new Canvas { Width = 12, Height = 30 };
            var scale = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0) };
            scale.GradientStops.Add(new GradientStop(Color.FromRgb(0x4C, 0xD9, 0x64), 0));
            scale.GradientStops.Add(new GradientStop(Tokens.Palette.Yellow, 0.35));
            scale.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x8A, 0x1E), 0.6));
            scale.GradientStops.Add(new GradientStop(Tokens.Palette.Red, 0.8));
            scale.GradientStops.Add(new GradientStop(Color.FromRgb(0xAF, 0x52, 0xDE), 1));
            var strip = new Rectangle { Width = 4, Height = 30, RadiusX = 2, RadiusY = 2, Fill = scale };
            Canvas.SetLeft(strip, 4);
            gUv.Children.Add(strip);
            gUvDot = new Ellipse { Width = 9, Height = 9, Fill = Fg, Stroke = Ink, StrokeThickness = 1.5 };
            Canvas.SetLeft(gUvDot, 1.5); Canvas.SetTop(gUvDot, 21);
            gUv.Children.Add(gUvDot);

            // Путь солнца: дуга от восхода до заката и точка «сейчас»
            gSun = new Canvas { Width = 34, Height = 30 };
            gSun.Children.Add(new Path { Stroke = Faint, StrokeThickness = 1.6, StrokeDashArray = new DoubleCollection { 2, 2 }, Data = ArcGeometry(17, 23, 14, -90, 180) });
            gSun.Children.Add(new Line { X1 = 1, Y1 = 23, X2 = 33, Y2 = 23, Stroke = Bar.TrackBrush, StrokeThickness = 1.5 });
            gSunDot = new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xC2, 0x3D)) };
            gSun.Children.Add(gSunDot);
        }

        // Доля светового дня, которая уже прошла: 0 — восход, 1 — закат; вне дня — -1
        public static double DayProgress(string sunrise, string sunset, DateTime now)
        {
            TimeSpan a, b;
            if (!TimeSpan.TryParse(sunrise, out a) || !TimeSpan.TryParse(sunset, out b) || b <= a) return -1;
            double f = (now.TimeOfDay - a).TotalMinutes / (b - a).TotalMinutes;
            return f < 0 || f > 1 ? -1 : f;
        }

        Border wIconHost;
        TextBlock wHumSub, wPresSub, wRainSub, wSunSub;

        // Плитка: подпись сверху, крупное значение и подстрочка снизу, прибор справа
        FrameworkElement WTileBig(string label, out TextBlock value, out TextBlock sub, FrameworkElement gauge)
        {
            var g = new Grid { Margin = new Thickness(11, 9, 9, 9) };
            g.Children.Add(new TextBlock { Text = label.ToUpper(), Foreground = Faint, FontSize = 9.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Top });
            var bottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            value = new TextBlock { Foreground = Fg, FontSize = 17, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            sub = new TextBlock { Foreground = Dim, FontSize = 10.5, Margin = new Thickness(0, 1, 0, 0) };
            // подстрочка — до двух строк («опасный · завтра 11» целиком, а не «…завтра 1…»): стопка растёт вверх и
            // помещается в плитку; подсказка повторяет текст, даже когда он меняется
            Ui.Lines(sub, 2);
            sub.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Text") { RelativeSource = System.Windows.Data.RelativeSource.Self });
            bottom.Children.Add(value); bottom.Children.Add(sub);
            g.Children.Add(bottom);
            var vb = new Viewbox { Height = 34, Child = gauge, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) };
            g.Children.Add(vb);
            return new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Block, Margin = new Thickness(3), Child = g };
        }

        void FillWeather()
        {
            Color[] sky = Weather.Sky(weather.Code, weather.IsDay);
            skyA.Color = sky[0]; skyB.Color = sky[1];
            wCity.Text = weather.City;
            wCity.ToolTip = weather.City + "\nКлик — сменить город";   // длинное название — целиком
            if (wIconHost != null) wIconHost.Child = WeatherArt.Icon(weather.Code, weather.IsDay, 48);
            wDesc.Text = Weather.Describe(weather.Code);
            if (wSummary != null) wSummary.Text = WeatherSummary(weather);
            if (wPet != null)
            {
                wPet.Prop = "";   // погоду и так показывает крупный значок рядом — второй у зверька лишний
                wPet.Sky = SkySign();   // а сценки — по небу: под дождём отряхивается, в снег мёрзнет, на солнце загорает
                wPet.Mood(weather.Code >= 95 ? "alarm" : weather.IsDay && weather.Code <= 1 ? "happy" : "idle");
            }
            wFeels.Text = "Ощущается как " + Weather.Temp(weather.Feels);
            wHiLo.Text = "Днём " + Weather.Temp(weather.Max) + " · ночью " + Weather.Temp(weather.Min);
            // в тесной карточке эти строки бывают сокращены «…» — целиком в подсказке (показывается, только если сокращены)
            wFeels.ToolTip = wFeels.Text; wHiLo.ToolTip = wHiLo.Text;
            if (wSummary != null) wSummary.ToolTip = wSummary.Text;
            // солнце: ближайшее событие крупно, оба времени в подстрочке. Запасной прогноз (MET Norway) восхода
            // и заката не знает — тогда прочерк и «нет данных», а не пустая плитка с «восход завтра»
            TimeSpan sr, ss;
            bool hasSun = !string.IsNullOrEmpty(weather.Sunrise) && !string.IsNullOrEmpty(weather.Sunset);
            bool beforeSet = TimeSpan.TryParse(weather.Sunset, out ss) && DateTime.Now.TimeOfDay < ss;
            bool beforeRise = TimeSpan.TryParse(weather.Sunrise, out sr) && DateTime.Now.TimeOfDay < sr;
            wSun.Text = hasSun ? (beforeRise ? weather.Sunrise : beforeSet ? weather.Sunset : weather.Sunrise) : "—";
            wSunSub.Text = hasSun ? (beforeRise ? "восход" : beforeSet ? "закат" : "восход завтра") : "нет данных";
            wHumSub.Text = "точка росы " + Weather.Temp(Math.Round(weather.DewPoint));
            wPresSub.Text = weather.PressureTrend > 0.4 ? "↑ растёт" : weather.PressureTrend < -0.4 ? "↓ падает" : "→ стабильно";
            // осадки — за сегодняшний день («сутки» в сводке неба — это 24 часа вперёд, и вместе они спорили бы);
            // десятичная запятая — и при английском формате чисел в Windows
            var ru = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
            wRainSub.Text = weather.RainMm > 0.05 ? weather.RainMm.ToString("0.#", ru) + " мм сегодня" : weather.RainProb > 0 ? "0 мм сегодня" : "сегодня без осадков";
            wUvSub.Text = (weather.Uv < 3 ? "низкий" : weather.Uv < 6 ? "средний" : weather.Uv < 8 ? "высокий" : "опасный") + (weather.UvTomorrow >= 0 ? " · завтра " + Math.Round(weather.UvTomorrow) : "");
            // штиль (меньше 0,3 м/с): у ветра нет направления — ни буквы стороны света, ни стрелки на компасе
            bool calm = weather.Wind < 0.3;
            wWindSub.Text = calm ? "штиль" : Weather.WindName(weather.WindDir);
            if (gCompass != null) foreach (UIElement part in gCompass.Children) if (part.RenderTransform == gNeedle) part.Visibility = calm ? Visibility.Hidden : Visibility.Visible;
            RenderForecast();
            weatherAnimAt = Environment.TickCount | 1;
            AnimateWeather();
        }

        // «Цифры оживают»: при открытии вкладки значения набегают от нуля.
        void AnimateWeather()
        {
            if (weather == null || weather.Error != null) return;
            double t = weatherAnimAt == 0 || Still ? 1 : Math.Min(1, unchecked(Environment.TickCount - weatherAnimAt) / 750.0);   // «Меньше движения» — сразу итоговые числа
            double e = 1 - Math.Pow(1 - t, 3);
            wTemp.Text = Weather.Temp(Math.Round(weather.Temp * e) + 0.0);
            var ru = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");   // «4,2 м/с» с запятой и в английской Windows
            wWind.Text = weather.Wind < 0.3 ? "0 м/с" : (weather.Wind * e).ToString("0.0", ru) + " м/с";   // штиль — «0», а не «0,0»
            wHum.Text = Math.Round(weather.Humidity * e) + "%";
            wPres.Text = Math.Round(weather.Pressure * e) + " мм";
            wUv.Text = (weather.Uv * e).ToString("0.#", ru);
            wRain.Text = weather.RainProb < 0 ? "—" : Math.Round(weather.RainProb * e) + "%";   // −1 — вероятность неизвестна (MET Norway её не даёт)
            if (gHum != null)
            {
                // Приборы оживают вместе с цифрами
                gHum.Set(weather.Humidity / 100.0 * e);
                gRain.Set(weather.RainProb / 100.0 * e);
                gNeedle.Angle = (weather.WindDir + 180) * e;                       // стрелка смотрит туда, куда дует
                double pf = Math.Max(0, Math.Min(1, (weather.Pressure - 720) / 60.0));   // 720…780 мм рт. ст.
                gPresNeedle.Angle = -110 + 220 * pf * e;
                double uf = Math.Max(0, Math.Min(1, weather.Uv / 11.0)) * e;
                Canvas.SetTop(gUvDot, 21 - 21 * uf);
                double day = DayProgress(weather.Sunrise, weather.Sunset, DateTime.Now);
                gSunDot.Visibility = day < 0 ? Visibility.Collapsed : Visibility.Visible;
                if (day >= 0)
                {
                    double ang = Math.PI * day * e;   // от левого края дуги к правому
                    Canvas.SetLeft(gSunDot, 17 - 14 * Math.Cos(ang) - 4);
                    Canvas.SetTop(gSunDot, 23 - 14 * Math.Sin(ang) - 4);
                }
            }
            if (t >= 1) weatherAnimAt = 0;
        }

        void RefreshWeather(string city)
        {
            if (Demo) return;   // в демо — выдуманный прогноз, в сеть не ходим
            if (string.IsNullOrEmpty(city) || weatherBusy) return;
            weatherBusy = true;
            weatherAt = Environment.TickCount;
            bool same = city == Store.Get("cityQuery");   // обновляем прогноз того же города, а не ищем новый
            ThreadPool.QueueUserWorkItem(delegate
            {
                WeatherData w = Weather.Fetch(city);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    weatherBusy = false;
                    weatherNoLink = w != null && w.NoLink;
                    // Не загрузилось (сети ещё нет — после сна, при входе в Windows): пробуем снова через пару минут, а не через полчаса,
                    // и прошлый прогноз не стираем ошибкой
                    bool failed = w == null || w.Error != null;
                    if (failed && city == Store.Get("cityQuery")) weatherAt = unchecked(Environment.TickCount - 28 * 60 * 1000);
                    if (failed && same && weather != null && weather.Error == null)
                    {
                        if (expanded && page == PWeather) Toast("", "Нет связи — показан прошлый прогноз", null, -1, null);
                        return;
                    }
                    weather = w; if (w != null && w.Error == null) weatherSearchOpen = false;
                    WeatherNoNet(false);
                    RenderWeather(); RenderCompact();
                    HubShareWeather();   // новый прогноз — и для других приложений dev.txt (CoreHub.cs)
                    RainCheck();
                }));
            });
        }

        // «Скоро дождь»: прогноз обновился — не пора ли предупредить (Weather.RainSoon). При «Не беспокоить» — тихо
        // в историю, как события календаря. Когда предупреждали, помнит ключ rainAt: и после перезапуска не чаще раза в три часа
        void RainCheck()
        {
            if (weather == null || weather.Error != null) return;
            long ticks;
            DateTime last = long.TryParse(Store.Get("rainAt"), out ticks) && ticks > 0 && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks) : DateTime.MinValue;
            int p = Weather.RainSoon(Store.Get("rainAlert") != "0", Store.Get("cityQuery") != "", weather.RainPrevHour, weather.RainNextHour, weather.Code, last, DateTime.Now);
            if (p < 0) return;
            Store.Set("rainAt", DateTime.Now.Ticks.ToString());
            string title = Weather.RainTitle(weather.CodeNextHour), sub = Weather.RainSub(p);
            if (CoreHub.RemindRoute("weather", QuietNow) == "history") { Quiet("Погода", title, sub); return; }
            ShowCardEx(RainArt(Weather.RainArtCode(weather.CodeNextHour), weather.IsDay), null, title, sub, delegate { SetState(2); ShowPage(PWeather); }, null, null, false);
            HideCardButton();
            if (state == 3) cardPage = PWeather;   // колёсиком вниз — во вкладку «Погода»
            cardUntil = Environment.TickCount + 12000;
        }

        // Значок карточки «Скоро дождь» — цветная погода (WeatherArt) на небе её цвета, картинкой: в карточке он квадратный
        static ImageSource RainArt(int code, bool day)
        {
            Color[] sky = Weather.Sky(code, day);
            var g = new Grid { Width = 52, Height = 52, Background = new LinearGradientBrush(sky[0], sky[1], 90) };
            var icon = WeatherArt.Icon(code, day, 36);
            icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(icon);
            g.Measure(new Size(52, 52)); g.Arrange(new Rect(0, 0, 52, 52)); g.UpdateLayout();
            var rt = new RenderTargetBitmap(104, 104, 192, 192, PixelFormats.Pbgra32);   // вдвое плотнее — чётко и на экране 200%
            rt.Render(g);
            rt.Freeze();
            return rt;
        }

        // Прогноз не загрузился, потому что не ответил ни один сервис, а Windows говорит, что интернета нет: так и пишем —
        // без догадок о провайдере и без обещания «через пару минут». Без интернета остров пробует редко (WeatherEvery),
        // а когда интернет вернётся, прогноз загрузит NetResult (Reactions.cs). render — перерисовать вкладку «Погода»
        const string WeatherNoNetText = "Нет интернета — прогноз загрузится, когда он появится";

        // Через сколько минут после прошлой попытки снова загружать прогноз (OnTick; после неудачи RefreshWeather сдвигает
        // прошлую попытку так, что следующая — через пару минут). Обычно раз в полчаса. Раз в три часа — только когда
        // прошлая попытка сорвалась из-за связи (noLink), а Windows говорит, что интернета нет: когда он вернётся, прогноз
        // загрузит NetResult. Совсем не пробуем — нельзя: Windows ошибается и пишет «нет интернета» при живой сети (бывает
        // с VPN и прокси). Удачная загрузка при таком «нет интернета» оставляет обычные полчаса
        public static int WeatherEvery(bool netKnown, bool netOnline, bool noLink)
        {
            return netKnown && !netOnline && noLink ? 3 * 60 : 30;
        }

        void WeatherNoNet(bool render)
        {
            if (weather == null || weather.Error == null || !weather.NoLink || !netKnown || netOnline || weather.Error == WeatherNoNetText) return;
            weather.Error = WeatherNoNetText;
            if (render) RenderWeather();
        }

        Grid weatherSearch;
        bool weatherSearchOpen;
        StackPanel wfcSwitch;

        // Переключатель «Часы / Неделя» и сам прогноз
        void RenderForecast()
        {
            if (weather == null) return;
            bool week = Store.Get("weatherWeek") == "1";
            wfcSwitch.Children.Clear();
            string[] names = { "Часы", "Неделя" };
            for (int i = 0; i < 2; i++)
            {
                bool on = (i == 1) == week;
                int idx = i;
                var chip = new Border { Height = 24, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 0, 10, 1), Margin = new Thickness(0, 1, 0, 1), Background = on ? (Brush)Glass.Strong : Brushes.Transparent, Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = names[i], FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = on ? Fg : Dim, VerticalAlignment = VerticalAlignment.Center } };
                Ui.Seg(chip, on);
                chip.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; Store.Set("weatherWeek", idx == 1 ? "1" : "0"); RenderForecast(); };
                wfcSwitch.Children.Add(chip);
            }
            wHours.Visibility = week ? Visibility.Collapsed : Visibility.Visible;
            wDays.Visibility = week ? Visibility.Visible : Visibility.Collapsed;
            if (week) RenderWeek(); else RenderHourCurve();
        }

        // Часы: колонки «время · значок · температура», первая — «Сейчас»
        void RenderHourCurve()
        {
            wHours.Children.Clear();
            int n = Math.Min(5, weather.Hours.Count);
            var ug = new UniformGrid { Rows = 1, Columns = Math.Max(1, n) };
            for (int i = 0; i < n; i++)
            {
                string[] h = weather.Hours[i];
                int code; int.TryParse(h.Length > 3 ? h[3] : "", out code);
                bool day = h.Length > 4 ? h[4] == "1" : true;
                ug.Children.Add(ForecastCell(i == 0 ? "Сейчас" : h[0], WeatherArt.Icon(code, day, 24), h[2], null, i == 0));
            }
            wHours.Children.Add(ug);
        }

        void RenderWeek()
        {
            wDays.Children.Clear();
            int n = Math.Min(6, weather.Days.Count);
            var ug = new UniformGrid { Rows = 1, Columns = Math.Max(1, n) };
            for (int i = 0; i < n; i++)
            {
                string[] d = weather.Days[i];
                int code; int.TryParse(d.Length > 4 ? d[4] : "", out code);
                ug.Children.Add(ForecastCell(d[0], WeatherArt.Icon(code, true, 24), d[2], d[3], i == 0));
            }
            wDays.Children.Add(ug);
        }

        FrameworkElement ForecastCell(string head, FrameworkElement icon, string temp, string low, bool now)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock { Text = head, Foreground = now ? Fg : Dim, FontSize = 10.5, FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center });
            icon.Margin = new Thickness(0, 3, 0, 3);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(icon);
            sp.Children.Add(new TextBlock { Text = temp, Foreground = Fg, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
            // ночная — своей строкой под дневной: «−15° −22°» в одну строку не влезает в колонку недели (около 49 точек)
            if (low != null) sp.Children.Add(new TextBlock { Text = low, Foreground = Dim, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -1, 0, 0) });
            return now ? (FrameworkElement)new Border { Background = Glass.Fill, CornerRadius = new CornerRadius(12), Margin = new Thickness(1, 0, 1, 0), Child = sp } : sp;
        }

        void RenderWeather()
        {
            bool ok = weather != null && weather.Error == null;
            if (wCredit != null) wCredit.Text = !ok ? "Данные Open-Meteo" : weather.Source == "демо" ? "Демо-данные" : "Данные " + weather.Source;
            if (weatherSearch != null) weatherSearch.Visibility = !ok || weatherSearchOpen ? Visibility.Visible : Visibility.Collapsed;
            weatherGrid.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
            if (pages != null) ApplyPageExtra();   // поиск города открыли или закрыли — панель растёт или возвращается (PageExtra); вкладки ещё строятся — pages пуст
            weatherBody.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
            weatherBody.Children.Clear();
            if (weather == null || weather.Error != null)
            {
                string msg = weather != null ? weather.Error : "Введите город и нажмите «Показать».\nТолько после этого приложение обратится в сеть — к open-meteo.com (если он недоступен — к OpenStreetMap и MET Norway).";
                // пустая погода — тоже со зверьком, как остальные пустые списки: подпись в 12 точках под ним, а не далеко внизу
                weatherBody.Children.Add(PetSpot(weather != null ? "sad" : "idle", 60, 12, "weather"));
                weatherBody.Children.Add(new TextBlock { Text = msg, Foreground = Dim, FontSize = 13, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 440, LineHeight = 20 });
                return;
            }
            FillWeather();
        }

        // ------------------------------------------------------ Система
        Tile quietTile;

        FrameworkElement BuildSystemPage()
        {
            var sp = new StackPanel();
            var lockTile = new Tile("", "Блокировка", delegate { Native.LockWorkStation(); });
            sleepTile = new Tile("", "Сон", delegate
            {
                int now = Environment.TickCount;
                if (sleepArmedAt != 0 && unchecked(now - sleepArmedAt) < 3000) { sleepArmedAt = 0; sleepTile.Label.Text = "Сон"; Native.SetSuspendState(false, false, false); }
                else { sleepArmedAt = now; sleepTile.Label.Text = "Ещё раз"; }
            });
            themeTile = new Tile("", "Тёмная тема", delegate { SetDarkTheme(!IsDarkTheme()); RenderSystem(); });
            micTile = new Tile("", "Микрофон", delegate { Audio.SetMicMuted(!Audio.MicMuted()); RenderSystem(); });
            autoTile = new Tile("", "Автозапуск", delegate { Autostart.Set(!Autostart.IsOn()); RenderSystem(); });
            lyrTile = new Tile("", "Тексты песен", delegate
            {
                Store.Set("lyrics", LyricsOn() ? "off" : "on");
                lyricsKey = null; SetLyrics(null); RenderMedia(); RenderSystem();
            });
            Tile restartTile = null, offTile = null;
            restartTile = new Tile("", "Перезагрузка", delegate { Arm(restartTile, "Перезагрузка", delegate { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); }); });
            offTile = new Tile("", "Выключение", delegate { Arm(offTile, "Выключение", delegate { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false }); }); });
            // Центр управления: сеть, Bluetooth, VPN
            netTile = new Tile("", "Сеть", delegate
            {
                if (control.HasWifi) ShowWifi(true);
                else { try { System.Diagnostics.Process.Start("ms-settings:network-status"); } catch { } }
            });
            btTile = new Tile("", "Bluetooth", delegate { ShowBt(true); });
            vpnTile = new Tile("", "VPN", delegate
            {
                if (control.VpnOn == null) { Toast("", "VPN-клиент WARP не найден", null, -1, null); return; }
                bool on = control.VpnOn != true;
                Toast("", on ? "VPN включается…" : "VPN выключается…", null, -1, accent);
                ThreadPool.QueueUserWorkItem(delegate { Warp.Set(on); Thread.Sleep(2500); Dispatcher.BeginInvoke(new Action(RefreshControl)); });
            });
            quietTile = new Tile(((char)0xE708).ToString(), "Не беспокоить", delegate { SetQuiet(QuietNow ? 0 : 60); RenderSystem(); });
            // Плитки разложены по смыслу, у каждой группы подпись: что подключено, как ведёт себя Kapsula, питание компьютера.
            // Плитки «Настройки» здесь больше нет — шестерёнка стоит в углу панели на любой вкладке.
            // Конструктор: двенадцать плиток и нагрузка лежат на сетке 4×4 — их можно переставлять и прятать
            Tile[] sysTiles = { netTile, btTile, vpnTile, micTile, themeTile, autoTile, lyrTile, quietTile, lockTile, sleepTile, restartTile, offTile };
            string[] sysIds = { "net", "bt", "vpn", "mic", "theme", "auto", "lyrics", "quiet", "lock", "sleep", "restart", "off" };
            var sb = PageBoard(PSystem, "system", 4, 4, 8);
            for (int i = 0; i < sysTiles.Length; i++)
            {
                Tile tl = sysTiles[i];
                // Подпись — сколько её помещается справа от значка (плитка 131: кромка 2, поля 10, значок 24, отступ 7),
                // до двух строк по 15 («Микрофон» / «выключен»), а не обрезок по букве у края плитки.
                // Подсказка плитки повторяет подпись, даже когда та меняется (RenderControl, RenderSystem, Arm)
                tl.Compact(); tl.Label.FontSize = 11.5; tl.Label.MaxWidth = sb.CellW - 43; tl.Label.LineHeight = 15;
                Ui.Lines(tl.Label, 2);
                tl.Root.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = tl.Label });
                sb.Add(sysIds[i], tl.Label.Text, tl.Root, i % 4, i / 4, 1, 1, false);
            }

            var stats = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(16, 8, 16, 8) };
            // процессор и память — в одну строку, чтобы над ними поместились яркость и питание
            var rows = new UniformGrid { Rows = 1, Columns = 2 };
            // полоса: половина ширины минус подпись 76, отступ «Памяти» 20 и проценты 48; у ноутбука справа — заряд батареи, за ним чашка «Не засыпать»
            double statW = (PageW - 32 - 24) / 2 - 76 - 20 - 48 + 4 - (BatteryPresent() ? 38 : 0) - 19;
            cpuBar = new Bar(statW, 5, accent, 22);
            ramBar = new Bar(statW, 5, new SolidColorBrush(Color.FromRgb(0x5A, 0xA9, 0xFF)), 22);
            rows.Children.Add(StatRow("Процессор", cpuBar, out cpuText));
            // «Память» отодвинута от процентов процессора: «25%» читается как его, а не как подпись к памяти
            var ramRow = StatRow("Память", ramBar, out ramText);
            ramRow.Margin = new Thickness(20, 0, 0, 0);
            rows.Children.Add(ramRow);
            var statsRow = new Grid();
            statsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            statsRow.Children.Add(rows);
            FrameworkElement chip = BuildBatChip();
            Grid.SetColumn(chip, 1); statsRow.Children.Add(chip);
            // «Не засыпать» — чашка рядом с батареей: всё про питание в одном месте
            statsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border cup = AwakeBtn(32);
            cup.Margin = new Thickness(6, 0, -4, 0); cup.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(cup, 2); statsRow.Children.Add(cup);
            stats.Child = statsRow;
            sb.Add("load", "Нагрузка", stats, 0, 3, 4, 1, false);
            WireBoard(sb);
            sb.Load();
            sp.Children.Add(sb.Root);

            sysMain = sp;
            var page = new Grid();
            page.Children.Add(sp);

            // Панель Bluetooth: открывается поверх плиток
            btPanel = new DockPanel { Visibility = Visibility.Collapsed };
            var head = new Grid { Height = 32, Margin = new Thickness(0, 0, 0, 10) };
            var back = Btn("Назад", false, 0, 30, delegate { ShowBt(false); });
            var backRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            backRow.Children.Add(new TextBlock { Text = "", FontFamily = Icons, FontSize = 11, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) });
            backRow.Children.Add(new TextBlock { Text = "Назад", Foreground = Fg, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            back.Child = backRow;
            back.HorizontalAlignment = HorizontalAlignment.Left;
            head.Children.Add(back);
            head.Children.Add(new TextBlock { Text = "Bluetooth", Foreground = Fg, FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            btSwitch = Btn("Включён", false, 0, 30, delegate
            {
                bool on = control.BtOn != true;
                btSwitchLabel.Text = on ? "Включается…" : "Выключается…";
                ThreadPool.QueueUserWorkItem(delegate { Radios.Set(false, on); Thread.Sleep(600); Dispatcher.BeginInvoke(new Action(RefreshControl)); });
            });
            btSwitchLabel = (TextBlock)btSwitch.Child;
            btSwitch.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(btSwitch);
            DockPanel.SetDock(head, Dock.Top);
            btPanel.Children.Add(head);
            var btFoot = new TextBlock { Text = "Наушники и колонки, связанные с компьютером: клик подключает или отключает. Ниже — другие подключённые устройства, например мышь или геймпад, с зарядом, если они его сообщают.", Foreground = Faint, FontSize = 11.5, Margin = new Thickness(4, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(btFoot, Dock.Bottom);
            btPanel.Children.Add(btFoot);
            btList = new StackPanel();
            var btScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = btList };
            btScroll.ScrollChanged += delegate { FadeScrollEdges(btScroll, true, 16); };   // длинный список — край тает, а не режет строку
            btPanel.Children.Add(btScroll);
            page.Children.Add(btPanel);

            // Панель Wi-Fi: список сетей, подключение с паролем, не открывая параметры Windows
            wifiPanel = new DockPanel { Visibility = Visibility.Collapsed };
            var whead = new Grid { Height = 32, Margin = new Thickness(0, 0, 0, 10) };
            var wback = Btn("Назад", false, 0, 30, delegate { ShowWifi(false); });
            var wbackRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            wbackRow.Children.Add(new TextBlock { Text = ((char)0xE72B).ToString(), FontFamily = Icons, FontSize = 11, Foreground = Fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) });
            wbackRow.Children.Add(new TextBlock { Text = "Назад", Foreground = Fg, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            wback.Child = wbackRow;
            wback.HorizontalAlignment = HorizontalAlignment.Left;
            whead.Children.Add(wback);
            whead.Children.Add(new TextBlock { Text = "Wi-Fi", Foreground = Fg, FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            wifiSwitch = Btn("Включён", false, 0, 30, delegate
            {
                bool on = control.WifiOn != true;
                wifiSwitchLabel.Text = on ? "Включается…" : "Выключается…";
                // Сети ищем, когда уже известно новое состояние радио (RenderControl), иначе подпись и список — от прежнего.
                // После включения Windows заполняет список сетей не сразу — через пару секунд ищем ещё раз.
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Radios.Set(true, on); Thread.Sleep(1500);
                    Dispatcher.BeginInvoke(new Action(delegate { wifiRescanPending = true; RefreshControl(); }));
                    if (!on) return;
                    Thread.Sleep(3000);
                    Dispatcher.BeginInvoke(new Action(delegate { if (wifiPanel.Visibility == Visibility.Visible) ScanWifi(); }));
                });
            });
            wifiSwitchLabel = (TextBlock)wifiSwitch.Child;
            wifiSwitch.HorizontalAlignment = HorizontalAlignment.Right;
            whead.Children.Add(wifiSwitch);
            DockPanel.SetDock(whead, Dock.Top);
            wifiPanel.Children.Add(whead);
            var wfoot = new TextBlock { Text = "Пароль передаётся только Windows: она запоминает сеть, как при подключении из своего меню.", Foreground = Faint, FontSize = 11.5, Margin = new Thickness(4, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(wfoot, Dock.Bottom);
            wifiPanel.Children.Add(wfoot);
            wifiList = new StackPanel();
            var wifiScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = wifiList };
            wifiScroll.ScrollChanged += delegate { FadeScrollEdges(wifiScroll, true, 16); };   // сетей в доме много — край тает, а не режет строку
            wifiPanel.Children.Add(wifiScroll);
            page.Children.Add(wifiPanel);
            return page;
        }

        DockPanel wifiPanel;
        StackPanel wifiList;
        Border wifiSwitch;
        TextBlock wifiSwitchLabel;
        List<WifiNet> wifiNets;
        bool wifiBusy;
        bool wifiRescanPending;   // Wi-Fi включили или выключили — поискать сети, когда придёт новое состояние радио
        string wifiAsk;   // сеть, для которой открыто поле пароля
        string wifiFailed;   // защищённая сеть, к которой только что не удалось подключиться: следующий «Подключить» спросит пароль

        void ShowWifi(bool on)
        {
            wifiPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            sysMain.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            if (!on) { wifiAsk = null; return; }
            wifiSwitchLabel.Text = control.WifiOn == true ? "Включён" : "Выключен";
            ScanWifi();
        }

        void ScanWifi()
        {
            if (Demo) { wifiNets = DemoWifi(); RenderWifi(); return; }   // в демо — придуманные сети
            if (wifiBusy) return;
            wifiBusy = true;
            if (wifiNets == null) { wifiList.Children.Clear(); wifiList.Children.Add(new TextBlock { Text = "Ищу сети…", Foreground = Dim, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 70, 0, 0) }); }
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<WifiNet> nets = Wifi.List();
                Dispatcher.BeginInvoke(new Action(delegate { wifiBusy = false; wifiNets = nets; RenderWifi(); }));
            });
        }

        void RenderWifi()
        {
            wifiSwitchLabel.Text = control.WifiOn == true ? "Включён" : "Выключен";
            wifiList.Children.Clear();
            if (wifiNets == null || wifiNets.Count == 0)
            {
                wifiList.Children.Add(new TextBlock { Text = control.WifiOn != true ? "Wi-Fi выключен" : (Wifi.Error ?? "Сети не найдены"), Foreground = Dim, FontSize = 13, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20, 60, 20, 12) });
                if (Wifi.NeedsLocation)
                {
                    var open = Btn("Открыть параметры местоположения", false, 0, 30, delegate { try { System.Diagnostics.Process.Start("ms-settings:privacy-location"); } catch { } });
                    open.HorizontalAlignment = HorizontalAlignment.Center;
                    wifiList.Children.Add(open);
                }
                return;
            }
            foreach (WifiNet wn in wifiNets)
            {
                WifiNet net = wn;
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                // значок силы сигнала: четыре ступени
                char sig = (char)(net.Signal >= 80 ? 0xE701 : net.Signal >= 55 ? 0xE874 : net.Signal >= 30 ? 0xE873 : 0xE872);
                row.Children.Add(new TextBlock { Text = sig.ToString(), FontFamily = Icons, FontSize = 17, Foreground = net.Connected ? accent : Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                // Имя сети — до двух строк шрифтом острова; замок — своей колонкой сразу за именем, «…» его не съедает
                var nameRow = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
                nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var ssid = new TextBlock { Text = net.Ssid, Foreground = Fg, FontSize = 13.5, FontWeight = FontWeights.SemiBold, ToolTip = net.Ssid };
                Ui.Lines(ssid, 2);
                nameRow.Children.Add(ssid);
                if (net.Secure)
                {
                    var lockGlyph = new TextBlock { Text = ((char)0xE72E).ToString(), FontFamily = Icons, FontSize = 11, Foreground = Dim, Margin = new Thickness(6, 3, 0, 0), VerticalAlignment = VerticalAlignment.Top, ToolTip = "Сеть с паролем" };
                    Grid.SetColumn(lockGlyph, 1); nameRow.Children.Add(lockGlyph);
                }
                texts.Children.Add(nameRow);
                // одним складом: «Подключено» · «Сохранено» · «Защищено» · «Без пароля»
                texts.Children.Add(new TextBlock { Text = net.Connected ? "Подключено" : net.Known ? "Сохранено" : net.Secure ? "Защищено" : "Без пароля", Foreground = Faint, FontSize = 11 });
                Grid.SetColumn(texts, 1); row.Children.Add(texts);
                var act = Btn(net.Connected ? "Отключить" : "Подключить", false, 0, 28, delegate
                {
                    if (net.Connected) { ThreadPool.QueueUserWorkItem(delegate { Wifi.Disconnect(); Thread.Sleep(800); Dispatcher.BeginInvoke(new Action(delegate { RefreshControl(); ScanWifi(); })); }); return; }
                    if (net.Secure && (!net.Known || net.Ssid == wifiFailed)) { wifiAsk = wifiAsk == net.Ssid ? null : net.Ssid; RenderWifi(); return; }
                    ConnectWifi(net, null);
                });
                if (!net.Connected) { act.Background = Tile.Accent; ((TextBlock)act.Child).Foreground = Brushes.White; }
                act.Margin = new Thickness(10, 0, 12, 0); act.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(act, 2); row.Children.Add(act);
                var box = new StackPanel();
                box.Children.Add(new Border { MinHeight = 50, Padding = new Thickness(0, 5, 0, 5), Child = row });   // имя в две строки — строка растёт
                if (wifiAsk == net.Ssid)
                {
                    // поле пароля прямо под сетью
                    var pw = new PasswordBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Fg, CaretBrush = Fg, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center };
                    var pwRow = new Grid { Margin = new Thickness(44, 0, 12, 10), Height = 34 };
                    pwRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    pwRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    pwRow.Children.Add(new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 0, 10, 0), Child = pw, ToolTip = "Пароль сети" });
                    var go = Btn("Подключиться", false, 0, 34, delegate { ConnectWifi(net, pw.Password); });
                    go.Margin = new Thickness(8, 0, 0, 0);
                    Grid.SetColumn(go, 1); pwRow.Children.Add(go);
                    pw.KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; ConnectWifi(net, pw.Password); } };
                    box.Children.Add(pwRow);
                    SetNoActivate(false); Activate();
                    Dispatcher.BeginInvoke(new Action(delegate { pw.Focus(); }), DispatcherPriority.Input);
                }
                wifiList.Children.Add(new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Row, Margin = new Thickness(0, 0, 0, 6), Child = box });
            }
        }

        void ConnectWifi(WifiNet net, string password)
        {
            wifiAsk = null;
            Toast(((char)0xE701).ToString(), "Подключаюсь к " + net.Ssid + "…", null, -1, accent);
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = Wifi.Connect(net, password);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Toast(((char)0xE701).ToString(), ok ? "Подключено: " + net.Ssid : "Не удалось подключиться к " + net.Ssid, null, -1, ok ? (Brush)accent : RecRed);
                    wifiFailed = !ok && net.Secure ? net.Ssid : null;   // сохранённый пароль не подошёл (например, его сменили на роутере) — по следующему нажатию дать ввести новый
                    RefreshControl(); ScanWifi();
                }));
            });
        }

        void ShowBt(bool on)
        {
            btPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            sysMain.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            if (on) { RenderBt(); RefreshControl(); }
        }

        // Состояние сети, Bluetooth и VPN опрашивается в фоне, чтобы интерфейс не замирал.
        void RefreshControl()
        {
            if (Demo) { control = DemoControl(); RenderControl(); return; }   // в демо — придуманные сеть и Bluetooth
            if (controlBusy) return;
            controlBusy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var c = new ControlState();
                try
                {
                    foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                        var t = ni.NetworkInterfaceType;
                        if (t == System.Net.NetworkInformation.NetworkInterfaceType.Loopback || t == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                        if (ni.GetIPProperties().GatewayAddresses.Count == 0) continue;
                        c.NetUp = true;
                        c.NetName = t == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet";
                        break;
                    }
                }
                catch { }
                c.WifiOn = Radios.Get(true);
                c.HasWifi = c.WifiOn != null;
                c.BtOn = Radios.Get(false);
                c.VpnOn = Warp.Status();
                c.Bt = BtAudio.List();
                try
                {
                    foreach (BtBattery.Device bd in BtBattery.Connected())
                    {
                        if (bd.Battery >= 0 && bd.Name != "") c.BtBattery[bd.Name] = bd.Battery;
                        if (!bd.Audio) c.Gadgets.Add(bd);   // мышь, клавиатура, геймпад — в списке Bluetooth под наушниками, с зарядом
                    }
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(delegate { controlBusy = false; control = c; RenderControl(); }));
            });
        }

        void RenderControl()
        {
            // словами целиком, без «вкл/выкл»: подпись плитки переносится на вторую строку («Wi-Fi не» / «подключён»)
            netTile.Label.Text = control.HasWifi ? (control.WifiOn == true ? (control.NetUp && control.NetName == "Wi-Fi" ? "Wi-Fi" : "Wi-Fi не подключён") : "Wi-Fi выключен") : (control.NetUp ? control.NetName : "Нет сети");
            netTile.Glyph.Text = control.HasWifi ? "" : "";
            netTile.SetActive(control.HasWifi ? control.WifiOn == true : control.NetUp);
            btTile.SetActive(control.BtOn == true);
            int connected = control.Bt.FindAll(delegate(BtDevice b) { return b.Connected; }).Count;
            // «Bluetooth · 1 устройство», а не загадочное «Bluetooth · 1» (Plural не отрывает число от слова при переносе)
            btTile.Label.Text = control.BtOn == null ? "Нет Bluetooth" : (connected > 0 ? "Bluetooth · " + Plural(connected, "устройство", "устройства", "устройств") : "Bluetooth");
            vpnTile.SetActive(control.VpnOn == true);
            vpnTile.Label.Text = control.VpnOn == null ? "VPN не найден" : (control.VpnOn == true ? "VPN включён" : "VPN");
            if (btPanel.Visibility == Visibility.Visible) RenderBt();
            // Панель Wi-Fi открыта — подпись переключателя и список сетей по свежему состоянию радио.
            // Пока радио переключается, «Включается…» не трогаем: новое состояние придёт вместе с просьбой поискать сети.
            bool rescan = wifiRescanPending; wifiRescanPending = false;
            if (wifiPanel != null && wifiPanel.Visibility == Visibility.Visible && (rescan || !wifiSwitchLabel.Text.EndsWith("…", StringComparison.Ordinal)))
            {
                string radio = control.WifiOn == true ? "Включён" : "Выключен";
                bool changed = wifiSwitchLabel.Text != radio;   // радио переключили (здесь или в Windows) — список сетей тоже устарел
                wifiSwitchLabel.Text = radio;
                if (wifiBusy) wifiRescanPending = rescan || changed;   // поиск ещё идёт по прежнему состоянию — повторим со следующим опросом
                else if (rescan || (changed && wifiAsk == null)) ScanWifi();
            }
        }

        void RenderBt()
        {
            // Bluetooth в компьютере нет вовсе (Radios.Get вернул null): переключать нечего — переключателя нет,
            // а в списке так и сказано, а не «выключен»
            btSwitch.Visibility = control.BtOn == null ? Visibility.Collapsed : Visibility.Visible;
            btSwitchLabel.Text = control.BtOn == true ? "Включён" : "Выключен";
            btList.Children.Clear();
            // мышь, клавиатура, геймпад: подключены, но звука у них нет — отдельными строками под наушниками, с зарядом
            List<BtBattery.Device> gadgets = control.Gadgets.FindAll(delegate(BtBattery.Device g) { return !control.Bt.Exists(delegate(BtDevice b) { return b.Name == g.Name; }); });
            if (control.Bt.Count == 0 && gadgets.Count == 0)
            {
                btList.Children.Add(new TextBlock { Text = control.BtOn == null ? "На этом компьютере нет Bluetooth" : control.BtOn == true ? "Связанных наушников и колонок не найдено" : "Bluetooth выключен", Foreground = Dim, FontSize = 13, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20, 70, 20, 0) });
                return;
            }
            foreach (BtDevice bd in control.Bt)
            {
                BtDevice dev = bd;
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = "", FontFamily = Icons, FontSize = 17, Foreground = dev.Connected ? accent : Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                // переименованные устройства бывают длинными — имя до двух строк, целиком в подсказке
                var name = new TextBlock { Text = dev.Name, Foreground = Fg, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, ToolTip = dev.Name };
                Ui.Lines(name, 2);
                Grid.SetColumn(name, 1); row.Children.Add(name);
                int bat = control.BtBattery != null && control.BtBattery.ContainsKey(dev.Name) ? control.BtBattery[dev.Name] : -1;
                var status = new TextBlock { Text = dev.Connected ? (bat >= 0 ? "Подключено · " : "Подключено") : "Подключить", Foreground = dev.Connected ? accent : Dim, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 16, 0) };
                if (dev.Connected && bat >= 0)
                {
                    // заряд — как у батареи компьютера: 20% и меньше — красным, «5%» цветом «всё хорошо» не пишем
                    var pct = new System.Windows.Documents.Run(bat + "%");
                    if (bat <= 20) pct.Foreground = RecRed;
                    status.Inlines.Add(pct);
                }
                Grid.SetColumn(status, 2); row.Children.Add(status);
                var b = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Row, MinHeight = 48, Padding = new Thickness(0, 5, 0, 5), Margin = new Thickness(0, 0, 0, 6), Child = row, Cursor = Cursors.Hand };
                b.MouseEnter += delegate { b.Background = Glass.Hover; };
                b.MouseLeave += delegate { b.Background = Glass.Fill; };
                b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    bool connect = !dev.Connected;
                    status.Text = connect ? "Подключается…" : "Отключается…";
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        bool ok = BtAudio.SetConnected(dev, connect);
                        Thread.Sleep(3500);
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!ok) Toast("", (connect ? "Не удалось подключить " : "Не удалось отключить ") + Ui.MiddleEllipsis(dev.Name, 28), null, -1, null);
                            RefreshControl();
                        }));
                    });
                };
                btList.Children.Add(b);
            }
            foreach (BtBattery.Device gd in gadgets) btList.Children.Add(GadgetRow(gd));
        }

        // Подключённое устройство без звука: значок по виду, имя и заряд, если устройство его сообщает.
        // Подключать и отключать его отсюда нечем — строка не нажимается
        FrameworkElement GadgetRow(BtBattery.Device dev)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = ((char)GadgetGlyph(dev.Kind)).ToString(), FontFamily = Icons, FontSize = 17, Foreground = accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var name = new TextBlock { Text = dev.Name, Foreground = Fg, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, ToolTip = dev.Name };
            Ui.Lines(name, 2);
            Grid.SetColumn(name, 1); row.Children.Add(name);
            var status = new TextBlock { Text = dev.Battery >= 0 ? "Подключено · " : "Подключено", Foreground = accent, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 16, 0) };
            if (dev.Battery >= 0)
            {
                var pct = new System.Windows.Documents.Run(dev.Battery + "%");   // как у наушников: 20% и меньше — красным
                if (dev.Battery <= 20) pct.Foreground = RecRed;
                status.Inlines.Add(pct);
            }
            Grid.SetColumn(status, 2); row.Children.Add(status);
            return new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Row, MinHeight = 48, Padding = new Thickness(0, 5, 0, 5), Margin = new Thickness(0, 0, 0, 6), Child = row };
        }

        // Значок устройства Bluetooth по его виду (BtBattery.Kind): геймпад, мышь, клавиатура, телефон, иначе — знак Bluetooth
        public static int GadgetGlyph(string kind)
        {
            switch (kind)
            {
                case "gamepad": return 0xE7FC;
                case "mouse": return 0xE962;
                case "keyboard": return 0xE765;
                case "phone": return 0xE8EA;
                default: return 0xE702;
            }
        }

        FrameworkElement StatRow(string label, Bar bar, out TextBlock value)
        {
            var r = new StackPanel { Orientation = Orientation.Horizontal, Height = 24 };
            // 76 — «Процессор» с запасом; шире — и проценты процессора прилипали к подписи «Память» соседней колонки
            r.Children.Add(new TextBlock { Text = label, Foreground = Dim, FontSize = 12.5, Width = 76, VerticalAlignment = VerticalAlignment.Center });
            r.Children.Add(bar.Root);
            value = new TextBlock { Foreground = Fg, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Width = 48, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            r.Children.Add(value);
            return r;
        }

        static bool IsDarkTheme()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                { object v = k == null ? null : k.GetValue("AppsUseLightTheme"); return v is int && (int)v == 0; }
            }
            catch { return false; }
        }

        static void SetDarkTheme(bool dark)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", true))
                {
                    if (k == null) return;
                    k.SetValue("AppsUseLightTheme", dark ? 0 : 1, Microsoft.Win32.RegistryValueKind.DWord);
                    k.SetValue("SystemUsesLightTheme", dark ? 0 : 1, Microsoft.Win32.RegistryValueKind.DWord);
                }
                IntPtr res;
                Native.SendMessageTimeout(new IntPtr(0xffff), 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 200, out res);
            }
            catch { }
        }

        bool camInUse;
        Ellipse camDot;

        static bool CamBusy()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam"))
                    return k != null && MicScan(k);
            }
            catch { return false; }
        }

        static bool MicBusy()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone"))
                    return k != null && MicScan(k);
            }
            catch { return false; }
        }

        static bool MicScan(Microsoft.Win32.RegistryKey k)
        {
            foreach (string n in k.GetSubKeyNames())
            {
                using (var s = k.OpenSubKey(n))
                {
                    if (s == null) continue;
                    object v = s.GetValue("LastUsedTimeStop");
                    if (v is long && (long)v == 0) return true;
                    if (n == "NonPackaged" && MicScan(s)) return true;
                }
            }
            return false;
        }

        // ------------------------------------------- окно и интеграция с системой
        // ---------------------------------------------------- горячие клавиши
        public List<Hot> Hots = new List<Hot>();

        void InitHotkeys()
        {
            const uint CA = 0x1 | 0x2; // Alt + Ctrl
            Hots.Clear();
            Hots.Add(new Hot { Id = 4, Key = "cmd", Name = "Строка команд", DefMods = 0x1, DefVk = 0x20, Run = ToggleCommand });
            Hots.Add(new Hot { Id = 1, Key = "area", Name = "Снимок области с разметкой", DefMods = CA, DefVk = 0x53, Run = delegate { StartSnip(false); } });
            Hots.Add(new Hot { Id = 2, Key = "full", Name = "Снимок всего экрана", DefMods = CA | 0x4, DefVk = 0x53, Run = FullShot });
            Hots.Add(new Hot { Id = 3, Key = "color", Name = "Пипетка", DefMods = CA, DefVk = 0x43, Run = delegate { StartSnip(true); } });
            Hots.Add(new Hot { Id = 11, Key = "ocr", Name = "Текст с экрана", DefMods = CA, DefVk = 0x4F, Run = StartOcr });
            Hots.Add(new Hot { Id = 7, Key = "qr", Name = "QR-код с экрана", DefMods = CA, DefVk = 0x51, Run = ScanQr });
            Hots.Add(new Hot { Id = 8, Key = "rec", Name = "Запись экрана", DefMods = CA, DefVk = 0x52, Run = delegate { ToggleRecord(false); } });
            Hots.Add(new Hot { Id = 10, Key = "chat", Name = "Чат с нейросетью", DefMods = CA, DefVk = 0x41, Run = OpenChat });   // отвечает выбранная нейросеть (без ключа — Duck.ai), не обязательно Claude
            Hots.Add(new Hot { Id = 9, Key = "dictate", Name = "Диктовка", DefMods = CA, DefVk = 0x44, Run = Dictate });
            Hots.Add(new Hot { Id = 6, Key = "theme", Name = "Светлая / тёмная тема", DefMods = CA, DefVk = 0x54, Run = ToggleLightDark });
            Hots.Add(new Hot { Id = 12, Key = "game", Name = "Игровой режим", DefMods = CA, DefVk = 0x47, Run = ToggleGamerMode });
            foreach (Hot h in Hots)
            {
                h.Mods = h.DefMods; h.Vk = h.DefVk;
                string[] p = Store.Get("hk_" + h.Key).Split(',');
                uint m, v;
                if (p.Length == 2 && uint.TryParse(p[0], out m) && uint.TryParse(p[1], out v)) { h.Mods = m; h.Vk = v; }
                RegisterHot(h);
            }
            // Alt+Space часто занят (PowerToys Run и подобные): тогда командная строка сама переезжает на Ctrl+Alt+Space.
            Hot cmd = Hots[0];
            if (!cmd.Ok && cmd.Mods == cmd.DefMods && cmd.Vk == cmd.DefVk)
            {
                // Перебираем запасные варианты и берём первый свободный: Ctrl+Alt+Space, Alt+Shift+Space, Ctrl+Shift+Space, Ctrl+Alt+K.
                uint[][] alt = { new uint[] { CA, 0x20 }, new uint[] { 0x1 | 0x4, 0x20 }, new uint[] { 0x2 | 0x4, 0x20 }, new uint[] { CA, 0x4B } };
                foreach (uint[] a in alt)
                {
                    cmd.Mods = a[0]; cmd.Vk = a[1];
                    RegisterHot(cmd);
                    if (cmd.Ok) break;
                }
            }
        }

        // На время ввода нового сочетания в настройках все сочетания снимаются, потом возвращаются.
        public void SuspendHotkeys(bool on)
        {
            foreach (Hot h in Hots)
            {
                if (on) Native.UnregisterHotKey(hwnd, h.Id);
                else RegisterHot(h);
            }
        }

        void RegisterHot(Hot h)
        {
            Native.UnregisterHotKey(hwnd, h.Id);
            h.Ok = h.Vk == 0 || Native.RegisterHotKey(hwnd, h.Id, h.Mods | 0x4000, h.Vk);
        }

        // Vk = 0 — сочетание отключено. Возвращает false, если сочетание занято другой программой.
        public bool SetHotkey(Hot h, uint mods, uint vk)
        {
            h.Mods = mods; h.Vk = vk;
            Store.Set("hk_" + h.Key, mods + "," + vk);
            RegisterHot(h);
            CoreHub.PublishFamily();   // страница «Клавиши» в core.txt видит новое сочетание сразу
            return h.Ok;
        }

        public static string HotText(uint mods, uint vk)
        {
            if (vk == 0) return "Отключено";
            var sb = new StringBuilder();
            if ((mods & 0x2) != 0) sb.Append("Ctrl+");
            if ((mods & 0x1) != 0) sb.Append("Alt+");
            if ((mods & 0x4) != 0) sb.Append("Shift+");
            if ((mods & 0x8) != 0) sb.Append("Win+");
            sb.Append(KeyName(KeyInterop.KeyFromVirtualKey((int)vk)));
            return sb.ToString();
        }

        // Клавиша так, как она подписана на клавиатуре: «-», «/», «PageDown», «Num 1», а не внутренние имена WPF
        // («OemMinus», «OemQuestion», «Next», «NumPad1»)
        static string KeyName(Key k)
        {
            if (k >= Key.D0 && k <= Key.D9) return ((int)(k - Key.D0)).ToString();
            if (k >= Key.NumPad0 && k <= Key.NumPad9) return "Num " + (int)(k - Key.NumPad0);
            switch (k)
            {
                case Key.Space: return "Space";
                case Key.OemTilde: return "`";
                case Key.OemMinus: return "-";
                case Key.OemPlus: return "=";
                case Key.OemComma: return ",";
                case Key.OemPeriod: return ".";
                case Key.OemQuestion: return "/";
                case Key.OemSemicolon: return ";";
                case Key.OemQuotes: return "'";
                case Key.OemOpenBrackets: return "[";
                case Key.OemCloseBrackets: return "]";
                case Key.OemPipe: case Key.OemBackslash: return "\\";
                case Key.Prior: return "PageUp";
                case Key.Next: return "PageDown";
                case Key.Return: return "Enter";
                case Key.Back: return "Backspace";
                case Key.Snapshot: return "PrintScreen";
                case Key.Capital: return "CapsLock";
                case Key.Scroll: return "ScrollLock";
                case Key.Left: return "←";
                case Key.Right: return "→";
                case Key.Up: return "↑";
                case Key.Down: return "↓";
                case Key.Multiply: return "Num *";
                case Key.Add: return "Num +";
                case Key.Subtract: return "Num −";
                case Key.Divide: return "Num /";
                case Key.Decimal: return "Num .";
            }
            return k.ToString();
        }

        // ------------------------------------------------ уведомления Windows
        volatile bool notifStop;
        volatile bool notifRunning;
        // Windows не дала доступ к уведомлениям: сам остров заново не спрашивает (запрос может показать окно Windows) —
        // только когда «Уведомления Windows» включат снова
        volatile bool notifDenied;
        // Какие уведомления уже видели — в окне, а не в потоке: поток упал и поднялся снова (OnTick), а уведомления, что
        // пришли в разрыве, всё равно показываются. То, что уже висит в Центре уведомлений, не показываем только при первом
        // запуске и когда «Уведомления Windows» включают снова (notifPrimed = false)
        HashSet<uint> notifSeen;
        volatile bool notifPrimed;
        // Падения потока подряд и когда было последнее (NotifRetry). Сбрасываются, когда поток прошёл круг без сбоя
        volatile int notifFails;
        volatile int notifFailAt;

        // Поднимать ли упавший поток уведомлений снова (OnTick пробует раз в десять секунд). После первого и второго
        // падения подряд — сразу: служба уведомлений перезапустилась, вызов Windows бросил исключение. После третьего — раз
        // в полчаса: служба отключена или эта Windows так не умеет, и попытки раз в десять секунд только засоряли бы журнал.
        // Включили «Уведомления Windows» снова — счёт сначала. fails — падения подряд, sinceFailMs — сколько прошло с последнего
        public static bool NotifRetry(int fails, int sinceFailMs)
        {
            return fails < 3 || sinceFailMs >= 30 * 60 * 1000;
        }

        static T WaitOp<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            int n = 0;
            while (op.Status == Windows.Foundation.AsyncStatus.Started && n++ < 1000) Thread.Sleep(10);
            return op.Status == Windows.Foundation.AsyncStatus.Completed ? op.GetResults() : default(T);
        }

        // Показывает новые уведомления других программ карточкой на острове. Сами уведомления не сохраняются.
        void StartNotifications()
        {
            if (notifRunning) { notifStop = false; return; }
            notifRunning = true;
            notifStop = false;
            bool fresh = notifSeen == null || !notifPrimed;   // заново: то, что уже висит, не показываем
            if (fresh) notifSeen = new HashSet<uint>();
            var seen = notifSeen;   // пока поток работает, набор трогает только он
            var t = new Thread(delegate()
            {
                bool first = fresh;
                try
                {
                    var listener = Windows.UI.Notifications.Management.UserNotificationListener.Current;
                    var access = WaitOp(listener.RequestAccessAsync());
                    if (access != Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed)
                    {
                        notifDenied = true;
                        Dispatcher.BeginInvoke(new Action(delegate { Toast("", "Windows не дала доступ к уведомлениям", null, -1, null); }));
                        return;
                    }
                    while (!notifStop)
                    {
                        var list = WaitOp(listener.GetNotificationsAsync(Windows.UI.Notifications.NotificationKinds.Toast));
                        if (list != null)
                            foreach (var n in list)
                            {
                                if (!seen.Add(n.Id) || first) continue; // то, что уже висело при запуске, не показываем
                                string app = "", title = "", body = "", aumid = "";
                                try { app = n.AppInfo.DisplayInfo.DisplayName; } catch { }
                                try { aumid = n.AppInfo.AppUserModelId; } catch { }
                                // «Только на острове»: уведомление Windows убираем сразу — остров покажет его сам
                                if (Banners.On && !Banners.Skip(aumid)) try { listener.RemoveNotification(n.Id); } catch { }
                                try
                                {
                                    var b = n.Notification.Visual.GetBinding(Windows.UI.Notifications.KnownNotificationBindings.ToastGeneric);
                                    if (b != null)
                                    {
                                        int i = 0;
                                        foreach (var tx in b.GetTextElements())
                                        {
                                            if (i++ == 0) title = tx.Text; else body += (body.Length > 0 ? " " : "") + tx.Text;
                                        }
                                    }
                                }
                                catch { }
                                // Первая строка уведомления — его заголовок. Совпал с названием программы («Telegram» от Telegram) —
                                // оно и так в заголовке карточки, второй раз не пишем; пустой — без висячего «— » в начале
                                string a = app ?? "", head = (title ?? "").Trim(), tail = (body ?? "").Trim();
                                if (a.Length > 0 && string.Equals(head, a, StringComparison.OrdinalIgnoreCase)) head = "";
                                string text = head.Length > 0 && tail.Length > 0 ? head + " — " + tail : head + tail;
                                if (text.Length == 0) continue;
                                // Discord уже присылает свои сообщения напрямую (с аватаром) — второй раз то же самое не показываем.
                                if (DiscordBridge.Clients > 0 && a.IndexOf("discord", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                // Steam подключён напрямую (Millennium) — его уведомления и так приходят, не дублируем
                                if (SteamBridge.Clients > 0 && a.IndexOf("steam", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                // Пустые по смыслу уведомления: весь текст — только название программы
                                // (Steam при запуске игры присылает просто «Steam»)
                                if (a.Length > 0 && (string.Equals(text, a, StringComparison.OrdinalIgnoreCase) || string.Equals(title.Trim(), a, StringComparison.OrdinalIgnoreCase) && body.Trim().Length == 0)) continue;
                                // Значок программы, приславшей уведомление, — в угол карточки
                                byte[] logo = null;
                                try
                                {
                                    var stream = WaitOp(n.AppInfo.DisplayInfo.GetLogo(new Windows.Foundation.Size(48, 48)).OpenReadAsync());
                                    if (stream != null && stream.Size > 0 && stream.Size < 1024 * 1024)
                                    {
                                        var reader = new Windows.Storage.Streams.DataReader(stream);
                                        WaitOp(reader.LoadAsync((uint)stream.Size));
                                        logo = new byte[stream.Size];
                                        reader.ReadBytes(logo);
                                    }
                                }
                                catch { logo = null; }
                                string aum = aumid;
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    ImageSource logoImg = ImageFrom(logo) ?? Shell.IconForApp(aum);   // у обычных программ Windows значок не отдаёт — берём из ярлыка в «Пуске»
                                    if (Quiet(a.Length > 0 ? a : "Windows", a.Length > 0 ? a : "Уведомление", text)) return;
                                    if (ClaudeCardUp()) return;   // не закрываем вопрос Claude Code; уведомление уже в истории
                                    ShowCardEx(null, "", a.Length > 0 ? a : "Уведомление", Store.Get("hideNotifText") == "1" ? "Новое уведомление" : text, delegate { }, null, null, false);
                                    SetCardLogo(logoImg);   // нет значка — остаётся колокольчик
                                    HideCardButton();
                                    CardIsNote();
                                    cardUntil = Environment.TickCount + 5500;
                                }));
                            }
                        first = false;
                        notifPrimed = true;   // круг прошёл: что висело при запуске, уже в seen
                        notifFails = 0;
                        Thread.Sleep(Banners.PollMs);
                    }
                }
                catch (Exception ex)
                {
                    notifFails = notifFails + 1;
                    notifFailAt = Environment.TickCount;
                    Store.LogError("уведомления Windows", ex);
                }
                finally { notifRunning = false; }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------------ Discord и Steam
        List<SteamGame> steamGames = new List<SteamGame>();
        bool steamScanning, steamFirst = true;
        int steamRunId, steamScanAt;   // steamScanAt — когда последний раз перечитывали список игр
        DateTime steamRunAt;

        static ImageSource ImageFrom(byte[] data)
        {
            if (data == null) return null;
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.DecodePixelWidth = 96;
                bi.StreamSource = new System.IO.MemoryStream(data);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        // Сообщение или звонок из Discord (приходит от плагина XSOverlay в Vencord)
        public void DiscordNotify(string title, string text, byte[] icon)
        {
            // звонок показывает своя карточка — с кнопками «Принять» и «Отклонить». DiscordBridge.Parse уже сделал из
            // XSOverlay-звонка заголовок с именем (или «Discord») и текст «Входящий звонок»
            if (DiscordLive && text == "Входящий звонок") return;
            // пересланное сообщение, опрос, одни свои эмодзи Discord — текста нет; как у Steam, пишем «Сообщение» (и в истории тоже)
            if (string.IsNullOrWhiteSpace(text)) text = "Сообщение";
            if (TestDemoCard == null && Quiet("Discord", title, text)) { UnreadAdd(true); return; }
            if (TestDemoCard == null && ClaudeCardUp()) { UnreadAdd(true); return; }   // не закрываем вопрос Claude Code; сообщение уже в истории
            Action open = delegate { try { System.Diagnostics.Process.Start("discord://-/channels/@me"); } catch { } };
            ShowCardEx(ImageFrom(icon), "", title, text, open, null, null, false);
            SetCardBadge(SourceIcon("discord"));
            HideCardButton();
            CardIsNote();
            cardUntil = Environment.TickCount + 6000;
            if (TestDemoCard == null) UnreadAdd(true);
        }

        // ---- Claude Code: запрос разрешения карточкой, «ждёт ответа» и «закончил» — короткой надписью
        public int TestPet;         // ключ --pet 1..4: настроение питомца для снимков
        public string TestClaude;   // ключ --claudetest allow|deny|wait: что «нажать» на карточке в проверочном режиме

        // Сейчас перед глазами сам Claude Code (приложение, терминал или редактор)? Тогда остров не вмешивается.
        bool ClaudeInFront()
        {
            uint pid;
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
            if (pid == 0) return false;
            string n;
            try { n = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName.ToLowerInvariant(); } catch { return false; }
            foreach (string s in new string[] { "claude", "windowsterminal", "conhost", "powershell", "pwsh", "cmd", "code", "cursor", "wezterm", "alacritty" })
                if (n == s || n.StartsWith(s + " ") || n.StartsWith(s + "-")) return true;
            return false;
        }

        static readonly string ClaudeGlyph = ((char)0xE756).ToString();
        int claudeSeq, claudeToastAt;

        bool ClaudeAway() { return TestClaude != null || !ClaudeInFront(); }

        void ClaudeAfter(int ms, Action a)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); a(); };
            t.Start();
        }

        // Открыто несколько сессий — в заголовке карточки видно, какая именно спрашивает.
        // Имя папки приходит целиком (до 80 знаков): длинное сокращается посередине — видны начало и конец («-v2»)
        string ClaudeTitle(ClaudeBridge.Pending p, string what)
        {
            bool many = ClaudeBridge.Sessions().Count > 1;
            return (many && p.Project.Length > 0 ? "Claude · " + Ui.MiddleEllipsis(p.Project, 28) : "Claude Code") + (what.Length > 0 ? " · " + what : "");
        }

        // Инструмент MCP «mcp__сервер__инструмент» — по-человечески: «инструмент · сервер» (главное — что он сделает — первым)
        static string ToolName(string tool)
        {
            if (string.IsNullOrEmpty(tool) || !tool.StartsWith("mcp__")) return tool ?? "";
            string[] parts = tool.Substring(5).Split(new string[] { "__" }, 2, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 2 ? parts[1] + " · " + parts[0] : tool.Substring(5);
        }

        // Инструменты Claude Code, которым передают путь к файлу или папке
        static bool FileTool(string tool)
        {
            foreach (string t in new string[] { "Read", "Write", "Edit", "MultiEdit", "NotebookEdit", "NotebookRead", "Glob", "Grep", "LS" })
                if (tool == t) return true;
            return false;
        }

        // Путь к файлу — сначала имя файла, потом папка, сокращённая посередине: так видно, о каком файле речь
        // («Отчёт.docx — C:\Users\…\Документы»), а не только начало пути «C:\Users\имя\AppData\Loc…»
        static string PathFirst(string s, int dirMax)
        {
            try
            {
                if (string.IsNullOrEmpty(s) || !System.IO.Path.IsPathRooted(s)) return s;
                string p = s.TrimEnd('\\', '/');
                string name = System.IO.Path.GetFileName(p), dir = System.IO.Path.GetDirectoryName(p);
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(dir)) return s;
                return name + " — " + Ui.MiddleEllipsis(dir, dirMax);
            }
            catch { return s; }   // в «пути» оказались недопустимые знаки — показываем как есть
        }

        // ---- очередь: запросы от разных сессий показываются по одному, следующий — когда ответили на предыдущий
        class ClaudeItem { public ClaudeBridge.Pending P; public Action Show; }
        List<ClaudeItem> claudeQueue = new List<ClaudeItem>();
        ClaudeBridge.Pending claudeNow;   // запрос, чья карточка сейчас на острове
        bool claudeBusy;                  // пользователь выбирает вариант или печатает ответ — не перебиваем

        // На острове вопрос Claude Code, на который ещё не ответили: уведомления и напоминания его не закрывают
        // (сам он чужие карточки тоже не перекрывает — ждёт, ClaudePump)
        bool ClaudeCardUp() { return state == 3 && claudeNow != null && !claudeNow.Answered; }

        void ClaudeEnqueue(ClaudeBridge.Pending p, Action show)
        {
            if (!ClaudeAway() || QuietNow) { p.Pass(); return; }   // пользователь и так смотрит на Claude Code (или просил не беспокоить) — пусть спросит сам
            claudeQueue.Add(new ClaudeItem { P = p, Show = show });
            ClaudePump();
        }

        void ClaudePump()
        {
            claudeQueue.RemoveAll(delegate(ClaudeItem x) { return x.P.Answered; });
            if (claudeQueue.Count == 0 || claudeBusy) return;
            if (state == 3 && claudeNow != null && !claudeNow.Answered) return;   // на предыдущий ещё не ответили
            if (state == 3 && claudeNow == null) return;                          // на острове чужая карточка — подождём
            if (state == 1) return;
            ClaudeItem it = claudeQueue[0];
            claudeQueue.RemoveAt(0);
            if (state == 2 || state == 4 || state == 5) { it.P.Pass(); return; }   // панель открыта, карточку показать некуда
            claudeNow = it.P;
            it.Show();
            if (state == 3 && !(it.P is ClaudeBridge.Finished)) ClaudeSound();
            if (state != 3) { it.P.Pass(); claudeNow = null; }
        }

        // Запрос разрешения: «Разрешить», «Всегда» (если Claude Code сам предложил такое правило) и крестик — отклонить.
        void ClaudeAsk(ClaudeBridge.Ask ask)
        {
            ClaudeEnqueue(ask, delegate
            {
                // Что именно разрешаем — до трёх строк; у пути к файлу сначала имя файла, потом папка (иначе видно лишь «C:\Users\…»)
                string sub = ask.Detail.Length > 0 ? (FileTool(ask.Tool) ? PathFirst(ask.Detail, 60) : ask.Detail) : "Просит разрешение";
                // «В терминале» — ответить самому в окне Claude Code: остров отдаёт вопрос обратно и переключает на терминал
                Action toTerm = delegate { ask.Pass(); FocusTerminal(ask.Project); };
                string[] labels = ask.CanAlways ? new string[] { "Разрешить", "Всегда", "В терминале" } : new string[] { "Разрешить", "В терминале" };
                Action[] acts = ask.CanAlways ? new Action[] { delegate { ask.Allow(); }, delegate { ask.AllowAlways(); }, toTerm } : new Action[] { delegate { ask.Allow(); }, toTerm };
                string title = ClaudeTitle(ask, ToolName(ask.Tool));
                ShowCardOptions(ClaudeGlyph, title, sub, labels, acts, delegate { ask.Deny(); }, ClaudeBridge.WaitMs - 1500);
                if (ask.Detail.Length > 0) CardTip(title + "\n" + ask.Detail);   // разрешают то, что видят: вся команда или полный путь — в подсказке
                CardPet("ask");
                if (TestClaude == "allow") ClaudeAfter(2500, delegate { ask.Allow(); });
                else if (TestClaude == "always") ClaudeAfter(2500, delegate { ask.AllowAlways(); });
                else if (TestClaude == "deny" || TestClaude == "queue") ClaudeAfter(2500, delegate { ask.Deny(); SetState(0); });
            });
        }

        // Вопрос с вариантами. Простой (один вопрос, один ответ, до трёх вариантов) — сразу кнопками.
        // Остальные — кнопка «Выбрать»: открывается список, где можно отметить несколько или вписать свой ответ.
        void ClaudeQuestion(ClaudeBridge.Question q)
        {
            ClaudeEnqueue(q, delegate
            {
                ClaudeBridge.QItem first = q.Items[0];
                string title = ClaudeTitle(q, first.Header.Length > 0 ? first.Header : "вопрос");
                // кнопками — только если все варианты помещаются целиком; длинные варианты — списком по кнопке «Выбрать»
                if (q.Items.Length == 1 && !first.Multi && first.Options.Length <= 3 && CardButtonsFit(first.Options))
                {
                    var acts = new Action[first.Options.Length];
                    for (int i = 0; i < acts.Length; i++)
                    {
                        string label = first.Options[i];
                        acts[i] = delegate { var a = new Dictionary<string, string>(); a[first.Text] = label; q.Answer(a); };
                    }
                    ShowCardOptions(ClaudeGlyph, title, ClaudeBridge.Clean(first.Text, 400), first.Options, acts, delegate { q.Pass(); }, ClaudeBridge.WaitMs - 1500);   // вопрос — до трёх строк, целиком — в подсказке
                    CardPet("ask");
                    if (TestClaude == "answer") ClaudeAfter(2500, acts[1]);
                    return;
                }
                string sub = q.Items.Length > 1 ? "Вопросов: " + q.Items.Length + ". " + ClaudeBridge.Clean(first.Text, 400) : ClaudeBridge.Clean(first.Text, 400);
                Action choose = delegate { q.Extend(ClaudeBridge.TypingWaitMs); ClaudeChoose(q, 0, new Dictionary<string, string>()); };
                ShowCardOptions(ClaudeGlyph, title, sub, new string[] { "Выбрать", "В терминале" }, new Action[] { choose, delegate { q.Pass(); FocusTerminal(q.Project); } }, delegate { q.Pass(); }, ClaudeBridge.WaitMs - 1500);
                CardPet("ask");
                if (TestClaude == "choose") ClaudeAfter(1200, delegate { SetState(0); choose(); });
            });
        }

        // Список вариантов для вопроса номер n; после ответа — следующий вопрос или отправка всех ответов.
        void ClaudeChoose(ClaudeBridge.Question q, int n, Dictionary<string, string> answers)
        {
            ClaudeBridge.QItem it = q.Items[n];
            claudeBusy = true;
            StartChoice(new Choice
            {
                Title = (q.Items.Length > 1 ? (n + 1) + " из " + q.Items.Length + ". " : "") + ClaudeBridge.Clean(it.Text, 400),   // вопрос целиком: в списке он до четырёх строк
                Labels = it.Options, Notes = it.Notes, Multi = it.Multi,
                Done = delegate(string answer)
                {
                    answers[it.Text] = answer;
                    if (n + 1 < q.Items.Length) ClaudeAfter(180, delegate { ClaudeChoose(q, n + 1, answers); });
                    else { claudeBusy = false; q.Answer(answers); Toast(ClaudeGlyph, "Ответ отправлен Claude Code", null, -1, accent); }
                },
                Cancel = delegate { claudeBusy = false; q.Pass(); }
            });
            // Проверочный режим: отмечаем первые два варианта и жмём «Готово», как это сделал бы пользователь.
            if (TestClaude == "choose")
                ClaudeAfter(1800, delegate
                {
                    if (choice == null) return;
                    if (choice.Multi) { RunCmd(1); RunCmd(2); ClaudeAfter(1500, delegate { RunCmd(cmdItems.Count - 1); }); }
                    else ClaudeAfter(1500, delegate { RunCmd(2); });
                });
        }

        // ---- выбор из списка в строке ввода (варианты ответа, отметки, свой текст)
        class Choice
        {
            public string Title; public string[] Labels, Notes; public bool Multi;
            public HashSet<int> Picked = new HashSet<int>();
            public Action<string> Done; public Action Cancel; public bool Finished;
        }
        Choice choice;

        void StartChoice(Choice c)
        {
            if (state == 4) SetState(0);
            choice = c;
            // короче ширины строки ввода, чтобы подсказка не обрывалась; «Готово» появляется в списке, как только что-то отмечено
            cmdHint.Text = c.Multi ? "Отметьте нужное или впишите свой ответ" : "Выберите вариант или впишите свой ответ";
            ToggleCommand();
            UpdateCmd();
        }

        // Строки списка для текущего вопроса
        void FillChoice(string typed)
        {
            Choice c = choice;
            AddCmd(c.Title, "", ClaudeGlyph, null, null);
            cmdItems[0].Stay = true;
            for (int i = 0; i < c.Labels.Length; i++)
            {
                int idx = i;
                string label = c.Labels[i];
                if (c.Multi)
                {
                    // отметка — галочкой в квадратике слева, а не «✓» перед текстом: подпись не сдвигается, когда её отмечают
                    AddCmd(label, c.Notes[i], c.Picked.Contains(idx) ? ((char)0xE73E).ToString() : "", null, delegate { if (!c.Picked.Remove(idx)) c.Picked.Add(idx); });
                    cmdItems[cmdItems.Count - 1].Stay = true;
                }
                else AddCmd(label, c.Notes[i], "", null, delegate { c.Finished = true; c.Done(label); });
            }
            // у действий — свои значки (карандаш, «отправить»): пустой квадратик у вариантов значит «не отмечено»,
            // и «Готово» с пустым квадратиком выглядело бы ещё одним неотмеченным вариантом
            if (typed.Length > 0) AddCmd("Свой ответ: " + typed, "", ((char)0xE70F).ToString(), null, delegate { c.Finished = true; c.Done(typed); });
            else if (c.Multi && c.Picked.Count > 0)
            {
                var chosen = new List<string>();
                for (int i = 0; i < c.Labels.Length; i++) if (c.Picked.Contains(i)) chosen.Add(c.Labels[i]);
                string joined = string.Join(", ", chosen.ToArray());
                AddCmd("Готово", "выбрано: " + c.Picked.Count, ((char)0xE724).ToString(), null, delegate { c.Finished = true; c.Done(joined); });
            }
            if (cmdSel == 0 && cmdItems.Count > 1) cmdSel = 1;   // первая строка — сам вопрос, выбирать её незачем
        }

        // Claude закончил: показываем начало ответа и кнопку «Ответить» — написать ему можно прямо отсюда.
        void ClaudeDone(ClaudeBridge.Finished f)
        {
            // Короткие ответы (меньше 30 секунд и не больше двух шагов) не стоят карточки — зверёк просто доволен
            ClaudeBridge.Session fs0 = ClaudeBridge.Sessions().Find(delegate(ClaudeBridge.Session x) { return x.Id == f.SessionId; });
            if (fs0 != null && fs0.StartedAt != 0 && unchecked(Environment.TickCount - fs0.StartedAt) < 30000 && fs0.Steps <= 2 && TestClaude == null)
            { f.Pass(); Happy(1500); return; }
            claudeDoneShownAt = Environment.TickCount;
            ClaudeEnqueue(f, delegate
            {
                Action reply = delegate
                {
                    f.Extend(ClaudeBridge.TypingWaitMs);
                    claudeBusy = true;
                    StartReplyTo("claude:" + (++claudeSeq), "Claude Code",
                        delegate(string text) { claudeBusy = false; f.Send(text); Toast(ClaudeGlyph, "Отправлено Claude Code", null, -1, accent); },
                        delegate { claudeBusy = false; f.Pass(); });
                };
                ClaudeBridge.Session fs = ClaudeBridge.Sessions().Find(delegate(ClaudeBridge.Session x) { return x.Id == f.SessionId; });
                // «12 шагов · 3 мин» — в заголовке: все три строки текста — самому ответу (целиком он в подсказке);
                // с часа — «1 ч 15 мин», а не «75 мин»
                string stat = fs != null && fs.Steps > 0 ? " · " + Plural(fs.Steps, "шаг", "шага", "шагов") + (fs.StartedAt != 0 ? " · " + LeftText(Math.Max(1, unchecked(Environment.TickCount - fs.StartedAt) / 60000)) : "") : "";
                ShowCardEx(null, ClaudeGlyph, ClaudeTitle(f, "закончил" + stat), f.Text.Length > 0 ? f.Text : "Можно ответить прямо отсюда", delegate { f.Pass(); }, "Ответить", reply, false);
                if (state != 3) return;
                if (fs != null && fs.Cwd.Length > 0 && Store.Get("vscodeButton") == "1")
                {
                    // открыть проект в редакторе, чтобы посмотреть изменения (альфа, по умолчанию выключено)
                    string dir = fs.Cwd;
                    cardAlt[0].Visibility = Visibility.Visible; cardAltLabel[0].Text = "Открыть в VS Code"; cardAltAction[0] = delegate { f.Pass(); OpenInEditor(dir); };
                }
                CardPet("done");
                FitCard();
                cardUntil = Environment.TickCount + ClaudeBridge.FinishWaitMs - 500;
                if (TestClaude == "reply") ClaudeAfter(2500, delegate { f.Send("проверь ещё раз тесты"); });
            });
        }

        // Что Claude Code делает сейчас — короткой надписью, не чаще раза в несколько секунд.
        void ClaudeWorking(string tool, string detail, string project)
        {
            if (Store.Get("claudeActivity") != "1" || QuietNow || !ClaudeAway() || state != 0 || claudeQueue.Count > 0) return;   // по умолчанию выключено: это шум
            int now = Environment.TickCount;
            if (claudeToastAt != 0 && unchecked(now - claudeToastAt) < 6000) return;
            claudeToastAt = now | 1;
            // без обрезки по числу букв: надпись сама растёт под текст; у пути к файлу имя файла — первым
            if (FileTool(tool)) detail = PathFirst(detail, 40);
            bool many = ClaudeBridge.Sessions().Count > 1;
            Toast(ClaudeGlyph, (many && project.Length > 0 ? Ui.MiddleEllipsis(project, 28) : "Claude") + " · " + ToolName(tool) + (detail.Length > 0 ? ": " + detail : ""), null, -1, accent);
        }

        int claudeDoneShownAt;

        void ClaudeWaiting(string project)
        {
            // «ждёт ответа» — только если про это же не было карточки «закончил» за последние 5 минут
            if (!ClaudeAway() || state != 0) return;
            if (claudeDoneShownAt != 0 && unchecked(Environment.TickCount - claudeDoneShownAt) < 5 * 60000) return;
            bool many = ClaudeBridge.Sessions().Count > 1;
            Toast(ClaudeGlyph, (many && project.Length > 0 ? "Claude · " + Ui.MiddleEllipsis(project, 28) : "Claude Code") + " ждёт ответа", null, -1, accent);
        }

        // sessionId = null — остановить все сессии, которые сейчас работают
        public void ClaudeStop(string sessionId, string name)
        {
            ClaudeBridge.RequestStop(sessionId);
            Toast(ClaudeGlyph, (name != null ? "Claude · " + Ui.MiddleEllipsis(name, 28) : "Claude Code") + " остановится перед следующим действием", null, -1, accent);
        }

        // ---- вкладка «Claude»: открытые сессии, что делает каждая, и расход за сегодня
        StackPanel claudeList;
        StackPanel claudeEmpty;   // пустой список сессий — с тем же спящим зверьком между перерисовками
        Border claudeStopAll;

        // ---- вкладка «Claude Code»: понятная статистика, живые сессии и новая задача в один шаг
        TextBlock claudeStepsVal, claudeOutVal, claudeWeekVal;
        StackPanel claudeWeekBars;
        Border[] claudeTiles;                   // три плитки статистики: на всех — подсказка с подробностями
        string claudePageSig, claudeBarsSig;    // что сейчас нарисовано: без изменений список и столбики не пересобираем
        TextBlock claudeProjLabel, claudeTaskHint;
        Border claudeProjChip;   // чип папки внизу: в подсказке — полный путь
        TextBox claudeTaskBox;
        string claudeTaskDir;

        Border StatTile(string caption, out TextBlock value, FrameworkElement extra)
        {
            var g = new Grid { Margin = new Thickness(12, 8, 12, 8) };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = caption, Foreground = Faint, FontSize = 10.5, FontWeight = FontWeights.SemiBold });
            value = new TextBlock { Foreground = Fg, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(value);
            g.Children.Add(sp);
            if (extra != null) g.Children.Add(extra);
            return new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = Ui.Block, Child = g };
        }

        FrameworkElement BuildClaudePage()
        {
            // ---- статистика
            // что считается — в подписи плитки, а в числе только оно само: «48,2 тыс.», а не «48,2 тыс. ток.»
            var t1 = StatTile("ШАГОВ СЕГОДНЯ", out claudeStepsVal, null);
            var t2 = StatTile("ТОКЕНОВ СЕГОДНЯ", out claudeOutVal, null);   // написанных за сегодня; подробности — в подсказке
            claudeWeekBars = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Height = 30 };
            var t3 = StatTile("ТОКЕНОВ ЗА 7 ДНЕЙ", out claudeWeekVal, claudeWeekBars);
            claudeTiles = new Border[] { t1, t2, t3 };   // подсказка с подробностями — на всех трёх плитках

            // ---- новая задача внизу: проект и что сделать
            // папка | имя (сколько влезет, дальше «…») | ⌄ — значок папки и стрелка всегда на месте; полный путь — в подсказке
            claudeProjLabel = new TextBlock { Foreground = Fg, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var projRow = new Grid();
            projRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            projRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            projRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            projRow.Children.Add(new TextBlock { Text = ((char)0xE8B7).ToString(), FontFamily = Icons, FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            Grid.SetColumn(claudeProjLabel, 1); projRow.Children.Add(claudeProjLabel);
            var projArrow = new TextBlock { Text = ((char)0xE70D).ToString(), FontFamily = Icons, FontSize = 8, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 1, 0, 0) };
            Grid.SetColumn(projArrow, 2); projRow.Children.Add(projArrow);
            var proj = claudeProjChip = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(12, 0, 12, 0), Child = projRow, Cursor = Cursors.Hand, ToolTip = "В какой папке работать" };
            proj.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; ClaudeProjectMenu(proj); };
            var field = new Grid();
            claudeTaskHint = new TextBlock { Text = "Попросить Claude Code… (Enter — запустить в терминале)", Foreground = Faint, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
            claudeTaskBox = MakeTextBox(false);
            claudeTaskBox.TextChanged += delegate { claudeTaskHint.Visibility = claudeTaskBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            claudeTaskBox.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key != Key.Enter || claudeTaskBox.Text.Trim().Length == 0) return;
                e.Handled = true;
                RunClaude(claudeTaskBox.Text.Trim(), ClaudeTaskDir());
                claudeTaskBox.Text = "";
            };
            field.Children.Add(claudeTaskHint); field.Children.Add(claudeTaskBox);
            var fieldCard = new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(14, 0, 14, 0), Child = field };


            // ---- сессии
            claudeList = new StackPanel();
            var claudeScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = claudeList };
            claudeScroll.ScrollChanged += delegate { FadeScrollEdges(claudeScroll, true, 16); };   // сессий много — край тает, а не режет строку посреди букв
            claudeStopAll = Btn("Остановить все", false, 0, 26, delegate { ClaudeStop(null, null); });
            ClaudeUsage.Updated += delegate { Dispatcher.BeginInvoke(new Action(delegate { if (expanded && page == PClaude) RenderClaudeUsage(); })); };
            // конструктор: три плитки статистики, сессии, папка и строка новой задачи
            var clb = PageBoard(PClaude, "claude", 12, 8, 8);
            clb.Add("steps", "Шагов сегодня", t1, 0, 0, 4, 2, false);
            clb.Add("written", "Токенов сегодня", t2, 4, 0, 4, 2, false);
            clb.Add("week", "Токенов за 7 дней", t3, 8, 0, 4, 2, false);
            clb.Add("sessions", "Сессии", claudeScroll, 0, 2, 12, 5, false);
            clb.Add("project", "Папка", proj, 0, 7, 3, 1, false);
            clb.Add("task", "Новая задача", fieldCard, 3, 7, 9, 1, false);
            return FinishBoard(clb);
        }

        // Недавние папки, где работал Claude Code
        List<string> ClaudeProjects()
        {
            var l = new List<string>();
            foreach (string p in Store.Get("claudeProjects").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) if (System.IO.Directory.Exists(p) && !l.Contains(p)) l.Add(p);
            return l;
        }

        void RememberClaudeProject(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !System.IO.Directory.Exists(dir)) return;
            var l = ClaudeProjects();
            l.Remove(dir); l.Insert(0, dir);
            if (l.Count > 8) l.RemoveRange(8, l.Count - 8);
            string joined = string.Join("|", l.ToArray());
            if (joined != Store.Get("claudeProjects")) Store.Set("claudeProjects", joined);   // ничего не изменилось — настройки не переписываем
        }

        string ClaudeTaskDir() { return ClaudeTaskDir(null); }

        // projects — уже прочитанный список папок, чтобы не проверять их на диске ещё раз (null — прочитать)
        string ClaudeTaskDir(List<string> projects)
        {
            if (claudeTaskDir != null && System.IO.Directory.Exists(claudeTaskDir)) return claudeTaskDir;
            var l = projects ?? ClaudeProjects();
            if (l.Count > 0) return l[0];
            return ClaudeBridge.LastProject;
        }

        void ClaudeProjectMenu(FrameworkElement anchor)
        {
            var menu = new WF.ContextMenuStrip { ShowItemToolTips = true };   // без этого подсказка с полным путём не появлялась
            string cur = ClaudeTaskDir();
            List<string> dirs = ClaudeProjects();
            foreach (string d in dirs)
            {
                string dir = d;
                // длинное имя — «…» в середине; две папки с одним именем различаются папкой выше: «app — work», «app — old»
                string name = ProjectName(dir), label = Ui.MiddleEllipsis(name, 32);
                int same = 0;
                foreach (string o in dirs) if (string.Equals(ProjectName(o), name, StringComparison.OrdinalIgnoreCase)) same++;
                if (same > 1)
                {
                    string parent = "";
                    try { parent = ProjectName(System.IO.Path.GetDirectoryName(dir.TrimEnd('\\', '/')) ?? ""); } catch { }
                    if (parent.Length > 0) label += " — " + Ui.MiddleEllipsis(parent, 20);
                }
                // «&» удвоен: иначе WinForms делает из него подчёркнутую букву, и папка «R&D» в меню — «RD»; в подсказке путь как есть
                var it = new WF.ToolStripMenuItem(label.Replace("&", "&&")) { Checked = string.Equals(dir, cur, StringComparison.OrdinalIgnoreCase), ToolTipText = dir };
                it.Click += delegate { claudeTaskDir = dir; RenderClaudePage(); };
                menu.Items.Add(it);
            }
            if (menu.Items.Count > 0) menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("Выбрать папку…", null, delegate
            {
                using (var fb = new WF.FolderBrowserDialog { Description = "В какой папке работать Claude Code" })
                    if (fb.ShowDialog() == WF.DialogResult.OK) { claudeTaskDir = fb.SelectedPath; RememberClaudeProject(fb.SelectedPath); RenderClaudePage(); }
            });
            DarkMenuRenderer.Apply(menu, 260, true);
            Point at = anchor.PointToScreen(new Point(0, -menu.PreferredSize.Height - 6));
            menu.Show(new System.Drawing.Point((int)at.X, (int)at.Y));
        }

        void RenderClaudeUsage()
        {
            if (claudeStepsVal == null) return;
            // подсказка с подробностями — на всех трёх плитках; ту же самую заново не ставим, иначе открытая подсказка закрывается
            string tip = ClaudeUsageTip();
            foreach (Border tile in claudeTiles) if ((tile.ToolTip as string) != tip) tile.ToolTip = tip;
            if (!ClaudeUsage.Ready) { claudeStepsVal.Text = "…"; claudeOutVal.Text = "…"; claudeWeekVal.Text = "…"; return; }
            claudeStepsVal.Text = TextTools.Thousands(ClaudeUsage.Replies);   // «1 284», как везде, а не «1,284» в английской Windows
            claudeOutVal.Text = ClaudeUsage.Short(ClaudeUsage.Out);
            claudeWeekVal.Text = ClaudeUsage.Short(ClaudeUsage.Week);
            // мини-график по дням: сегодня — ярче
            Dictionary<DateTime, long> byDay;
            lock (ClaudeUsage.Days) byDay = new Dictionary<DateTime, long>(ClaudeUsage.Days);
            // столбики пересоздаём, только когда изменились их цифры: иначе их подсказки пропадают, не успев открыться
            var barsSig = new StringBuilder(DateTime.Today.ToString("yyyyMMdd"));
            for (int i = 6; i >= 0; i--) { long v; byDay.TryGetValue(DateTime.Today.AddDays(-i), out v); barsSig.Append('|').Append(v); }
            if (barsSig.ToString() == claudeBarsSig) return;
            claudeBarsSig = barsSig.ToString();
            claudeWeekBars.Children.Clear();
            long max = 1;
            for (int i = 6; i >= 0; i--) { long v; if (byDay.TryGetValue(DateTime.Today.AddDays(-i), out v)) max = Math.Max(max, v); }
            for (int i = 6; i >= 0; i--)
            {
                DateTime d = DateTime.Today.AddDays(-i);
                long v; byDay.TryGetValue(d, out v);
                double h = Math.Max(2, 26.0 * v / max);
                claudeWeekBars.Children.Add(new Border { Width = 5, Height = h, CornerRadius = new CornerRadius(2), Margin = new Thickness(1.5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom,
                    Background = i == 0 ? (Brush)accent : Faint,
                    // «Пн, 16 ноября — 152 токена», «21 токен», но «48,2 тыс. токенов»; месяц словом, а не «16 ноя»
                    ToolTip = d.ToString("ddd, d MMMM", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + " — " + (v < 1000 ? Plural((int)v, "токен", "токена", "токенов") : ClaudeUsage.Short(v) + " токенов") });
            }
        }
        static string ClaudeUsageTip()
        {
            // тысячи — как везде (узкий неразрывный пробел), при любом формате чисел в Windows
            return "Токены за сегодня по журналам Claude Code на этом компьютере.\nНаписал (выход): " + TextTools.Thousands(ClaudeUsage.Out) + "\nНовый ввод: " + TextTools.Thousands(ClaudeUsage.In) + "\nЗаписано в кэш: " + TextTools.Thousands(ClaudeUsage.CacheWrite) + "\nПрочитано из кэша: " + TextTools.Thousands(ClaudeUsage.CacheRead);
        }

        void RenderClaudePage()
        {
            if (claudeList == null) return;
            RenderClaudeUsage();
            List<ClaudeBridge.Session> list = ClaudeBridge.Sessions();
            // Вкладка обновляется каждые полсекунды, а пересобирается, только когда что-то изменилось: иначе подсказки
            // пропадают, не успев открыться. «5 мин назад» и «работает N мин» сверяются раз в 10 секунд.
            var sig = new StringBuilder();
            sig.Append(ClaudeBridge.Enabled).Append('|').Append(claudeTaskDir).Append('|').Append(Environment.TickCount / 10000);
            foreach (ClaudeBridge.Session s2 in list)
                sig.Append('\n').Append(s2.Id).Append('|').Append(s2.Name).Append('|').Append(s2.State).Append('|').Append(s2.Detail).Append('|').Append(s2.Last)
                   .Append('|').Append(s2.Cwd).Append('|').Append(s2.Transcript).Append('|').Append(s2.At).Append('|').Append(s2.Steps).Append('|').Append(s2.StartedAt);
            if (sig.ToString() == claudePageSig) return;
            claudePageSig = sig.ToString();
            // папку сессии запоминаем, только когда она новая: список не переставляется и не пишется в настройки каждые полсекунды
            List<string> projects = ClaudeProjects();
            bool added = false;
            foreach (ClaudeBridge.Session s0 in list) if (!string.IsNullOrEmpty(s0.Cwd) && !projects.Contains(s0.Cwd)) { RememberClaudeProject(s0.Cwd); added = true; }
            if (added) projects = ClaudeProjects();
            if (projects.Count == 0 && !string.IsNullOrEmpty(ClaudeBridge.LastProject)) { RememberClaudeProject(ClaudeBridge.LastProject); projects = ClaudeProjects(); }
            string dir = ClaudeTaskDir(projects);
            claudeProjLabel.Text = string.IsNullOrEmpty(dir) ? "Папка…" : ProjectName(dir);
            SetTip(claudeProjChip, string.IsNullOrEmpty(dir) ? "В какой папке работать" : "Папка: " + dir);
            claudeList.Children.Clear();

            if (!ClaudeBridge.Enabled)
            {
                // не подключён — объясняем и даём подключить, а не показываем пустоту
                var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
                box.Children.Add(new TextBlock { Text = "Claude Code не подключён к острову", Foreground = Fg, FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
                box.Children.Add(new TextBlock { Text = "Тогда здесь будут его сессии, а запросы разрешений и вопросы — карточками на острове.", Foreground = Dim, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 10), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 420 });
                var b = Btn("Подключить в настройках", false, 0, 30, delegate { OpenSettingsFor("claudeCode"); });   // сразу на «Claude Code на острове»
                b.HorizontalAlignment = HorizontalAlignment.Center;
                box.Children.Add(b);
                claudeList.Children.Add(box);
                return;
            }

            // заголовок списка: сколько работает и «Остановить все»
            int busyN = 0;
            foreach (ClaudeBridge.Session s1 in list) if (s1.State == "работает" && unchecked(Environment.TickCount - s1.At) < 60000) busyN++;
            var head = new Grid { Height = 28, Margin = new Thickness(2, 0, 0, 4) };   // «Остановить все» высотой 26 — целиком, без срезанного низа
            head.Children.Add(new TextBlock { Text = list.Count == 0 ? "СЕССИИ" : "СЕССИИ · " + list.Count + (busyN > 0 ? " · работает " + busyN : ""), Foreground = Faint, FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            if (busyN > 0) { claudeStopAll.HorizontalAlignment = HorizontalAlignment.Right; if (claudeStopAll.Parent != null) ((Panel)claudeStopAll.Parent).Children.Remove(claudeStopAll); head.Children.Add(claudeStopAll); }
            claudeList.Children.Add(head);

            if (list.Count == 0)
            {
                // Пустой список — один и тот же спящий зверёк между перерисовками (раз в 10 секунд и при каждой перемене): новый каждый раз
                // не успевал бы ни уснуть по-настоящему, ни увидеть сон
                if (claudeEmpty == null)
                {
                    claudeEmpty = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
                    var pet = new PetView(1.8, Ink); pet.Mood("sleep"); pet.Context = "claude";
                    claudeEmpty.Children.Add(pet.Root);
                    claudeEmpty.Children.Add(new TextBlock { Text = "Сейчас ничего не запущено — дайте задачу строкой ниже", Foreground = Dim, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
                }
                claudeList.Children.Add(claudeEmpty);
                return;
            }
            foreach (ClaudeBridge.Session s in list)
            {
                ClaudeBridge.Session ses = s;
                bool working = ses.State == "работает" && unchecked(Environment.TickCount - ses.At) < 60000;
                bool needs = ses.State == "ждёт разрешения" || ses.State == "спрашивает" || ses.State == "ждёт ответа";
                string state = needs ? "ждёт вас" : working ? "работает" : ses.State == "закончил" ? "закончил" : ses.State == "остановлен" ? "остановлен" : "без дела";
                // Ни действия, ни ответа — под именем состояние словами («ждёт вашего ответа», «остановлен с острова»), а не время:
                // «5 мин назад» уже стоит справа; сказать нечего — второй строки нет
                string sub = working && ses.Detail.Length > 0 ? ses.Detail : ses.Last.Length > 0 ? ses.Last : ses.Detail.Length > 0 ? ses.Detail
                    : ses.State == "ждёт разрешения" ? "ждёт вашего разрешения" : needs ? "ждёт вашего ответа" : ses.State == "остановлен" ? "остановлен с острова" : "";
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = needs ? ClaudeOrange : working ? (Brush)accent : ses.State == "закончил" ? ClaudeGreen : Faint, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(2, 6, 0, 0) });
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                // Имя папки и состояние — в разных колонках: не влезает — сокращается имя («…» в середине, конец вроде
                // «-v2» остаётся; полный путь — в подсказке), а «ждёт вас · 12 шагов» видно всегда
                var headL = new Grid();
                headL.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                headL.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                string sesName = ses.Cwd.Length > 0 ? ProjectName(ses.Cwd) : ses.Name;
                headL.Children.Add(new TextBlock { Text = Ui.MiddleEllipsis(sesName, 34), Foreground = Fg, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = ses.Cwd.Length > 0 ? ses.Cwd : sesName });
                string extra = (ses.Steps > 0 ? " · " + Plural(ses.Steps, "шаг", "шага", "шагов") : "") + (working && ses.StartedAt != 0 ? " · " + LeftText(Math.Max(1, unchecked(Environment.TickCount - ses.StartedAt) / 60000)) : "");   // с часа — «1 ч 15 мин»
                var stateTb = new TextBlock { Text = state + extra, Foreground = needs ? ClaudeOrange : working ? (Brush)accent : Dim, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 0, 0) };
                Grid.SetColumn(stateTb, 1); headL.Children.Add(stateTb);
                texts.Children.Add(headL);
                // что делает сейчас (до двух строк) или последний ответ (до трёх); целиком — в подсказке
                if (sub.Length > 0)
                {
                    var subTb = new TextBlock { Text = sub, Foreground = Dim, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), ToolTip = TipText(sub) };
                    Ui.Lines(subTb, working ? 2 : 3);
                    texts.Children.Add(subTb);
                }
                FrameworkElement ctxBar = ContextBar(ses);
                if (ctxBar != null) texts.Children.Add(ctxBar);
                Grid.SetColumn(texts, 1); row.Children.Add(texts);
                var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                if (working)
                    right.Children.Add(Btn("Стоп", false, 0, 28, delegate { ClaudeStop(ses.Id, ses.Name); RenderClaudePage(); }));
                else
                {
                    right.Children.Add(new TextBlock { Text = Ago(ses.At), Foreground = Faint, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
                    if (!string.IsNullOrEmpty(ses.Cwd))
                    {
                        // продолжить в той же папке: подставляем её в строку новой задачи
                        var cont = IconBtn(((char)0xE70F).ToString(), 28, delegate { claudeTaskDir = ses.Cwd; RenderClaudePage(); claudeTaskBox.Focus(); });
                        cont.ToolTip = "Новая задача в этой папке";
                        right.Children.Add(cont);
                    }
                }
                Grid.SetColumn(right, 2); row.Children.Add(right);
                claudeList.Children.Add(new Border { Background = Glass.Fill, BorderBrush = Glass.Rim, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 9, 10, 9), Margin = new Thickness(0, 0, 0, 6), Child = row });
            }
        }
        static readonly Brush ClaudeGreen = new SolidColorBrush(Tokens.Palette.Green);
        static readonly Brush ClaudeOrange =new SolidColorBrush(Tokens.Palette.Orange);

        // Значок в капсуле: 0 — нет, 1 — Claude Code работает, 2 — ждёт вас, 3 — только что закончил
        int claudeState;
        StackPanel claudeDot;

        // ---- питомец Claude Code в капсуле: пиксельный зверёк, настроение зависит от того, чем занят Claude.
        // Работает — смотрит вниз и подпрыгивает; ждёт вас — глаза круглые и мигает «!»; закончил — довольный, с галочкой;
        // давно молчит — спит. Рисунок свой, из квадратиков; это не копия чужого персонажа.
        static readonly Brush PetBody = new SolidColorBrush(Tokens.Palette.Brand);
        static readonly string[] PetShape =
        {
            ".B.......B.",
            ".BB.....BB.",
            ".BBBBBBBBB.",
            "BBBBBBBBBBB",
            "BBBBBBBBBBB",
            "BBBBBBBBBBB",
            "BBBBBBBBBBB",
            ".BBBBBBBBB.",
            ".B.B...B.B."
        };
        const double PetPx = 1.6;
        TranslateTransform petShift = new TranslateTransform();
        List<Rectangle>[] petEyes = new List<Rectangle>[5];   // 0 обычные, 1 смотрит вниз, 2 круглые, 3 довольные, 4 спит
        TextBlock petMark;
        int petMood = -1;

        Rectangle PetPixel(Canvas c, int x, int y, int w, int h, Brush fill)
        {
            // +0.3: соседние квадратики чуть перекрываются, чтобы между ними не было щелей при масштабе
            var r = new Rectangle { Width = w * PetPx + 0.3, Height = h * PetPx + 0.3, Fill = fill, SnapsToDevicePixels = true };
            Canvas.SetLeft(r, x * PetPx); Canvas.SetTop(r, y * PetPx);
            r.Tag = new double[] { x * PetPx, y * PetPx };   // исходное место — глаза потом сдвигаются за курсором
            c.Children.Add(r);
            return r;
        }

        StackPanel BuildClaudePet()
        {
            var c = new Canvas { Width = 11 * PetPx, Height = 9 * PetPx, RenderTransform = petShift, VerticalAlignment = VerticalAlignment.Center };
            for (int y = 0; y < PetShape.Length; y++)
            {
                // подряд идущие клетки строки рисуем одним прямоугольником
                int x = 0;
                while (x < 11)
                {
                    if (PetShape[y][x] != 'B') { x++; continue; }
                    int start = x;
                    while (x < 11 && PetShape[y][x] == 'B') x++;
                    PetPixel(c, start, y, x - start, 1, PetBody);
                }
            }
            // Глаза — «вырезы» цвета острова. Каждая пара координат: левый глаз, правый — зеркально.
            int[][][] eyes =
            {
                new int[][] { new int[] { 2, 4, 1, 2 } },                                                   // обычные
                new int[][] { new int[] { 2, 5, 1, 2 } },                                                   // смотрит вниз
                new int[][] { new int[] { 2, 3, 2, 3 } },                                                   // круглые
                new int[][] { new int[] { 1, 5, 1, 1 }, new int[] { 2, 4, 1, 1 }, new int[] { 3, 5, 1, 1 } }, // довольные: дужкой
                new int[][] { new int[] { 1, 5, 3, 1 } }                                                    // спит: чёрточки
            };
            for (int m = 0; m < eyes.Length; m++)
            {
                petEyes[m] = new List<Rectangle>();
                foreach (int[] e in eyes[m])
                {
                    petEyes[m].Add(PetPixel(c, e[0], e[1], e[2], e[3], Ink));
                    petEyes[m].Add(PetPixel(c, 11 - e[0] - e[2], e[1], e[2], e[3], Ink));
                }
            }
            // громкость на максимуме: прижал кончики ушей и зажал уши лапами (обычно спрятано)
            petPaws.Add(PetPixel(c, 1, 0, 1, 1, Ink)); petPaws.Add(PetPixel(c, 9, 0, 1, 1, Ink));
            petPaws.Add(PetPixel(c, 0, 1, 2, 2, PawShade)); petPaws.Add(PetPixel(c, 9, 1, 2, 2, PawShade));
            foreach (Rectangle r in petPaws) r.Visibility = Visibility.Collapsed;
            int dressFrom = c.Children.Count;
            PetView.Dress(c, PetPx);
            for (int i = dressFrom; i < c.Children.Count; i++) petOutfit.Add(c.Children[i]);
            petCanvas = c; petDressedAs = PetView.OutfitVersion;
            petMark = new TextBlock { FontSize = 11, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2.5, -4, 0, 0), MinWidth = 8 };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 5, 0), Visibility = Visibility.Collapsed };
            sp.Children.Add(c); sp.Children.Add(petMark);
            sp.Background = Brushes.Transparent;
            sp.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (PetProps() && state == 0) { PetPoke(); e.Handled = true; } };
            PetFace(0, "", null);
            return sp;
        }

        readonly List<Rectangle> petPaws = new List<Rectangle>();
        static readonly Brush PawShade = new SolidColorBrush(Color.FromRgb(0xC8, 0x62, 0x2A));
        bool petPawsOn;
        void PetPaws(bool on)
        {
            if (on == petPawsOn) return;
            petPawsOn = on;
            foreach (Rectangle r in petPaws) r.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        // Глаза: 0 обычные, 1 вниз, 2 круглые, 3 довольные, 4 закрытые. Значок справа от зверька — «!», «✓», «z», «…».
        void PetFace(int eyesKind, string mark, Brush markBrush)
        {
            if (petEyes[0] == null) return;
            if (eyesKind != petMood)
            {
                petMood = eyesKind;
                for (int m = 0; m < petEyes.Length; m++)
                    foreach (Rectangle r in petEyes[m]) r.Visibility = m == eyesKind ? Visibility.Visible : Visibility.Collapsed;
            }
            if (petMark.Text != mark)
            {
                petMark.Text = mark;
                // значок из шрифта Windows (наушники, колокольчик) — тем же шрифтом, что и все значки острова
                bool icon = mark.Length == 1 && mark[0] >= '' && mark[0] <= '';
                if (icon) petMark.FontFamily = Icons; else petMark.ClearValue(TextBlock.FontFamilyProperty);
            }
            petMark.Foreground = markBrush ?? Faint;
        }

        // Глаза на свои места и в обычный размер. Подмигивание, прищур и взгляд за курсором ставит только обычное
        // состояние — без сброса глаз так и оставались кривыми, если зверёк переключился на запись, звонок или музыку.
        bool petEyesMoved;   // глаза сдвинуты или сжаты — вернуть их, когда зверёк займётся другим
        void ResetPetEyes()
        {
            petEyesMoved = false;
            if (petEyes[0] == null) return;
            for (int set = 0; set < petEyes.Length; set++)
                foreach (Rectangle r in petEyes[set])
                {
                    double[] home = (double[])r.Tag;
                    Canvas.SetLeft(r, home[0]); Canvas.SetTop(r, home[1]);
                    if (set == 0) r.Height = 2 * PetPx + 0.3;
                }
        }

        // Зверёк — сам персонаж капсулы (а не только значок Claude Code)?
        bool PetIsCharacter() { return Character == "pet" && (ShowEyes || TestCharacter != null) && (!(media.Has && media.Playing) || TestEyes); }

        // Играет музыка — зверёк встаёт справа в капсуле, вместо мини-эквалайзера, и танцует.
        bool PetDancing() { return Character == "pet" && ShowEyes && media.Has && media.Playing && !TestEyes; }
        bool petByCover;
        int petMove = -1, petMoveUntil;

        // ---- свой стикер в капсуле (PNG, JPG, GIF — с анимацией, WEBP)
        Image stickerImg;
        List<BitmapSource> stickerFrames;
        List<int> stickerDelays;
        DispatcherTimer stickerTimer;
        int stickerFrame;
        public static string StickerPath { get { foreach (string ext in new[] { ".gif", ".png", ".webp", ".jpg" }) { string p = System.IO.Path.Combine(Store.Dir, "sticker" + ext); if (System.IO.File.Exists(p)) return p; } return null; } }

        public void LoadSticker()
        {
            if (stickerTimer != null) stickerTimer.Stop();
            stickerFrames = null; stickerDelays = null;
            string path = StickerPath;
            if (path != null)
                try
                {
                    List<BitmapSource> frames; List<int> delays;
                    if (DecodeSticker(System.IO.File.ReadAllBytes(path), out frames, out delays)) { stickerFrames = frames; stickerDelays = delays; }
                }
                catch (Exception ex) { Store.LogError("стикер", ex); }
            if (stickerImg == null) return;
            stickerImg.Source = stickerFrames != null ? stickerFrames[0] : null;
            if (stickerFrames != null && stickerFrames.Count > 1)
            {
                stickerFrame = 0;
                if (stickerTimer == null)
                {
                    stickerTimer = new DispatcherTimer();
                    stickerTimer.Tick += delegate
                    {
                        if (stickerFrames == null || stickerFrames.Count < 2) { stickerTimer.Stop(); return; }
                        if (stickerImg.Visibility != Visibility.Visible || gameLite) { stickerTimer.Interval = TimeSpan.FromMilliseconds(300); return; }   // не виден или идёт игра — не тратим силы
                        stickerFrame = (stickerFrame + 1) % stickerFrames.Count;
                        stickerImg.Source = stickerFrames[stickerFrame];
                        stickerTimer.Interval = TimeSpan.FromMilliseconds(stickerDelays[stickerFrame]);
                    };
                }
                stickerTimer.Interval = TimeSpan.FromMilliseconds(stickerDelays[0]);
                stickerTimer.Start();
            }
            Dispatcher.BeginInvoke(new Action(delegate { try { RenderCompact(); } catch { } }));
        }

        // Кадры стикера из файла. false — кадров нет; картинку, которую не открыть (нет кодека WEBP, битый файл), — исключение.
        // Кадры GIF бывают кусочками — собираем полный кадр поверх предыдущего и делаем с прошлым кадром то, что велит GIF:
        // оставить (0, 1), стереть его место до прозрачного (2) или вернуть то, что было под ним (3) — иначе от движения остаются следы.
        static bool DecodeSticker(byte[] data, out List<BitmapSource> frames, out List<int> delays)
        {
            frames = new List<BitmapSource>(); delays = new List<int>();
            var dec = BitmapDecoder.Create(new System.IO.MemoryStream(data), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            bool gif = dec is GifBitmapDecoder;
            int fw = 0, fh = 0, prevDisposal = 0;
            byte[] cur = null, saved = null;   // холст и его копия до кадра с «верни как было»
            Int32Rect prevRect = Int32Rect.Empty;
            foreach (BitmapFrame fr in dec.Frames)
            {
                if (frames.Count >= 300) break;
                int delay = 100;
                if (gif)
                {
                    if (cur == null)
                    {
                        // холст — во весь «экран» GIF, а не по первому кадру: он тоже бывает кусочком
                        fw = dec.Frames[0].PixelWidth; fh = dec.Frames[0].PixelHeight;
                        try
                        {
                            int lw = Convert.ToInt32(dec.Metadata.GetQuery("/logscrdesc/Width")), lh = Convert.ToInt32(dec.Metadata.GetQuery("/logscrdesc/Height"));
                            if (lw > 0 && lh > 0 && lw <= 4096 && lh <= 4096) { fw = lw; fh = lh; }
                        }
                        catch { }
                        cur = new byte[fw * fh * 4];
                    }
                    var md = fr.Metadata as BitmapMetadata;
                    int left = 0, top = 0, disposal = 0;
                    try { if (md != null) { delay = Math.Max(20, Convert.ToInt32(md.GetQuery("/grctlext/Delay")) * 10); left = Convert.ToInt32(md.GetQuery("/imgdesc/Left")); top = Convert.ToInt32(md.GetQuery("/imgdesc/Top")); } } catch { }
                    try { if (md != null) disposal = Convert.ToInt32(md.GetQuery("/grctlext/Disposal")); } catch { }
                    // сначала — что GIF велел сделать с прошлым кадром
                    if (prevDisposal == 2)
                        for (int y = prevRect.Y; y < prevRect.Y + prevRect.Height; y++) Array.Clear(cur, (y * fw + prevRect.X) * 4, prevRect.Width * 4);
                    else if (prevDisposal == 3 && saved != null) Buffer.BlockCopy(saved, 0, cur, 0, cur.Length);
                    if (disposal == 3) saved = (byte[])cur.Clone();
                    var src = new FormatConvertedBitmap(fr, PixelFormats.Pbgra32, null, 0);
                    int w = Math.Min(src.PixelWidth, fw - left), h = Math.Min(src.PixelHeight, fh - top);
                    if (w > 0 && h > 0)
                    {
                        var px = new byte[src.PixelWidth * src.PixelHeight * 4];
                        src.CopyPixels(px, src.PixelWidth * 4, 0);
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++)
                            {
                                int si = (y * src.PixelWidth + x) * 4, di = ((y + top) * fw + x + left) * 4;
                                if (px[si + 3] == 0) continue;   // прозрачное — оставляем то, что под ним
                                cur[di] = px[si]; cur[di + 1] = px[si + 1]; cur[di + 2] = px[si + 2]; cur[di + 3] = px[si + 3];
                            }
                    }
                    prevDisposal = disposal;
                    prevRect = w > 0 && h > 0 ? new Int32Rect(left, top, w, h) : Int32Rect.Empty;
                    var snap = new WriteableBitmap(fw, fh, 96, 96, PixelFormats.Pbgra32, null);
                    snap.WritePixels(new Int32Rect(0, 0, fw, fh), cur, fw * 4, 0);
                    snap.Freeze();
                    frames.Add(snap);
                }
                else { var f2 = fr.Clone(); f2.Freeze(); frames.Add(f2); }
                delays.Add(delay);
            }
            return frames.Count > 0;
        }

        // Выбранная картинка копируется в папку Kapsula, чтобы стикер не пропал, если исходный файл удалят
        public bool SetSticker(string file)
        {
            try
            {
                // сначала проверяем, что новая картинка открывается: иначе прежний стикер был бы уже удалён, а на его месте — битый файл
                List<BitmapSource> testFrames; List<int> testDelays;
                if (file != null && !DecodeSticker(System.IO.File.ReadAllBytes(file), out testFrames, out testDelays)) return false;
                foreach (string ext in new[] { ".gif", ".png", ".webp", ".jpg" }) { string p = System.IO.Path.Combine(Store.Dir, "sticker" + ext); if (System.IO.File.Exists(p)) System.IO.File.Delete(p); }
                if (file != null)
                {
                    string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                    if (ext == ".jpeg") ext = ".jpg";
                    System.IO.File.Copy(file, System.IO.Path.Combine(Store.Dir, "sticker" + ext), true);
                }
                LoadSticker();
                return file == null || stickerFrames != null;
            }
            catch (Exception ex) { Store.LogError("стикер", ex); return false; }
        }

        void PlacePet()
        {
            bool by = PetDancing();
            if (by == petByCover) return;
            petByCover = by;
            // Танцует он справа, на месте мини-эквалайзера; без музыки возвращается влево, к точке микрофона.
            ((Panel)claudeDot.Parent).Children.Remove(claudeDot);
            if (by) ((Panel)eq.Parent).Children.Add(claudeDot); else ((Panel)micDot.Parent).Children.Insert(1, claudeDot);
            claudeDot.Margin = by ? new Thickness(8, 0, -6, 0) : new Thickness(9, 0, 5, 0);
            // стикер стоит там же, где зверёк: справа во время музыки, слева без неё
            if (stickerImg != null)
            {
                ((Panel)stickerImg.Parent).Children.Remove(stickerImg);
                var host = (Panel)claudeDot.Parent;
                host.Children.Insert(host.Children.IndexOf(claudeDot) + 1, stickerImg);
                stickerImg.Margin = by ? new Thickness(8, 0, 0, 0) : new Thickness(6, 0, 6, 0);
            }
        }

        int petBlinkAt, petBlinkUntil, petNotifyUntil, petLowUntil;
        int petFlashUntil, petPokeUntil, petEggUntil, petGiftUntil, petHurtUntil, petStretchUntil, petPokes, petPokeAt, petCheerAt;
        bool petLively;   // зверёк в капсуле сейчас в движении (подпрыгивает, машет, кивает) — CalmCheck не замедляет опрос
        bool PetProps() { return Character == "pet" && ShowEyes; }
        static bool Until(int u) { int left = unchecked(u - Environment.TickCount); return u != 0 && left > 0 && left <= 86400000; }   // по оставшемуся времени (не больше суток): давняя метка не «оживает», когда счётчик Windows через 25 дней работы меняет знак

        // Кликнули по зверьку: подпрыгивает; пять кликов подряд — маленькая пасхалка
        void PetPoke()
        {
            int now = Environment.TickCount;
            petPokes = unchecked(now - petPokeAt) < 1500 ? petPokes + 1 : 1;
            petPokeAt = now;
            if (petPokes >= 5) { petPokes = 0; petEggUntil = now + 4200; } else petPokeUntil = now + 800;
        }

        // ---- «настроение дня»: сколько сегодня сделано кругов помодоро и как давно вы без перерыва
        int activeSince = Environment.TickCount;
        bool breakHinted;
        int breakAt, petWaveUntil;   // когда начался перерыв; до какого момента зверёк машет «привет»
        static readonly bool TestBack = Environment.GetEnvironmentVariable("KAPSULA_TEST_BACK") == "1";
        int DoneToday()
        {
            string[] p = Store.Get("petDone").Split(':');
            int n;
            return p.Length == 2 && p[0] == DateTime.Now.ToString("yyyyMMdd") && int.TryParse(p[1], out n) ? n : 0;
        }
        void DoneAdd() { Store.Set("petDone", DateTime.Now.ToString("yyyyMMdd") + ":" + (DoneToday() + 1)); }
        bool NeedsBreak() { return unchecked(Environment.TickCount - activeSince) > 90 * 60000; }

        void MoodTick()
        {
            int now = Environment.TickCount;
            int idle = Native.IdleMs();
            if (TestBack && !onBreak && unchecked(now - bootAt) > 22000 && unchecked(now - bootAt) < 26000) idle = 11 * 60000;   // проверка: «отошли» на 11 минут
            if (idle > 5 * 60000)
            {
                // отошли минут на пять после долгой работы — это перерыв (к повязке)
                if (!onBreak) { if (unchecked(now - activeSince) > 45 * 60000) HabitAdd(0, 1); breakAt = now - idle; }
                onBreak = true; activeSince = now; breakHinted = false;
            }
            else
            {
                // вернулись после перерыва дольше десяти минут — зверёк машет лапой: «привет!»
                if (onBreak && unchecked(now - breakAt) > 10 * 60000 && PetProps() && !QuietNow) { petWaveUntil = now + 3200; if (petWaveUntil == 0) petWaveUntil = 1; }
                onBreak = false;
            }
            if (PetProps() && NeedsBreak() && !breakHinted && state == 0 && !toastOn && !hiddenFs && !QuietNow)
            {
                breakHinted = true;
                Toast("", "Полтора часа без перерыва — передохните", null, -1, null);
            }
            // утро: первый раз за день, когда вы за компьютером, зверёк потягивается
            int h = DateTime.Now.Hour;
            string today = DateTime.Now.ToString("yyyyMMdd");
            if (PetProps() && h >= 6 && h < 11 && Store.Get("petMorning") != today && Native.IdleMs() < 4000 && !StartingUp())
            {
                Store.Set("petMorning", today);
                petStretchUntil = now + 4000;
                petWaveUntil = 0;   // утром — потягивается, а не машет
            }
            TrayIconTick();
        }

        // Значок у часов показывает состояние: спит при «Не беспокоить», с точкой при непрочитанном, с красной точкой при записи
        int trayVariant;
        void TrayIconTick()
        {
            if (tray == null) return;
            int v = Recorder.Active ? 3 : unreadDiscord + unreadSteam > 0 ? 2 : QuietNow ? 1 : 0;
            if (v == trayVariant) return;
            trayVariant = v;
            try
            {
                using (var bmp = PetView.Bitmap(32, v))
                {
                    IntPtr hi = bmp.GetHicon();
                    var old = tray.Icon;
                    tray.Icon = (System.Drawing.Icon)System.Drawing.Icon.FromHandle(hi).Clone();
                    Native.DestroyIcon(hi);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }

        // Погода у зверька: в дождь он с зонтиком, в снег — со снежинкой, в грозу — с молнией
        string PetWeatherMark()
        {
            if (TestMood == "rain") return "☂";
            if (weather == null || weather.Error != null) return "";
            string sym = Weather.Symbol(weather.Code);
            return sym == "☂" || sym == "❄" || sym == "⚡" ? sym : "";
        }

        // Настроение и движение зверька. Важное перебивает обычное: ждёт вас → тревога таймера → работает → думает →
        // радуется → спит → просто смотрит за курсором и моргает.
        void PetAnimate()
        {
            petLively = false;
            if (claudeDot == null || claudeDot.Visibility != Visibility.Visible) return;
            if (petDressedAs != PetView.OutfitVersion) PetRedress();   // новый наряд — переодеться
            int now = Environment.TickCount;
            double t = now / 1000.0;
            bool chr = PetIsCharacter();
            bool asleep = Native.IdleMs() > 120000;
            string mood = TestMood ?? (timerRinging ? "alarm" : chatBusy ? "think" : Until(happyUntil) ? "happy" : asleep ? "sleep" : "");
            if (mood == "" || mood == "sleep")
            {
                if (Until(petNotifyUntil)) mood = "notify";
                else if (Until(petLowUntil)) mood = "low";
            }
            if (!chr && !PetDancing() && TestMood == null) mood = "";
            string act = TestMood != null ? TestMood : !PetProps() ? "" : Recorder.Active ? "rec"
                : Until(petFriendUntil) ? (petFriendJoin ? "hi" : "bye") : Until(petPartyUntil) ? "party" : CallVisible() ? "call"
                : steamDlApp != null || dlActive != null ? (steamDlApp != null && steamDlDone ? "carried" : "carry")
                : toastOn && toastValue >= 0 ? (toastBright ? "bright" : toastCharge == 1 ? "charge" : "vol") : Until(petNetUntil) ? (netOnline ? "online" : "offline") : Until(petUpdUntil) ? "update" : Until(petBudsUntil) ? "buds" : Until(petFlashUntil) ? "flash" : Until(petEggUntil) ? "egg" : Until(petPokeUntil) ? "poke"
                : Until(petGiftUntil) ? "gift" : Until(petHurtUntil) ? "hurt" : Until(petStretchUntil) ? "stretch" : Until(petWaveUntil) ? "wave" : Until(petLoveUntil) ? "love" : "";   // значок Claude Code при другом персонаже на таймер и чат не реагирует
            // подпрыгивает, машет, кивает в звонке… — опрос не замедлять (CalmCheck): при 10 кадрах в секунду движение шло бы рывками.
            // Спокойные — только обычное состояние, сон и усталость
            petLively = act != "" || mood != "" && mood != "sleep" && mood != "low";
            petShift.X = 0; petShift.Y = 0; petMark.Opacity = 1;
            bool eyesOwn = false;   // обычное состояние и танец ставят глаза сами; после остальных глаза возвращаются на место (в конце)
            if (act != "update" && act != "wave" && act != "hi" && act != "bye" && petMark.RenderTransform != Transform.Identity) petMark.RenderTransform = Transform.Identity;   // крутился значок «обновить» или махала лапа — выпрямить
            PetPaws(act == "vol" && toastValue >= 0.98);   // громкость на максимуме — зажал уши лапами

            if (claudeState == 2) { PetFace(2, "!", ClaudeOrange); petMark.Opacity = (now / 420) % 2 == 0 ? 1 : 0.25; }
            else if (mood == "alarm") { PetFace(2, "!", RecRed); petShift.X = rnd.NextDouble() * 2.4 - 1.2; petShift.Y = rnd.NextDouble() * 1.6 - 0.8; }
            else if (mood == "notify") { PetFace(2, "!", accent); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 6)) * -1.8 * 2) / 2; }   // пришло сообщение: глаза круглые, подпрыгивает
            else if (act == "rec") { PetFace(0, "●", RecRed); petMark.Opacity = (now / 600) % 2 == 0 ? 1 : 0.3; }   // снимает: красный огонёк мигает
            else if (act == "hi")
            {
                // в ваш голосовой канал зашли: машет — «привет!»
                PetFace(3, "✋", Amber);
                petMark.RenderTransform = new RotateTransform(Math.Sin(t * 10) * 22, petMark.ActualWidth / 2, petMark.ActualHeight);
                petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 5)) * -1.2 * 2) / 2;
            }
            else if (act == "bye")
            {
                // кто-то вышел из канала: машет вслед, глаза вниз
                PetFace(1, "✋", Dim);
                petMark.RenderTransform = new RotateTransform(Math.Sin(t * 5) * 18, petMark.ActualWidth / 2, petMark.ActualHeight);
            }
            else if (act == "party")
            {
                // всё на сегодня сделано: прыгает, искры-конфетти меняют цвет
                Brush[] confetti = { Amber, LovePink, ClaudeGreen, accent };
                PetFace(3, (now / 200) % 2 == 0 ? "✦" : "✧", confetti[(now / 200) % confetti.Length]);
                petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 8)) * -2 * 2) / 2;
                petShift.X = Math.Round(Math.Sin(t * 4) * 1 * 2) / 2;
            }
            else if (act == "call")
            {
                // звонок: микрофон выключен — зверёк потупился, рядом красный крестик; в эфире — зелёный огонёк,
                // а когда в разговоре звучит голос, зверёк кивает и огонёк пульсирует
                bool voice = callVoiceAt != 0 && unchecked(now - callVoiceAt) < 900;
                if (DiscordCall && dvDeaf) { PetFace(4, "", RecRed); petShift.Y = 0.5; }   // полный мут: зажмурился, рядом красные наушники
                else if (callMuted) { PetFace(1, "×", RecRed); petShift.Y = 0.5; }
                else if (DiscordCall && dvStream)
                {
                    // демонстрация экрана: красный огонёк «в эфире» мигает, а под голос зверёк ещё и кивает
                    PetFace(voice ? 3 : 0, "●", RecRed);
                    petMark.Opacity = (now / 600) % 2 == 0 ? 1 : 0.3;
                    if (voice) petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 7)) * -1.2 * 2) / 2;
                }
                else
                {
                    PetFace(voice ? 3 : 0, "●", ClaudeGreen);
                    petMark.Opacity = voice ? 0.55 + 0.45 * Math.Abs(Math.Sin(t * 8)) : 0.35;
                    if (voice) petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 7)) * -1.2 * 2) / 2;
                }
            }
            else if (act == "carry") { PetFace(1, "▼", accent); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 6)) * -1.4 * 2) / 2; petShift.X = Math.Round(Math.Sin(t * 3) * 1.2 * 2) / 2; }   // несёт загрузку
            else if (act == "carried") { PetFace(3, "✓", ClaudeGreen); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 7)) * -1.6 * 2) / 2; }
            else if (act == "vol")
            {
                // громкость: на максимуме зажимает уши лапами и дрожит, на громком жмурится, без звука — блаженно дремлет
                if (toastValue <= 0.005) { PetFace(4, "z", Faint); petMark.Opacity = 0.35 + 0.45 * (0.5 + 0.5 * Math.Sin(t * 2.4)); petShift.Y = 0.5; }
                else if (toastValue >= 0.98) { PetFace(4, "", null); petShift.X = rnd.NextDouble() * 1.8 - 0.9; petShift.Y = 1; }
                else if (toastValue > 0.8) { PetFace(4, "", null); petShift.X = rnd.NextDouble() * 1.6 - 0.8; petShift.Y = 1; }
                else PetFace(toastValue > 0.45 ? 2 : 0, "", null);
            }
            else if (act == "charge") { PetFace(3, "⚡", ClaudeGreen); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 7)) * -1.6 * 2) / 2; petMark.Opacity = 0.45 + 0.55 * Math.Abs(Math.Sin(t * 5)); }   // зарядку подключили: радуется, молния мигает
            else if (act == "offline")
            {
                // пропал интернет: встревожен, красный значок сети мигает, зверёк поёживается
                PetFace(2, "", RecRed);
                petMark.Opacity = (now / 450) % 2 == 0 ? 1 : 0.35;
                petShift.X = Math.Round(Math.Sin(t * 14) * 0.6 * 2) / 2;
            }
            else if (act == "wave")
            {
                // вернулись после перерыва: машет лапой — «привет!»
                PetFace(3, "✋", Amber);
                petMark.RenderTransform = new RotateTransform(Math.Sin(t * 10) * 22, petMark.ActualWidth / 2, petMark.ActualHeight);
                petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 5)) * -1.2 * 2) / 2;
            }
            else if (act == "love")
            {
                // недавно гладили: довольно жмурится, рядом мягко мигает сердечко
                PetFace(3, "♥", LovePink);
                petMark.Opacity = 0.35 + 0.65 * Math.Abs(Math.Sin(t * 2.2));
                petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 2.6)) * -1 * 2) / 2;
            }
            else if (act == "update")
            {
                // обновления ждут перезагрузки: значок «обновить» медленно крутится, зверёк кивает — мол, пора
                PetFace(0, "", accent);
                petMark.RenderTransform = new RotateTransform((now / 6) % 360, petMark.ActualWidth / 2, petMark.ActualHeight / 2);
                petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 3)) * -1.2 * 2) / 2;
            }
            else if (act == "online")
            {
                // вернулся: радуется, зелёный значок сети, пара прыжков
                PetFace(3, "", ClaudeGreen);
                petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 7)) * -1.6 * 2) / 2;
            }
            else if (act == "buds")
            {
                // подключили наушники: надел их и пританцовывает
                PetFace(3, PetView.BudsSign, accent);
                petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 6.5)) * -1.6 * 2) / 2;
                petShift.X = Math.Round(Math.Sin(t * 3.25) * 0.8 * 2) / 2;
            }
            else if (act == "bright")
            {
                // яркость: на ярком щурится от солнца, в темноте таращит глаза
                if (toastValue > 0.75) { PetFace(4, "☀", Amber); petShift.Y = 0.5; }
                else if (toastValue < 0.25) PetFace(2, "☾", Dim);
                else PetFace(0, "", null);
            }
            else if (claudeState == 1) { PetFace(1, "", null); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 5.5)) * -2.2 * 2) / 2; }
            else if (mood == "think") { PetFace(1, "…", Dim); petShift.Y = Math.Round(Math.Sin(t * 3) * 0.8 * 2) / 2; }
            else if (claudeState == 3) PetFace(3, "✓", ClaudeGreen);
            else if (act == "flash") { int left = unchecked(petFlashUntil - now); if (TestMood != null || left > 3900) PetFace(4, "✦", Brushes.White); else { PetFace(3, "✦", accent); petMark.Opacity = Math.Max(0, Math.Min(1, left / 2500.0)); } }   // вспышка после снимка
            else if (act == "egg")
            {
                // пасхалка: крутит всеми «лицами» и сыплет сердечками
                PetFace((now / 220) % 4, "♥", RecRed);
                petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 9)) * -3 * 2) / 2; petShift.X = Math.Round(Math.Sin(t * 5) * 2 * 2) / 2;
                petMark.Opacity = 0.4 + 0.6 * Math.Abs(Math.Sin(t * 6));
            }
            else if (act == "poke") { PetFace(2, "", null); petShift.Y = Math.Round(Math.Abs(Math.Sin((800 - unchecked(petPokeUntil - now)) / 800.0 * Math.PI)) * -3.2 * 2) / 2; }
            else if (act == "gift") { PetFace(3, "✦", accent); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 6)) * -1.8 * 2) / 2; petMark.Opacity = 0.5 + 0.5 * Math.Abs(Math.Sin(t * 3)); }
            else if (act == "hurt") { PetFace(1, "✚", RecRed); petShift.Y = 1; }
            else if (act == "stretch") { PetFace(3, "☀", Amber); petShift.Y = Math.Round(Math.Sin(Math.Min(1, (4000 - unchecked(petStretchUntil - now)) / 1500.0) * Math.PI) * -2.6 * 2) / 2; }
            else if (mood == "happy") { PetFace(3, "", null); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 7)) * -1.6 * 2) / 2; }
            else if (mood == "low") { PetFace(4, "!", RecRed); petShift.Y = 1; petMark.Opacity = 0.4 + 0.6 * (0.5 + 0.5 * Math.Sin(t * 2.4)); }   // наушники садятся: прикрыл глаза и осел
            else if (chr && pomoPhase == 1 && timerEnd > DateTime.Now) { PetFace(1, "", null); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 2.2)) * -1.2 * 2) / 2; }   // помодоро, работа: сосредоточен
            else if (chr && pomoPhase == 2 && timerEnd > DateTime.Now) { PetFace(4, "z", Faint); petMark.Opacity = 0.35 + 0.45 * (0.5 + 0.5 * Math.Sin(t * 1.6)); }       // помодоро, перерыв: отдыхает
            else if (PetDancing() && (claudeState == 0 || claudeState == 4))
            {
                eyesOwn = true;
                if (petEyesMoved) ResetPetEyes();   // танец двигает только обычные глаза: подмигивание или прищур не должны остаться
                // Под музыку зверёк не спит. Раз в несколько секунд он выбирает новое движение — наугад, но не то же самое.
                if (petMoveUntil == 0 || unchecked(now - petMoveUntil) >= 0)
                {
                    int next = rnd.Next(6);
                    if (next == petMove) next = (next + 1) % 6;
                    petMove = next; petMoveUntil = now + 3500 + rnd.Next(3500);
                }
                double beat = t * 2.1 * Math.PI, amp = 1 + 1.6 * level;
                int look = 0;
                string note = "♪";
                if (petMove == 0)
                {   // качается и подпрыгивает
                    petShift.X = Math.Sin(beat) * 1.6; petShift.Y = Math.Abs(Math.Sin(beat)) * -1.4 * amp;
                    PetFace(3, note, accent);
                }
                else if (petMove == 1)
                {   // кивает в такт, смотрит то влево, то вправо
                    petShift.Y = Math.Abs(Math.Sin(beat * 2)) * 1.2 * amp - 0.6;
                    look = Math.Sin(beat / 2) > 0 ? 1 : -1;
                    PetFace(0, note, accent);
                }
                else if (petMove == 2)
                {   // скользит из стороны в сторону, глаза — куда едет
                    petShift.X = Math.Sin(beat / 2) * 3;
                    look = Math.Cos(beat / 2) > 0 ? 1 : -1;
                    PetFace(0, "♫", accent);
                }
                else if (petMove == 3)
                {   // прыгает высоко, глаза круглые
                    petShift.Y = Math.Abs(Math.Sin(beat / 2)) * -3.2 * Math.Min(1.4, amp);
                    PetFace(2, "♫", accent);
                }
                else if (petMove == 4)
                {   // мелко трясётся от удовольствия
                    petShift.X = Math.Sin(beat * 4) * 0.9; petShift.Y = Math.Sin(beat) * 0.6;
                    PetFace(3, note, accent);
                }
                else
                {   // закрыл глаза и плавно покачивается
                    petShift.X = Math.Sin(beat / 2) * 1.8; petShift.Y = Math.Cos(beat) * 0.7;
                    PetFace(4, "♫", accent);
                }
                petShift.X = Math.Round(petShift.X * 2) / 2; petShift.Y = Math.Round(petShift.Y * 2) / 2;
                petMark.Opacity = 0.45 + 0.55 * Math.Abs(Math.Cos(beat));
                foreach (Rectangle r in petEyes[0])
                {
                    double[] home = (double[])r.Tag;
                    Canvas.SetLeft(r, home[0] + look * PetPx); Canvas.SetTop(r, home[1]);
                }
                if (look != 0) petEyesMoved = true;
            }
            else if (mood == "sleep" || (claudeState == 4 && !chr)) { PetFace(4, "z", Faint); petMark.Opacity = 0.35 + 0.45 * (0.5 + 0.5 * Math.Sin(t * 1.6)); }
            else
            {
                // Обычное состояние: глаза сдвигаются на клетку в сторону курсора; раз в несколько секунд зверёк моргает
                eyesOwn = true;
                if (petBlinkAt == 0) petBlinkAt = now + 2500 + rnd.Next(4000);
                if (unchecked(now - petBlinkAt) >= 0) { petBlinkUntil = now + 140; petBlinkAt = now + 2500 + rnd.Next(4500); }
                string wm = NeedsBreak() && chr ? "☕" : PetWeatherMark();
                int hour = DateTime.Now.Hour;
                bool night = hour < 5 || hour >= 23 || PetView.TestNight == 1 || act == "night";   // поздно — в колпаке и клюёт носом
                if (night && unchecked(petBlinkUntil - now) > 100 && unchecked(petBlinkUntil - now) <= 140) petBlinkUntil = now + 900;   // ночью клюёт носом: глаза закрываются надолго
                bool emoting = TestEmote != null || petEmote != "" && unchecked(now - petEmoteUntil) < 0;   // во время эмоции не моргает
                if (petBlinkUntil != 0 && unchecked(now - petBlinkUntil) < 0 && !emoting) { PetFace(4, night ? "z" : wm, night ? Faint : Dim); if (night) petShift.Y = 1; return; }
                // сделано три круга помодоро и больше — время от времени довольно подпрыгивает
                if (chr && DoneToday() >= 3)
                {
                    if (petCheerAt == 0 || unchecked(now - petCheerAt) > 26000) petCheerAt = now;
                    int ca = unchecked(now - petCheerAt);
                    if (ca < 900) { PetFace(3, wm, Dim); petShift.Y = Math.Round(Math.Abs(Math.Sin(ca / 900.0 * Math.PI * 2)) * -2 * 2) / 2; return; }
                }
                Native.POINT pt;
                int sx = 0, sy = 0;
                double dist = 9999, speed = 0;
                if (Native.GetCursorPos(out pt))
                {
                    double ex = Left + (BaseW / 2 - sw.X / 2 + Ear + 12 + 12) * Scale, ey = Top + RestH / 2 * Scale;
                    double dx = pt.X / dpi - ex, dy = pt.Y / dpi - ey;
                    dist = Math.Sqrt(dx * dx + dy * dy);
                    sx = dx > 70 ? 1 : dx < -70 ? -1 : 0;
                    sy = dy > 120 ? 1 : 0;
                    // скорость курсора — для «укачало»
                    if (petLastCursorAt != 0)
                    {
                        double dt = Math.Max(1, unchecked(now - petLastCursorAt));
                        double mv = Math.Sqrt(Math.Pow(pt.X - petLastCursor.X, 2) + Math.Pow(pt.Y - petLastCursor.Y, 2)) / dpi;
                        speed = mv / dt * 1000;
                        petSpeedAvg = petSpeedAvg * 0.85 + speed * 0.15;
                        if (mv > 2) petCursorStillSince = now;
                    }
                    petLastCursor = pt; petLastCursorAt = now;
                    // микрофон занят — зверёк поворачивается к оранжевой точке и «слушает»: иногда вздрагивает
                    if (micInUse || act == "mic") { sx = -1; sy = 0; if ((now / 1700) % 2 == 0 && now % 1700 < 160) petShift.Y = -1; }
                }
                string emote = PetEmote(now, dist);
                int eyeSet = 0;
                double wink = 0, narrow = 0;
                switch (emote)
                {
                    case "surprised": eyeSet = 2; PetFace(2, "!", accent); petShift.Y = PetHop(now, 420, 2.4); break;
                    case "happy": eyeSet = 3; PetFace(3, "", null); petShift.Y = Math.Round(Math.Abs(Math.Sin(t * 8)) * -1.6 * 2) / 2; break;
                    case "wink": PetFace(0, "", null); wink = 1; break;
                    case "love": eyeSet = 3; PetFace(3, "♥", PetLove); petMark.Opacity = 0.55 + 0.45 * Math.Abs(Math.Sin(t * 5)); petShift.Y = Math.Round(Math.Sin(t * 4) * -0.8 * 2) / 2; break;
                    case "confused": eyeSet = 2; PetFace(2, "?", Dim); petShift.X = Math.Round(Math.Sin(t * 6) * 1.2 * 2) / 2; break;
                    case "suspicious": PetFace(0, "…", Dim); narrow = 1; break;
                    case "yawn": eyeSet = 4; PetFace(4, "o", Dim); petShift.Y = Math.Round(Math.Sin(Math.Min(1, (now - petEmoteAt) / 900.0) * Math.PI) * -1.2 * 2) / 2; break;
                    case "proud": eyeSet = 3; PetFace(3, "✦", Amber); petMark.Opacity = 0.5 + 0.5 * Math.Abs(Math.Sin(t * 3)); break;
                    case "dizzy": PetFace(2, "@", Dim); petShift.X = Math.Round(Math.Sin(t * 22) * 1.4 * 2) / 2; petShift.Y = Math.Round(Math.Cos(t * 17) * 0.8 * 2) / 2; sx = (now / 110) % 2 == 0 ? 1 : -1; eyeSet = 2; break;
                    case "shy": eyeSet = 3; PetFace(3, "♥", PetLove); petShift.Y = 0.5; break;
                    case "bored": PetFace(0, "", null); sx = Math.Sin(t * 2.2) > 0 ? 1 : -1; break;
                    case "sneeze":
                    {
                        // чихнул: зажмурился, набрал воздуха — «апчхи!» — и дёрнулся вперёд
                        double p = Math.Min(1, unchecked(now - petEmoteAt) / 1300.0);
                        eyeSet = 4;
                        if (p < 0.55) { PetFace(4, "", null); petShift.Y = Math.Round(-p / 0.55 * 1.2 * 2) / 2; }
                        else { PetFace(4, "✱", Dim); petShift.X = Math.Round(Math.Sin((p - 0.55) / 0.45 * Math.PI) * 1.6 * 2) / 2; petShift.Y = 0.5; }
                        break;
                    }
                    case "fly":
                    {
                        // ловит мушку: точка кружит у головы, глаза за ней — и цап!
                        double p = Math.Min(1, unchecked(now - petEmoteAt) / 2200.0);
                        if (p < 0.82)
                        {
                            double fx = Math.Sin(p * Math.PI * 5) * 5, fy = Math.Cos(p * Math.PI * 7) * 3 - 3;
                            PetFace(0, "·", Fg);
                            petMark.RenderTransform = new TranslateTransform(fx - 4, fy);
                            sx = fx > 1 ? 1 : fx < -1 ? -1 : 0; sy = 0;
                        }
                        else { eyeSet = 3; PetFace(3, "!", Amber); petShift.Y = Math.Round(Math.Sin((p - 0.82) / 0.18 * Math.PI) * -1.6 * 2) / 2; }
                        break;
                    }
                    default: PetFace(0, wm, Dim); break;
                }
                // глаза смотрят на курсор в любом настроении; подмигивание и прищур — у обычных глаз
                for (int set = 0; set < petEyes.Length; set++)
                {
                    int k = 0;
                    foreach (Rectangle r in petEyes[set])
                    {
                        double[] home = (double[])r.Tag;
                        bool follow = set == eyeSet && set != 4;
                        Canvas.SetLeft(r, home[0] + (follow ? sx * PetPx : 0));
                        double top = home[1] + (follow ? sy * PetPx : 0);
                        if (set == 0)
                        {
                            bool right = k % 2 == 1;
                            double h = 2 * PetPx + 0.3;
                            if (wink > 0 && right) { r.Height = PetPx * 0.5; top += PetPx; }
                            else if (narrow > 0) { r.Height = PetPx * 0.9; top += PetPx * 0.6; }
                            else r.Height = h;
                        }
                        Canvas.SetTop(r, top);
                        k++;
                    }
                }
                petEyesMoved = true;
            }
            // Запись, звонок, яркость и прочее показывают глаза как есть — возвращаем их на место (один раз, а не каждый кадр)
            if (!eyesOwn && petEyesMoved) ResetPetEyes();
        }

        // ---- случайные эмоции и реакции на курсор, пока зверёк просто следит за мышью
        Native.POINT petLastCursor;
        int petLastCursorAt, petCursorStillSince, petEmoteAt, petEmoteUntil, petEmoteNext, petNearSince, petDizzyAt, petApproachAt;
        double petSpeedAvg, petLastDist = 9999;
        string petEmote = "", petLastEmote = "";
        static readonly Brush PetLove = new SolidColorBrush(Color.FromRgb(0xFF, 0x5C, 0x8A));
        static readonly string[] PetRandomEmotes = { "surprised", "happy", "wink", "love", "confused", "suspicious", "yawn", "proud", "sneeze", "fly" };

        double PetHop(int now, int ms, double height)
        {
            double p = Math.Min(1, unchecked(now - petEmoteAt) / (double)ms);
            return Math.Round(Math.Sin(p * Math.PI) * -height * 2) / 2;
        }

        public string TestEmote;   // ключ --emote имя: показывать эту эмоцию постоянно (для проверки)

        string PetEmote(int now, double dist)
        {
            if (TestEmote != null) { if (petEmote != TestEmote || unchecked(now - petEmoteUntil) >= 0) StartEmote(TestEmote, 1200, now); return petEmote; }
            bool active = petEmote != "" && unchecked(now - petEmoteUntil) < 0;
            // реакции на курсор важнее случайных
            if (petSpeedAvg > 2600 && petEmote != "dizzy" && (petDizzyAt == 0 || unchecked(now - petDizzyAt) > 20000)) { petDizzyAt = now; StartEmote("dizzy", 1300, now); return petEmote; }   // курсор носится — укачало (не чаще раза в 20 с)
            if (dist < 32) { if (petNearSince == 0) petNearSince = now; } else petNearSince = 0;
            if (petNearSince != 0 && unchecked(now - petNearSince) > 600 && petEmote != "shy" && !active) { StartEmote("shy", 1500, now); return petEmote; }   // курсор прямо над ним — смущается
            if (petLastDist > 260 && dist < 110 && !active && (petApproachAt == 0 || unchecked(now - petApproachAt) > 45000) && rnd.Next(3) == 0)
            { petApproachAt = now; StartEmote("surprised", 800, now); petLastDist = dist; return petEmote; }   // курсор подлетел издалека — иногда удивляется
            petLastDist = dist;
            if (!active && petCursorStillSince != 0 && unchecked(now - petCursorStillSince) > 25000 && Native.IdleMs() < 5000 && unchecked(now - petEmoteAt) > 20000)
            { StartEmote("bored", 2600, now); return petEmote; }                                                                          // вы печатаете, курсор забыт — скучает
            if (active) return petEmote;
            if (petEmote != "") { petEmote = ""; petEmoteNext = now + 7000 + rnd.Next(11000); }
            if (petEmoteNext == 0) petEmoteNext = now + 6000 + rnd.Next(8000);
            if (unchecked(now - petEmoteNext) >= 0)
            {
                string e;
                do e = PetRandomEmotes[rnd.Next(PetRandomEmotes.Length)]; while (e == petLastEmote);
                int hr = DateTime.Now.Hour;
                if ((hr >= 23 || hr < 5 || PetView.TestNight == 1) && rnd.Next(2) == 0) e = "yawn";   // поздно — зевает чаще
                StartEmote(e, e == "yawn" ? 1400 : e == "sneeze" ? 1300 : e == "fly" ? 2200 : 1000 + rnd.Next(600), now);
            }
            return petEmote;
        }

        void StartEmote(string e, int ms, int now)
        {
            petEmote = e; petLastEmote = e; petEmoteAt = now; petEmoteUntil = now + ms;
            petEmoteNext = now + ms + 7000 + rnd.Next(11000);
        }
        int ClaudeStateNow()
        {
            if (!ClaudeBridge.Enabled) return 0;
            int now = Environment.TickCount, best = 0;
            if (TestPet != 0) return TestPet;
            foreach (ClaudeBridge.Session s in ClaudeBridge.Sessions())
            {
                int age = unchecked(now - s.At);
                if ((s.State == "ждёт разрешения" || s.State == "спрашивает" || s.State == "ждёт ответа") && age < 5 * 60000) return 2;
                if (s.State == "работает" && age < 60000) best = 1;
                else if (s.State == "закончил" && age < 45000 && best == 0) best = 3;
            }
            // Сессии были, но сейчас тихо — питомец спит (пока о Claude Code слышно хоть что-то за последние полчаса)
            if (best == 0 && ClaudeBridge.Sessions().Count > 0) best = 4;
            return best;
        }

        // ---- «Не беспокоить» и история уведомлений (история живёт только в памяти, до закрытия программы)
        class Seen { public DateTime At; public string Source, Title, Text; }
        List<Seen> seenNotes = new List<Seen>();
        DateTime quietUntil = DateTime.MinValue;

        // Тихо: своё «Не беспокоить» или общее из core.txt (core.family.focus) — с ним оно одно на все приложения dev.txt
        public bool QuietNow
        {
            get
            {
                FamilyState f = CoreHub.FamilyInfo;
                return CoreHub.QuietOn(quietUntil, DateTime.Now, f != null && f.Focus, f != null ? f.FocusUntil : 0, FamilyState.Now());
            }
        }

        // ---- Игровой режим (Ctrl+Alt+G): остров уезжает за край и не выезжает и не раскрывается от наведения мыши — в игре
        // курсор часто у верхней кромки. Достать его — двойной щелчок у верхней кромки над островом. Уведомления и карточки по-прежнему появляются (в том числе поверх игры на весь экран),
        // Qwen выгружается из видеопамяти, остров тратит минимум ресурсов. Повторное нажатие — всё как было.
        // После перезапуска Kapsula режим выключен.
        public bool GamerMode, TestGamer;
        public string TestEditTab;   // ключ --edittab weather|system
        public volatile bool InGame;   // игра на весь экран или игровой режим
        int phoneBlockedToastAt;
        // Телефон попытался нажать за игрока во время игры — напоминаем не чаще раза в минуту
        public void PhoneInputBlocked()
        {
            if (phoneBlockedToastAt != 0 && unchecked(Environment.TickCount - phoneBlockedToastAt) < 60000) return;
            phoneBlockedToastAt = Environment.TickCount;
            Toast(((char)0xE8EA).ToString(), "В игре курсор с телефона выключен", null, -1, null);
        }
        // Пример для окна настроек: наведение на строку — остров показывает, как это выглядит
        public void ShowDemo(string kind)
        {
            if (kind == "motion") { DemoMotion(); return; }   // характер анимаций и попутчик: раскрыться и свернуться
            if (kind == "walk") { if (state == 0 && !walkerOut && WalkAllowed() && PetAtHome()) WalkGo(true); return; }   // пример: зверёк садится на окно настроек
            if (kind == "bright" && (state == 0 || state == 1)) { Toast(((char)0xE706).ToString(), null, "70%", 0.7, Amber); toastBright = true; return; }
            if (state == 2 || state == 4 || state == 5) return;
            Action card = null;
            switch (kind)
            {
                case "notif":
                    card = delegate { ShowCardEx(null, ((char)0xEA8F).ToString(), "Пример уведомления", Store.Get("hideNotifText") == "1" ? "Новое уведомление" : "Так сообщения программ выглядят на острове", delegate { }, null, null, false); };
                    break;
                case "calendar":
                    card = delegate { ShowCardEx(null, ((char)0xE787).ToString(), "Через 10 минут: созвон", "Так остров напоминает о событиях календаря", delegate { }, null, null, false); };
                    break;
                case "layout": Toast("", "Раскладка: RU", null, -1, null); return;
                case "soon": SoonDemo(); return;
                case "gamer": Toast(((char)0xE7FC).ToString(), "Игровой режим включён", null, -1, accent); return;
                case "track": Toast("", media.Has ? (string.IsNullOrEmpty(media.Artist) ? media.Title : media.Title + " — " + media.Artist) : "Новый трек — Исполнитель", null, -1, accent); return;
                case "unread": Toast(((char)0xE8BD).ToString(), "Красный кружок — непрочитанное в Discord и Steam", null, -1, null); return;
                case "privacy": Toast(((char)0xE720).ToString(), "Точка у острова — микрофон или камера включены", null, -1, null); return;
            }
            if (card != null) { card(); HideCardButton(); cardUntil = Environment.TickCount + 2600; }
        }

        public void ToggleGamerMode()
        {
            GamerMode = !GamerMode;
            if (GamerMode)
            {
                if (state == 2 || state == 4 || state == 5) SetState(0);
                try { QwenLocal.Stop(); } catch { }
                Toast(((char)0xE7FC).ToString(), "Игровой режим включён", null, -1, accent);
            }
            else
            {
                Toast(((char)0xE7FC).ToString(), "Игровой режим выключен", null, -1, null);
            }
            RenderCompact();
        }

        // Запоминает уведомление в истории. true — сейчас «Не беспокоить», показывать карточку не нужно.
        bool Quiet(string source, string title, string text)
        {
            seenNotes.Add(new Seen { At = DateTime.Now, Source = source, Title = title ?? "", Text = text ?? "" });
            if (seenNotes.Count > 60) seenNotes.RemoveAt(0);
            LetterCounted();   // пять за минуту — зверька заваливает письмами
            return QuietNow;
        }

        // Плитка на вкладке «Система», строка команд и меню значка у часов. С core.txt «Не беспокоить» одно на всю семью:
        // просим его на те же минуты (QuietHandOver), а своё держим, пока он не подтвердит, — не ответит, тишина не пропадёт.
        // Без core.txt — своё, как раньше. Выключение выключает и общее
        public void SetQuiet(int minutes)
        {
            quietAsked = 0;
            quietUntil = minutes > 0 ? DateTime.Now.AddMinutes(minutes) : DateTime.MinValue;
            if (minutes > 0) QuietHandOver();
            else { quietSeenEnd = 0; CoreHub.SetFocus(false, 0); }
            Toast("", minutes > 0 ? "Не беспокоить: " + LeftText(minutes) : "Уведомления снова показываются", null, -1, minutes > 0 ? (Brush)accent : null);   // «1 ч», «20 мин», а 90 — «1 ч 30 мин», не «1 ч»
        }

        void FillQuiet()
        {
            if (QuietNow)
            {
                FamilyState f = CoreHub.FamilyInfo;
                AddCmd("Выключить «Не беспокоить»", QuietLeft(quietUntil, f != null && f.Focus, f != null ? f.FocusEnds : null, DateTime.Now), "", null, delegate { SetQuiet(0); });   // «осталось 2 ч 59 мин», а не «179 мин»
                return;
            }
            AddCmd("Не беспокоить 1 час", "карточки не появляются, всё попадает в историю", "", null, delegate { SetQuiet(60); });
            AddCmd("Не беспокоить 3 часа", "", "", null, delegate { SetQuiet(180); });
            AddCmd("Не беспокоить 20 минут", "", "", null, delegate { SetQuiet(20); });
        }

        // Сколько ещё тихо: своё «Не беспокоить» (до localUntil) или общее из core.txt (familyEnds; null — пока не выключат) —
        // «осталось 2 ч 59 мин», «пока не выключите»
        static string QuietLeft(DateTime localUntil, bool family, DateTime? familyEnds, DateTime now)
        {
            DateTime end = localUntil;
            if (end <= now && family)
            {
                if (!familyEnds.HasValue) return "пока не выключите";
                end = familyEnds.Value;
            }
            return "осталось " + LeftText(Math.Max(1, (int)Math.Ceiling((end - now).TotalMinutes)));
        }

        void FillHistory()
        {
            if (seenNotes.Count == 0) { AddCmd("Уведомлений пока не было", "история хранится до закрытия kapsula.txt", "", null, null); return; }
            for (int i = seenNotes.Count - 1; i >= 0 && cmdItems.Count < 6; i--)
            {
                Seen s = seenNotes[i];
                string line = s.Title + (s.Text.Length > 0 ? " — " + s.Text : "");   // целиком: строка списка переносится на две
                // время — как в истории уведомлений: «5 мин назад», «вчера, 14:05»; история живёт сутками, одно «14:05» выдавало бы вчерашнее за сегодняшнее
                AddCmd(line, (string.IsNullOrEmpty(s.Source) ? "" : s.Source + " · ") + NotifAgo(s.At), "", null, delegate { CopyResult(s.Title + (s.Text.Length > 0 ? " — " + s.Text : "")); });
            }
        }

        // ---- сообщение об ошибке: собираем сведения в буфер обмена и открываем страницу, куда их вставить
        public static string Scrub(string text)
        {
            // В журнале встречаются пути с именем пользователя Windows — заменяем их, чтобы имя не утекло.
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) text = System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(home), "%USERPROFILE%", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            string user = Environment.UserName;
            if (!string.IsNullOrEmpty(user) && user.Length >= 3) text = System.Text.RegularExpressions.Regex.Replace(text, "(?<![A-Za-zА-Яа-я0-9_])" + System.Text.RegularExpressions.Regex.Escape(user) + "(?![A-Za-zА-Яа-я0-9_])", "<user>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return text;
        }

        public void ReportBug()
        {
            var sb = new StringBuilder();
            sb.AppendLine("**Что случилось:** (опишите здесь)").AppendLine();
            sb.AppendLine("**Сведения**");
            sb.AppendLine("- Kapsula " + Updater.CurrentText);
            sb.AppendLine("- " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? ", 64-bit" : ", 32-bit"));
            sb.AppendLine("- Экран: " + (int)SystemParameters.PrimaryScreenWidth + "×" + (int)SystemParameters.PrimaryScreenHeight + ", масштаб " + Math.Round(dpi * 100) + "%, размер острова " + Math.Round(Scale * 100) + "%");
            try
            {
                // Последние записи журнала — целиком, со стеком, а не обрывок последних строк. Самые старые из них
                // отбрасываются, если вместе выходит больше 20 тысяч знаков; одна, последняя, остаётся всегда
                List<string> entries = Store.LastEntries(Store.LogTail(), 6);
                int total = 0;
                foreach (string e in entries) total += e.Length;
                while (entries.Count > 1 && total > 20000) { total -= entries[0].Length; entries.RemoveAt(0); }
                if (entries.Count > 0)
                {
                    sb.AppendLine().AppendLine("**Последние записи журнала ошибок**").AppendLine("```");
                    foreach (string e in entries)
                        foreach (string line in e.Split('\n'))
                        {
                            string l = line.TrimEnd('\r');
                            sb.AppendLine(l.Length > 300 ? l.Substring(0, 300) : l);
                        }
                    sb.AppendLine("```");
                }
            }
            catch { }
            try { Clipboard.SetText(Scrub(sb.ToString())); } catch { Toast("", "Не удалось скопировать сведения", null, -1, null); return; }
            Toast("", "Сведения скопированы — вставьте их на открывшейся странице", null, -1, accent);
            petHurtUntil = Environment.TickCount + 8000;   // зверёк с пластырем
            try { System.Diagnostics.Process.Start("https://github.com/" + Updater.Repo + "/issues/new"); } catch { }
        }

        // Первые двадцать секунд после запуска остров молчит о том, что и так было: микрофон уже занят, Steam уже
        // подключён, наушники уже разряжены. Иначе при каждом запуске и обновлении подряд идут три-четыре надписи.
        readonly int bootAt = Environment.TickCount;
        bool StartingUp() { return unchecked(Environment.TickCount - bootAt) < 20000; }

        // ---- наушники AirPods и Beats: заряд при появлении, предупреждение о низком заряде, пауза, когда сняли
        bool budsSeen, budsWorn, budsPausedByUs;
        int budsCardAt, budsWarned = 101;
        static readonly string BudsGlyph = ((char)0xE7F6).ToString();

        int budsAnnounceUntil;                 // до какого момента ждём заряд, чтобы показать карточку подключения
        bool budsWasConnected, budsConnKnown;

        // Карточка «наушники подключены»: крупная, если есть свои картинки (папка headphones), иначе обычная
        void BudsAnnounce(EarbudsState s)
        {
            if (QuietNow || s.Lowest < 0) return;
            budsCardAt = Environment.TickCount | 1;
            cardCarryNext = "buds";   // зверёк приносит на карточку наушники, надевает их и пританцовывает
            bool overEar = s.Single >= 0 || s.Model.Contains("Max");
            if (overEar && BudsFrames() != null) { ShowBudsCard(s); return; }
            ShowCardEx(null, BudsGlyph, s.Model, s.Text, delegate { }, null, null, false);
            HideCardButton();
            cardUntil = Environment.TickCount + 5000;
        }

        // Вызывается, когда обновился список подключённых Bluetooth-наушников
        void BudsConnection(bool connected, string name, int pct)
        {
            if (!budsConnKnown) { budsConnKnown = true; budsWasConnected = connected; return; }   // при запуске Kapsula карточку не показываем
            if (connected == budsWasConnected) return;
            budsWasConnected = connected;
            if (!connected) { budsAnnounceUntil = 0; return; }
            // Заряд от Windows известен сразу — показываем сразу. Иначе ждём до пятнадцати секунд сигнал самих наушников.
            if (pct >= 0 && Earbuds.Current == null && state == 0)
            {
                string clean = System.Text.RegularExpressions.Regex.Replace(name, "\\s*\\(.*?\\)", "").Trim();
                BudsAnnounce(new EarbudsState { Model = clean.Length > 0 ? clean : "Наушники", Single = pct, At = Environment.TickCount });
            }
            else { budsAnnounceUntil = Environment.TickCount + 15000; if (budsAnnounceUntil == 0) budsAnnounceUntil = 1; }
        }

        void EarbudsTick()
        {
            Earbuds.EnsureRunning();   // после выключения Bluetooth слушатель наушников сам не оживает — перезапускаем (не чаще раза в 15 с)
            EarbudsState s = Earbuds.Current;
            if (s == null) { budsSeen = false; return; }
            int now = Environment.TickCount;
            if (!budsSeen) { budsSeen = true; budsWorn = s.InEar; }
            // Наушники только что подключились к компьютеру, и их заряд уже известен — показываем карточку
            if (budsAnnounceUntil != 0)
            {
                if (unchecked(now - budsAnnounceUntil) > 0) budsAnnounceUntil = 0;
                else if (s.Lowest >= 0 && state == 0 && !toastOn) { budsAnnounceUntil = 0; BudsAnnounce(s); }
            }
            int low = s.Lowest;
            if (low > 25) budsWarned = 101;
            else if (low >= 0)
                foreach (int mark in new int[] { 10, 20 })
                    if (low <= mark && budsWarned > mark)
                    {
                        budsWarned = mark;
                        if (StartingUp()) break;   // при запуске не предупреждаем: заряд и так виден в панели
                        Toast(BudsGlyph, s.Model + ": заряд " + low + "%", null, -1, low <= 10 ? RecRed : (Brush)accent);
                        petLowUntil = Environment.TickCount + 12000;   // зверёк «устаёт» вместе с наушниками
                        break;
                    }
            // Сняли наушники — ставим музыку на паузу; надели обратно — продолжаем (только если паузу поставили мы)
            if (Store.Get("earbudsPause") == "1" && s.InEar != budsWorn)
            {
                budsWorn = s.InEar;
                if (!s.InEar && media.Has && media.Playing) { watcher.Command(0xB3); budsPausedByUs = true; }
                else if (s.InEar && budsPausedByUs && media.Has && !media.Playing) { watcher.Command(0xB3); budsPausedByUs = false; }
                else if (s.InEar) budsPausedByUs = false;
            }
        }

        // ---- заряд подключённых наушников в раскрытой панели (справа от вкладок)
        Border budsChip;
        TextBlock budsChipText;
        FrameworkElement budsChipIcon;

        // Полноразмерные наушники анфас: широкое оголовье и две вытянутые чашки со скруглёнными углами
        static FrameworkElement HeadphonesIcon(Brush fill, double size)
        {
            var c = new Canvas { Width = 24, Height = 24 };
            // оголовье: толстая дуга
            var band = new PathFigure { StartPoint = new Point(4.6, 12.5), IsClosed = false };
            band.Segments.Add(new ArcSegment(new Point(19.4, 12.5), new Size(7.4, 8.2), 0, false, SweepDirection.Clockwise, true));
            var bandGeo = new PathGeometry(); bandGeo.Figures.Add(band);
            c.Children.Add(new Path { Data = bandGeo, Stroke = fill, StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            // чашки
            for (int i = 0; i < 2; i++)
            {
                var cup = new Rectangle { Width = 6.2, Height = 9.6, RadiusX = 2.4, RadiusY = 2.4, Fill = fill };
                Canvas.SetLeft(cup, i == 0 ? 1.6 : 16.2); Canvas.SetTop(cup, 11.6);
                c.Children.Add(cup);
            }
            return new Viewbox { Width = size, Height = size, Child = c, VerticalAlignment = VerticalAlignment.Center };
        }
        string budsChipName = "";
        int budsChipPct = -1, budsChipBusy;

        // Раз в несколько секунд узнаём в фоне, какие Bluetooth-наушники подключены и сколько у них заряда.
        // Заряд берём у Windows, а если она его не знает и это наушники Apple — из их собственного сигнала.
        void BudsChipRefresh()
        {
            bool buds = Earbuds.Enabled;
            if (!buds) budsChipPct = -1;
            if (Demo) { if (buds) { budsChipName = "Наушники"; budsChipPct = 80; BudsChipRender(); } return; }   // в демо — выдуманные наушники, свои не опрашиваем
            // заряд мыши, клавиатуры и геймпада нужен и без «Заряда AirPods и Beats» — тогда Windows спрашиваем реже, раз в полминуты
            int now = Environment.TickCount;
            if (!buds && gadgetPollAt != 0 && unchecked(now - gadgetPollAt) < 30000) return;
            if (System.Threading.Interlocked.Exchange(ref budsChipBusy, 1) != 0) return;
            gadgetPollAt = now | 1;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string name = ""; int pct = -1;
                bool any = false; string anyName = "";
                var gadgets = new List<BtBattery.Device>();
                try
                {
                    foreach (BtBattery.Device d in BtBattery.Connected())
                    {
                        // телефон, геймпад, клавиатура — не наушники: ни заряд, ни карточку подключения от них не берём,
                        // о заряде мыши и геймпада — своя надпись (GadgetsBattery)
                        if (!d.Audio) { if (d.Battery >= 0) gadgets.Add(d); continue; }
                        if (!any) { any = true; anyName = d.Name; }
                        if (pct >= 0) continue;   // заряд наушников уже нашёлся
                        int p = d.Battery;
                        if (p < 0 && (d.Name.IndexOf("AirPods", StringComparison.OrdinalIgnoreCase) >= 0 || d.Name.IndexOf("Beats", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            EarbudsState s = Earbuds.Current;
                            if (s != null) p = s.Lowest;
                        }
                        if (p >= 0) { name = d.Name; pct = p; }
                    }
                }
                catch { }
                finally { budsChipBusy = 0; }
                // в карточке — имя тех наушников, чей заряд показан, а не первых попавшихся
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (buds) { budsChipName = name; budsChipPct = pct; BudsChipRender(); BudsConnection(any, pct >= 0 ? name : anyName, pct); }
                    GadgetsBattery(gadgets);
                }));
            });
        }

        // ---- заряд мыши, клавиатуры и геймпада по Bluetooth: на 20% и на 10% — надпись, как у наушников
        readonly Dictionary<string, int> gadgetWarned = new Dictionary<string, int>();   // о каком пороге уже сказали — по имени устройства
        int gadgetPollAt;

        void GadgetsBattery(List<BtBattery.Device> list)
        {
            foreach (BtBattery.Device d in list)
            {
                int was;
                if (!gadgetWarned.TryGetValue(d.Name, out was)) was = 101;
                int mark = LowMark(d.Battery, was);
                gadgetWarned[d.Name] = mark;
                if (mark >= was || StartingUp()) continue;   // при запуске не предупреждаем: заряд и так виден в списке Bluetooth
                Toast(((char)GadgetGlyph(d.Kind)).ToString(), Ui.MiddleEllipsis(d.Name, 28) + ": заряд " + d.Battery + "%", null, -1, d.Battery <= 10 ? RecRed : Amber);
                petLowUntil = Environment.TickCount + 12000;   // зверёк «устаёт» вместе с геймпадом
            }
        }

        // Порог предупреждения о заряде: 20% и 10% — по разу на каждый, пока устройство не зарядят выше 25%.
        // warned — порог, о котором уже сказали (101 — ни о каком); вернулся меньший — пора сказать о нём
        public static int LowMark(int pct, int warned)
        {
            if (pct < 0) return warned;
            if (pct > 25) return 101;
            if (pct <= 10) return Math.Min(warned, 10);
            if (pct <= 20) return Math.Min(warned, 20);
            return warned;
        }

        void BudsChipRender()
        {
            if (budsChip == null) return;
            int pct = TestChip >= 0 ? TestChip : TestBuds >= 0 ? TestBuds : budsChipPct;
            budsChip.Visibility = pct >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (pct < 0) return;
            budsChipText.Text = pct + "%";
            budsChipText.Foreground = pct <= 10 ? RecRed : pct <= 20 ? (Brush)Amber : Dim;
            budsChip.ToolTip = (TestBuds >= 0 || TestChip >= 0 ? "AirPods Max" : budsChipName) + ": заряд " + pct + "%";
        }

        void FillEarbuds()
        {
            EarbudsState s = Earbuds.Current;
            if (s == null) { AddCmd(Earbuds.Error != null ? "Наушники: " + Earbuds.Error : "Наушников AirPods или Beats рядом не слышно", "наденьте их или откройте футляр", BudsGlyph, null, null); return; }
            AddCmd(s.Model + " — " + s.Text, s.InEar ? "надеты" : "не надеты", BudsGlyph, null, null);
        }

        // Звук напоминания, задачи, таймера и помодоро — системный звук напоминаний Windows, как у будильников и календаря,
        // а не «Восклицание» окон с ошибкой. Его громкость — у системных звуков, а сам звук меняется в панели «Звуки».
        // Такого звука в Windows нет — прежний «Восклицание»
        public const string CueSound = "Notification.Reminder";

        static void PlayCue()
        {
            try { if (Native.PlaySound(CueSound, IntPtr.Zero, Native.SND_ALIAS | Native.SND_ASYNC | Native.SND_NODEFAULT | Native.SND_SYSTEM)) return; } catch { }
            try { System.Media.SystemSounds.Exclamation.Play(); } catch { }
        }

        // Звук, когда Claude Code ждёт решения: карточку можно не заметить, если вы отвернулись от экрана
        void ClaudeSound()
        {
            if (Store.Get("claudeSound") == "0" || TestClaude != null) return;
            try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
        }

        // ---- календарь Windows: напоминание за десять минут до события и список по команде «календарь»
        HashSet<string> calAnnounced = new HashSet<string>();

        void CalendarTick()
        {
            Calendar.Refresh(false);   // события нужны и вкладке «Сегодня», и отсчёту в капсуле — даже без напоминаний
            if (Store.Get("calendar") == "0") return;
            DateTime now = DateTime.Now;
            foreach (CalEvent e in Calendar.Events())
            {
                if (e.AllDay) continue;
                double min = (e.Start - now).TotalMinutes;
                if (min > 10 || min < -1) continue;
                string key = e.Subject + "|" + e.Start.Ticks;
                if (!calAnnounced.Add(key)) continue;
                // место бывает пробелом или адресом в несколько строк (вставлен в Outlook) — одной строкой, без висячего «·»
                string loc = System.Text.RegularExpressions.Regex.Replace(e.Location ?? "", "\\s+", " ").Trim();
                string sub = Calendar.In(e.Start, now) + (loc.Length > 0 ? " · " + loc : "");
                if (CoreHub.RemindRoute("calendar", QuietNow) == "history") { Quiet("Календарь", e.Subject, sub); return; }   // «Не беспокоить» — тихо в историю
                ShowCardEx(null, ((char)0xE787).ToString(), e.Subject, sub, delegate { }, null, null, false);
                HideCardButton();
                cardUntil = Environment.TickCount + 12000;
                return;
            }
        }

        void FillCalendar()
        {
            Calendar.Refresh(false);
            DateTime now = DateTime.Now;
            List<CalEvent> list = Calendar.Events().FindAll(delegate(CalEvent e) { return e.Start >= now.AddMinutes(-5) && e.Start <= now.AddHours(48); });
            if (list.Count == 0)
            {
                bool feed = Calendar.FeedSet;   // есть календарь по ссылке — события не только из календаря Windows
                AddCmd(Calendar.Failed ? (feed ? "Календарь не загрузился" : "Календарь Windows не открылся") : "На ближайшие два дня событий нет", feed ? "календарь Windows и по ссылке" : "календарь Windows", ((char)0xE787).ToString(), null, null);
                return;
            }
            foreach (CalEvent e in list)
                AddCmd(e.Subject, Calendar.When(e, now) + (!e.AllDay && e.Start > now && e.Start.Date == now.Date ? " · " + Calendar.In(e.Start, now) : ""), ((char)0xE787).ToString(), null, null);
        }

        // ---- непрочитанное: сообщения из Discord и Steam, пришедшие, пока вы не смотрели в эти программы
        int unreadDiscord, unreadSteam;
        Border unreadBadge;
        TextBlock unreadText;

        void UnreadAdd(bool discord)
        {
            petNotifyUntil = Environment.TickCount + 7000;   // зверёк удивляется новому сообщению
            if (Store.Get("unread") == "0") return;
            if (discord) unreadDiscord++; else unreadSteam++;
            HubShareUnread();   // счётчик — и для других приложений dev.txt (CoreHub.cs)
            if (!toastOn) RenderCompact();
            SetTargets();
        }

        // Открыли Discord или Steam — их счётчик сбрасывается
        void UnreadTick()
        {
            if (unreadDiscord == 0 && unreadSteam == 0) return;
            uint pid;
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
            if (pid == 0) return;
            string n = FrontProcName(pid).ToLowerInvariant();   // тот же запомненный ответ, что у HideAppInFront
            if (n.Length == 0) return;
            bool changed = false;
            if (unreadDiscord > 0 && (n.StartsWith("discord") || n == "vesktop")) { unreadDiscord = 0; changed = true; }
            if (unreadSteam > 0 && n.StartsWith("steam")) { unreadSteam = 0; changed = true; }
            if (changed) { HubShareUnread(); if (!toastOn) RenderCompact(); SetTargets(); }
        }

        // ---- помодоро: 25 минут работы, 5 отдыха; после четырёх кругов — длинный перерыв
        int pomoPhase, pomoRounds;   // 0 — выключено, 1 — работа, 2 — перерыв

        void PomodoroStart()
        {
            pomoPhase = 1; pomoRounds = 0;
            timerRinging = false;
            timerTotal = TimeSpan.FromMinutes(25);   // кольцо на «Заметке» считает долю от длины отрезка
            timerEnd = DateTime.Now.AddMinutes(25);
            if (ringArc != null) UpdateRing();
            RenderCompact(); SetTargets();
            Toast("", "Помодоро: 25 минут работы", null, -1, accent);
        }

        void PomodoroStop()
        {
            pomoPhase = 0;
            timerEnd = DateTime.MinValue; timerRinging = false;
            RenderCompact(); SetTargets();
            Toast("", "Помодоро остановлен", null, -1, null);
        }

        // Таймер дошёл до нуля. true — это был круг помодоро, и следующий отрезок уже запущен.
        bool PomodoroNext()
        {
            if (pomoPhase == 0) return false;
            if (CoreHub.RemindRoute("timer", QuietNow) == "card") PlayCue();   // при «Не беспокоить» — без звука
            if (pomoPhase == 1)
            {
                pomoRounds++;
                DoneAdd();
                HabitAdd(3, 1);   // круг помодоро — к короне
                int rest = pomoRounds % 4 == 0 ? 15 : 5;
                pomoPhase = 2;
                timerTotal = TimeSpan.FromMinutes(rest);
                timerEnd = DateTime.Now.AddMinutes(rest);
                Toast("", "Перерыв " + rest + " минут · кругов: " + pomoRounds, null, -1, accent);
            }
            else
            {
                pomoPhase = 1;
                timerTotal = TimeSpan.FromMinutes(25);
                timerEnd = DateTime.Now.AddMinutes(25);
                Toast("", "За работу: 25 минут", null, -1, accent);
            }
            if (ringArc != null) UpdateRing();
            RenderCompact(); SetTargets();
            return true;
        }

        static string Ago(int at)
        {
            int sec = Math.Max(0, unchecked(Environment.TickCount - at) / 1000);
            return sec < 60 ? "только что" : sec < 3600 ? (sec / 60) + " мин назад" : (sec / 3600) + " ч назад";   // с часа — «2 ч назад», а не «125 мин назад»
        }

        // «claude» в строке ввода: все открытые сессии и что каждая делает; Enter на работающей — остановить её.
        void FillClaudeSessions()
        {
            List<ClaudeBridge.Session> list = ClaudeBridge.Sessions();
            if (list.Count == 0) { AddCmd("Claude Code пока не давал о себе знать", "новые сессии появятся здесь", ClaudeGlyph, null, null); return; }
            foreach (ClaudeBridge.Session s in list)
            {
                ClaudeBridge.Session ses = s;
                bool working = ses.State == "работает" && unchecked(Environment.TickCount - ses.At) < 60000;
                string detail = ses.Detail;   // целиком: строка списка переносится на две, остальное — в подсказке
                AddCmd(Ui.MiddleEllipsis(ses.Name, 28) + " — " + ses.State + (detail.Length > 0 ? " · " + detail : ""), working ? "Enter — остановить" : Ago(ses.At), ClaudeGlyph, null,
                    working ? (Action)delegate { ClaudeStop(ses.Id, ses.Name); } : null);
            }
        }


        public bool TestSteam;   // ключ --steamtest
        public string TestDemoCard;   // ключ --democard message|invite|discord: карточка с выдуманными данными для снимков

        // Выдуманная аватарка для демо-карточек: цветной квадрат с буквой.
        static byte[] DemoAvatar(string letter, Color a, Color b)
        {
            var dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(a, b, 45), null, new Rect(0, 0, 96, 96));
                var ft = new FormattedText(letter, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 50, Brushes.White, 1.0);
                dc.DrawText(ft, new Point((96 - ft.Width) / 2, (96 - ft.Height) / 2));
            }
            var rt = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rt));
            using (var ms = new System.IO.MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        // ---- подсказки про интеграции: один раз предлагаем то, что можно подключить на этом компьютере
        public bool Plain;        // обычный запуск без проверочных ключей
        public string TestHint;   // ключ --hinttest steam|discord|steamdone

        // Текущее сочетание клавиш для действия (например «Alt+Space»)
        public string HotkeyText(string key)
        {
            foreach (Hot h in Hots) if (h.Key == key) return HotText(h.Mods, h.Vk);
            return "задаётся в настройках";
        }

        public bool TestWelcome;   // ключ --welcome
        public bool TestSlide;     // ключ --slidetest
        public string TestDuckAsk;  // ключ --duckask: отправить в Duck.ai проверочное сообщение (только по прямому разрешению человека)
        public bool TestTimerDone;  // ключ --timerdone: показать карточку «Время вышло» без ожидания
        public bool TestTray;       // ключ --traymenu: показать меню значка у часов без нажатий
        public bool TestQuiet;      // ключ --quiettest: «Не беспокоить» само включается на 20 минут и выключается — проверка с core.txt
        public bool TestDuckToggle; // ключ --ducktoggle: панель сама закрывается и открывается каждые несколько секунд
        public int TestChip = -1;   // ключ --chiptest N: только значок заряда в панели
        public int TestBuds = -1;  // ключ --budstest N: карточка наушников с зарядом N%

        // Первый запуск на этом компьютере — один раз показываем короткое приветствие.
        void StartWelcome()
        {
            if (!(TestWelcome || Plain && Store.Fresh && Store.Get("welcomed") != "1")) return;
            if (!TestWelcome) Store.Set("welcomed", "1");
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            t.Tick += delegate
            {
                t.Stop();
                var w = new WelcomeWindow(this);
                if (TestWelcome) { w.Topmost = true; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Top = 70; w.Left = (SystemParameters.PrimaryScreenWidth - 520) / 2; }
                w.Show();
            };
            t.Start();
        }

        public bool TestNews;   // ключ --newstest: показать карточку «Что нового» без обновления

        // После обновления — один раз на версию — карточка «Что нового» с пунктами из встроенного списка (Updater.News);
        // у версии без пунктов — короткое «kapsula.txt обновлена до …». Обновление мог поставить и core.txt (без ключа
        // --updated), поэтому версия сверяется с последней увиденной (Store «seenVersion», Updater.NewsDue). Карточка ждёт
        // спокойного момента: не поверх игры, открытой панели или другой карточки и не при «Не беспокоить». Не дождалась
        // за час — покажется при следующем запуске: версия считается увиденной, только когда карточку показали
        void StartNews()
        {
            string cur = Updater.CurrentText;
            if (!TestNews)
            {
                if (!Plain) return;
                if (!Updater.NewsDue(Store.Get("seenVersion"), cur, Store.Fresh))
                {
                    if (Store.Get("seenVersion") == "") Store.Set("seenVersion", cur);   // первый запуск: с этой версией уже знакомятся
                    return;
                }
            }
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TestNews ? 2.5 : 4) };
            int tries = 0;
            t.Tick += delegate
            {
                if (!TestNews && (state != 0 || hiddenFs || toastOn || QuietNow))
                {
                    if (++tries >= 900) t.Stop();
                    return;
                }
                t.Stop();
                ShowNews(cur);
            };
            t.Start();
        }

        void ShowNews(string version)
        {
            if (!TestNews) Store.Set("seenVersion", version);
            string[] news = Updater.News(version);
            if (news == null && TestNews && Updater.LatestNews != null) { version = Updater.LatestNews; news = Updater.News(version); }
            petGiftUntil = Environment.TickCount + 9000;   // зверёк с подарком
            string glyph = ((char)0xE896).ToString(), title = "kapsula.txt обновлена до " + version;
            if (news == null) { Toast(glyph, title, null, -1, null); return; }
            string url = "https://github.com/" + Updater.Repo + "/releases/tag/v" + version;   // страница выпуска — в вашем браузере
            ShowCardEx(null, glyph, title, Updater.NewsText(news), delegate { }, "Все изменения", delegate { try { System.Diagnostics.Process.Start(url); } catch { } }, false);
            cardUntil = Environment.TickCount + 12000;
        }

        void StartIntegrationHints()
        {
            if (!Plain && TestHint == null) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TestHint != null ? 2.5 : 12) };
            int tries = 0;
            t.Tick += delegate
            {
                // Ждём спокойного момента: не поверх игры, открытой панели или другой карточки
                if (TestHint == null && (state != 0 || hiddenFs || toastOn) && ++tries < 40) return;
                t.Stop();
                ShowIntegrationHint();
            };
            t.Start();
        }

        void ShowIntegrationHint()
        {
            string which = TestHint;
            if (which == null)
            {
                if (Steam.Found && SteamBridge.MillenniumFound && !SteamBridge.PluginInstalled && Store.Get("hintSteam") != "1") which = "steam";
                else if (DiscordBridge.VencordFound && !DiscordBridge.XsOverlayEnabled && DiscordBridge.Clients == 0 && Store.Get("hintDiscord") != "1") which = "discord";
            }
            if (which == "steam")
            {
                if (TestHint == null) Store.Set("hintSteam", "1");
                ShowCardChoice(SourceIcon("steam"), "", "Уведомления Steam на острове", "Сообщения, приглашения, загрузки игр", "Подключить", delegate
                {
                    if (SteamBridge.InstallPlugin()) SteamPluginInstalledHint();
                    else Toast("", "Не удалось записать в папку Millennium", null, -1, null);
                }, delegate { });
            }
            else if (which == "steamdone") SteamPluginInstalledHint();
            else if (which == "discord")
            {
                if (TestHint == null) Store.Set("hintDiscord", "1");
                ShowCardEx(SourceIcon("discord"), "", "Сообщения Discord на острове", "В Vencord включите плагин XSOverlay", delegate { OpenSettingsFor("discord"); }, "Подробнее", delegate { OpenSettingsFor("discord"); }, false);   // сразу на «Discord через Vencord»
                cardUntil = Environment.TickCount + 15000;
            }
        }

        // Плагин положен в папку, но включить его в Millennium может только сам человек — говорим, где.
        void SteamPluginInstalledHint()
        {
            ShowCardEx(SourceIcon("steam"), "", "Остался один шаг", "В Steam: Millennium → Плагины → включите Kapsula", delegate { }, "Понятно", delegate { }, false);
            cardUntil = Environment.TickCount + 20000;
        }

        // Всплывающее уведомление Steam (приходит от плагина Kapsula для Millennium)
        bool steamCupNext;   // это достижение — зверёк принесёт на карточку кубок

        public void SteamNotify(string title, string text, byte[] icon, Action open, string replyTo)
        {
            bool cup = steamCupNext; steamCupNext = false;
            if (TestDemoCard == null && Quiet("Steam", title, text)) { if (replyTo != null) UnreadAdd(false); return; }
            if (cup) cardCarryNext = "cup";
            // У сообщения друга есть кнопка «Ответить»: ответ набирается прямо на острове.
            if (replyTo != null) ShowCardEx(ImageFrom(icon), "", title, text, open, "Ответить", delegate { StartReply(replyTo, title); }, false);
            else ShowCardEx(ImageFrom(icon), "", title, text, open, null, null, false);
            // Значок Steam — только на сообщениях: там важно, откуда пишут. У достижений и «друг в игре» источник и так понятен.
            if (replyTo != null) SetCardBadge(SourceIcon("steam")); else HideCardButton();
            CardIsNote();
            cardUntil = Environment.TickCount + (replyTo != null ? 8000 : 6000);
            if (replyTo != null && TestDemoCard == null) UnreadAdd(false);
            if (TestReply && replyTo != null && !replyShown)
            {
                // Проверочный режим: один раз показываем поле ответа с набранным текстом. Ничего не отправляется.
                replyShown = true;
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                t.Tick += delegate { t.Stop(); StartReply(replyTo, title); cmdBox.Text = "привет, сейчас зайду"; };
                t.Start();
            }
        }
        bool replyShown;
        public bool TestReply;   // ключ --replytest

        // ---- загрузка игры в Steam: значок, полоса и проценты в капсуле
        volatile string steamDlApp;
        string steamDlName = "";
        double steamDlPct, steamDlRate;
        bool steamDlPaused, steamDlDone;
        int steamDlAt;
        Border cDlIcon;
        TextBlock cDlName;
        double steamDlNameW;

        // ---- зверёк-курьер для загрузок Steam
        // Смысл: пустая часть полосы — то, что ещё качается. Зверёк стоит на переднем крае скачанного, отбегает вправо
        // за коробкой, поднимает её, несёт к краю и кладёт — полоса подрастает (каждая доставка догоняет настоящий процент
        // наполовину). Иногда вместо обычного рейса случается сценка: споткнулся, бросок как в баскетболе, коробка на голову,
        // пинок, сальто, чих. Кадры считаются на каждое обновление экрана (CompositionTarget.Rendering).
        Canvas dlLane, courier;
        Rectangle courierBox, groundBox, dropBox;
        Rectangle[] courierEyes;
        Ellipse[] dust = new Ellipse[4], stars = new Ellipse[3];
        TranslateTransform courierPos = new TranslateTransform();
        ScaleTransform courierSquash = new ScaleTransform(1, 1);
        RotateTransform courierRot = new RotateTransform(0);
        RotateTransform dropSpin = new RotateTransform(0);
        const double CourierPx = 1.2, CourierFloor = 23.5, LaneW = 130, BoxW = 6.5, BoxH = 5.5;
        readonly System.Diagnostics.Stopwatch courierClock = new System.Diagnostics.Stopwatch();
        readonly Random courierRnd = new Random();
        double courierEdge = -1, courierCycleAt, courierTrip, courierBase;
        bool courierDropped, courierOn;
        string courierApp;
        int courierEpisode, courierLastEpisode = -1;

        // Сценки: имена отрезков и их длительность в секундах
        static readonly string[][] EpisodeSegs =
        {
            new[] { "out", "pick", "back", "drop", "rest" },                                                   // 0 обычный рейс
            new[] { "out", "pick", "backA", "fall", "lie", "getup", "dust", "backB", "rest" },                 // 1 споткнулся
            new[] { "out", "pick", "windup", "throw", "cheer", "home", "rest" },                               // 2 бросок
            new[] { "out", "bonk", "faint", "getup", "dust", "pick", "back", "drop", "rest" },                 // 3 коробка на голову
            new[] { "out", "kickwind", "kick", "home", "rest" },                                               // 4 пинок
            new[] { "out", "pick", "back", "drop", "flip", "rest" },                                           // 5 сальто
            new[] { "out", "pick", "sniff", "sneeze", "back", "drop", "rest" }                                 // 6 чих
        };
        // Ходьба длится по расстоянию: склад коробок у правого края, и путь бывает и коротким, и через всю полосу
        double SegDur(string s)
        {
            double trip = courierTrip;
            switch (s)
            {
                case "out": return Math.Max(0.46, trip / 55); case "pick": return 0.26; case "back": return Math.Max(0.6, trip / 40); case "drop": return 0.3; case "rest": return 0.22;
                case "backA": return Math.Max(0.3, trip * 0.5 / 40); case "fall": return 0.22; case "lie": return 0.5; case "getup": return 0.32; case "dust": return 0.42; case "backB": return Math.Max(0.34, trip * 0.5 / 45);
                case "windup": return 0.2; case "throw": return 0.52 + trip / 400; case "cheer": return 0.34; case "home": return Math.Max(0.5, trip / 55);
                case "bonk": return 0.34; case "faint": return 1.0; case "kickwind": return 0.18; case "kick": return 0.6 + trip / 300;
                case "flip": return 0.5; case "sniff": return 0.3; case "sneeze": return 0.32;
            }
            return 0.3;
        }

        static Rectangle Parcel()
        {
            return new Rectangle { Width = BoxW, Height = BoxH, RadiusX = 0.8, RadiusY = 0.8, Fill = new SolidColorBrush(Color.FromRgb(0xC8, 0x92, 0x5A)), Stroke = new SolidColorBrush(Color.FromRgb(0x8E, 0x62, 0x36)), StrokeThickness = 0.8, IsHitTestVisible = false };
        }

        void BuildCourier()
        {
            double pw = 11 * CourierPx, ph = 9 * CourierPx;
            courier = new Canvas { Width = pw, Height = ph, RenderTransformOrigin = new Point(0.5, 1) };
            var tg = new TransformGroup(); tg.Children.Add(courierSquash); tg.Children.Add(courierRot); tg.Children.Add(courierPos);
            courier.RenderTransform = tg;
            for (int y = 0; y < PetShape.Length; y++)
            {
                int x = 0;
                while (x < 11)
                {
                    if (PetShape[y][x] != 'B') { x++; continue; }
                    int start = x;
                    while (x < 11 && PetShape[y][x] == 'B') x++;
                    var r = new Rectangle { Width = (x - start) * CourierPx + 0.3, Height = CourierPx + 0.3, Fill = PetBody };
                    Canvas.SetLeft(r, start * CourierPx); Canvas.SetTop(r, y * CourierPx);
                    courier.Children.Add(r);
                }
            }
            courierEyes = new Rectangle[2];
            for (int i = 0; i < 2; i++)
            {
                courierEyes[i] = new Rectangle { Width = CourierPx + 0.3, Height = 2 * CourierPx, Fill = Ink };
                Canvas.SetTop(courierEyes[i], 4 * CourierPx);
                courier.Children.Add(courierEyes[i]);
            }
            courierBox = Parcel();
            Canvas.SetLeft(courierBox, pw / 2 - BoxW / 2); Canvas.SetTop(courierBox, -BoxH + 0.4);
            courier.Children.Add(courierBox);
            Canvas.SetTop(courier, CourierFloor - ph);
            groundBox = Parcel(); groundBox.Visibility = Visibility.Collapsed;
            dropBox = Parcel(); dropBox.Visibility = Visibility.Collapsed; dropBox.RenderTransformOrigin = new Point(0.5, 0.5); dropBox.RenderTransform = dropSpin;
            dlLane.Children.Add(groundBox);
            dlLane.Children.Add(dropBox);
            dlLane.Children.Add(courier);
            var dustBrush = new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xBC));
            for (int i = 0; i < dust.Length; i++) { dust[i] = new Ellipse { Width = 2.4, Height = 2.4, Fill = dustBrush, Visibility = Visibility.Collapsed, IsHitTestVisible = false }; dlLane.Children.Add(dust[i]); }
            var starBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x4A));
            for (int i = 0; i < stars.Length; i++) { stars[i] = new Ellipse { Width = 2.2, Height = 2.2, Fill = starBrush, Visibility = Visibility.Collapsed, IsHitTestVisible = false }; dlLane.Children.Add(stars[i]); }
        }

        // Перерисовка капсулы вызывает это при каждом сообщении Steam — рейс не начинается заново, пока качается та же игра
        void CourierStart()
        {
            if (courierApp != steamDlApp)
            {
                courierApp = steamDlApp;
                courierEdge = -1;
                courierClock.Restart(); courierCycleAt = 0; courierTrip = 0; courierDropped = false; courierEpisode = 0;
            }
            if (courierOn) return;
            courierOn = true;
            if (!courierClock.IsRunning) courierClock.Start();
            CompositionTarget.Rendering += CourierFrame;
        }

        void CourierStop()
        {
            if (!courierOn) return;
            courierOn = false;
            CompositionTarget.Rendering -= CourierFrame;
        }

        static double Smooth(double v) { v = Math.Max(0, Math.Min(1, v)); return v * v * (3 - 2 * v); }

        // Доставка: полоса догоняет настоящий процент наполовину
        void CourierDeliver(double real)
        {
            if (courierDropped) return;
            courierDropped = true;
            double gap = real - courierEdge;
            courierEdge = gap > 2 ? courierEdge + gap * 0.55 : Math.Max(courierEdge, real);
            cBar.Glide(courierEdge / LaneW, 260);
        }

        int PickEpisode(double trip)
        {
            if (trip < 12) return 0;   // у самого конца полосы не до сценок
            int forced;   // для проверки: KAPSULA_COURIER=номер сценки
            if (int.TryParse(Environment.GetEnvironmentVariable("KAPSULA_COURIER") ?? "", out forced) && forced >= 0 && forced < EpisodeSegs.Length) return forced;
            int ep;
            double r = courierRnd.NextDouble();
            // обычный рейс — только в трети случаев, остальное — сценки
            ep = r < 0.3 ? 0 : r < 0.42 ? 1 : r < 0.54 ? 2 : r < 0.65 ? 3 : r < 0.76 ? 4 : r < 0.88 ? 5 : 6;
            if (ep != 0 && ep == courierLastEpisode) ep = 0;   // одна и та же сценка дважды подряд — скучно
            if (ep != 0) courierLastEpisode = ep;
            return ep;
        }

        void CourierFrame(object sender, EventArgs e)
        {
            if (dlLane == null || dlLane.Visibility != Visibility.Visible) { CourierStop(); courierApp = null; return; }
            if (state != 0) return;
            double pw = 11 * CourierPx, ph = 9 * CourierPx;
            double real = Math.Max(0, Math.Min(1, steamDlPct / 100.0)) * LaneW;
            if (courierEdge < 0) { courierEdge = real; cBar.Set(courierEdge / LaneW); }   // загрузка уже шла — начинаем с её места
            double now = courierClock.Elapsed.TotalMilliseconds;
            double t = (now - courierCycleAt) / 1000.0;
            foreach (Ellipse d in dust) d.Visibility = Visibility.Collapsed;
            foreach (Ellipse s in stars) s.Visibility = Visibility.Collapsed;
            courierRot.Angle = 0; dropSpin.Angle = 0; dropBox.Opacity = 1;
            double eyeH = 2;

            if (steamDlDone)
            {
                // всё скачано: полоса до конца, зверёк прыгает у финиша
                if (courierEdge < LaneW) { courierEdge = LaneW; cBar.Glide(1, 380); }
                courierBox.Visibility = Visibility.Collapsed; groundBox.Visibility = Visibility.Collapsed; dropBox.Visibility = Visibility.Collapsed;
                ApplyCourier(LaneW - pw, Math.Abs(Math.Sin(t * 6.5)) * 3.2, 1 - Math.Max(0, Math.Cos(t * 13)) * 0.06, 0, 2);
                return;
            }
            double baseNow = Math.Max(0, Math.Min(LaneW - pw, courierEdge - pw / 2));   // передний край скачанного
            if (steamDlPaused)
            {
                courierBox.Visibility = Visibility.Visible; groundBox.Visibility = Visibility.Collapsed; dropBox.Visibility = Visibility.Collapsed;
                ApplyCourier(baseNow, 0, 0.9 + Math.Sin(t * 2) * 0.015, 0, 0.6);   // пауза: сидит с коробкой и дремлет
                courierCycleAt = now;
                return;
            }

            // длина сценки
            string[] segs = EpisodeSegs[courierEpisode];
            double total = 0; foreach (string sg in segs) total += SegDur(sg);
            if (t >= total || courierTrip <= 0)
            {
                courierCycleAt = now; t = 0; courierDropped = false;
                courierBase = baseNow;
                courierTrip = Math.Max(0, LaneW - pw - baseNow);   // за коробкой — к правому краю, где «склад»
                courierEpisode = PickEpisode(courierTrip);
                segs = EpisodeSegs[courierEpisode];
            }
            double baseX = courierBase, trip = courierTrip, far = baseX + trip;
            double steps = Math.Max(3, Math.Round(trip / 9));   // шагов на путь — по длине пути
            double boxGroundX = far + pw / 2 - BoxW / 2 + 3.5;
            double headX = pw / 2 - BoxW / 2;   // коробка на голове относительно зверька
            double edgeX = courierEdge - BoxW / 2 + 2;

            // текущий отрезок и доля пройденного в нём
            string seg = segs[segs.Length - 1]; double p = 1, acc = 0;
            for (int i = 0; i < segs.Length; i++)
            {
                double d = SegDur(segs[i]);
                if (t < acc + d) { seg = segs[i]; p = (t - acc) / d; break; }
                acc += d;
            }

            double x = baseX, hop = 0, squash = 1, eyeDir = 0;
            courierBox.Visibility = Visibility.Collapsed; groundBox.Visibility = Visibility.Collapsed; dropBox.Visibility = Visibility.Collapsed;
            switch (seg)
            {
                case "out":   // налегке за коробкой
                    x = baseX + trip * Smooth(p); hop = Math.Abs(Math.Sin(p * Math.PI * steps)) * 1.4; eyeDir = 1;
                    if (courierEpisode != 3) { groundBox.Visibility = Visibility.Visible; Canvas.SetLeft(groundBox, boxGroundX); Canvas.SetTop(groundBox, CourierFloor - BoxH); }
                    break;
                case "pick":  // присел и поднял коробку на голову
                {
                    x = far; squash = 1 - Math.Sin(p * Math.PI) * 0.16; eyeDir = 1;
                    double lift = Smooth(p), hx = x + headX, hy = CourierFloor - ph * squash - BoxH + 0.4;
                    groundBox.Visibility = Visibility.Visible;
                    Canvas.SetLeft(groundBox, boxGroundX + (hx - boxGroundX) * lift);
                    Canvas.SetTop(groundBox, (CourierFloor - BoxH) + (hy - (CourierFloor - BoxH)) * lift);
                    break;
                }
                case "back":  // с коробкой к краю — шаги тяжелее
                    x = baseX + trip * (1 - Smooth(p)); hop = Math.Abs(Math.Sin(p * Math.PI * steps)) * 0.9; squash = 1 - Math.Abs(Math.Sin(p * Math.PI * steps)) * 0.04; eyeDir = -1;
                    courierBox.Visibility = Visibility.Visible;
                    break;
                case "drop":  // кладёт коробку на край — она «вливается» в полосу
                {
                    x = baseX; eyeDir = -1;
                    double fx = baseX + headX, fy = CourierFloor - ph - BoxH + 0.4, q = Smooth(Math.Min(1, p * 1.6));
                    if (p < 0.7) { dropBox.Visibility = Visibility.Visible; Canvas.SetLeft(dropBox, fx + (edgeX - fx) * q); Canvas.SetTop(dropBox, fy + (CourierFloor + 0.5 - fy) * q - Math.Sin(q * Math.PI) * 3); dropBox.Opacity = 1 - Math.Max(0, p - 0.45) * 3; }
                    if (p >= 0.55) CourierDeliver(real);
                    hop = p > 0.55 ? Math.Sin((p - 0.55) / 0.45 * Math.PI) * 2.2 : 0;
                    break;
                }
                case "backA": // несёт, на полпути…
                    x = baseX + trip * (1 - 0.5 * Smooth(p)); hop = Math.Abs(Math.Sin(p * Math.PI * Math.Max(1.5, steps / 2))) * 0.9; eyeDir = -1;
                    courierBox.Visibility = Visibility.Visible;
                    break;
                case "fall":  // …спотыкается и падает вперёд, коробка вылетает к краю
                {
                    x = baseX + trip * 0.5; courierRot.Angle = -82 * Smooth(p); eyeH = 2 - p * 1.4; eyeDir = -1;
                    FlyBox(baseX + trip * 0.5 + headX, CourierFloor - ph - BoxH, edgeX, CourierFloor + 0.5, Math.Min(1, p * 0.45), 10, -540);
                    break;
                }
                case "lie":   // лежит; коробка долетает и засчитывается
                {
                    x = baseX + trip * 0.5; courierRot.Angle = -82; eyeH = 0.5;
                    double q = 0.1 + p * 0.9;
                    if (q < 1) FlyBox(baseX + trip * 0.5 + headX, CourierFloor - ph - BoxH, edgeX, CourierFloor + 0.5, q * 0.99, 10, -540);
                    if (q >= 0.95) CourierDeliver(real);
                    break;
                }
                case "getup": // встаёт
                    x = courierEpisode == 3 ? far : baseX + trip * 0.5; courierRot.Angle = (courierEpisode == 3 ? 84 : -82) * (1 - Smooth(p)); hop = Math.Sin(p * Math.PI) * 1.5; eyeH = 0.5 + p * 1.5;
                    if (courierEpisode == 3) { groundBox.Visibility = Visibility.Visible; Canvas.SetLeft(groundBox, boxGroundX); Canvas.SetTop(groundBox, CourierFloor - BoxH); }
                    break;
                case "dust":  // отряхивается: дрожит, вокруг ног пылинки
                {
                    x = (courierEpisode == 3 ? far : baseX + trip * 0.5) + Math.Sin(p * Math.PI * 8) * 0.8 * (1 - p);
                    for (int i = 0; i < dust.Length; i++)
                    {
                        double a = i * Math.PI / 2 + p * 2, r = 2 + p * 7;
                        dust[i].Visibility = Visibility.Visible; dust[i].Opacity = 1 - p;
                        Canvas.SetLeft(dust[i], x + pw / 2 + Math.Cos(a) * r - 1.2); Canvas.SetTop(dust[i], CourierFloor - 3 - Math.Abs(Math.Sin(a)) * r * 0.5);
                    }
                    if (courierEpisode == 3) { groundBox.Visibility = Visibility.Visible; Canvas.SetLeft(groundBox, boxGroundX); Canvas.SetTop(groundBox, CourierFloor - BoxH); }
                    break;
                }
                case "backB": // дальше налегке, коробка уже на месте
                    x = baseX + trip * 0.5 * (1 - Smooth(p)); hop = Math.Abs(Math.Sin(p * Math.PI * Math.Max(2, steps / 2))) * 1.2; eyeDir = -1;
                    break;
                case "windup":   // бросок: присел с коробкой
                    x = far; squash = 1 - Smooth(p) * 0.18; eyeDir = -1;
                    courierBox.Visibility = Visibility.Visible;
                    break;
                case "throw":    // запуск дугой — как в баскетболе
                {
                    x = far; eyeDir = -1;
                    hop = p < 0.45 ? Math.Sin(p / 0.45 * Math.PI) * 3.5 : 0; squash = p < 0.12 ? 0.82 + p * 1.5 : 1;
                    if (p < 1) FlyBox(far + headX, CourierFloor - ph - BoxH - hop, edgeX, CourierFloor + 0.5, p, 15, -360);
                    if (p >= 0.97) CourierDeliver(real);
                    break;
                }
                case "cheer":    // попал!
                    x = far; hop = Math.Abs(Math.Sin(p * Math.PI * 2)) * 2.6; eyeH = 0.8; eyeDir = -1;
                    break;
                case "home":     // налегке к краю
                    x = baseX + trip * (1 - Smooth(p)); hop = Math.Abs(Math.Sin(p * Math.PI * steps)) * 1.3; eyeDir = -1;
                    break;
                case "bonk":     // коробка падает сверху на голову
                {
                    x = far; eyeDir = 1;
                    double fallP = Math.Min(1, p / 0.55);
                    double topY = -BoxH - 4, headY = CourierFloor - ph - BoxH + 0.4;
                    if (p < 0.55) { dropBox.Visibility = Visibility.Visible; Canvas.SetLeft(dropBox, far + headX); Canvas.SetTop(dropBox, topY + (headY - topY) * fallP * fallP); }
                    else
                    {
                        // удар: сплющился, коробка отскочила на землю рядом
                        double q = (p - 0.55) / 0.45;
                        squash = 0.72 + q * 0.2; eyeH = 0.4;
                        dropBox.Visibility = Visibility.Visible;
                        Canvas.SetLeft(dropBox, far + headX + (boxGroundX - far - headX) * Smooth(q));
                        Canvas.SetTop(dropBox, headY + ((CourierFloor - BoxH) - headY) * Smooth(q) - Math.Sin(q * Math.PI) * 4);
                        dropSpin.Angle = q * 90;
                    }
                    break;
                }
                case "faint":    // в обмороке, над ним кружат звёздочки
                {
                    x = far; courierRot.Angle = 84 * Smooth(Math.Min(1, p * 4)); eyeH = 0.35;
                    groundBox.Visibility = Visibility.Visible; Canvas.SetLeft(groundBox, boxGroundX); Canvas.SetTop(groundBox, CourierFloor - BoxH);
                    double cx = x + pw / 2 + 5, cy = CourierFloor - 8;
                    for (int i = 0; i < stars.Length; i++)
                    {
                        double a = p * Math.PI * 4 + i * Math.PI * 2 / stars.Length;
                        stars[i].Visibility = p > 0.2 ? Visibility.Visible : Visibility.Collapsed;
                        Canvas.SetLeft(stars[i], cx + Math.Cos(a) * 5 - 1.1); Canvas.SetTop(stars[i], cy + Math.Sin(a) * 1.8 - 1.1);
                    }
                    break;
                }
                case "kickwind": // разворот и замах ногой
                    x = far - 2 * Smooth(p); squash = 1 - Math.Sin(p * Math.PI) * 0.1; eyeDir = -1;
                    groundBox.Visibility = Visibility.Visible; Canvas.SetLeft(groundBox, boxGroundX); Canvas.SetTop(groundBox, CourierFloor - BoxH);
                    courierRot.Angle = -12 * Math.Sin(p * Math.PI);
                    break;
                case "kick":     // пнул: коробка катится к краю с подскоками и кувырками
                {
                    x = far + 1.5 * Math.Sin(Math.Min(1, p * 4) * Math.PI); hop = p < 0.2 ? Math.Sin(p / 0.2 * Math.PI) * 1.5 : 0; eyeDir = -1;
                    double q = Smooth(p);
                    dropBox.Visibility = Visibility.Visible;
                    Canvas.SetLeft(dropBox, boxGroundX + (edgeX - boxGroundX) * q);
                    Canvas.SetTop(dropBox, CourierFloor - BoxH - Math.Abs(Math.Sin(p * Math.PI * 3)) * 5 * (1 - p));
                    dropSpin.Angle = -p * 540;
                    if (p >= 0.97) CourierDeliver(real);
                    break;
                }
                case "flip":     // на радостях — сальто назад
                    x = baseX; hop = Math.Sin(p * Math.PI) * 7; courierRot.Angle = 360 * Smooth(p); eyeH = 1.2;
                    break;
                case "sniff":    // из коробки пыль — сейчас чихнёт…
                    x = far; eyeH = 2 - Smooth(p) * 1.5; squash = 1 + Smooth(p) * 0.08; eyeDir = 1;
                    courierBox.Visibility = Visibility.Visible;
                    break;
                case "sneeze":   // апчхи! подпрыгнул, вылетела пыль
                {
                    x = far - Math.Sin(p * Math.PI) * 1.5; hop = Math.Sin(p * Math.PI) * 3; squash = p < 0.15 ? 0.86 : 1; eyeH = 0.5; eyeDir = 1;
                    courierBox.Visibility = Visibility.Visible;
                    for (int i = 0; i < 3; i++)
                    {
                        dust[i].Visibility = Visibility.Visible; dust[i].Opacity = 1 - p;
                        Canvas.SetLeft(dust[i], x + pw + 1 + p * (6 + i * 3)); Canvas.SetTop(dust[i], CourierFloor - ph * 0.55 + (i - 1) * p * 3 - hop);
                    }
                    break;
                }
                default:         // передышка: пара шагов к новому краю полосы, моргает
                {
                    x = baseX + (baseNow - baseX) * Smooth(p);
                    hop = Math.Abs(baseNow - baseX) > 0.5 ? Math.Abs(Math.Sin(p * Math.PI * 2)) * 0.9 : 0;
                    eyeDir = baseNow > baseX + 0.5 ? 1 : 0;
                    eyeH = p > 0.4 && p < 0.7 ? 0.5 : 2;
                    break;
                }
            }
            ApplyCourier(x, hop, squash, eyeDir, eyeH);
        }

        // Коробка летит дугой из (x0,y0) в (x1,y1); arc — высота дуги, spin — сколько градусов успевает повернуться
        void FlyBox(double x0, double y0, double x1, double y1, double p, double arc, double spin)
        {
            p = Math.Max(0, Math.Min(1, p));
            dropBox.Visibility = Visibility.Visible;
            Canvas.SetLeft(dropBox, x0 + (x1 - x0) * p);
            Canvas.SetTop(dropBox, y0 + (y1 - y0) * p - Math.Sin(p * Math.PI) * arc);
            dropSpin.Angle = spin * p;
            dropBox.Opacity = p > 0.9 ? 1 - (p - 0.9) * 8 : 1;
        }

        void ApplyCourier(double x, double hop, double squash, double eyeDir, double eyeH)
        {
            // повёрнутый (упал, сальто) — опираем на полосу самой нижней точкой, чтобы не проваливался под неё
            double rad = courierRot.Angle * Math.PI / 180, cw = 11 * CourierPx, chh = 9 * CourierPx, low = 0;
            foreach (double[] c in new double[][] { new[] { -cw / 2, 0.0 }, new[] { cw / 2, 0.0 }, new[] { -cw / 2, -chh }, new[] { cw / 2, -chh } })
                low = Math.Max(low, c[0] * Math.Sin(rad) + c[1] * Math.Cos(rad));
            courierPos.X = x; courierPos.Y = -hop - low;
            courierSquash.ScaleY = squash; courierSquash.ScaleX = 1 + (1 - squash) * 0.5;
            // глаза смотрят туда, куда он идёт; закрываются и «сплющиваются» по настроению
            for (int i = 0; i < 2; i++)
            {
                Canvas.SetLeft(courierEyes[i], ((i == 0 ? 2 : 8) + eyeDir * 0.7) * CourierPx);
                courierEyes[i].Height = Math.Max(0.3, eyeH) * CourierPx;
                Canvas.SetTop(courierEyes[i], (4 + (2 - Math.Max(0.3, eyeH)) * 0.5) * CourierPx);
            }
        }
        public void SteamDownload(string appid, string name, double percent, double rate, bool paused, byte[] icon)
        {
            if (appid == "" || appid == "0")
            {
                // Загрузка кончилась: полоса доезжает до конца, секунду-полторы висит «готово», и только потом капсула возвращается к часам.
                if (steamDlApp != null && !steamDlDone)
                {
                    steamDlDone = true;
                    steamDlAt = Environment.TickCount;
                    if (!toastOn) RenderCompact();
                    var done = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1900) };
                    done.Tick += delegate
                    {
                        done.Stop();
                        if (!steamDlDone) return;   // за это время началась следующая загрузка
                        steamDlDone = false; steamDlApp = null;
                        cBar.SetColor(Fg);
                        RenderCompact(); SetTargets();
                    };
                    done.Start();
                }
                return;
            }
            if (steamDlDone) { steamDlDone = false; cBar.SetColor(Fg); }
            bool started = steamDlApp != appid;
            steamDlApp = appid; steamDlName = name; steamDlPct = percent; steamDlRate = rate; steamDlPaused = paused;
            steamDlAt = Environment.TickCount;
            if (started)
            {
                ImageSource img = ImageFrom(icon);
                cDlIcon.Background = img != null ? (Brush)new ImageBrush(img) { Stretch = Stretch.UniformToFill } : Glass.Fill;
                if (state == 0 && !hiddenFs) Toast("", name != "" ? "Скачивается: " + name : "Steam скачивает игру", null, -1, accent);
            }
            if (!toastOn) RenderCompact();
            if (started) SetTargets();   // после RenderCompact: там измеряется ширина названия
        }

        // Приглашение в игру: «Принять» открывает ссылку входа из самого приглашения, крестик отклоняет его в Steam.
        public void SteamInvite(string title, string text, byte[] icon, string url, string steamid)
        {
            if (TestDemoCard == null && Quiet("Steam", title, text)) return;
            Action accept = delegate { try { System.Diagnostics.Process.Start(url); } catch { } };
            Action decline = delegate
            {
                if (System.Text.RegularExpressions.Regex.IsMatch(steamid ?? "", "^\\d{5,20}$"))
                    SteamBridge.Send("{\"cmd\":\"dismissInvite\",\"steamid\":\"" + steamid + "\"}");
            };
            // Вместо длинного «такой-то приглашает вас в игру такую-то» — коротко: имя в заголовке, игра в подписи.
            var m = System.Text.RegularExpressions.Regex.Match(url ?? "", "^steam://(?:joinlobby|rungame)/(\\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (m.Success)
            {
                SteamGame g = steamGames.Find(delegate(SteamGame x) { return x.Id == m.Groups[1].Value; });
                text = g != null ? "Зовёт в " + g.Name : "Зовёт в игру";
            }
            ShowCardChoice(ImageFrom(icon), "", title, text, "Принять", accept, decline);
        }

        string SteamName(int id)
        {
            SteamGame g = steamGames.Find(delegate(SteamGame x) { return x.Id == id.ToString(); });
            return g != null ? g.Name : "Игра Steam";
        }

        // Раз в 2 секунды: что запущено. Раз в 15 секунд: список игр и загрузки (чтение файлов — в фоне).
        void PollSteam()
        {
            if (!Steam.Enabled) return;
            int run = Steam.RunningAppId();
            if (run != steamRunId)
            {
                if (steamRunId != 0 && run == 0)
                {
                    TimeSpan played = DateTime.Now - steamRunAt;
                    if (played.TotalMinutes >= 1) Toast("", SteamName(steamRunId), LeftText((int)played.TotalMinutes), -1, accent);   // сколько играли — справа, целиком: длинное название его не выталкивает; «2 ч» без «0 мин», «1 ч 05 мин» — как у батареи
                }
                else if (run != 0 && !steamFirst) Toast("", SteamName(run), null, -1, accent);
                if (run != 0) steamRunAt = DateTime.Now;
                steamRunId = run;
            }
            // по времени, а не по номеру тика: PollSteam зовётся только на нечётных тиках, и «tick % 30 == 0» не наступало
            if ((steamFirst || unchecked(Environment.TickCount - steamScanAt) > 15000) && !steamScanning)
            {
                steamScanAt = Environment.TickCount;
                steamScanning = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<SteamGame> fresh = null;
                    try { fresh = Steam.Scan(); } catch (Exception ex) { Store.LogError("Steam", ex); }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        steamScanning = false;
                        if (fresh == null) return;
                        if (!steamFirst)
                            foreach (SteamGame g in fresh)
                            {
                                // Была в загрузке, стала готова — сообщаем карточкой
                                SteamGame old = steamGames.Find(delegate(SteamGame x) { return x.Id == g.Id; });
                                // только из прежнего списка: игра, которой там не было (подключили диск с библиотекой, файл разок не прочитался), — не загрузка
                                if (g.Ready && old != null && !old.Ready && g.Id != steamRunId.ToString())
                                {
                                    string id = g.Id;
                                    // С плагином Millennium Steam сам присылает «Загрузка завершена» — вторая карточка не нужна
                                    if (SteamBridge.Clients == 0 && !Quiet("Steam", "Steam: игра готова", g.Name))
                                        ShowCardEx(null, "", "Steam: игра готова", g.Name, delegate { Steam.Launch(id); }, "Играть", delegate { Steam.Launch(id); }, false);
                                }
                            }
                        steamGames = fresh;
                        steamFirst = false;
                    }));
                });
            }
        }

        // -------------------------------------------- положение, автоскрытие
        void PlaceWindow()
        {
            WF.Screen scr = IslandScreen();   // выбранный монитор, а в режиме «Где активное окно» — тот, куда остров перешёл (Follow.cs)
            onPrimary = scr.Primary;   // верхняя полоса dock.txt — только на главном мониторе (UpdateBar)
            if (detached) { PlaceDetached(false); return; }   // отцеплен — стоит там, где его оставили
            if (GifRec) { Left = -32000; Top = -32000; return; }   // запись сцены (Scenes.cs): окно за краем экрана
            // у верхнего края самого монитора (Bounds), а не рабочей области: под полосой dock.txt рабочая область начинается ниже на высоту полосы
            Left = scr.Bounds.X / dpi + (scr.Bounds.Width / dpi - Width) / 2;
            Top = scr.Bounds.Y / dpi + TestDY;
        }
        public double TestDY;   // ключ --y: проверочная копия ниже края экрана, чтобы не заслонять основную

        // KAPSULA_TEST_MONITORS — для снимков настроек на компьютере с одним монитором: строка «Монитор» видна
        public int MonitorCount { get { int n; return Store.Test && int.TryParse(Environment.GetEnvironmentVariable("KAPSULA_TEST_MONITORS"), out n) && n > 0 ? n : WF.Screen.AllScreens.Length; } }

        public void SetMonitor(int idx)
        {
            // «Где активное окно» начинается с того монитора, где остров стоит сейчас: переходит, только когда вы перейдёте
            if (idx == FollowActive && MonitorIndex != FollowActive) { followScreen = IslandScreen().DeviceName; followTo = followScreen; }
            MonitorIndex = idx;
            Store.Set("monitor", MonitorValue(idx));
            PlaceWindow();
            UpdateBar();
        }

        public void SetLyricOffset(double v)
        {
            LyricOffset = v;
            Store.Set("lyricOffset", v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            HubShareLyrics();   // сдвиг уже учтён во времени строк kapsula.lyrics — уходят заново
        }

        void OnSourceInitialized(object sender, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
            SetNoActivate(true);
            HwndSource.FromHwnd(hwnd).AddHook(WndProc);
            if (!Demo) Native.AddClipboardFormatListener(hwnd);   // в демо буфер обмена не читается
            LibLoadCache();   // список программ для библиотеки — здесь, когда ключи запуска (--demo) уже прочитаны
            // Остров не попадает на скриншоты, записи и трансляции.
            ApplyCapture();
            PlaceWindow();
            ShelfSendInit();   // «Отправить → Полка kapsula.txt»: второй запуск находит остров по метке (ShelfSend.cs)
            if (!GifRec) InitHotkeys();   // запись сцены не занимает сочетания клавиш
            if (ShowNotifications) StartNotifications();
            if (TestChat)
            {
                // Проверочный режим: образец переписки без обращения к сети.
                AddBubble(true, "Сколько будет 15% от 2400?");
                AddBubble(false, "360.\n\nСчитается так: 2400 × 0,15 = 360. Если нужно отнять эти проценты от суммы, останется 2040.");
                AddBubble(true, "А как это быстро прикинуть в уме?");
                AddBubble(false, "Возьмите 10% — это 240, затем половину от них — 120. В сумме 360.");
                if (TestChatLong)
                {
                    AddBubble(true, "А если процент неудобный, например 17%?");
                    AddBubble(false, "Разбейте его на удобные части: 17% = 10% + 5% + 2%.\n\n10% от 2400 — это 240.\n5% — половина от этого, 120.\n2% — пятая часть от 10%, то есть 48.\n\nСкладываем: 240 + 120 + 48 = 408.\n\nТот же приём работает с любым числом: сначала найдите 10% и 1%, а остальное соберите из них сложением.");
                }
            }
            if (TestSettings) OpenSettings();
            if (TestNote)
            {
                // Проверочный режим: образец оформления, в файл заметки не пишется.
                noteLoading = true;
                var d = noteRich.Document;
                d.Blocks.Clear();
                var p1 = new System.Windows.Documents.Paragraph();
                p1.Inlines.Add(new System.Windows.Documents.Run("Выпуск в пятницу") { FontWeight = FontWeights.Bold });
                d.Blocks.Add(p1);
                var p2 = new System.Windows.Documents.Paragraph();
                p2.Inlines.Add(new System.Windows.Documents.Run("Обычный, "));
                p2.Inlines.Add(new System.Windows.Documents.Run("курсив") { FontStyle = FontStyles.Italic });
                p2.Inlines.Add(new System.Windows.Documents.Run(", "));
                p2.Inlines.Add(new System.Windows.Documents.Run("зачёркнутый") { TextDecorations = TextDecorations.Strikethrough });
                p2.Inlines.Add(new System.Windows.Documents.Run(", "));
                p2.Inlines.Add(new System.Windows.Documents.Run("выделенный") { Background = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xD6, 0x0A)) });
                d.Blocks.Add(p2);
                var list = new System.Windows.Documents.List { MarkerStyle = TextMarkerStyle.Disc };
                list.ListItems.Add(new System.Windows.Documents.ListItem(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run("Пункт списка"))));
                list.ListItems.Add(new System.Windows.Documents.ListItem(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run("Ещё пункт"))));
                d.Blocks.Add(list);
                d.Blocks.Add(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run("☐ Проверить обновление")));
                d.Blocks.Add(new System.Windows.Documents.Paragraph(new System.Windows.Documents.Run("☑ Написать заметку")));
            }
            if (TestRec)
            {
                // Проверочный режим: запись на несколько секунд без нажатий клавиш.
                var t1 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
                t1.Tick += delegate
                {
                    t1.Stop();
                    ToggleRecord(false);
                    var t2 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(6500) };
                    t2.Tick += delegate { t2.Stop(); ToggleRecord(false); };
                    t2.Start();
                };
                t1.Start();
            }
            if (TestCmd != null || TestCard)
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
                t.Tick += delegate
                {
                    t.Stop();
                    bool newCard = TestDemoCard == "rain" || TestDemoCard == "mixer" || TestDemoCard == "chrono" || TestDemoCard == "chronopill";
                    if (TestDemoCard == "message") SteamNotify("Марк", "го вечером в кооп?", DemoAvatar("М", Color.FromRgb(0x4F, 0x8D, 0xF7), Tokens.Palette.Purple), delegate { }, "0");
                    else if (TestDemoCard == "invite") SteamInvite("Лена", "Зовёт в игру", DemoAvatar("Л", Color.FromRgb(0xF2, 0x8B, 0x52), Color.FromRgb(0xE8, 0x4A, 0x7A)), "", "");
                    else if (TestDemoCard == "discord") DiscordNotify("Саша", "скинул скрин, глянь", DemoAvatar("С", Color.FromRgb(0x34, 0xC7, 0x8A), Color.FromRgb(0x2A, 0x8F, 0xD8)));
                    else if (TestDemoCard == "achievement") { steamCupNext = true; SteamNotify("Первые шаги", "Достижение · Пиксельный поход", DemoAvatar("★", Color.FromRgb(0xF7, 0xC9, 0x48), Color.FromRgb(0xE0, 0x8A, 0x1E)), delegate { }, null); }
                    else if (TestCard && !newCard) ShowCard(null,"", "Отчёт за квартал.pdf", "Загружено · 2,4 МБ", null);   // как настоящая карточка загрузки: имя файла — заголовком
                    else if (!newCard) { ToggleCommand(); cmdBox.Text = TestCmd; }
                    // новые части на снимках (--democard): «Скоро дождь», микшер, секундомер на вкладке и в капсуле
                    if (TestDemoCard == "rain") { ShowCardEx(RainArt(61, true), null, Weather.RainTitle(61), Weather.RainSub(70), null, null, null, false); HideCardButton(); cardUntil = Environment.TickCount + 60000; }
                    if (TestDemoCard == "mixer") { SetState(2); ShowPage(PHome); ShowMixer(true); }
                    if (TestDemoCard == "chrono" || TestDemoCard == "chronopill")
                    {
                        DateTime now = DateTime.UtcNow;
                        chrono.Start(now.AddSeconds(-95)); chrono.Lap(now.AddSeconds(-61)); chrono.Lap(now.AddSeconds(-17));
                        if (TestDemoCard == "chrono") { SetState(2); ShowPage(PNote); ChronoPick(); }
                        ChronoChanged();
                    }
                };
                t.Start();
            }
            if (TestLibrary != null)
            {
                // проверочный режим: библиотека открывается сама; --libraryrun ещё и «нажимает Enter» на первом пункте
                ClaudeAfter(2500, delegate
                {
                    OpenLibrary(TestLibrary);
                    if (TestLibRun) ClaudeAfter(1500, delegate { if (state == 5) LibKey(Key.Enter); });
                    if (TestLibMenu) ClaudeAfter(1200, delegate { if (state == 5 && libCells.Count > 0) LibMenu(0, libCells[0], false); });
                });
            }
            if (ForceOpen >= 0) { ShowPage(Math.Min(ForceOpen, pages.Length - 1)); SetExpanded(true); }
            else if (ForceOpen == -2) SetState(1);
            else if (ForceOpen == -3) SetTargets();
            if (TestRider != null) RiderTestScript();
            StartIntegrationHints();
            StartWelcome();
            StartNews();
            if (TestBuds >= 0) ClaudeAfter(2500, delegate { ShowBudsCard(new EarbudsState { Model = "AirPods Max", Single = TestBuds, At = Environment.TickCount }); });
            if (TestTimerDone) ClaudeAfter(1500, delegate { timerTotal = TimeSpan.FromMinutes(5); timerRinging = true; SetTargets(); TimerDoneCard(); });
            if (TestTray) ClaudeAfter(1500, delegate { tray.ContextMenuStrip.Show((int)(SystemParameters.PrimaryScreenWidth * dpi / 2) - 150, 110); });
            if (TestQuiet) { ClaudeAfter(2500, delegate { SetQuiet(20); }); ClaudeAfter(14000, delegate { SetQuiet(0); }); }
            if (TestDuckToggle)
            {
                var tg = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(4000) };
                tg.Tick += delegate { SetState(state == 2 ? 0 : 2); };
                tg.Start();
            }
            if (TestEditTab != null) ClaudeAfter(1500, delegate
            {
                OpenEditor(TestEditTab);
                if (Environment.GetEnvironmentVariable("KAPSULA_BOARDTEST") == "1")
                {
                    Board b = BoardFor(BoardPage(TestEditTab));
                    var log = new System.Text.StringBuilder();
                    if (TestEditTab == "system") { log.AppendLine("load->0,0 " + b.TestMove("load", 0, 0)); log.AppendLine("net->3,3 " + b.TestMove("net", 3, 3)); b.TestHide("vpn"); }
                    else { log.AppendLine("sky->8,0 " + b.TestMove("sky", 8, 0)); log.AppendLine("wind->10,4 " + b.TestMove("wind", 10, 4)); log.AppendLine("forecast->4,4 " + b.TestMove("forecast", 4, 4)); b.TestHide("uv"); }
                    try { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kapsula-boardtest.txt"), log.ToString()); } catch { }
                }
            });
            if (TestGamer) { ClaudeAfter(3000, ToggleGamerMode); ClaudeAfter(9000, ToggleGamerMode); }   // проверка игрового режима без нажатий
            if (TestSlide) { ClaudeAfter(3000, delegate { ShowPage(PText); }); ClaudeAfter(5200, delegate { ShowPage(PSystem); }); }   // проверочный режим: смена вкладки без нажатий
            if (Demo)
            {
                TestLyrics = true;   // не искать текст выдуманной песни в сети
                media = new MediaInfo { Has = true, Playing = true, Title = "Ночной маршрут", Artist = "Kapsula Demo", Cover = DemoCover(), Pos = 47, Dur = 204, PosAt = DateTime.UtcNow, CanSeek = true };
                RenderMedia();
                LoadLauncher();
                DemoSeed();   // буфер, погода — выдуманные
                if (Environment.GetEnvironmentVariable("KAPSULA_TRACKTEST") == "1")
                {
                    // проверка перехода: каждые 2,5 с другой трек (обложка — перевёрнутая, чтобы было видно её смену)
                    int n = 0;
                    byte[] a = DemoCover(), b = DemoCoverFlipped();
                    var sw2 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
                    sw2.Tick += delegate { n++; media = new MediaInfo { Has = true, Playing = true, Title = n % 2 == 1 ? "Утренний перегон" : "Ночной маршрут", Artist = n % 2 == 1 ? "Другой исполнитель" : "Kapsula Demo", Cover = n % 2 == 1 ? b : a, Pos = 0, Dur = 204, PosAt = DateTime.UtcNow, CanSeek = true }; RenderMedia();
                        // текст «находится» через 0,8 с, как из сети
                        int nn = n;
                        ClaudeAfter(300, delegate { if (n == nn) LyricsArrived(null); });
                        ClaudeAfter(1100, delegate { if (n != nn) return; var l = new List<LyricLine>(); for (int i = 0; i < 40; i++) l.Add(new LyricLine { T = i * 1.2 - 12, Text = (nn % 2 == 1 ? "Утро строка " : "Ночь строка ") + (i + 1) }); LyricsArrived(l); });
                    };
                    sw2.Start();
                }
                if (TestFs)
                {
                    var next = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(4000) };
                    next.Tick += delegate { next.Stop(); media.Title = "Утренний перегон"; media.Pos = 0; media.PosAt = DateTime.UtcNow; RenderMedia(); };
                    next.Start();
                }
                var once = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                once.Tick += delegate
                {
                    once.Stop();
                    var l = new List<LyricLine>();
                    double t0 = media.Now();
                    string[] demo = { "Город гаснет за стеклом", "Фонари плывут, как по воде", "Мы поедем дальше — до рассвета", "Пусть дорога знает, где наш дом", "Тише, мотор, не буди огни", "Ночь длинна, а мы ещё в пути" };
                    for (int i = 0; i < 60; i++) l.Add(new LyricLine { T = t0 - 3 + i * 2.6, Text = demo[i % demo.Length] });
                    SetLyrics(l);
                };
                once.Start();
            }
            else if (TestLyrics)
            {
                // Проверочный режим: подставные строки каждые 1,3 с от текущей позиции трека.
                var once = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
                once.Tick += delegate
                {
                    once.Stop();
                    var l = new List<LyricLine>();
                    double t0 = media.Now();
                    string[] demo = { "Первая строка для проверки", "Вторая строка подлиннее, чтобы она перенеслась на новую", "Третья", "Четвёртая строка ленты", "Пятая — снова с переносом на вторую строчку текста", "Шестая" };
                    for (int i = 0; i < 60; i++) l.Add(new LyricLine { T = t0 + 1 + i * 1.3, Text = demo[i % demo.Length] });
                    SetLyrics(l);
                };
                once.Start();
            }
            if (GifRec) ClaudeAfter(1500, RecStart);   // запись сцены — когда выдуманные трек и текст уже на месте (Scenes.cs)
        }

        void OnClosed(object sender, EventArgs e)
        {
            // Заметка сохраняется через 700 мс после правки (noteSave). При выходе («Выход», перезапуск после обновления,
            // закрытие снаружи, конец сеанса) таймер уже не сработает — последнюю правку сохраняем сейчас, пока ничего не
            // освобождено: документ заметки — обычный объект в памяти, окно для сохранения не нужно
            if (noteSave != null && noteSave.IsEnabled)
            {
                noteSave.Stop();
                try { SaveNote(); } catch { }
            }
            // Значок у часов уходит насовсем. Связь с хабом ещё жива: сигнал семьи (FamilyChanged → ApplyTray) не должен
            // трогать освобождённый NotifyIcon — у него падает UpdateIcon
            trayGone = true;
            var t = tray;
            tray = null;
            if (t != null) { try { t.Visible = false; } catch { } t.Dispose(); }
            CoreHub.Detach();
            watcher.Stop();
            StopBrightnessWatch();
            if (walker != null) try { walker.Close(); } catch { }
            if (hwnd != IntPtr.Zero)
            {
                ShelfSend.Unmark(hwnd);
                Native.RemoveClipboardFormatListener(hwnd);
                foreach (Hot h in Hots) Native.UnregisterHotKey(hwnd, h.Id);
                notifStop = true;
                if (Recorder.Active) Recorder.Stop(); // не оставляем ffmpeg писать после выхода
            }
        }

        void SetNoActivate(bool on)
        {
            if (hwnd == IntPtr.Zero) return;
            long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64() | Native.WS_EX_TOOLWINDOW;
            if (on) ex |= Native.WS_EX_NOACTIVATE; else ex &= ~Native.WS_EX_NOACTIVATE;
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Native.WM_CLIPBOARDUPDATE) OnClipboard();
            // пути из «Отправить → Полка kapsula.txt» (ShelfSend.cs): 1 — второй запуск видит, что остров их взял
            else if (msg == ShelfSend.WM_COPYDATA) { if (ShelfMessage(l)) { handled = true; return new IntPtr(1); } }
            else if (msg == Native.WM_HOTKEY)
            {
                int id = w.ToInt32();
                Hot hk = Hots.Find(delegate(Hot x) { return x.Id == id; });
                if (hk != null && hk.Run != null) hk.Run();
            }
            // WM_MOUSEHWHEEL — наклон колёсика или свайп двумя пальцами по тачпаду; сам WPF его не ловит (PlayerGestures.cs)
            else if (msg == 0x020E) { if (SwipeWheel((short)((w.ToInt64() >> 16) & 0xFFFF))) handled = true; }
            // Alt+F4, пока остров в фокусе (библиотека, строка, заметка), закрывает только открытое, а не kapsula.txt. Как Esc
            // (PreviewKeyDown): библиотека закрывается, строка сворачивается, из панели (правка заметки) уходит фокус — и она
            // сворачивается, как только курсор уйдёт с острова (UpdateHover); закреплённая панель остаётся
            else if (UserCloseMessage(msg, w))
            {
                handled = true;
                if (state == 5) CloseLibrary(true);
                else { if (state == 4) SetState(0); Keyboard.ClearFocus(); }
                SetNoActivate(true);
            }
            else if (ScreensMessage(msg, w)) ScreensChanged();
            else if (AnimationMessage(msg, w)) WindowsAnimationsChanged();
            else if (msg == Native.WM_SETTINGCHANGE && l != IntPtr.Zero && ThemeMessage(msg, Marshal.PtrToStringUni(l))) ThemeChanged();
            return IntPtr.Zero;
        }

        // «Закрыть» от самого пользователя: Alt+F4 приходит как WM_SYSCOMMAND с SC_CLOSE (младшие 4 бита — служебные), и
        // только потом Windows шлёт WM_CLOSE. Закрыть окно снаружи просят сразу WM_CLOSE — это выход (Closing)
        public static bool UserCloseMessage(int msg, IntPtr w)
        {
            return msg == 0x0112 && (w.ToInt64() & 0xFFF0) == 0xF060;
        }

        // В Windows включили или выключили «Эффекты анимации»: приходит WM_SETTINGCHANGE с SPI_SETCLIENTAREAANIMATION
        public static bool AnimationMessage(int msg, IntPtr w)
        {
            return msg == Native.WM_SETTINGCHANGE && w.ToInt64() == Native.SPI_SETCLIENTAREAANIMATION;
        }

        // Светлую или тёмную тему Windows переключили: Windows рассылает WM_SETTINGCHANGE со строкой «ImmersiveColorSet»
        public static bool ThemeMessage(int msg, string area)
        {
            return msg == Native.WM_SETTINGCHANGE && area == "ImmersiveColorSet";
        }

        // Такие сообщения тоже приходят пачкой (одно — от самой Kapsula, SetDarkTheme): тема сверяется, когда они стихнут.
        // Опрос раз в две секунды (OnTick) остаётся запасным
        DispatcherTimer themeTimer;
        void ThemeChanged()
        {
            if (themeTimer == null)
            {
                themeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                themeTimer.Tick += delegate { themeTimer.Stop(); WinThemeCheck(); GlassSysCheck(); };   // «Эффекты прозрачности» Windows приходят тем же сообщением
            }
            themeTimer.Stop();
            themeTimer.Start();
        }

        // «Тема как в Windows»: тема Windows сменилась — остров перекрашивается
        void WinThemeCheck()
        {
            if (!FollowWindows) return;
            bool dark = IsDarkTheme();
            if (dark != lastWinDark) { lastWinDark = dark; ApplyEffectiveTheme(); }
        }

        // Экраны поменялись: игра сменила разрешение и вернула его, ноутбук отключили от док-станции, второй монитор
        // выключили, сдвинули панель задач. Windows сообщает об этом WM_DISPLAYCHANGE и WM_SETTINGCHANGE с SPI_SETWORKAREA
        public static bool ScreensMessage(int msg, IntPtr w)
        {
            return msg == Native.WM_DISPLAYCHANGE || msg == Native.WM_SETTINGCHANGE && w.ToInt64() == Native.SPI_SETWORKAREA;
        }

        // Такие сообщения приходят пачкой — место острова считается заново, когда они стихнут (300 мс тишины), и не посреди
        // перетаскивания или перелёта отцепленного острова. Ключ «monitor» не меняется: монитора с этим номером нет —
        // остров на основном (PlaceWindow), вернётся монитор — вернётся и остров
        DispatcherTimer screensTimer;
        void ScreensChanged()
        {
            if (screensTimer == null)
            {
                screensTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                screensTimer.Tick += delegate
                {
                    if (dragging || glideOn) return;   // таймер идёт дальше — ещё раз через 300 мс
                    screensTimer.Stop();
                    PlaceWindow();
                    UpdateBar();
                    SetTargets();   // отцепленный остров: подъём и сдвиг под новую рабочую область
                };
            }
            screensTimer.Stop();
            screensTimer.Start();
        }

        void BuildTray()
        {
            tray = new WF.NotifyIcon();
            // Значок у часов — зверёк
            using (var bmp = PetView.Bitmap(32))
            {
                IntPtr hi = bmp.GetHicon();
                tray.Icon = (System.Drawing.Icon)System.Drawing.Icon.FromHandle(hi).Clone();
                Native.DestroyIcon(hi);
            }
            tray.Text = "kapsula.txt " + Updater.CurrentText;
            var menu = new WF.ContextMenuStrip();
            var auto = new WF.ToolStripMenuItem("Запускать вместе с Windows");
            menu.Opening += delegate { auto.Checked = Autostart.IsOn(); };
            auto.Click += delegate { Autostart.Set(!Autostart.IsOn()); };
            menu.Items.Add(auto);
            var lyr = new WF.ToolStripMenuItem("Тексты песен (lrclib.net)");
            lyr.Click += delegate { ToggleLyrics(); };
            menu.Opening += delegate { lyr.Checked = LyricsOn(); };
            menu.Items.Add(lyr);
            menu.Items.Add("Настройки…", null, delegate { OpenSettings(); });
            // та же строка, что в меню каждого приложения dev.txt: открыть лаунчер, а если его нет — скачать
            var coreItem = new WF.ToolStripMenuItem("Открыть core.txt");
            coreItem.Click += delegate { DevTxt.CoreApp.Go(CoreHub.Online, CoreHub.ShowCore); };
            menu.Opening += delegate { coreItem.Text = DevTxt.CoreApp.Label(CoreHub.Online); };
            menu.Items.Add(coreItem);
            menu.Items.Add("Папка со снимками", null, delegate { try { System.Diagnostics.Process.Start(ShotDir()); } catch { } });
            // новая версия уже скачана — пункт перезапускает Kapsula, и «Проверяю обновления…» тогда не к месту
            menu.Items.Add("Проверить обновления (сейчас " + Updater.CurrentText + ")", null, delegate { if (!Updater.Ready) Toast("", "Проверяю обновления…", null, -1, null); Updater.CheckNow(); });
            var quiet = new WF.ToolStripMenuItem("Не беспокоить 1 час");
            quiet.Click += delegate { SetQuiet(QuietNow ? 0 : 60); };
            menu.Items.Add(quiet);
            var awakeItem = new WF.ToolStripMenuItem("Не засыпать");
            awakeItem.Click += delegate { SetAwake(!awakeOn, TimeSpan.Zero, true); };
            menu.Items.Add(awakeItem);
            menu.Opening += delegate { awakeItem.Checked = awakeOn; };
            menu.Opening += delegate { quiet.Text = QuietNow ? "Выключить «Не беспокоить»" : "Не беспокоить 1 час"; };   // то же условие, что у щелчка
            var games = new WF.ToolStripMenuItem("Показывать остров в играх");
            games.Click += delegate
            {
                bool v = Store.Get("showInGames") != "1";
                Store.Set("showInGames", v ? "1" : "0");
                Toast("", v ? "В играх остров остаётся на месте" : "В играх остров прячется", null, -1, v ? (Brush)accent : Dim);
            };
            menu.Opening += delegate { games.Checked = Store.Get("showInGames") == "1"; };
            menu.Items.Add(games);
            menu.Items.Add("Сообщить об ошибке…", null, delegate { ReportBug(); });
            var stopClaude = new WF.ToolStripMenuItem("Остановить Claude Code");
            stopClaude.Click += delegate { ClaudeStop(null, null); };
            menu.Items.Add(stopClaude);
            menu.Opening += delegate { stopClaude.Visible = ClaudeBridge.Enabled && ClaudeBridge.Listening; stopClaude.Enabled = ClaudeBridge.Busy; };
            menu.Items.Add("Выход", null, delegate { Quit(); });
            // Порядок по смыслу: главное сверху, переключатели, служебное, выход
            {
                var all = new List<WF.ToolStripItem>();
                foreach (WF.ToolStripItem it in menu.Items) all.Add(it);
                Func<string, WF.ToolStripItem> find = delegate(string start) { foreach (WF.ToolStripItem it in all) if (it.Text != null && it.Text.StartsWith(start)) return it; return null; };
                WF.ToolStripItem upd = find("Проверить обновления");
                if (upd != null) upd.Text = "Проверить обновления";
                // подпись — по делу, как кнопка в настройках; подписан до Apply: меню меряет строки при открытии, уже по новой подписи
                menu.Opening += delegate { if (upd != null) upd.Text = Updater.Ready ? "Перезапустить и обновить" : "Проверить обновления"; };
                WF.ToolStripItem[] order =
                {
                    find("Настройки"), upd, coreItem, new WF.ToolStripSeparator(),
                    quiet, awakeItem, games, lyr, auto, new WF.ToolStripSeparator(),
                    find("Папка со снимками"), find("Сообщить об ошибке"), stopClaude, new WF.ToolStripSeparator(),
                    find("Выход")
                };
                menu.Items.Clear();
                foreach (WF.ToolStripItem it in order) if (it != null) menu.Items.Add(it);
                lyr.Text = "Тексты песен";
                games.Text = "Показывать остров в играх";   // как в окне настроек и в core.txt
                DarkMenuRenderer.Apply(menu);
            }
            tray.ContextMenuStrip = menu;
            // Значок появляется чуть позже, когда ясно, есть ли core.txt: он может взять значок на себя (TrayStart, CoreHub.cs)
            Dispatcher.BeginInvoke(new Action(TrayStart));
        }

        // «Тексты песен»: пункт своего меню у часов и тот же пункт в общем меню core.txt
        void ToggleLyrics()
        {
            Store.Set("lyrics", LyricsOn() ? "off" : "on");
            lyricsKey = null;
            SetLyrics(null);
            RenderMedia();
        }

        // ------------------------------------------------- физика и геометрия
        // Своя форма капсулы: шире на pillExtraW точек и выше (pillOwnH вместо 34) — настраивается в «Внешнем виде»
        double pillOwnH = CH, pillExtraW;
        public double PillExtraW { get { return pillExtraW; } }
        public double PillH { get { return pillOwnH; } }   // своя высота из настроек — та, что на ползунке
        // Высота капсулы в покое сейчас: под верхней полосой dock.txt — ровно её высота на экране (CoreHub.RestHeight), иначе своя
        double RestH { get { return CoreHub.RestHeight(barFit, pillOwnH, Scale); } }
        public void SetPillSize(double extraW, double h, bool save)
        {
            pillExtraW = Math.Max(0, Math.Min(240, extraW)); pillOwnH = Math.Max(CH, Math.Min(60, h));
            if (compactHost != null) compactHost.Height = RestH;
            if (save) { Store.Set("pillW", ((int)pillExtraW).ToString()); Store.Set("pillH", ((int)pillOwnH).ToString()); }
            if (state != 0) SetState(0); else SetTargets();
            RenderCompact();
        }

        double CompactWidth() { return Math.Min(BaseW - 24, CompactWidthBase() + pillExtraW); }   // шире окна капсула не бывает

        // Ширина капсулы без своей прибавки pillExtraW. Где подпись бывает длинной (надпись, встреча, звонок, строка песни),
        // капсула растёт под неё — это посчитала RenderCompact (compactW); здесь — наименьшая ширина состояния.
        double CompactWidthBase()
        {
            if (toastOn) return Math.Max(300, compactW);   // надпись — до 520
            if (timerRinging) return 230;
            if (Recorder.Active) return 270;
            if (steamDlApp != null) return Math.Max(360 + steamDlNameW, compactW);   // название слева не заходит под полосу по центру
            if (dlActive != null) return 340;
            bool w = weather != null && weather.Error == null;
            double sec = (ShowSeconds ? 24 : 0) + (claudeState != 0 && !PetIsCharacter() && !PetDancing() ? 36 : 0) +(unreadDiscord + unreadSteam > 0 ? 26 : 0);   // место под значок Claude Code и счётчик непрочитанного
            if (CallVisible()) return Math.Max(330, compactW);   // имя или канал — до 440
            bool count = CountOn;   // таймер или секундомер — отсчёт справа (RenderCompactCore)
            if (soonNow != null && !count) return Math.Max(330, compactW);   // «Созвон с командой … 12 мин» — до 460
            if (GameLoadLine() && !count) return Math.Max(190 + sec, compactW);   // строка нагрузки в игре: ширину посчитала RenderGameLoad
            if (media.Has && media.Playing) return Math.Max((PillTitle || count ? 350 : (w ? 310 : 270)) + sec, compactW);   // строка песни — до 440
            if (count) return 240 + sec;
            return (w ? 220 : 190) + sec;
        }

        void SetTargets()
        {
            sw.Target = StateW();
            sh.Target = StateH();
            sr.Target = state == 2 ? ER : (state == 1 ? MR : (state == 0 ? CR * RestH / CH : 8));
            for (int i = 0; i < so.Length; i++) so[i].Target = state == i ? 1 : 0;
            // В полноэкранной программе остров спрятан, но выглядывает на несколько секунд при смене трека (fsPeekUntil).
            bool fsHide = hiddenFs && unchecked(Environment.TickCount - fsPeekUntil) >= 0;
            bool hide = (fsHide || autoHidden) && state == 0;
            sy.Target = hide && !detached ? -(RestH + 44) : 0;   // с запасом на волну нижнего края
            sFade.Target = hide && detached ? 0 : 1;              // отцепленному некуда уезжать — он тает
            sBar.Target = barFit ? 1 : 0;                         // в полосе dock.txt ушей нет — и в покое, и раскрытым
            FloatTargets();                                       // отцепленный: приподняться, чтобы панель влезла
            HubShareIsland();                                     // ширина и раскрытие — для полосы dock.txt
            Wake();
        }

        double StateW()
        {
            switch (state) { case 1: return MiniW(); case 2: return EW; case 3: return CardW + cardExtra; case 4: return CmdW; case 5: return libW; default: return CompactWidth(); }
        }

        double StateH()
        {
            switch (state) { case 1: return MH; case 2: return ExpandedH(); case 3: return cardHeight; case 4: return CmdH(); case 5: return libH; default: return RestH; }   // высота карточки — по её тексту (FitCard, ShowBudsCard)
        }

        // Высота строки ввода со списком: строки бывают в две-четыре строки текста — меряем сам список.
        // 60 — поле ввода с отступом сверху, 10 — поле снизу; в высоте списка уже его отступ сверху (6) и промежутки (4).
        double CmdH()
        {
            if (cmdItems.Count == 0 || cmdList == null) return 66;
            cmdList.Measure(new Size(CmdW - 40, double.PositiveInfinity));
            return 70 + cmdList.DesiredSize.Height;
        }

        double[] specBands;
        bool spikes;   // край рисуется иглами, а не каплями
        int visMin = 30, visMax = 50;   // какие капли сейчас видны (остров бывает узким и широким)

        // Полосы спектра растягиваются на видимую часть края: самая левая капля — бас, самая правая — верха.
        double BandAt(int k)
        {
            double p = Clamp01((double)(k - visMin) / Math.Max(1, visMax - visMin)) * (specBands.Length - 1);
            int i = (int)p;
            if (i >= specBands.Length - 1) return specBands[specBands.Length - 1];
            return specBands[i] + (specBands[i + 1] - specBands[i]) * (p - i);
        }

        // Жидкий край: каждая «капля» тянется вниз в такт реальной громкости звука.
        // Жидкий край слушает только медиаплеер, а не весь звук системы
        bool SpectrumFromPlayer() { Spectrum.Player = media.Has ? PlayerKey() : ""; return Spectrum.Player.Length > 0; }

        bool StepLiquid(double dt)
        {
            bool playingNow = media.Has && media.Playing && !hiddenFs && !gameLite;
            // Звенит таймер — остров «ощетинивается»: край встаёт дыбом и дрожит, пока таймер не остановят.
            bool alarm = (timerRinging || TestMood == "alarm") && !hiddenFs;
            bool hiddenNow = (autoHidden || hiddenFs && unchecked(Environment.TickCount - fsPeekUntil) >= 0) && state == 0;
            bool on = (playingNow && LiquidOn || alarm) && !hiddenNow;   // спрятанный остров не плещет краем из-за верхней кромки
            if (alarm) spikes = true; else if (level < 0.05) spikes = false;
            // Край как эквалайзер: слева низкие частоты, справа высокие. Не вышло снять звук — пляшет от общей громкости.
            if (specBands == null) specBands = new double[24];
            // при записи сцены (Scenes.cs) звук выдуманный: настоящий звук компьютера не слушаем
            bool spec = on && !alarm && Store.Get("liquidSpectrum") != "0" && (GifRec ? GifScenes.Beat(liquidClock, specBands) : SpectrumFromPlayer() && Spectrum.Read(specBands));
            double peak = alarm ? 1 : (on ? (GifRec ? GifScenes.Level(liquidClock) : Audio.Peak()) : 0);
            gainMax = Math.Max(peak, gainMax - dt * 0.04);
            if (gainMax < 0.02) gainMax = 0.02;
            double lv = on ? Math.Min(1, peak / gainMax) : 0;
            lv = lv * lv;
            level += (lv - level) * (1 - Math.Exp(-dt * (lv > level ? 45 : 9)));
            double gt = playingNow ? 0.4 + 0.6 * level : 0, et = on ? Math.Min(1, 0.3 + level * 2) : 0;
            glowAmt += (gt - glowAmt) * (1 - Math.Exp(-dt * 8));
            edgeAmt += (et - edgeAmt) * (1 - Math.Exp(-dt * 10));
            liquidClock += dt;
            bool any = glowAmt > 0.004 || edgeAmt > 0.004;
            for (int k = 0; k < amp.Length; k++)
            {
                if (liquidClock >= nextRoll[k]) { noise[k] = rnd.NextDouble(); nextRoll[k] = liquidClock + (alarm ? 0.03 + rnd.NextDouble() * 0.05 : 0.07 + rnd.NextDouble() * 0.13); }
                double tgt = alarm ? (k % 2 == 0 ? 0.4 + 0.6 * noise[k] : 0.25 + 0.45 * noise[k])
                           : spec ? Math.Max(0.06 * level, BandAt(k))
                           : level * (0.15 + 0.85 * noise[k]);
                amp[k] += (tgt - amp[k]) * (1 - Math.Exp(-dt * (alarm ? 60 : spec ? (tgt > amp[k] ? 50 : 14) : (tgt > amp[k] ? 38 : 11))));
                if (amp[k] > 0.004) any = true;
            }
            return on || any;
        }

        static void Wave(StreamGeometryContext c, List<Point> tips, double bl, double br, double h, bool sharp)
        {
            Point prev = new Point(bl, h);
            for (int i = 0; i <= tips.Count; i++)
            {
                Point t = i < tips.Count ? tips[i] : new Point(br, h);
                if (sharp)
                {
                    // «Щетина»: прямые иглы с острыми кончиками вместо округлых капель.
                    if (i > 0 && i < tips.Count) c.LineTo(new Point((prev.X + t.X) / 2, h), true, true);
                    c.LineTo(t, true, true);
                    prev = t;
                    continue;
                }
                // Контрольная точка подобрана так, что дуга между каплями касается ровного края.
                c.QuadraticBezierTo(new Point((prev.X + t.X) / 2, h - ((prev.Y - h) + (t.Y - h)) / 2), t, true, false);
                prev = t;
            }
        }

        void Wake()
        {
            if (frameOn) return;
            frameOn = true;
            lastFrame = 0;
            CompositionTarget.Rendering += OnFrame;
        }

        // Как часто обновляется край, когда пляшет только он. Каждое обновление — перерисовка всего прозрачного окна
        // острова, поэтому на мониторе с высокой частотой (120, 144, 165 Гц) свёрнутой капсуле хватает около 40 раз
        // в секунду (замер 0.7: 3,6 % ядра вместо 5,4–8,3 % при 64). На обычном мониторе 60–90 Гц край, как и раньше,
        // меняется на каждом кадре: через кадр было бы уже заметно рывками. В раскрытой панели — до 64 раз в секунду.
        // KAPSULA_LIQUIDHZ — для замеров.
        static readonly double LiquidGap = 1.0 / 64.5, LiquidGapPill = 1.0 / LiquidHz();
        double frameDt;   // сколько в среднем длится кадр монитора: 0,0069 — 144 Гц, 0,0167 — 60 Гц

        double LiquidGapNow() { return state == 0 && frameDt > 0 && frameDt < 0.0105 ? LiquidGapPill : LiquidGap; }

        static double LiquidHz()
        {
            double hz;
            string v = Environment.GetEnvironmentVariable("KAPSULA_LIQUIDHZ");
            return v != null && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hz) && hz >= 10 && hz <= 240 ? hz : 40.5;
        }

        void OnFrame(object sender, EventArgs e)
        {
            long f0 = Prof.T();
            try { FrameStep(e); }
            finally { Prof.Add("кадр анимации (OnFrame)", f0); }
        }

        void FrameStep(EventArgs e)
        {
            double t = ((RenderingEventArgs)e).RenderingTime.TotalSeconds;
            if (libFrozen) { ApplyFrame(); CompositionTarget.Rendering -= OnFrame; frameOn = false; return; }   // --libraryhalf: перетекание стоит на середине
            if (t == lastFrame) return;
            if (lastFrame == 0) { liquidAt = t - 0.004; appliedAt = 0; }
            double dt = lastFrame == 0 ? 0.004 : Math.Min(0.05, t - lastFrame);
            if (lastFrame != 0 && t - lastFrame < 0.05) frameDt = frameDt == 0 ? t - lastFrame : frameDt * 0.95 + (t - lastFrame) * 0.05;
            lastFrame = t;
            bool springs = sw.Step(dt);
            springs |= sh.Step(dt);
            springs |= sr.Step(dt);
            springs |= sy.Step(dt);
            for (int i = 0; i < so.Length; i++) springs |= so[i].Step(dt);
            LibFrameCheck();             // переход в библиотеку или обратно закончился — снова обычные пружины
            springs |= FloatFrame(dt);   // отцепленный остров: уши, растворение, перелёт и подъём окна
            bool riderBusy = RiderBusy();   // зверёк-попутчик в прыжке или пружинит после посадки
            // Пока движется форма острова, рисуем каждый кадр монитора. Когда пляшет только жидкий край,
            // хватает около 60 обновлений в секунду, а в капсуле на мониторе с высокой частотой — около 40 (LiquidGapNow):
            // глаз разницы не видит, а нагрузка падает в разы.
            if (springs || riderBusy || heroOn || t - appliedAt >= LiquidGapNow())
            {
                liquidLive = StepLiquid(Math.Min(0.05, t - liquidAt));
                liquidAt = t;
                ApplyFrame();
                RiderPlace();
                HeroFrame();   // карточка улетает в историю уведомлений
                if (springs && duck != null && state == 2 && page == PChat) DuckTick();
                LibFrameShot();   // только KAPSULA_TEST_FRAMES: кадры перехода в папку
                appliedAt = t;
            }
            bool moving = springs || liquidLive || riderBusy || heroOn;
            bool edgeOnly = liquidLive && !springs && !riderBusy && !heroOn;
            if (!moving || edgeOnly && EdgeTimerOn && state == 0 && frameDt > 0 && frameDt < 0.0105)
            {
                CompositionTarget.Rendering -= OnFrame;
                frameOn = false;
                if (moving) EdgeTimerStart();   // пляшет только край капсулы — дальше по своему таймеру
            }
        }

        // Капсула на мониторе с высокой частотой, а движется только край (играет музыка): не просыпаться на каждый
        // кадр монитора (до 144 раз в секунду), а обновлять край по своему таймеру — около 32–40 раз в секунду.
        // Как только снова движется форма острова или его раскрыли, Wake() возвращает кадры монитора.
        // KAPSULA_EDGETIMER=0 — по-старому (для замеров).
        static readonly bool EdgeTimerOn = Environment.GetEnvironmentVariable("KAPSULA_EDGETIMER") != "0";
        DispatcherTimer edgeTimer;
        System.Diagnostics.Stopwatch edgeClock;
        double edgeAt;

        void EdgeTimerStart()
        {
            if (edgeTimer == null)
            {
                edgeTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(25) };
                edgeTimer.Tick += delegate { long f0 = Prof.T(); EdgeTick(); Prof.Add("край по своему таймеру", f0); };
                edgeClock = System.Diagnostics.Stopwatch.StartNew();
            }
            edgeAt = edgeClock.Elapsed.TotalSeconds;
            edgeTimer.Start();
        }

        void EdgeTick()
        {
            if (frameOn) { edgeTimer.Stop(); return; }                  // снова кадры монитора — они и ведут край
            if (state != 0) { edgeTimer.Stop(); Wake(); return; }       // раскрыли — плавно, по кадрам
            double t = edgeClock.Elapsed.TotalSeconds;
            liquidLive = StepLiquid(Math.Min(0.05, t - edgeAt));
            edgeAt = t;
            ApplyFrame();
            RiderPlace();
            if (!liquidLive) edgeTimer.Stop();                          // музыка кончилась, край улёгся
        }

        static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }

        // Часы для покадровых перелётов: прыжок зверька-попутчика (RiderPlace), карточка в историю (HeroFrame), окно
        // плавающего острова (FloatFrame). Environment.TickCount меняется шагами по 15,6 мс, и на мониторе 144–180 Гц
        // положение стояло бы на месте два кадра из трёх — перелёт шёл рывками. Здесь — доли миллисекунды.
        static readonly System.Diagnostics.Stopwatch flightClock = System.Diagnostics.Stopwatch.StartNew();
        public static double NowMs() { return flightClock.Elapsed.TotalMilliseconds; }

        // ---- «Матовое стекло». Windows умеет размывать фон только прямоугольником — из-под скруглённой панели торчали
        // бы углы. Поэтому Kapsula сама снимает то, что находится за панелью, сильно уменьшает снимок (это и даёт
        // размытие) и рисует его фоном острова по его же форме. Снимок никуда не сохраняется.
        public bool GlassOn;       // настройка «Матовое стекло»
        Path glassLayer;
        ImageBrush glassBrush;
        int glassShotAt, glassHideAt, glassGen;   // glassGen меняется, когда панель закрылась: опоздавший снимок не ставится
        bool glassFailed, glassHide, glassBusy;   // glassBusy — снимок уже снимается в фоне
        double glassShotH;                        // до какой высоты панели достаёт нынешний снимок фона
        const double GlassPad = 24;
        const int GlassEvery = 220;               // фон обновляется четыре-пять раз в секунду
        // нижний край пляшет под музыку до 16 вниз — GlassWave, с запасом; снимок (GlassTail) берётся ниже панели и на
        // волну, и на перелёт пружины (у раскрытой панели — до 12), чтобы не переснимать на каждом раскрытии
        const double GlassWave = 18, GlassTail = 34;
        // Растры снимка: живут, пока открыта панель, и переиспользуются, пока размер тот же. Пока glassBusy, их трогает
        // только фоновый поток, иначе — только поток интерфейса
        System.Drawing.Bitmap glassFull, glassMid, glassSmall;

        // Стекло прячет остров от снимков экрана, пока открыта панель. Если остров велено показывать на снимках,
        // стекло не включается: иначе запись экрана (например, оверлей NVIDIA) останавливалась бы на каждое открытие панели.
        // Как панели Windows 11, стекло уступает самой Windows: выключены «Эффекты прозрачности» или включена экономия
        // энергии — панель плотная и экран под ней не снимается. Ключ «glass» при этом не меняется: вернётся прозрачность — вернётся и стекло
        bool GlassActive { get { return GlassWorks(GlassOn, glassFailed, gameLite, ShowInCapture, Capturable, glassWinOk, glassSaver); } }
        public static bool GlassWorks(bool glassOn, bool failed, bool gameLite, bool showInCapture, bool capturable, bool winTransparency, bool energySaver)
        {
            return glassOn && !failed && !gameLite && (!showInCapture || capturable) && winTransparency && !energySaver;
        }

        bool glassWinOk = TransparencyOn(), glassSaver = Native.EnergySaver();

        // «Эффекты прозрачности» Windows (Параметры → Персонализация → Цвета). Нет значения — как в Windows: включены
        static bool TransparencyOn()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return TransparencyValue(k == null ? null : k.GetValue("EnableTransparency"));
            }
            catch { return true; }
        }

        public static bool TransparencyValue(object v) { return !(v is int) || (int)v != 0; }

        // Раз в две секунды и сразу после сообщения Windows о смене темы: прозрачность и экономию энергии переключили —
        // стекло пропадает или возвращается, не дожидаясь, пока панель откроют заново
        void GlassSysCheck()
        {
            bool ok = TransparencyOn(), saver = Native.EnergySaver();
            if (ok == glassWinOk && saver == glassSaver) return;
            glassWinOk = ok; glassSaver = saver;
            if (GlassOn) { ApplyEffectiveTheme(); Wake(); }
        }

        public void SetGlass(bool on)
        {
            GlassOn = on;
            glassFailed = false; glassShotAt = 0;   // переключили вручную — пробуем снова, даже если стекло раньше сломалось
            Store.Set("glass", on ? "1" : "0");
            ApplyEffectiveTheme();   // у подписей на стекле другой контраст
            Wake();
        }

        public string TestGlassDump;   // ключ --glassdump: складывать снимки фона в папку, чтобы проверить, что они живые
        int glassDumpN;

        // Снимок фона обновляется четыре-пять раз в секунду, пока панель открыта, а если панель вытянулась ниже снятого —
        // сразу. Вызывается и из отрисовки, и по обычному таймеру: когда панель открыта и неподвижна, отрисовка
        // останавливается, а фон должен жить дальше.
        void GlassTick()
        {
            if (!GlassOn || gameLite || glassFailed || !glassWinOk || glassSaver || !glassHide || glassLayer.Visibility != Visibility.Visible) return;
            int now = Environment.TickCount;
            // первый снимок — чуть позже, когда система уже убрала остров из снимков экрана
            bool ready = Capturable || unchecked(now - glassHideAt) > 70;
            if (ready && GlassDue(glassShotAt, now, GlassNeed(sh.X, sh.Target, BaseH - 20), glassShotH)) GlassShot();
        }

        // До какой высоты нужен фон: панель сейчас или та, к которой она растёт (перешли на высокую страницу, вырос чат), и
        // волна края. По цели, а не по нынешней высоте: иначе новый снимок начинался бы, только когда пружина уже вылезла
        // ниже снятого, и низ панели мигал бы без фона
        public static double GlassNeed(double h, double target, double max)
        {
            return Math.Min(max, Math.Max(h, target) + GlassWave);
        }

        // Пора ли снимать фон: снимка ещё не было, с прошлого прошло GlassEvery или панель (need) вытянулась ниже снятого
        // (have) — тогда не ждём, но и не чаще раза в 50 мс. shotAt впереди — пережидаем экран блокировки
        public static bool GlassDue(int shotAt, int now, double need, double have)
        {
            if (shotAt == 0) return true;
            int since = unchecked(now - shotAt);
            return since > GlassEvery || need > have + 0.5 && since > 50;
        }

        // Какую высоту снимать: панель сейчас или та высота, к которой она растёт, — с запасом, но не больше окна. Раньше
        // снималось всё окно с местом под длинный чат, даже когда панель вдвое ниже
        public static double GlassShotHeight(double h, double target, double max)
        {
            return Math.Min(max, Math.Max(h, target) + GlassTail);
        }

        void GlassShot()
        {
            // В проверочном режиме (--capturable) остров виден на снимках и попал бы сюда сам. Тогда фон
            // снимается один раз, в момент открытия, на всю высоту окна, и дальше не обновляется.
            bool selfVisible = Capturable;
            if (selfVisible && glassShotAt != 0) return;
            if (glassBusy) return;   // прошлый снимок ещё снимается
            glassShotAt = Environment.TickCount | 1;
            double bx = BaseW / 2 - EW / 2 - GlassPad, bw = EW + 2 * GlassPad;
            double bh = selfVisible ? BaseH - 20 : GlassShotHeight(sh.X, sh.Target, BaseH - 20);
            double k = Scale * dpi;
            int sx = (int)Math.Round((Left + bx * Scale) * dpi), sy0 = (int)Math.Round((Top + sy.X * Scale) * dpi);
            int sw0 = Math.Max(16, (int)Math.Round(bw * k)), sh0 = Math.Max(16, (int)Math.Round(bh * k));
            int gen = glassGen;
            string dump = TestGlassDump;
            var view = new Rect(bx, 0, bw, bh);
            glassBusy = true;
            // Снимок экрана и уменьшение — в фоновом потоке: интерфейс их не ждёт
            ThreadPool.QueueUserWorkItem(delegate
            {
                byte[] px = null;
                int w2 = 0, h2 = 0;
                Exception err = null;
                try { px = GlassGrab(sx, sy0, sw0, sh0, dump, out w2, out h2); }
                catch (Exception ex) { err = ex; }
                Dispatcher.BeginInvoke(new Action(delegate { GlassDone(gen, px, w2, h2, err, view); }));
            });
        }

        // Фоновый поток: снять экран за панелью и уменьшить. Точки маленького снимка — в формате Bgr32
        byte[] GlassGrab(int x, int y, int w, int h, string dump, out int w2, out int h2)
        {
            glassFull = GlassBitmap(glassFull, w, h);
            using (var gfx = System.Drawing.Graphics.FromImage(glassFull)) gfx.CopyFromScreen(x, y, 0, 0, glassFull.Size);
            byte[] px = GlassShrink(glassFull, ref glassMid, ref glassSmall);
            w2 = glassSmall.Width; h2 = glassSmall.Height;
            if (dump != null && glassDumpN < 60) { try { glassSmall.Save(System.IO.Path.Combine(dump, "g_" + (glassDumpN++).ToString("00") + ".png")); } catch { } }
            return px;
        }

        // Два уменьшения подряд: вшестеро и ещё раз, до 1/46, — получается мягкое ровное размытие: чем сильнее уменьшение,
        // тем сильнее размытие, при 1/46 мелкий узор и текст сливаются в ровные пятна. mid и small переиспользуются, пока
        // размер тот же. Возвращает точки маленького снимка (Bgr32, строка за строкой без пропусков)
        public static byte[] GlassShrink(System.Drawing.Bitmap full, ref System.Drawing.Bitmap mid, ref System.Drawing.Bitmap small)
        {
            int w = full.Width, h = full.Height;
            mid = GlassBitmap(mid, Math.Max(8, w / 6), Math.Max(8, h / 6));
            small = GlassBitmap(small, Math.Max(4, w / 46), Math.Max(4, h / 46));
            GlassDraw(full, mid);
            GlassDraw(mid, small);
            int w2 = small.Width, h2 = small.Height;
            var data = small.LockBits(new System.Drawing.Rectangle(0, 0, w2, h2), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                var px = new byte[w2 * 4 * h2];
                for (int r = 0; r < h2; r++) Marshal.Copy(data.Scan0 + r * data.Stride, px, r * w2 * 4, w2 * 4);
                return px;
            }
            finally { small.UnlockBits(data); }
        }

        static void GlassDraw(System.Drawing.Bitmap from, System.Drawing.Bitmap to)
        {
            using (var g = System.Drawing.Graphics.FromImage(to))
            {
                g.Clear(System.Drawing.Color.Black);   // растр переиспользуется: края уменьшения ложатся на чёрное, как на новом
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                g.DrawImage(from, 0, 0, to.Width, to.Height);
            }
        }

        static System.Drawing.Bitmap GlassBitmap(System.Drawing.Bitmap old, int w, int h)
        {
            if (old != null && old.Width == w && old.Height == h) return old;
            if (old != null) old.Dispose();
            return new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        }

        // Снимок готов — в интерфейсе
        void GlassDone(int gen, byte[] px, int w2, int h2, Exception err, Rect view)
        {
            glassBusy = false;
            // панель закрылась, пока снимали, — снимок опоздал
            if (gen != glassGen || glassLayer.Visibility != Visibility.Visible) { if (!glassHide) GlassFree(); return; }
            // Экран блокировки или окно UAC: снять экран нельзя, но это ненадолго — пропускаем кадр и пробуем через полторы секунды
            if (err is System.ComponentModel.Win32Exception) { glassShotAt = unchecked(Environment.TickCount + 1500) | 1; return; }
            if (err != null) { glassFailed = true; GlassFree(); Store.LogError("матовое стекло", err); return; }
            var src = BitmapSource.Create(w2, h2, 96, 96, PixelFormats.Bgr32, null, px, w2 * 4);
            src.Freeze();
            glassBrush.ImageSource = src;
            glassBrush.Viewport = view;
            glassShotH = view.Height;
        }

        // Растры снимка не держим, пока панель закрыта. Пока снимок снимается, они заняты — тогда освободит GlassDone
        void GlassFree()
        {
            if (glassBusy) return;
            if (glassFull != null) { glassFull.Dispose(); glassFull = null; }
            if (glassMid != null) { glassMid.Dispose(); glassMid = null; }
            if (glassSmall != null) { glassSmall.Dispose(); glassSmall = null; }
        }

        void ApplyFrame()
        {
            double w = Math.Max(60, sw.X), h = Math.Max(20, sh.X);
            double r = Math.Max(4, Math.Min(sr.X, h / 2));
            // Отцепленный остров: «уши», которыми он держится за верхний край, тают, а верхние углы скругляются
            double ea = Clamp01(se.X);
            // В верхней полосе dock.txt ушей нет совсем (e → 0): в покое остров — блок ровно её высоты, раскрытый выходит
            // из полосы прямыми боками от верхнего края, скруглены только нижние углы
            double ka = Clamp01(sBar.X);
            double cx = BaseW / 2, x0 = cx - w / 2, x1 = cx + w / 2, e = Ear * ea * (1 - ka), rt = r * (1 - ea);
            root.Opacity = Clamp01(sFade.X);
            root.IsHitTestVisible = sFade.X > 0.5;

            // Капли нижнего края: шаг фиксирован от центра, чтобы при растяжении они не прыгали.
            double bl = x0 + r, br = x1 - r, A = state == 0 ? 13 : 16;
            var tips = new List<Point>();
            int kmin = (int)Math.Ceiling((bl + 8 - cx) / Pitch), kmax = (int)Math.Floor((br - 8 - cx) / Pitch);
            if (kmax > kmin) { visMin = Math.Max(0, kmin + 40); visMax = Math.Min(80, kmax + 40); }
            for (int k = kmin; k <= kmax; k++)
            {
                int idx = k + 40;
                if (idx < 0 || idx > 80) continue;
                double x = cx + k * Pitch;
                double taper = Clamp01(Math.Min(x - bl, br - x) / 30);
                tips.Add(new Point(x, h + amp[idx] * A * taper));
            }

            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                bool round = rt > e;   // уши почти растаяли — дальше скругляются верхние углы
                if (round)
                {
                    c.BeginFigure(new Point(x0 + rt, 0), true, true);
                    c.ArcTo(new Point(x0, rt), new Size(rt, rt), 0, false, SweepDirection.Counterclockwise, true, false);
                }
                else
                {
                    c.BeginFigure(new Point(x0 - e, 0), true, true);
                    if (e > 0.05) c.ArcTo(new Point(x0, e), new Size(e, e), 0, false, SweepDirection.Clockwise, true, false);
                }
                c.LineTo(new Point(x0, h - r), true, false);
                c.ArcTo(new Point(bl, h), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                Wave(c, tips, bl, br, h, spikes);
                c.ArcTo(new Point(x1, h - r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                if (round)
                {
                    c.LineTo(new Point(x1, rt), true, false);
                    c.ArcTo(new Point(x1 - rt, 0), new Size(rt, rt), 0, false, SweepDirection.Counterclockwise, true, false);
                }
                else
                {
                    c.LineTo(new Point(x1, e), true, false);
                    if (e > 0.05) c.ArcTo(new Point(x1 + e, 0), new Size(e, e), 0, false, SweepDirection.Clockwise, true, false);
                }
            }
            g.Freeze();
            shape.Data = g;
            clipHost.Clip = g;
            slide.Y = sy.X;
            rimTips = tips; rimH = h; rimBl = bl; rimBr = br;   // по этому краю ездит зверёк-попутчик
            ApplyDecor(g);

            // «Матовое стекло»: раскрытая панель и строка команд становятся полупрозрачными, а фон за ними размывается.
            // Капсула, карточки и библиотека программ остаются плотными чёрными: библиотека «вытекает» из острова, и сквозь
            // неё не должен читаться текст окна под ней.
            double glassAmt = GlassActive ? Clamp01(Math.Max(so[2].X, so[4].X)) : 0;
            shape.Opacity = IslandOpacity * (1 - 0.26 * glassAmt);   // стекло тёмное: фон просвечивает на четверть, текст остаётся читаемым
            if (glassAmt > 0.03)
            {
                glassLayer.Data = g;   // та же форма, что у острова: скругления и край совпадают точно
                glassLayer.Opacity = glassAmt;
                glassLayer.Visibility = Visibility.Visible;
                if (!glassHide) { glassHide = true; glassHideAt = Environment.TickCount; ApplyCapture(); }
                GlassTick();
            }
            else if (glassLayer.Visibility == Visibility.Visible)
            {
                glassLayer.Visibility = Visibility.Collapsed; glassShotAt = 0;
                glassBrush.ImageSource = null;   // следующий раз начнём с чистого фона, а не со старой картинки
                glassGen++; glassShotH = 0;      // снимок, что ещё снимается, уже не нужен
                GlassFree();
                if (glassHide) { glassHide = false; ApplyCapture(); }
            }

            if (edgeAmt > 0.004)
            {
                var eg = new StreamGeometry();
                using (var c = eg.Open())
                {
                    c.BeginFigure(new Point(x0 + r * 0.3, h - r * 0.3), false, false);
                    c.ArcTo(new Point(bl, h), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                    Wave(c, tips, bl, br, h, spikes);
                    c.ArcTo(new Point(x1 - r * 0.3, h - r * 0.3), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, false);
                }
                eg.Freeze();
                edge.Data = eg;
                edge.Opacity = Clamp01(edgeAmt);
                edge.Visibility = Visibility.Visible;
            }
            else edge.Visibility = Visibility.Hidden;

            // Слои сменяют друг друга: уходящий гаснет раньше, чем появляется новый.
            compactHost.Width = w + 2 * Ear * ea;   // в полосе ушей нет, но содержимое капсулы стоит, как с ними: отступы рассчитаны на уши
            if (testBar != null) testBar.Height = CoreHub.BarH / Scale;
            // Переход в библиотеку и обратно (libTune): слой виден только на последних 40 % пути — уходящий гаснет сразу,
            // новый проявляется у почти готовой формы; содержимое библиотеки растёт вместе с шириной формы
            for (int i = 0; i < layers.Length; i++)
            {
                double o = libTune != 0 ? Lib.LayerFade(so[i].X) : Clamp01((so[i].X - 0.5) * 2);
                layers[i].Opacity = o;
                layers[i].Visibility = o <= 0 ? Visibility.Hidden : Visibility.Visible;
                if (layerScale[i] != null)
                {
                    double sc = 0.9 + 0.1 * Clamp01(so[i].X);
                    if (i == 5 && libTune != 0) sc = Lib.ContentScale(w, libW);
                    if (i == 3 && cardFlow) sc = 1 + 0.03 * (1 - Clamp01(so[3].X));   // карточка уходит в панель: не сжимается к капсуле, а опускается
                    layerScale[i].ScaleX = sc; layerScale[i].ScaleY = sc;
                }
            }
            cardShift.Y = cardFlow ? 34 * (1 - Clamp01(so[3].X)) : 0;

            double go = Clamp01(glowAmt) * Clamp01(Math.Max(so[1].X, so[2].X * 0.6));
            bottomGlow.Opacity = go;
            bottomGlow.Visibility = go <= 0.004 ? Visibility.Hidden : Visibility.Visible;
            bottomGlow.Margin = new Thickness(0, h - 70 + A, 0, 0);
        }

        void SetExpanded(bool on) { SetState(on ? 2 : 0); }

        void SetState(int s)
        {
            if (state == s) return;
            bool walkBack = walkerOut;   // гулял по окну — прыгнет на остров вслед за попутчиком (или растает на окне)
            RiderCapture();   // запомнить, где сейчас сидит зверёк: оттуда он и прыгнет
            if (s != 2) { Board eb = BoardFor(page); if (eb != null && eb.Editing) eb.SetEditing(false); RefreshPencil(); }   // панель закрылась — правка закончена
            if (s == 1) RenderMiniVolume();   // ползунок громкости — сразу с текущим значением
            bool wasFull = state == 2 || state == 4 || state == 5;
            bool wasCmd = state == 4;
            bool wasLib = state == 5;
            // Карточка ещё на экране, а открывается панель — карточка опускается в неё, а не сжимается к капсуле.
            // Новая карточка появляется как обычно, с прежним значком и текстом.
            if (s == 2 && so[3].X > 0.3) cardFlow = true;
            if (s == 3) { cardFlow = false; CardContentBack(); }
            if (s != 2) HeroEnd();
            state = s;
            if (s != 2) ShowMixer(false);   // панель закрылась — микшер тоже: программы опрашиваются, только пока его видно
            if (wasCmd && s != 4)
            {
                dictating = false;
                if (choice != null)
                {
                    // Список вариантов закрыли. Если так ничего и не выбрали — отмена (чуть позже: выбор срабатывает первым).
                    Choice gone = choice;
                    choice = null;
                    cmdHint.Text = CmdHintDefault;
                    Dispatcher.BeginInvoke(new Action(delegate { if (!gone.Finished && gone.Cancel != null) gone.Cancel(); }), DispatcherPriority.Background);
                }
                if (replySteamId != null) { ReplyClosed(replySteamId); replySteamId = null; cmdHint.Text = CmdHintDefault; cmdGlyph.Text = cmdGlyphDefault; cmdGlyph.Foreground = Dim; }
                if (prevFg != IntPtr.Zero) { Native.SetForegroundWindow(prevFg); prevFg = IntPtr.Zero; }
            }
            for (int i = 1; i < layers.Length; i++) layers[i].IsHitTestVisible = s == i;
            if (s == 2)
            {
                BudsChipRender(); BudsChipRefresh();
                Dispatcher.BeginInvoke(new Action(delegate { MoveTabGlow(false); }), DispatcherPriority.Loaded);
                RisePage();   // панель открылась — ставим подсветку на место без анимации
                if (timerRinging) timerRinging = false;
                RenderSystem(); RenderHomeLive(); RenderTextPreview(); UpdateOutLabel();
            }
            if (s == 1) RenderHomeLive();
            if (wasFull && s != 2 && s != 4)
            {
                Keyboard.ClearFocus();
                SetNoActivate(true);
            }
            RenderCompact();
            SetTargets();
            // в библиотеку и из неё — свои пружины (Library.cs, LibTune); между остальными режимами — как раньше
            if (s == 5 || wasLib) LibTune(s == 5 ? 1 : 2);
            else if (libTune != 0) LibTune(0);
            DuckTick();
            RiderRetarget();   // зверёк перебирается туда, где он теперь нужен
            if (walkBack) WalkToIsland();
        }

        // Панель открылась — содержимое страницы мягко «всплывает» снизу, блоки — по очереди
        void RisePage()
        {
            if (pages == null || page < 0 || page >= pages.Length) return;
            FrameworkElement cur = pages[page];
            var t = cur.RenderTransform as TranslateTransform;
            if (t == null) { t = new TranslateTransform(); cur.RenderTransform = t; }
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(Still ? 0 : 12, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = SlideEase });
            cur.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Still ? 160 : 300)) { EasingFunction = SlideEase });
            CascadeBlocks(page, 60);
        }

        Border pinBtn;
        bool pinned;

        void SetPinned(bool on)
        {
            pinned = on;
            var tb = (TextBlock)pinBtn.Child;
            tb.Text = ((char)(on ? 0xE841 : 0xE718)).ToString();
            tb.Foreground = on ? (Brush)accent : Fg;
            pinBtn.ToolTip = on ? "Панель закреплена — нажмите, чтобы открепить" : "Не закрывать панель";
            if (!on && state == 2) leaveAt = 0;
        }

        bool Typing() { return IsActive && Keyboard.FocusedElement is TextBoxBase || duck != null && duck.Active; }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDoubleClickTime();
        bool gamerBtnDown, escDown;
        int gamerClickAt;

        // Двойной щелчок левой кнопкой у верхней кромки экрана в районе острова. Нажатия видим опросом кнопки
        // (каждые 33 мс) — без перехвата мыши, игре щелчок тоже достаётся как обычно.
        bool GamerDoubleClick(double x, double y, double cx, int now)
        {
            bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0;
            bool pressed = down && !gamerBtnDown;
            gamerBtnDown = down;
            if (!pressed) return false;
            bool zone = y <= 8 && Math.Abs(x - cx) <= Math.Max(sw.X / 2 + 24, 160);
            if (!zone) { gamerClickAt = 0; return false; }
            if (gamerClickAt != 0 && unchecked(now - gamerClickAt) <= (int)GetDoubleClickTime() + 60) { gamerClickAt = 0; return true; }
            gamerClickAt = now;
            return false;
        }

        void UpdateHover()
        {
            if (ForceOpen != -1 || snipActive) return;
            Native.POINT pt;
            if (!Native.GetCursorPos(out pt)) return;
            double x = (pt.X / dpi - Left) / Scale, y = (pt.Y / dpi - Top) / Scale, cx = BaseW / 2;
            int now = Environment.TickCount;
            // Отцепленному некуда прятаться за край — автоскрытие для него не действует. В верхней полосе dock.txt (barFit)
            // тоже: уехавший остров оставил бы в полосе дыру, а ниже полосы он и так не выступает
            if ((AutoHide || appHide) && !detached && !barFit || GamerMode)
            {
                // Автоскрытие (всегда или только в выбранных программах): остров уезжает за край и возвращается, когда курсор у верхней кромки или есть что показать.
                // В игровом режиме курсор остров не достаёт — только уведомления, таймер, запись и загрузки.
                bool nearTop = !GamerMode && y <= 3 && Math.Abs(x - cx) <= 320;
                bool overPill = !GamerMode && !autoHidden && Math.Abs(x - cx) <= sw.X / 2 + 8 && y <= sh.X + 8;
                if (nearTop || overPill || state != 0 || toastOn || timerRinging || Recorder.Active || dlActive != null) revealUntil = now + 1800;
                bool hide = unchecked(now - revealUntil) > 0;
                if (hide != autoHidden) { autoHidden = hide; SetTargets(); }
            }
            else if (autoHidden) { autoHidden = false; SetTargets(); }
            if (GamerMode && state == 0 && GamerDoubleClick(x, y, cx, now))
            {
                // двойной щелчок у верхней кромки над островом — единственный способ достать его в игровом режиме
                revealUntil = now + 1800; autoHidden = false;
                SetState(media.Has && media.Playing && HoverMini ? 1 : 2);
                return;
            }
            if (state == 0)
            {
                bool inside = !GamerMode && !hiddenFs && !autoHidden && Math.Abs(x - cx) <= sw.X / 2 + 2 && y >= -1 && y <= sh.X + 1;
                if (Recorder.Active) { enterAt = 0; return; }   // во время записи капсула — кнопка «Стоп», а не вход в панель
                // Только что нажали кнопку на карточке — курсор ещё над островом, но раскрывать панель не нужно.
                if (hoverBlock) { if (!inside && Math.Abs(x - cx) > (CardW + cardExtra) / 2 + 12 || y > cardHeight + 16) hoverBlock = false; enterAt = 0; return; }
                if (!inside) { enterAt = 0; return; }
                if (enterAt == 0) enterAt = now;
                else if (unchecked(now - enterAt) >= 60) { enterAt = 0; SetState(media.Has && media.Playing && HoverMini ? 1 : 2); }
            }
            else if (state == 4) { }
            else if (state == 5) LibHover(x, y, cx);   // библиотека держится, пока её не закрыли: щелчок мимо, Esc, запуск
            else if (state == 3)
            {
                // Карточка события держится, пока на ней курсор, и уходит сама по истечении времени.
                bool inside = Math.Abs(x - cx) <= (CardW + cardExtra) / 2 + 12 && y <= cardHeight + 16;
                if (inside) { if (unchecked(cardUntil - now) < 1200) cardUntil = now + 1200; }
                else if (unchecked(now - cardUntil) >= 0) SetState(0);
            }
            else
            {
                double tw = state == 2 ? EW : MiniW(), th = state == 2 ? ExpandedH() : MH;
                bool inside = Math.Abs(x - cx) <= tw / 2 + 14 && y <= th + 20;
                if ((pinned || EditingBoard() != null) && state == 2) { leaveAt = 0; return; }   // закреплённая панель и правка вкладки не закрываются сами
                if (inside) holdOpenUntil = 0;   // курсор пришёл на остров — дальше обычные правила
                if (inside || Typing() || volBar.Root.IsMouseCaptured || miniVolBar != null && miniVolBar.Root.IsMouseCaptured || SeekDragging() || holdOpenUntil != 0 && unchecked(Environment.TickCount - holdOpenUntil) < 0) { leaveAt = 0; return; }
                if (leaveAt == 0) leaveAt = now;
                else if (unchecked(now - leaveAt) >= 260) { leaveAt = 0; SetState(0); }
            }
        }

        // ---- щелчки сквозь тень. Окно острова слоёное: Windows отдаёт ему мышь в каждой точке, где оно хоть чуть-чуть
        // непрозрачно, — и на тени вокруг капсулы тоже (IsHitTestVisible тут ничего не меняет). Поэтому, пока курсор не над
        // самим островом (его формой с ушами плюс 2 точки) и не над зверьком-попутчиком, окно пропускает мышь насквозь
        // (WS_EX_TRANSPARENT): щелчок по вкладке браузера под капсулой доходит до браузера. Над островом окно снова ловит
        // мышь — наведение, колёсико, файл на полку, кнопки и поля ввода работают как раньше. Флаг меняется только при смене
        // состояния. Раз в опрос (OnPoll): пока окно пропускает мышь, само оно не узнает, что курсор вернулся.
        // Ограничение — сенсорный экран: при касании курсор прыгает в точку касания уже во время нажатия, а опрос узнаёт об
        // этом только через 33–100 мс. Если до касания курсор был в стороне, первое касание капсулы уходит окну под ней,
        // остров раскрывается со второго. Запас у края (HitMargin) тут не помогает — курсор подходит не постепенно.
        // С мышью и пером так бывает, только если курсор издалека одним рывком прилетел на капсулу и щёлкнул быстрее
        // опроса: вдали от острова опрос идёт 10 раз в секунду (CalmCheck), и щелчок в первые 100 мс после прилёта уходит
        // окну под капсулой. Файлу, который тащат, это не грозит: пока кнопка зажата, опрос частый и вдали (CalmCheck).
        // Совсем без опроса мышь поймала бы только ловушка мыши на всю систему (WH_MOUSE_LL) — её остров не ставит:
        // каждое движение мыши в Windows ждало бы его поток
        bool passMouse;
        static readonly Pen HitEdge = HitEdgePen();
        const double HitMargin = 2;

        static Pen HitEdgePen()
        {
            var p = new Pen(Brushes.Black, 2 * HitMargin);
            p.Freeze();
            return p;
        }

        void PassMouseTick()
        {
            if (hwnd == IntPtr.Zero) return;
            bool pass = PassMouse(passMouse, MouseOverIsland(), MouseHeld());
            if (pass == passMouse) return;
            passMouse = pass;
            long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
            ex = pass ? ex | Native.WS_EX_TRANSPARENT : ex & ~Native.WS_EX_TRANSPARENT;
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
        }

        // Зажата ли кнопка мыши — левая или правая: кнопки бывают переставлены
        static bool MouseHeld()
        {
            return (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
        }

        // Пропускать ли мышь насквозь. Над островом — нет. Мимо — да, но начатое на острове с зажатой кнопкой (тянут остров
        // или ползунок, выделяют текст) не обрывается: насквозь окно станет, когда кнопку отпустят. Наоборот можно всегда:
        // файл, который тащат из Проводника, ловится, как только курсор с ним дошёл до острова
        public static bool PassMouse(bool passing, bool over, bool held)
        {
            if (over) return false;
            return passing || !held;
        }

        bool MouseOverIsland()
        {
            if (Mouse.Captured != null) return true;   // мышь захвачена (ползунок, перетаскивание острова) — она остаётся у окна
            if (!root.IsHitTestVisible) return false;  // отцепленный остров растворился
            Native.POINT pt;
            if (!Native.GetCursorPos(out pt) || PresentationSource.FromVisual(root) == null) return true;
            // в координатах формы — через сам WPF: остров масштабирован (Scale) и ещё сдвинут вверх, когда уехал за край (slide)
            if (OverShape(shape.Data, root.PointFromScreen(new Point(pt.X, pt.Y)))) return true;
            // попутчик сидит на нижнем краю или летит — лапки свисают за форму, а его можно погладить и ткнуть
            Rect r;
            if (rider != null && rOut && rider.Root.Visibility == Visibility.Visible && FigureRect(rider, out r))
            {
                r.Inflate(HitMargin, HitMargin);
                if (r.Contains(pt.X / dpi, pt.Y / dpi)) return true;
            }
            return false;
        }

        // Точка p над формой g или не дальше двух точек от её края
        public static bool OverShape(Geometry g, Point p)
        {
            if (g == null || g.IsEmpty()) return false;
            Rect b = g.Bounds;
            b.Inflate(HitMargin, HitMargin);
            if (!b.Contains(p)) return false;   // курсор далеко — самая частая и самая дешёвая проверка
            return g.FillContains(p) || g.StrokeContains(HitEdge, p);
        }

        // ----------------------------------------------------------- отрисовка
        void Toast(string glyph, string text, string right, double value, Brush glyphBrush)
        {
            if (TestCharacter != null) return;   // при съёмке персонажей надписи не нужны
            toastBright = false; toastCharge = 0; toastLive = false;   // надписи про яркость, зарядку и демку отмечают себя сами, сразу после этого вызова
            toastGlyph = glyph; toastText = text; toastRight = right; toastValue = value; toastBrush = glyphBrush;
            if (glyphBrush == accent && value < 0) Happy(3300);   // удачное действие — персонаж радуется, когда надпись уйдёт
            // длинную надпись держим дольше — её надо успеть прочитать: от 1,8 до 5 секунд
            toastUntil = Environment.TickCount + Math.Min(5000, 1800 + 45 * Math.Max(0, (text ?? "").Length - 28));
            toastOn = true;
            RenderCompact();
            SetTargets();
        }

        // Сколько места подписи по центру капсулы: значки слева и справа берём по большей стороне (подпись стоит ровно
        // по центру и не должна заходить ни под одну). Ширина панелей — вместе с их отступами от краёв.
        double CompactSide() { return Math.Max(NaturalWidth(cLeftPanel), NaturalWidth(cRightPanel)); }

        // Подпись — снова одной строкой обычного размера; двумя строками помельче её делает только длинная надпись
        void CompactOneLine()
        {
            cText.FontSize = 13;
            cText.TextWrapping = TextWrapping.NoWrap;
            cText.TextTrimming = TextTrimming.CharacterEllipsis;
            cText.MaxHeight = double.PositiveInfinity;
            cText.ClearValue(TextBlock.LineHeightProperty);
            cText.ClearValue(TextBlock.LineStackingStrategyProperty);
        }

        // Длинная надпись — двумя строками помельче: две строки по 15 точек помещаются в капсулу высотой 34
        void CompactTwoLines()
        {
            cText.FontSize = 11.5;
            cText.LineHeight = 15;
            Ui.Lines(cText, 2);
        }

        // Название по центру капсулы не шире avail: влезает — стоит как есть, нет — бегущей строкой той же ширины,
        // как в плеерах Apple (за круг видно всё название), а не «Очень длинное назв…». Полное — в подсказке.
        void CompactTitle(string text, string tip, double avail)
        {
            avail = Math.Max(40, Math.Floor(avail));
            cText.Text = text ?? "";
            cTextTip = tip;
            if (NaturalWidth(cText) <= avail + 0.5) { cText.MaxWidth = avail; return; }
            cMarqOn = true;
            cText.Visibility = Visibility.Collapsed;
            // Место чуть выросло (зверёк сменил значок, отсчёт стал короче) — строку той же ширины не трогаем: новая ширина
            // начинала бы её сначала, и длинное название так и не доезжало бы до конца. Сузиться — всегда: иначе заедет под значки.
            double cur = cMarq.Root.Width;
            bool same = cMarq.Root.Visibility == Visibility.Visible && cMarqText.Text == (text ?? "") && !double.IsNaN(cur);
            cMarqText.Text = text ?? "";
            if (!(same && cur <= avail && avail - cur < 12)) cMarq.Root.Width = avail;
        }

        // То же, но и капсула растёт под название — не шире max (без прибавки pillExtraW); наименьшую ширину даёт CompactWidthBase
        void CompactFitTitle(string text, string tip, double max)
        {
            double side = CompactSide();
            cText.Text = text ?? "";
            compactW = Math.Min(max, Math.Ceiling(NaturalWidth(cText) + 2 * side + 12) - pillExtraW);
            CompactTitle(text, tip, CompactWidth() - 2 * side - 12);
        }

        // Подсказку меняем, только если она другая: переставленная заново, она закрывалась бы на каждом тике
        static void SetTip(FrameworkElement e, string tip)
        {
            tip = TipText(tip);
            if ((e.ToolTip as string) != tip) e.ToolTip = tip;
        }

        void RenderCompact()
        {
            cMarqOn = false; compactW = 0; cTextTip = null; cRightTip = null; compactTrack = false;
            compactRendering = true;
            try { RenderCompactCore(); }
            finally { compactRendering = false; }
            SyncEq();   // полоски эквалайзера — по тому, чем кончилась отрисовка
            // Бегущую строку показываем или прячем один раз за отрисовку: каждое переключение начинало бы её сначала
            cMarq.Root.Visibility = cMarqOn ? Visibility.Visible : Visibility.Collapsed;
            SetTip(cText, cTextTip); SetTip(cMarq.Root, cTextTip); SetTip(cRight, cRightTip);
            // Остров уехал за край экрана (программа на весь экран, спрятался сам) или стоит поверх игры — бегущие строки
            // капсулы стоят у начала: каждый их шаг — перерисовка окна, а над игрой — отнятые у неё кадры (см. OnTick)
            bool still = gameLite || state == 0 && (autoHidden || hiddenFs && unchecked(Environment.TickCount - fsPeekUntil) >= 0);
            cMarq.Paused = still; cDlMarq.Paused = still;
        }

        void RenderCompactCore()
        {
            bool playing = media.Has && media.Playing;
            bool timerOn = timerEnd > DateTime.Now;
            bool timing = timerOn || chrono.Running;   // таймер или секундомер (Chrono.cs): отсчёт справа, как у таймера
            cBar.Root.Visibility = Visibility.Collapsed;
            cBar.Root.Margin = new Thickness(0); if (dlLane != null) dlLane.Visibility = Visibility.Collapsed;   // курьер сам остановится на следующем кадре
            cText.Visibility = Visibility.Visible;
            cText.MaxWidth = 1000;
            CompactOneLine();
            cDlIcon.Visibility = Visibility.Collapsed;
            // Точка Claude Code: цветная — работает, оранжевая — ждёт вас, зелёная — только что закончил
            bool plain = !toastOn && !Recorder.Active && steamDlApp == null && dlActive == null;
            PlacePet();
            bool petProp = PetProps() && (Recorder.Active || steamDlApp != null || dlActive != null || toastOn && toastValue >= 0 || Until(petBudsUntil) || Until(petNetUntil) || Until(petUpdUntil)
                || Until(petFriendUntil) || Until(petPartyUntil));   // запись, загрузка, громкость, наушники, интернет, обновления, друг в канале, всё сделано — зверёк с реквизитом
            claudeDot.Visibility = (claudeState != 0 || PetIsCharacter() || PetDancing()) && plain || petProp ? Visibility.Visible : Visibility.Collapsed;
            // свой стикер: зверёк уступает ему место (кроме случаев, когда зверёк что-то сообщает — Claude Code, загрузка, запись)
            bool stickerOn = stickerFrames != null && claudeState == 0 && !petProp;
            if (stickerOn) claudeDot.Visibility = Visibility.Collapsed;
            stickerImg.Visibility = stickerOn && plain && (PetIsCharacter() || PetDancing()) ? Visibility.Visible : Visibility.Collapsed;   // там же, где был бы зверёк
            stickerImg.Height = Math.Min(RestH - 6, 40);
            int unread = unreadDiscord + unreadSteam;
            unreadBadge.Visibility = unread > 0 && plain ? Visibility.Visible : Visibility.Collapsed;
            unreadText.Text = unread > 99 ? "99+" : unread.ToString();
            unreadBadge.ToolTip = "Непрочитанные сообщения: Discord — " + unreadDiscord + ", Steam — " + unreadSteam;
            claudeDot.ToolTip = claudeState == 2 ? "Claude Code ждёт вас" : claudeState == 3 ? "Claude Code закончил" : claudeState == 4 ? "Claude Code отдыхает" : "Claude Code работает";
            // Steam перестал сообщать о загрузке (закрыт или плагин выгружен) — убираем полосу
            if (steamDlApp != null && unchecked(Environment.TickCount - steamDlAt) > 20000) steamDlApp = null;
            // название скачиваемой игры — бегущей строкой: показываем или прячем один раз за отрисовку, иначе она начиналась бы заново
            bool dlName = !toastOn && !Recorder.Active && steamDlApp != null && !timerRinging && steamDlName != "";
            cDlMarq.Root.Visibility = dlName ? Visibility.Visible : Visibility.Collapsed;

            if (toastOn)
            {
                micDot.Visibility = Visibility.Collapsed; cCover.Visibility = Visibility.Collapsed; eq.Visibility = Visibility.Collapsed;
                cGlyph.Visibility = string.IsNullOrEmpty(toastGlyph) ? Visibility.Collapsed : Visibility.Visible;
                cGlyph.Text = toastGlyph ?? "";
                cGlyph.Foreground = toastBrush ?? Fg;
                cRight.Visibility = string.IsNullOrEmpty(toastRight) ? Visibility.Collapsed : Visibility.Visible;
                cRight.Text = toastRight ?? ""; cRight.Foreground = toastLive ? RecRed : Fg;
                if (toastValue >= 0) { cText.Visibility = Visibility.Collapsed; cBar.Root.Visibility = Visibility.Visible; cBar.Set(toastValue); return; }
                // Надпись — целиком: капсула растёт под неё (до 520), а что и так не влезает — двумя строками помельче.
                // Место — между значками слева и справа (они бывают и во время надписи: камера, чашка, зверёк, «LIVE»).
                cText.Text = (toastText ?? "").Replace("\r", " ").Replace("\n", " ");   // переводы строк растянули бы капсулу вниз
                cTextTip = toastText;
                double side = CompactSide(), nat = NaturalWidth(cText);
                compactW = Math.Min(520, Math.Ceiling(nat + 2 * side + 12) - pillExtraW);
                double avail = CompactWidth() - 2 * side - 12;
                if (nat > avail + 0.5) CompactTwoLines();
                cText.MaxWidth = Math.Max(40, avail);
                return;
            }

            if (Recorder.Active)
            {
                // Идёт запись экрана: красная точка и время.
                micDot.Visibility = Visibility.Collapsed; cCover.Visibility = Visibility.Collapsed; eq.Visibility = Visibility.Collapsed;
                cGlyph.Visibility = PetProps() ? Visibility.Collapsed : Visibility.Visible; cGlyph.Text = ""; cGlyph.Foreground = RecRed;
                TimeSpan el = DateTime.Now - Recorder.Started;
                cText.Text = "Запись · " + CallClock(el);   // с часа — «1:15:03», как у звонка и таймера, а не «75:03»
                // остановить можно щелчком по капсуле — панель во время записи не раскрывается
                cRight.Visibility = Visibility.Visible; cRight.Text = "■ Стоп"; cRight.Foreground = RecRed;
                return;
            }

            if (steamDlApp != null && !timerRinging)
            {
                // Steam скачивает игру: её значок, полоса и проценты (на паузе — «пауза»).
                micDot.Visibility = Visibility.Collapsed; cCover.Visibility = Visibility.Collapsed; eq.Visibility = Visibility.Collapsed;
                cGlyph.Visibility = Visibility.Collapsed;
                cDlIcon.Visibility = Visibility.Visible;
                claudeDot.Visibility = Visibility.Collapsed;   // зверёк сейчас работает курьером на полосе
                cBar.Root.Margin = new Thickness(0, 18, 0, 0);
                dlLane.Visibility = PetProps() ? Visibility.Visible : Visibility.Collapsed;
                if (PetProps()) CourierStart(); else CourierStop();
                // название — до 150 точек, длиннее идёт бегущей строкой (целиком — в подсказке); ширина капсулы зависит от него
                cDlName.Text = steamDlName;
                steamDlNameW = dlName ? Math.Min(150, Math.Ceiling(NaturalWidth(cDlName))) : 0;
                cDlMarq.Root.Width = Math.Max(1, steamDlNameW);
                SetTip(cDlMarq.Root, dlName ? steamDlName : null);
                cText.Visibility = Visibility.Collapsed;
                cBar.Root.Visibility = Visibility.Visible;
                cRight.Visibility = Visibility.Visible;
                if (steamDlDone)
                {
                    cBar.SetColor(accent); if (!courierOn) cBar.Glide(1, 420);
                    cRight.Foreground = accent; cRight.Text = "✓ готово";
                }
                else
                {
                    if (!courierOn) cBar.Glide(steamDlPct / 100.0, 900);   // плавно между сообщениями Steam; с курьером полосу двигают его доставки
                    cRight.Foreground = Dim;
                    cRight.Text = steamDlPaused ? "пауза" : Math.Round(steamDlPct) + "%" + (steamDlRate > 1024 ? " · " + SizeText(steamDlRate) + "/с" : "");
                }
                // Полоса (130 точек) стоит по центру: капсула такая, чтобы ни название слева, ни проценты справа не заходили
                // под неё (зазор 10). Справа место держим с запасом на «100% · 999,9 МБ/с» — иначе ширина дрожала бы со скоростью.
                double dlSide = Math.Max(NaturalWidth(cLeftPanel), Math.Max(NaturalWidth(cRightPanel), Ear + 13 + 110));
                compactW = Math.Ceiling(2 * (dlSide - Ear) + 2 * 10 + 130) - pillExtraW;
                return;
            }

            if (dlActive != null && !timerRinging)
            {
                // Идёт загрузка: значок, сколько скачано и скорость.
                micDot.Visibility = Visibility.Collapsed; cCover.Visibility = Visibility.Collapsed; eq.Visibility = Visibility.Collapsed;
                cGlyph.Visibility = PetProps() ? Visibility.Collapsed : Visibility.Visible; cGlyph.Text = ""; cGlyph.Foreground = accent;
                cText.Text = "Загрузка · " + SizeText(dlSize);
                cRight.Visibility = Visibility.Visible; cRight.Text = SizeText(dlSpeed) + "/с"; cRight.Foreground = Dim;
                return;
            }

            cGlyph.Visibility = Visibility.Collapsed;
            micDot.Visibility = micInUse && !playing ? Visibility.Visible : Visibility.Collapsed;
            camDot.Visibility = camInUse ? Visibility.Visible : Visibility.Collapsed;
            cCover.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
            eq.Visibility = playing && !timing && !timerRinging && !PetDancing() ? Visibility.Visible : Visibility.Collapsed;

            if (timerRinging) { cText.Text = "Время вышло"; cRight.Visibility = Visibility.Collapsed; return; }
            if (CallVisible() && !timing)
            {
                bool live = DiscordCall;   // звонок Discord: канал, мут, полный мут и демонстрация — точно, по словам плагина
                bool mutedNow = live ? dvMute : Audio.MicMuted();
                // Время звонка — справа и всегда целиком: длинное имя или канал его больше не выталкивают.
                // Рядом значки состояния — только когда его не показывает зверёк в капсуле.
                cRight.Inlines.Clear();
                cRight.Inlines.Add(new System.Windows.Documents.Run(CallTime()) { Foreground = Fg });
                cRight.Visibility = Visibility.Visible;
                eq.Visibility = Visibility.Collapsed;
                if (claudeDot == null || claudeDot.Visibility != Visibility.Visible)
                {
                    var tip = new List<string>();
                    if (live && dvStream) { CallIcon(0xE7F4, RecRed); tip.Add("идёт демонстрация экрана"); }
                    if (live && dvVideo) { CallIcon(0xE714, ClaudeGreen); tip.Add("камера включена"); }
                    if (live && dvDeaf) { CallIcon(0xE74F, RecRed); tip.Add("полный мут: вы никого не слышите"); }
                    else if (mutedNow) { CallIcon(0xF781, RecRed); tip.Add("микрофон выключен"); }
                    else { CallIcon(0xE720, ClaudeGreen); tip.Add("в эфире: вас слышно"); }
                    cRightTip = string.Join(" · ", tip.ToArray());
                }
                // имя, канал или «Имя, Имя и ещё 2» — капсула растёт под них до 440 точек, длиннее — бегущей строкой
                string callName = live ? DvCallName("Звонок") : "Звонок";
                CompactFitTitle(callName, callName, 440);
                return;
            }
            // Скоро встреча или задача со временем — как «живая активность» на iPhone: значок и название слева,
            // а сколько осталось — справа, акцентом, всегда целиком («Созвон с командой … 12 мин»)
            if (soonNow != null && !timing)
            {
                cGlyph.Visibility = Visibility.Visible; cGlyph.Text = soonNow.Glyph; cGlyph.Foreground = accent;
                cCover.Visibility = Visibility.Collapsed; eq.Visibility = Visibility.Collapsed;
                cRight.Visibility = Visibility.Visible; cRight.Text = SoonLeft(soonNow); cRight.Foreground = accent;
                if (state == 1) SetClock(nClock);
                // название — между значками, не заходя ни под «12 мин», ни под зверька; капсула растёт под него до 460 точек,
                // длиннее — бегущей строкой: отсчёт висит минутами, название успеет пройти целиком
                CompactFitTitle(soonNow.Title, soonNow.Title + " · " + SoonWhen(soonNow), 460);
                return;
            }
            // «Нагрузка в игре»: поверх игры вместо часов и трека — процессор, видеокарта и память одной строкой (CoreHub.cs).
            // Надпись, запись, загрузка, звонок, встреча и таймер важнее — они выше и показываются как обычно
            if (GameLoadLine() && !timing) { RenderGameLoad(); return; }
            compactTrack = playing;   // дальше капсула показывает играющий трек (обложка, название или полоса) — его и листает жест вбок
            // Без музыки и таймера: часы по центру, погода — справа, а не одной строкой посередине
            bool weatherRight = !playing && !timing && weather != null && weather.Error == null;
            if (weatherRight) cText.Text = DateTime.Now.ToString(ShowSeconds ? "HH:mm:ss" : "HH:mm"); else SetClock(cText);
            if (state == 1) SetClock(nClock);
            if (playing && PillMode == 3 && media.Dur > 0 && !timing)
            {
                // «Полоса трека»: сколько прошло и сколько осталось
                double pos = media.Now();
                cText.Visibility = Visibility.Collapsed;
                cBar.Root.Visibility = Visibility.Visible; cBar.Set(pos / media.Dur);
                eq.Visibility = Visibility.Collapsed;
                cRight.Visibility = Visibility.Visible; cRight.Foreground = Dim;
                cRight.Text = "−" + FmtSec(Math.Max(0, media.Dur - pos));
                return;
            }

            if (timing)
            {
                cRight.Visibility = Visibility.Visible; cRight.Foreground = accent;
                // идут оба — таймер важнее; секундомер — счёт вверх, круги в подсказке
                if (timerOn) cRight.Text = Fmt(timerEnd - DateTime.Now);
                else { cRight.Text = Chrono.Text(chrono.Elapsed(DateTime.UtcNow)); cRightTip = ChronoTip(); }
            }
            else if (weatherRight)
            {
                cRight.Visibility = Visibility.Visible; cRight.Foreground = Fg;
                cRight.Inlines.Clear();
                cRight.Inlines.Add(new System.Windows.Documents.Run(Weather.Symbol(weather.Code) + " ") { FontFamily = Symbols, Foreground = Amber });
                cRight.Inlines.Add(new System.Windows.Documents.Run(Weather.Temp(weather.Temp)));
            }
            else cRight.Visibility = Visibility.Collapsed;

            // Название и строка песни — после значков справа (таймер, эквалайзер, танцующий зверёк): им нужно знать,
            // сколько места осталось между ними и значками слева (обложка, счётчик непрочитанного, зверёк Claude Code)
            if (playing && PillMode != 0)
            {
                string title = string.IsNullOrWhiteSpace(media.Artist) ? media.Title : media.Title + " — " + media.Artist;
                if (PillMode == 2 && !string.IsNullOrEmpty(currentLyric))
                {
                    // «С текстом»: строка, которая звучит сейчас. Капсула растёт под неё до 440 точек; длиннее — двумя строками помельче
                    double side = CompactSide();
                    cText.Text = currentLyric;
                    cTextTip = currentLyric;
                    double nat = NaturalWidth(cText);
                    compactW = Math.Min(440, Math.Ceiling(nat + 2 * side + 12) - pillExtraW);
                    double avail = CompactWidth() - 2 * side - 12;
                    if (nat > avail + 0.5) CompactTwoLines();
                    cText.MaxWidth = Math.Max(40, avail);
                }
                // «С названием» (и «С текстом», пока текста нет): трек и исполнитель; не влезают — бегущей строкой
                else CompactTitle(title, title, CompactWidth() - 2 * CompactSide() - 12);
            }
        }

        static string Fmt(TimeSpan t)
        {
            if (t.TotalSeconds < 0) t = TimeSpan.Zero;
            int total = (int)Math.Ceiling(t.TotalSeconds);
            if (total >= 3600) return (total / 3600) + ":" + ((total / 60) % 60).ToString("00") + ":" + (total % 60).ToString("00");
            return (total / 60) + ":" + (total % 60).ToString("00");
        }

        // Время трека: «3:07», а с часа — «2:00:00», как у таймера и звонка (а не «120:00»)
        static string FmtSec(double s)
        {
            int t = Math.Max(0, (int)s);
            if (t >= 3600) return (t / 3600) + ":" + ((t / 60) % 60).ToString("00") + ":" + (t % 60).ToString("00");
            return (t / 60) + ":" + (t % 60).ToString("00");
        }

        // Время по бокам полосы трека: колонки — по самому длинному времени («−1:35:12»), но не уже min; полоса — на остаток,
        // так что ряд остаётся той же ширины total и время не обрезается у полосы
        static void FitTimes(TextBlock a, TextBlock b, Bar bar, double min, double total)
        {
            var row = a.Parent as Grid;
            if (row == null || row.ColumnDefinitions.Count < 3) return;
            double side = Math.Max(min, Math.Ceiling(Math.Max(NaturalWidth(a), NaturalWidth(b))) + 2);
            if (row.ColumnDefinitions[0].Width.Value != side)
            {
                row.ColumnDefinitions[0].Width = new GridLength(side);
                row.ColumnDefinitions[2].Width = new GridLength(side);
            }
            bar.Resize(total - 2 * side);
        }

        Color AccentFrom(BitmapSource bi)
        {
            try
            {
                var small = new TransformedBitmap(bi, new ScaleTransform(24.0 / bi.PixelWidth, 24.0 / bi.PixelHeight));
                var fb = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
                int w = fb.PixelWidth, h = fb.PixelHeight;
                var px = new byte[w * h * 4];
                fb.CopyPixels(px, w * 4, 0);
                double r = 0, g = 0, b = 0, ws = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    double bb = px[i], gg = px[i + 1], rr = px[i + 2];
                    double max = Math.Max(rr, Math.Max(gg, bb)), min = Math.Min(rr, Math.Min(gg, bb));
                    double sat = max <= 0 ? 0 : (max - min) / max;
                    double wgt = sat * sat * (max / 255.0);
                    r += rr * wgt; g += gg * wgt; b += bb * wgt; ws += wgt;
                }
                if (ws < w * h * 0.02) return Color.FromRgb(0xF2, 0xF2, 0xF4);
                r /= ws; g /= ws; b /= ws;
                double m = Math.Max(r, Math.Max(g, b));
                if (m < 1) return OwnAccent;
                double k = 240 / m;
                // чуть осветляем, чтобы читалось на чёрном
                return Color.FromRgb((byte)Math.Min(255, r * k * 0.85 + 38), (byte)Math.Min(255, g * k * 0.85 + 38), (byte)Math.Min(255, b * k * 0.85 + 38));
            }
            catch { return OwnAccent; }
        }

        // ---- плавная смена трека: текст уезжает и выезжает с другой стороны, обложка перетекает в новую
        int trackDir = 1, trackDirAt;

        // Бегущая строка: сдвигом самого текста управляет она, поэтому гасим и сдвигаем её целиком,
        // а с новым текстом она начинает сначала
        void SwapMarquee(Marquee m, string text)
        {
            TextBlock tb = m.Text;
            if ((tb.Tag as string ?? tb.Text) == text) return;
            tb.Tag = text;
            Grid r = m.Root;
            if (!r.IsVisible || tb.Text.Trim().Length == 0) { r.BeginAnimation(UIElement.OpacityProperty, null); r.Opacity = 1; tb.Text = text; m.Restart(); return; }
            var tt = r.RenderTransform as TranslateTransform;
            if (tt == null) { tt = new TranslateTransform(); r.RenderTransform = tt; }
            double d = Still ? 0 : (unchecked(Environment.TickCount - trackDirAt) < 4000 ? trackDir : 1) * 12;   // при «Меньше движения» — только гаснет и проявляется
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
            fadeOut.Completed += delegate
            {
                tb.Text = tb.Tag as string ?? text;
                m.Restart();
                r.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(d, 0, TimeSpan.FromMilliseconds(300)) { EasingFunction = ease });
            };
            r.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-d, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
        }

        void SwapCover(Border b, Brush brush)
        {
            if (b == null) return;
            // обложки нет (видео в браузере, файл без тегов) — на стекле нота, как пустая обложка в плеерах, а не серый
            // квадрат, будто картинка не загрузилась. Только у больших обложек: в капсуле значок 20 точек — там ноту не разглядеть
            Action apply = delegate
            {
                b.Background = brush;
                b.Child = brush == Glass.Fill && b.Width >= 40 ? new TextBlock { Text = ((char)0xE8D6).ToString(), FontFamily = Icons, FontSize = Math.Round(b.Width * 0.36), Foreground = Faint,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false } : null;
            };
            if (!b.IsVisible || b.Background == null || b.Background == Chip || b.Background == Glass.Fill) { apply(); return; }
            var st = b.RenderTransform as ScaleTransform;
            if (st == null) { st = new ScaleTransform(1, 1); b.RenderTransform = st; b.RenderTransformOrigin = new Point(0.5, 0.5); }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dim = new DoubleAnimation(0.15, TimeSpan.FromMilliseconds(110));
            dim.Completed += delegate
            {
                apply();
                b.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.15, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
                if (Still) return;   // «Меньше движения» — новая обложка только проявляется, не вырастает
                var pop = new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(Tokens.Motion.BaseMs)) { EasingFunction = new ExponentialEase { Exponent = 7, EasingMode = EasingMode.EaseOut } };   // быстрый вход Windows 11, без отскока
                st.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
            };
            b.BeginAnimation(UIElement.OpacityProperty, dim);
        }

        void RenderMedia()
        {
            HubShareMedia();   // трек сменился, встал на паузу или пропал — об этом узнают и другие приложения dev.txt (CoreHub.cs)
            playerBody.Visibility = media.Has ? Visibility.Visible : Visibility.Collapsed;
            UpdateRateButtons();
            playerEmpty.Visibility = media.Has ? Visibility.Collapsed : Visibility.Visible;
            if (media.Has != homeHadMedia) { homeHadMedia = media.Has; ApplyHomeLayout(); }
            if (srcBtn != null)
            {
                bool several = media.Sources != null && media.Sources.Length > 1;
                srcBtn.Visibility = several ? Visibility.Visible : Visibility.Collapsed;
                if (several) SetSrcLabel(media.Source);
                FitHomeTitle();
            }
            if (media.Has)
            {
                SwapMarquee(titleRun, media.Title);
                // исполнителя нет (видео в браузере, файл без тегов) — строки исполнителя нет вовсе: пустая держала место,
                // и название стояло выше середины обложки. Текст меняется, пока строка спрятана, — прежний не мелькает
                bool noArtist = string.IsNullOrWhiteSpace(media.Artist);
                if (!noArtist) SwapMarquee(artistRun, media.Artist);
                artistRun.Root.Visibility = noArtist ? Visibility.Collapsed : Visibility.Visible;
                // при «Меньше движения» строка не едет — целиком название и исполнитель в подсказке (на «Главной» и в мини-плеере)
                string namesTip = media.Title + (noArtist ? "" : "\n" + media.Artist);
                SetTip(homeNames, namesTip);
                SetTip(miniNames, namesTip);
                string coverTip = "Открыть " + MediaWatcher.DisplayName(media.Source);   // щелчок по обложке (CoverOpens)
                SetTip(mCover, coverTip);
                SetTip(nCover, coverTip);
                // после нажатия значок уже переключён — 1,2 с не откатываем его назад, пока плеер выполняет команду
                bool showPlaying = unchecked(Environment.TickCount - playClickAt) < 1200 ? playClickWant : media.Playing;
                mPlayGlyph.Text = showPlaying ? "" : "";
                nPlayGlyph.Text = mPlayGlyph.Text;
                SwapMarquee(nTitleMarq, media.Title);
                if (!noArtist) SwapMarquee(nArtistMarq, media.Artist);
                nArtistMarq.Root.Visibility = artistRun.Root.Visibility;   // мини-плеер: название встаёт ровно против обложки
                StageMedia(null);
                string lk = media.Title + "|" + media.Artist;
                if (lk != lyricsKey)
                {
                    bool changed = lyricsKey != null;
                    lyricsKey = lk;
                    lyricsDur = media.Dur;
                    HoldLyrics();
                    // В игре или в видео на весь экран остров спрятан — на смену трека выглядываем с названием.
                    if (changed && hiddenFs && state == 0 && media.Playing && Store.Get("fsTrack") != "0")
                    {
                        Toast("", noArtist ? media.Title : media.Title + " — " + media.Artist, null, -1, accent);
                        toastUntil = Environment.TickCount + 3500;
                        fsPeekUntil = toastUntil + 200;
                        fsPeeking = true;
                        if (AutoHide) revealUntil = fsPeekUntil;
                        SetTargets();
                    }
                    if (LyricsOn() && !TestLyrics) FetchLyrics(lk, media.Title, media.Artist, media.Dur);
                }
                else if (Math.Abs(media.Dur - lyricsDur) > 2 && LyricsOn() && !TestLyrics)
                {
                    // При смене трека плеер сначала отдаёт длительность предыдущего. Когда она уточнилась — ищем заново.
                    lyricsDur = media.Dur;
                    FetchLyrics(lk, media.Title, media.Artist, media.Dur);
                }
                if (!ReferenceEquals(media.Cover, shownCover))
                {
                    shownCover = media.Cover;
                    coverBrush = null;
                    Color ac = OwnAccent;   // без обложки — свой цвет подсветки (общий из core.txt, если он его задаёт)
                    if (media.Cover != null)
                    {
                        try
                        {
                            var bi = new BitmapImage();
                            bi.BeginInit();
                            bi.CacheOption = BitmapCacheOption.OnLoad;
                            bi.DecodePixelWidth = 200;
                            bi.StreamSource = new System.IO.MemoryStream(media.Cover);
                            bi.EndInit();
                            bi.Freeze();
                            coverBrush = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
                            RenderOptions.SetBitmapScalingMode(coverBrush, BitmapScalingMode.HighQuality);
                            ac = AccentFrom(bi);
                        }
                        catch { coverBrush = null; }
                    }
                    accentFromCover = coverBrush != null && ac != OwnAccent;   // общий цвет из core.txt цвет обложки не перекрывает
                    coverAccent = accentFromCover ? (Color?)ac : null;   // тот же цвет — другим приложениям (kapsula.media, color)
                    UpdateAccent(ac);
                    HubShareMedia();
                    SwapCover(mCover, coverBrush != null ? (Brush)coverBrush : Glass.Fill);
                    SwapCover(cCover, coverBrush != null ? (Brush)coverBrush : Glass.Fill);
                    SwapCover(nCover, coverBrush != null ? (Brush)coverBrush : Glass.Fill);
                    StageMedia(coverBrush != null ? (Brush)coverBrush : Glass.Fill);
                    coverGlow.Visibility = coverBrush != null ? Visibility.Visible : Visibility.Collapsed;
                    if (PlayerStyle == 3) ApplyPlayerStyle();
                }
            }
            else
            {
                if (lyricsKey != null) { lyricsKey = null; HoldLyrics(); }   // плеер мог пропасть на миг между треками — не сужаемся сразу
                if (state == 1 && ForceOpen == -1) SetState(0);
            }
            RenderCompact();   // там же полоски эквалайзера: качаются или стоят (SyncEq)
            RenderHomeLive();
            SetTargets();
        }

        // Полоски эквалайзера качаются, только пока их видно и музыка играет. Запускаются один раз — когда стали видны
        // при музыке или музыка пошла при видных полосках; спрятали или пауза — останавливаются. Обновления плеера
        // (у некоторых — раз в секунду: в подписи трека есть позиция) их больше не перезапускают с начала.
        // Бесконечная анимация держит кадры WPF, пока идёт, — поэтому и 30 кадров в секунду: полоскам больше не нужно.
        void SyncEq()
        {
            if (eq == null) return;
            int act = EqStep(eqRunning, eq.IsVisible, media.Has && media.Playing);
            if (act == 0) return;
            eqRunning = act > 0;
            double[] ms = { 420, 300, 520, 360 };
            for (int i = 0; i < eq.Children.Count; i++)
            {
                var st = (ScaleTransform)((Rectangle)eq.Children[i]).RenderTransform;
                if (act > 0)
                {
                    var a = new DoubleAnimation(0.22, 1, TimeSpan.FromMilliseconds(ms[i % ms.Length])) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, BeginTime = TimeSpan.FromMilliseconds(i * 90) };
                    Timeline.SetDesiredFrameRate(a, 30);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                }
                else st.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            }
        }

        // Что делать с полосками: 1 — запустить, -1 — остановить, 0 — ничего (уже качаются или уже стоят)
        public static int EqStep(bool running, bool visible, bool playing)
        {
            bool want = visible && playing;
            return want == running ? 0 : want ? 1 : -1;
        }

        void RenderHomeLive()
        {
            if (state == 2 && page == PHome) RenderHomeBlocks();   // календарь, сеть, батарея — если их достали на «Главную»
            if (homeCallCard != null && homeCallCard.Visibility == Visibility.Visible) PaintMute();   // в карточке звонка — и музыка: новый трек, пауза
            if (media.Has)
            {
                bool hasTime = media.Dur > 1;
                progressRow.Visibility = hasTime ? Visibility.Visible : Visibility.Hidden;
                // полосу тянут или плеер ещё перематывает — показываем точку перемотки, а не ход трека
                bool seekShown = SeekDragging() || seekWait && SeekKey(media) == seekWaitKey;
                // часовое видео или подкаст: колонки времени шире, полоса короче — «−1:35:12» не обрезается (FitTimes в PaintProgress)
                if (hasTime) PaintProgress(seekShown ? seekFrac * media.Dur : media.Now());
                else
                {
                    nProgress.Set(0); if (stageProgress != null) stageProgress.Set(0); nPos.Text = ""; nRem.Text = "";
                    FitTimes(mPos, mDur, mProgress, 36, 258 + 72);
                    FitTimes(nPos, nRem, nProgress, 38, MW - 36);
                }
            }
            // Выбранный режим запоминается: «только плеер» включается сам, как только у плеера находится свой звук.
            bool wantPlayer = Store.Get("volPlayer") == "1";
            if (wantPlayer && !volPlayer && media.Has && AppVolume.Get(PlayerKey()) >= 0) SetVolMode(true);
            else if (!wantPlayer && volPlayer) SetVolMode(false);
            double v = volPlayer ? AppVolume.Get(PlayerKey()) : Audio.GetVolume();
            if (volPlayer && v < 0) { SetVolMode(false); v = Audio.GetVolume(); }   // плеер закрылся — возвращаемся к общей громкости
            if (v >= 0) { volBar.Set(v); volText.Text = Math.Round(v * 100) + "%"; } else volText.Text = "—";
        }

        // ---- ползунок громкости на «Главной»: вся система или только плеер
        bool volPlayer;
        TextBlock volIcon, volLabel;
        Border volChip;
        const double VolSegW = 24, VolChipW = 3 * VolSegW + 8;   // три кнопки на дорожке: вся система, плеер, микшер
        Border volSysSeg, volPlySeg;

        Border VolSeg(string glyph, string tip, bool player)
        {
            var b = new Border { Width = VolSegW, Height = 22, CornerRadius = new CornerRadius(11), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip,
                Child = new TextBlock { Text = glyph, FontFamily = Icons, FontSize = 11.5, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (volPlayer != player) ToggleVolMode(); };
            return b;
        }
        string volIconDefault;

        string PlayerKey() { return MediaWatcher.PrettyName(media.Source); }

        void SetVolMode(bool player)
        {
            volPlayer = player;
            if (volIcon == null) return;
            volIcon.Text = player ? "" : volIconDefault;
            volIcon.Foreground = player ? (Brush)accent : Fg;
            if (volLabel != null) volLabel.Text = player ? MediaWatcher.DisplayName(media.Source) : "Весь звук";
            if (volSysSeg != null)
            {
                Ui.Seg(volSysSeg, !player); ((TextBlock)volSysSeg.Child).Foreground = player ? Dim : Fg;
                Ui.Seg(volPlySeg, player); ((TextBlock)volPlySeg.Child).Foreground = player ? (Brush)accent : Dim;
            }
            volIcon.ToolTip = player ? "Громкость только плеера. Клик — громкость всей системы" : "Громкость всей системы. Клик — только плеер";
        }

        void ToggleVolMode()
        {
            if (volPlayer) { Store.Set("volPlayer", "0"); SetVolMode(false); RenderHomeLive(); return; }
            if (!media.Has || AppVolume.Get(PlayerKey()) < 0) { Toast("", "Не нашёл звук плеера", null, -1, null); return; }
            Store.Set("volPlayer", "1");
            SetVolMode(true);
            RenderHomeLive();
            Toast("", "Громкость: " + MediaWatcher.DisplayName(media.Source), null, -1, accent);   // имя для глаз: длинное — «…» в середине, надпись в одну строку
        }

        void SetVolumeFrom(Point p)
        {
            double v = volBar.ValueAt(p);
            if (volPlayer) AppVolume.Set(PlayerKey(), v);
            else { Audio.SetVolume(v); lastVol = v; }
            volBar.Set(v);
            volText.Text = Math.Round(v * 100) + "%";
        }

        // ---- перемотка за полосу хода трека (на «Главной», в мини-плеере и в «только тексте»). Пока тянут — полоса и время
        // показывают точку под курсором; отпустили (или просто щёлкнули) — одна перемотка туда.
        // Плеер не умеет перематывать — полоса как раньше: стрелка, нажатие ничего не делает
        Bar seekBar;          // какую полосу тянут сейчас; null — никакую
        double seekFrac;      // точка под курсором, доля трека

        bool SeekOk() { return media.Has && media.CanSeek && media.Dur > 1; }
        bool SeekDragging() { return seekBar != null && seekBar.Root.IsMouseCaptured; }

        void SeekBar(Bar b)
        {
            b.Root.MouseEnter += delegate { b.Root.Cursor = SeekOk() ? Cursors.Hand : null; };
            b.Root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!SeekOk()) return;
                e.Handled = true;   // нажатие не тащит остров и не раскрывает панель
                seekBar = b;
                b.Root.CaptureMouse();
                SeekShow(b.ValueAt(e.GetPosition(b.Root)));
            };
            b.Root.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (seekBar == b && b.Root.IsMouseCaptured) SeekShow(b.ValueAt(e.GetPosition(b.Root)));
                else b.Root.Cursor = SeekOk() ? Cursors.Hand : null;
            };
            b.Root.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (seekBar != b) return;
                e.Handled = true;
                double f = seekFrac = b.ValueAt(e.GetPosition(b.Root));
                seekBar = null;   // до ReleaseMouseCapture: иначе LostMouseCapture принял бы это за отмену
                b.Root.ReleaseMouseCapture();
                if (SeekOk()) SeekTo(f * media.Dur);
                else RenderHomeLive();
            };
            // захват пропал посреди перетаскивания (Alt+Tab, окно UAC) — не перематываем, полоса возвращается к настоящей позиции
            b.Root.LostMouseCapture += delegate { if (seekBar == b) { seekBar = null; RenderHomeLive(); } };
        }

        void SeekShow(double frac)
        {
            seekFrac = frac;
            if (!media.Has || media.Dur <= 1) return;
            PaintProgress(frac * media.Dur);
        }

        // Перемотка с острова: плеер ждём в фоне, по ответу полоса сразу встаёт на место (SeekDone); отказ — ничего,
        // следующий отчёт плеера вернёт полосу туда, где трек на самом деле
        void SeekTo(double sec)
        {
            if (!SeekOk()) return;
            sec = Math.Max(0, Math.Min(media.Dur, sec));
            string key = SeekKey(media);
            if (Demo) { SeekDone(key, sec); return; }   // в демо трек выдуманный — настоящий плеер не трогаем
            int n = ++seekN;
            seekWait = true; seekWaitKey = key;   // пока плеер отвечает, полоса стоит там, где её отпустили
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = watcher.Seek(sec);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (n != seekN) return;   // за это время перемотали ещё раз — ответ устарел
                    seekWait = false;
                    if (ok) SeekDone(key, sec); else RenderHomeLive();
                }));
            });
        }
        int seekN; bool seekWait; string seekWaitKey;

        // полосы и время в плеере на «Главной», в мини-плеере и в «только тексте» — для позиции pos, секунды
        void PaintProgress(double pos)
        {
            mProgress.Set(pos / media.Dur);
            mPos.Text = FmtSec(pos);
            mDur.Text = FmtSec(media.Dur);
            nProgress.Set(pos / media.Dur);
            if (stageProgress != null) stageProgress.Set(pos / media.Dur);
            nPos.Text = FmtSec(pos);
            nRem.Text = "−" + FmtSec(Math.Max(0, media.Dur - pos));
            FitTimes(mPos, mDur, mProgress, 36, 258 + 72);
            FitTimes(nPos, nRem, nProgress, 38, MW - 36);
        }

        // ---- громкость в мини-плеере: только этот плеер
        Bar miniVolBar;
        TextBlock miniVolIcon, miniVolText;

        // Громкость источника: своя у плеера (микшер Windows) или, если её нет, общая. player — нашлась ли своя.
        double MiniVolume(out bool player)
        {
            double v = media.Has ? AppVolume.Get(PlayerKey()) : -1;
            player = v >= 0;
            return player ? v : Audio.GetVolume();
        }

        void SetMiniVolume(double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            bool player; MiniVolume(out player);
            if (player) AppVolume.Set(PlayerKey(), v);
            else { Audio.SetVolume(v); lastVol = v; }
            PaintMiniVolume(v, player);
        }

        void PaintMiniVolume(double v, bool player)
        {
            if (miniVolBar == null) return;
            if (v < 0) { miniVolText.Text = "—"; return; }
            miniVolBar.Set(v);
            miniVolText.Text = Math.Round(v * 100) + "%";
            miniVolIcon.Text = ((char)VolGlyph(v, false)).ToString();
            miniVolIcon.Foreground = player ? (Brush)accent : Dim;
            string tip = player ? "Громкость: " + MediaWatcher.DisplayName(media.Source) : "Громкость всей системы (у плеера нет своего звука)";
            miniVolIcon.ToolTip = tip; miniVolBar.Root.ToolTip = tip;
        }

        void RenderMiniVolume()
        {
            if (miniVolBar == null || miniVolBar.Root.IsMouseCaptured) return;
            bool player; double v = MiniVolume(out player);
            PaintMiniVolume(v, player);
        }

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            swipe.Vertical(e.Delta, Environment.TickCount);   // косой жест по тачпаду — громкость, а не смена трека (TrackSwipe)
            if (WheelMuted(wheelMuteUntil, Environment.TickCount)) { e.Handled = true; return; }   // хвост жеста над карточкой
            if (CardWheel(e)) { e.Handled = true; return; }   // над карточкой: вниз — в панель, вверх — смахнуть
            // Ctrl + колёсико над капсулой или мини-плеером — яркость экрана
            if (BrightHud && (state == 0 || state == 1) && (GetAsyncKeyState(0x11) & 0x8000) != 0) { BrightnessWheel(e.Delta > 0 ? 5 : -5); e.Handled = true; return; }
            if (state == 1 && media.Has)
            {
                // в мини-плеере колёсико крутит громкость этого плеера
                bool pl; double cur = MiniVolume(out pl);
                if (cur < 0) return;
                SetMiniVolume(cur + (e.Delta > 0 ? 0.02 : -0.02));
                e.Handled = true;
                return;
            }
            if (!expanded || page != 0) return;
            if (tabHost != null && tabHost.IsMouseOver) return;   // над вкладками колёсико листает их (tabHost.MouseWheel), а не крутит громкость
            // в микшере — громкость программы под курсором; мимо строк колёсико листает список
            if (mixerOpen) { if (MixerWheel(e.Delta)) e.Handled = true; return; }
            // колёсико крутит то, что выбрано на «Главной»: громкость плеера или общую
            bool player = volPlayer && AppVolume.Get(PlayerKey()) >= 0;
            double v = player ? AppVolume.Get(PlayerKey()) : Audio.GetVolume();
            if (v < 0) return;
            v = Math.Max(0, Math.Min(1, v + (e.Delta > 0 ? 0.02 : -0.02)));
            if (player) AppVolume.Set(PlayerKey(), v);
            else { Audio.SetVolume(v); lastVol = v; }
            RenderHomeLive();
            e.Handled = true;
        }

        void SampleCpu()
        {
            Native.FILETIME i, k, u;
            if (!Native.GetSystemTimes(out i, out k, out u)) return;
            ulong idle = Native.ToU64(i), total = Native.ToU64(k) + Native.ToU64(u);
            if (lastTotal != 0 && total > lastTotal) cpu = 1.0 - (double)(idle - lastIdle) / (double)(total - lastTotal);
            lastIdle = idle; lastTotal = total;
        }

        void RenderSystem()
        {
            cpuBar.Set(cpu);
            cpuText.Text = Math.Round(cpu * 100) + "%";
            var m = new Native.MEMORYSTATUSEX();
            m.dwLength = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX));
            if (Native.GlobalMemoryStatusEx(ref m)) { ramBar.Set(m.dwMemoryLoad / 100.0); ramText.Text = m.dwMemoryLoad + "%"; }
            themeTile.SetActive(IsDarkTheme());
            bool muted = Audio.MicMuted();
            micTile.SetActive(muted);
            micTile.Label.Text = muted ? "Микрофон выключен" : "Микрофон";   // в плитке — двумя строками, без «выкл»
            autoTile.SetActive(Autostart.IsOn());
            lyrTile.SetActive(LyricsOn());
            if (quietTile != null) quietTile.SetActive(QuietNow);
            if (armedTile != null && unchecked(Environment.TickCount - armedAt) > 3000) { armedTile.Label.Text = armedLabel; armedTile = null; }
            if (sleepArmedAt != 0 && unchecked(Environment.TickCount - sleepArmedAt) > 3000) { sleepArmedAt = 0; sleepTile.Label.Text = "Сон"; }
        }

        void AddTimerSpan(TimeSpan span)
        {
            timerRinging = false;
            // таймер ставится заново, а не продлевается: это уже не помодоро, и его конец не засчитается кругом
            if (timerEnd <= DateTime.Now) pomoPhase = 0;
            DateTime from = timerEnd > DateTime.Now ? timerEnd : DateTime.Now;
            timerEnd = from + span;
            timerTotal = timerEnd - DateTime.Now;
            if (ringArc != null) UpdateRing();
            RenderCompact();
            RenderSystem();
            SetTargets();
        }

        // ------------------------------------------------------------ снимки
        static string ShotDir()
        {
            string d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Kapsula");
            System.IO.Directory.CreateDirectory(d);
            return d;
        }

        // Монитор, на котором сейчас курсор: снимок, выделение, пипетка и запись — там, где вы работаете, а не всегда на основном
        static System.Drawing.Rectangle CursorScreen() { return WF.Screen.FromPoint(WF.Cursor.Position).Bounds; }

        static System.Drawing.Bitmap Grab(System.Drawing.Rectangle b)
        {
            var bmp = new System.Drawing.Bitmap(b.Width, b.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(b.X, b.Y, 0, 0, bmp.Size);
            return bmp;
        }

        static BitmapSource ToSource(System.Drawing.Bitmap bmp)
        {
            IntPtr h = bmp.GetHbitmap();
            try
            {
                var s = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                s.Freeze();
                return s;
            }
            finally { Native.DeleteObject(h); }
        }

        void SaveShot(System.Drawing.Bitmap bmp)
        {
            try
            {
                petFlashUntil = Environment.TickCount + 4500; string path = System.IO.Path.Combine(ShotDir(), "Снимок " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                BitmapSource bs = ToSource(bmp);
                Clipboard.SetImage(bs);
                ShotCard(bs, path);
            }
            catch { Toast("", "Не удалось сохранить снимок", null, -1, null); }
        }

        // ---------------------------------------------------- QR-код с экрана
        void ScanQr()
        {
            if (state != 0) SetState(0);
            System.Drawing.Bitmap bmp;
            try { bmp = Grab(WF.SystemInformation.VirtualScreen); } catch { return; }   // все мониторы сразу: код может быть на любом
            Toast("", "Ищу QR-код на экране…", null, -1, null);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text = null;
                try { text = Qr.Decode(bmp); } catch (Exception ex) { Store.LogError("QR", ex); }
                bmp.Dispose();
                Dispatcher.BeginInvoke(new Action(delegate { ShowQrResult(text); }));
            });
        }

        void ShowQrResult(string text)
        {
            if (text == null) { Toast("", "QR-код на экране не найден", null, -1, null); return; }
            try { Clipboard.SetText(text); } catch { }
            bool url = text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            string one = text.Replace("\r", " ").Replace("\n", " ");
            if (url) ShowCardEx(null, "", "QR-код · скопировано", one, delegate { }, "Открыть", delegate { try { System.Diagnostics.Process.Start(text); } catch { } }, true);
            else ShowCardEx(null, "", "QR-код · скопировано", one, delegate { }, null, null, true);
            cardUntil = Environment.TickCount + 9000;
        }

        // ------------------------------------------------------ запись экрана
        // Выбор прямоугольника на экране (без разметки) — общий шаг для распознавания текста и записи области.
        // Прямоугольник — в точках снимка; третий аргумент — где этот снимок лежит на экране (левый верхний угол монитора).
        void PickRect(Action<System.Drawing.Bitmap, System.Drawing.Rectangle, System.Drawing.Point> done)
        {
            if (snipActive) return;
            snipActive = true;
            if (state != 0) SetState(0);
            System.Drawing.Rectangle scr = CursorScreen();
            System.Drawing.Bitmap bmp;
            try { bmp = Grab(scr); } catch { snipActive = false; return; }
            var win = new SnipWindow(bmp, ToSource(bmp), false, dpi) { RectOnly = true, Left = scr.X / dpi, Top = scr.Y / dpi };
            win.Cancelled = delegate { snipActive = false; bmp.Dispose(); };
            win.RectPicked = delegate(System.Drawing.Rectangle r)
            {
                snipActive = false;
                try { if (r.Width >= 8 && r.Height >= 8) done(bmp, r, scr.Location); }
                finally { bmp.Dispose(); }
            };
            win.Show();
            win.Activate();
        }

        // ------------------------------------------------- текст с экрана
        void StartOcr()
        {
            PickRect(delegate(System.Drawing.Bitmap bmp, System.Drawing.Rectangle r, System.Drawing.Point at)
            {
                byte[] png;
                using (var crop = bmp.Clone(r, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    // Мелкий текст распознаётся заметно лучше в увеличенном виде.
                    int k = crop.Height < 500 && crop.Width * 2 <= 4000 ? 2 : 1;
                    using (var big = new System.Drawing.Bitmap(crop.Width * k, crop.Height * k))
                    {
                        using (var g = System.Drawing.Graphics.FromImage(big))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(crop, 0, 0, big.Width, big.Height);
                        }
                        using (var ms = new System.IO.MemoryStream()) { big.Save(ms, System.Drawing.Imaging.ImageFormat.Png); png = ms.ToArray(); }
                    }
                }
                Toast("", "Распознаю текст…", null, -1, null);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string text = null;
                    try { text = Ocr.Recognize(png); } catch (Exception ex) { Store.LogError("распознавание текста", ex); }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (string.IsNullOrWhiteSpace(text)) { Toast("", "Текст в выделенной области не найден", null, -1, null); return; }
                        try { Clipboard.SetText(text); } catch { }
                        ShowCardEx(null, "", "Текст с экрана · скопировано", text.Replace("\r", " ").Replace("\n", " "), delegate { }, null, null, true);
                        cardUntil = Environment.TickCount + 7000;
                    }));
                });
            });
        }

        void ToggleRecord(bool area)
        {
            if (recBusy) return;
            recBusy = true;
            if (Recorder.Active)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Recorder.Stop();
                    string file = Recorder.FilePath;
                    long len = file != null && System.IO.File.Exists(file) ? FileLen(file) : 0;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        recBusy = false;
                        RenderRec();
                        // имя файла — первым и сокращённым посередине (время записи и «.mp4» остаются), размер и звук — второй строкой
                        if (len > 0) ShowCardEx(null, "", "Запись готова",
                                Ui.MiddleEllipsis(System.IO.Path.GetFileName(file), 40) + "\n" + SizeText(len) + (Recorder.HasAudio ? (Recorder.HasMic ? " · звук и микрофон" : " · со звуком") : " · без звука"), delegate { RevealFile(file); }, null, null, true);
                        if (len > 0) CardTip(file);   // полный путь — в подсказке
                        else Toast("", "Запись не сохранилась", null, -1, null);
                    }));
                });
                return;
            }
            if (state != 0) SetState(0);
            if (area)
            {
                // Сначала выбираем область; запись начнётся после выбора.
                recBusy = false;
                // ffmpeg ждёт координаты экрана, а выбранный прямоугольник — в точках снимка монитора: сдвигаем на его угол
                PickRect(delegate(System.Drawing.Bitmap shot, System.Drawing.Rectangle r, System.Drawing.Point at) { recBusy = true; r.Offset(at); BeginRecord(r); });
                return;
            }
            BeginRecord(CursorScreen());
        }

        void BeginRecord(System.Drawing.Rectangle b)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string ff = Recorder.FindFfmpeg();
                bool ok = false;
                if (ff != null)
                {
                    string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Kapsula");
                    System.IO.Directory.CreateDirectory(dir);
                    string path = System.IO.Path.Combine(dir, "Запись " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".mp4");
                    // Пробуем кодировщики по очереди: не в каждой сборке ffmpeg есть libx264.
                    // Сначала пробуем со звуком; если не вышло ни с одним кодировщиком — записываем хотя бы без звука.
                    bool wantAudio = Store.Get("recAudio") != "0";
                    foreach (bool withAudio in wantAudio ? new bool[] { true, false } : new bool[] { false })
                    {
                        foreach (string codec in new string[] { "-c:v libx264 -preset veryfast -tune zerolatency -crf 23","-c:v h264_mf -b:v 8M", "-c:v mpeg4 -q:v 5" })
                        {
                            if (!Recorder.Start(ff, path, b.X, b.Y, b.Width, b.Height, codec, withAudio, withAudio && Store.Get("recAudio") == "2")) { if (withAudio) break; continue; }
                            Thread.Sleep(withAudio ? 2200 : 1500);
                            if (Recorder.Active) { ok = true; break; }
                            Recorder.DropAudio();
                        }
                        if (ok) break;
                    }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    recBusy = false;
                    RenderRec();
                    if (ff == null) Toast("", "Для записи нужен ffmpeg — он не найден", null, -1, null);
                    else if (!ok) Toast("", "Не удалось начать запись", null, -1, null);
                }));
            });
        }

        void RenderRec()
        {
            bool on = Recorder.Active;
            recTile.Label.Text = on ? "Стоп" : "Запись экрана";
            recTile.SetActive(on);
            RenderCompact();
            SetTargets();
        }

        // Карточка готового снимка: «Перевести» распознаёт текст на снимке и переводит, «Папка» показывает файл.
        // Само превью можно перетащить в чат, письмо или папку — как файл.
        void ShotCard(BitmapSource bs, string path)
        {
            ShowCardEx(bs, null, "Снимок готов", "В буфере и в папке · " + bs.PixelWidth + " × " + bs.PixelHeight, delegate { RevealFile(path); }, "Перевести", delegate { TranslateShot(path); }, false);
            if (state != 3) return;
            cardAlt[0].Visibility = Visibility.Visible; cardAltLabel[0].Text = "Папка"; cardAltAction[0] = delegate { RevealFile(path); };
            cardThumbBox.ToolTip = "Перетащите превью в чат, письмо или папку";
            shotDragPath = path;
            FitCard();
            cardUntil = Environment.TickCount + 7000;
        }

        string shotDragPath;
        Point shotDragFrom;
        bool shotDragDown;

        // ---- переключиться в окно терминала, где работает Claude Code. Ищем среди открытых окон терминалов и редакторов
        // то, в заголовке которого есть имя проекта или «claude»; не нашли — первое попавшееся окно терминала.
        delegate bool EnumWinProc(IntPtr h, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumWindows(EnumWinProc f, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        static readonly string[] TermProcs = { "WindowsTerminal", "cmd", "powershell", "pwsh", "Code", "Cursor", "wezterm-gui", "alacritty", "Hyper", "Tabby", "conhost", "mintty", "idea64", "pycharm64", "webstorm64", "rider64", "Windsurf" };

        void FocusTerminal(string project)
        {
            IntPtr best = IntPtr.Zero, any = IntPtr.Zero;
            string proj = (project ?? "").ToLowerInvariant();
            var names = new Dictionary<uint, string>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                var sb = new StringBuilder(300);
                GetWindowText(h, sb, 300);
                string title = sb.ToString();
                if (title.Length == 0) return true;
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                string pn;
                if (!names.TryGetValue(pid, out pn)) { try { pn = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch { pn = ""; } names[pid] = pn; }
                if (Array.IndexOf(TermProcs, pn) < 0) return true;
                string low = title.ToLowerInvariant();
                if (best == IntPtr.Zero && ((proj.Length > 1 && low.Contains(proj)) || low.Contains("claude"))) best = h;
                if (any == IntPtr.Zero) any = h;
                return true;
            }, IntPtr.Zero);
            IntPtr target = best != IntPtr.Zero ? best : any;
            if (target == IntPtr.Zero) { Toast(ClaudeGlyph, "Окно терминала не найдено", null, -1, null); return; }
            if (IsIconic(target)) ShowWindow(target, 9);
            Native.SetForegroundWindow(target);
        }

        void TranslateShot(string path)
        {
            Toast(((char)0xE8C1).ToString(), "Распознаю текст на снимке…", null, -1, null);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text = null;
                try { text = Ocr.Recognize(System.IO.File.ReadAllBytes(path)); } catch (Exception ex) { Store.LogError("перевод снимка", ex); }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (string.IsNullOrWhiteSpace(text)) { Toast(((char)0xE8C1).ToString(), "На снимке нет текста", null, -1, null); return; }
                    const string task = "переведи текст: если он на русском — на английский, иначе на русский";
                    if (Ai.Key() != "")
                    {
                        // есть ключ — переводит нейросеть, результат кладётся в буфер
                        try { Clipboard.SetText(text); } catch { }
                        AiText(task);
                    }
                    else AskInChat("Переведи: если текст на русском — на английский, иначе на русский.\n\n" + text);   // без ключа — во вкладку «Чат»
                }));
            });
        }

        void FullShot()
        {
            SetExpanded(false);
            // Остров исключён из захвата экрана, поэтому в кадр он не попадает.
            using (var bmp = Grab(CursorScreen())) SaveShot(bmp);
        }

        void StartSnip(bool color)
        {
            if (snipActive) return;
            snipActive = true;
            SetExpanded(false);
            System.Drawing.Rectangle scr = CursorScreen();
            System.Drawing.Bitmap bmp;
            try { bmp = Grab(scr); } catch { snipActive = false; return; }
            var win = new SnipWindow(bmp, ToSource(bmp), color, dpi) { Left = scr.X / dpi, Top = scr.Y / dpi };   // окно выбора — на том же мониторе
            win.Cancelled = delegate { snipActive = false; bmp.Dispose(); };
            win.AreaPicked = delegate(BitmapSource shot)
            {
                snipActive = false;
                bmp.Dispose();
                try
                {
                    petFlashUntil = Environment.TickCount + 4500; string path = System.IO.Path.Combine(ShotDir(), "Снимок " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
                    using (var fs = System.IO.File.Create(path))
                    {
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(shot));
                        enc.Save(fs);
                    }
                    Clipboard.SetImage(shot);
                    ShotCard(shot, path);
                }
                catch (Exception ex) { Store.LogError("сохранение снимка", ex); Toast("", "Не удалось сохранить снимок", null, -1, null); }
            };
            win.ColorPicked = delegate(System.Drawing.Color c)
            {
                snipActive = false;
                bmp.Dispose();
                string hex = "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
                try { Clipboard.SetText(hex); } catch { }
                Toast("", hex + " скопирован", null, -1, new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)));
            };
            win.Show();
            win.Activate();
        }

        // -------------------------------------------------------------- таймеры
        // Игра или видео на весь экран впереди — по общему правилу семьи (DevTxt.FullScreen из Family.cs): окно ровно на весь
        // свой монитор, без заголовка и рамки и не развёрнутое; слои поверх экрана, спрятанные системой окна и окна приложений
        // dev.txt — не в счёт. Так же решают core.txt и остальные: развёрнутый Steam или Discord без заголовка игрой не считается.
        // Своё тут одно: прячемся только от окна на том же мониторе, где стоит остров (а не обязательно на основном)
        bool FullscreenAppInFront()
        {
            if (!DevTxt.FullScreen.Ahead()) return false;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == hwnd) return false;
            IntPtr mon = Native.MonitorFromWindow(fg, 2);
            if (hwnd != IntPtr.Zero) return mon == Native.MonitorFromWindow(hwnd, 2);
            var mi = new Native.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
            return Native.GetMonitorInfo(mon, ref mi) && (mi.dwFlags & 1) != 0;   // окна ещё нет — остров на основном мониторе
        }

        // ---- программы, в которых остров прячется (выбирает пользователь в настройках)
        bool appHide;
        public string TestHideApps;   // ключ --hideapps: список на один запуск, настройки не трогает
        uint frontPid; string frontName = "";

        // Имя программы переднего окна (без «.exe»), "" — не узнали. Ищется заново, только когда сменился процесс: в .NET
        // Process.ProcessName снимает список всех процессов и потоков системы, а спрашивают его по нескольку раз в секунду
        // (HideAppInFront, UnreadTick — пока висит непрочитанное)
        string FrontProcName(uint pid)
        {
            if (pid != frontPid)
            {
                frontPid = pid;
                try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) frontName = p.ProcessName; } catch { frontName = ""; }
            }
            return frontName;
        }

        public static List<string> HideApps()
        {
            var list = new List<string>();
            foreach (string s in Store.Get("hideApps").Split('|')) if (s.Trim().Length > 0) list.Add(s.Trim());
            return list;
        }

        public static void SetHideApps(List<string> apps) { Store.Set("hideApps", string.Join("|", apps.ToArray())); }

        // Активное окно принадлежит программе из списка?
        bool HideAppInFront()
        {
            string raw = TestHideApps ?? Store.Get("hideApps");
            if (raw.Length == 0) return false;
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == hwnd) return appHide && fg == hwnd;   // клик по самому острову ничего не меняет
            uint pid;
            Native.GetWindowThreadProcessId(fg, out pid);
            if (pid == 0) return false;
            string name = FrontProcName(pid);
            if (name.Length == 0) return false;
            foreach (string s in raw.Split('|')) if (string.Equals(s.Trim(), name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void OnPoll()
        {
            pollN++;
            UpdateHover();
            PassMouseTick();   // мимо острова — щелчки сквозь его тень
            StrokeTick();   // зверька гладят курсором?
            HuntTick();     // или курсор замер рядом — прыгнуть на него
            AwakeTick();    // «Не засыпать»: вышло время или садится батарея
            // Esc заканчивает правку вкладки (окно острова фокус не берёт — смотрим клавишу сами)
            { Board eb = EditingBoard(); bool esc = eb != null && (GetAsyncKeyState(0x1B) & 0x8000) != 0; if (esc && !escDown) eb.SetEditing(false); escDown = esc; }

            if (toastOn && unchecked(Environment.TickCount - toastUntil) >= 0) { toastOn = false; RenderCompact(); SetTargets(); }
            if (fsPeeking && unchecked(Environment.TickCount - fsPeekUntil) >= 0) { fsPeeking = false; SetTargets(); }

            if (calm || pollN % 3 == 0)
            {
                double v = Audio.GetVolume();
                if (v >= 0)
                {
                    if (lastVol >= 0 && Math.Abs(v - lastVol) > 0.004)
                    {
                        if (expanded) RenderHomeLive();
                        else Toast(v < 0.005 ? "" : "", null, Math.Round(v * 100) + "%", v, null);
                    }
                    lastVol = v;
                }
                bool caps = (Native.GetKeyState(0x14) & 1) != 0;
                if (!firstPoll && caps != capsLast) Toast("", caps ? "Caps Lock включён" : "Caps Lock выключен", null, -1, caps ? (Brush)accent : Dim);
                capsLast = caps;
                firstPoll = false;
                if (ShowLayout && pollN % 9 == 0)
                {
                    // Смена раскладки клавиатуры в активном окне
                    uint pid;
                    uint tid = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
                    int lang = (int)(Native.GetKeyboardLayout(tid).ToInt64() & 0xFFFF);
                    if (lang != 0)
                    {
                        if (lastLayout != 0 && lang != lastLayout)
                        {
                            string nm;
                            try { nm = new System.Globalization.CultureInfo(lang).TwoLetterISOLanguageName.ToUpperInvariant(); } catch { nm = "?"; }
                            Toast("", "Раскладка: " + nm, null, -1, null);
                        }
                        lastLayout = lang;
                    }
                }
            }
            if (state == 0 && (!gameLite || pollN % 6 == 0)) PetAnimate();   // в игре — пять раз в секунду вместо тридцати
            GlassTick();
            DuckTick();
            if ((expanded && page == 0 || state == 1) && pollN % 6 == 0) RenderHomeLive();
            if ((expanded && page == 0 || state == 1 || state == 0 && PillMode == 2) && pollN % 2 == 0) UpdateLyrics();
            if (state == 1 && pollN % 4 == 0) RenderMiniVolume();
            if (state == 0 && PillMode == 3 && pollN % 15 == 0 && media.Has && media.Playing && !toastOn) RenderCompact();   // полоса трека в капсуле
            if (expanded && page == PWeather && weatherAnimAt != 0) AnimateWeather();
            if (expanded && page == PNote && pollN % 4 == 0) UpdateRing();
            WalkTick();    // прогулка по окнам: пора ли, не пора ли домой (до попутчика: тот должен знать, где зверёк)
            RiderPoll();
            CalmCheck();
        }

        void OnTick()
        {
            tick++;
            // «Показывать в играх» — остров остаётся на месте, но в облегчённом виде: без пляшущего края, без стекла,
            // зверёк двигается реже. Каждая перерисовка окна поверх игры отнимает у неё кадры.
            bool fsRaw = !GifRec && FullscreenAppInFront(), showGames = Store.Get("showInGames") == "1";
            InGame = fsRaw || GamerMode;   // для пульта с телефона: в игре он не нажимает за игрока
            bool fs = fsRaw && !showGames && !GamerMode;   // в игровом режиме остров и так спрятан, а уведомления должны доходить
            bool lite = TestGameLite || fsRaw && showGames || GamerMode;
            if (lite != gameLite)
            {
                gameLite = lite;
                SystemTick();   // строка «Нагрузка в игре» — сразу с числами, не дожидаясь следующего замера
                RenderCompact(); Wake();
            }
            if (fs != hiddenFs) { hiddenFs = fs; SetTargets(); if (!fs) ShowHeldNote(); }   // остров снова на месте — карточка, что ждала (CoreHub.cs)
            if (trayWaitUntil != 0) ApplyTray();   // при запуске core.txt так и не ответил — свой значок появляется (CoreHub.cs)
            if (tick % 20 == 3 && state == 0 && !toastOn) CalendarTick();
            if (tick % 4 == 1) { MoodTick(); MorningTick(); }
            if (tick % 4 == 3) { TaskRemindTick(); SoonTick(); TodayCalendarTick(); HeadphonesTick(); NetTick(); UpdateTick(); }   // задача — карточкой в свой час, а до того — отсчёт в капсуле; наушники; интернет; обновления Windows
            if (state != 0) lastOpenAt = Environment.TickCount;
            if (tick % 60 == 7) TrimTick();     // панель давно закрыта — неиспользуемую память отдаём системе
            // Vencord поставили, пока Kapsula работала (например, core.txt с карточки Maska), — уведомления XSOverlay
            // начинаем слушать без перезапуска. Раз в десять секунд; без Vencord Start только проверяет три папки
            if (tick % 20 == 13 && !DiscordBridge.Listening && DiscordBridge.Error == null) DiscordBridge.Start();
            // Поток уведомлений Windows упал (служба уведомлений перезапустилась, вызов Windows бросил исключение) — через
            // десять секунд поднимаем его снова, а не ждём перезапуска kapsula.txt; падает раз за разом — реже (NotifRetry).
            // Остановленный нами (notifStop) и без доступа (notifDenied) — не трогаем
            if (tick % 20 == 17 && ShowNotifications && !notifRunning && !notifStop && !notifDenied && NotifRetry(notifFails, unchecked(Environment.TickCount - notifFailAt))) StartNotifications();
            ExtrasTick();
            if (tick % 4 == 2) EarbudsTick();
            if (tick % 2 == 1) BatteryTick();   // батарея ноутбука: зарядка, «садится»
            HabitTick();                        // наряды за привычки: минуты музыки, карточка с обновкой
            if (tick % 4 == 1) BudsChipRefresh();   // раз в две секунды: так подключение наушников замечается почти сразу
            if (mixerOpen && tick % 2 == 0) RenderMixer();   // микшер открыт — раз в секунду: новые программы, громкость, кто звучит
            UnreadTick();
            int cs = ClaudeStateNow();
            if (cs != claudeState) { claudeState = cs; if (!toastOn) RenderCompact(); SetTargets(); }
            if (expanded && page == PClaude) { RenderClaudePage(); if (tick % 30 == 0) ClaudeUsage.Refresh(); }
            if (claudeQueue.Count > 0) ClaudePump();
            if (state != 3 && claudeNow != null && claudeNow.Answered) claudeNow = null;
            bool ah = HideAppInFront();
            if (ah != appHide) { appHide = ah; if (!ah) revealUntil = Environment.TickCount + 600; }
            FollowTick();   // «Монитор → Где активное окно»: свёрнутый остров переходит туда, где вы работаете (Follow.cs)
            if (!fs && tick % 6 == 0 && hwnd != IntPtr.Zero && !snipActive && !libMenuOpen)   // меню плитки библиотеки — над островом
            {
                Native.SetWindowPos(hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
                WalkerTop();   // гуляющий зверёк — всё равно над островом
                PopupsTop();   // и подсказки тоже
            }

            if (tick % 4 == 1) PollSteam();
            if (tick % 2 == 0) SampleCpu();
            if (tick % 4 == 0) SystemTick();   // нагрузка для хаба и для строки в игре — только пока она кому-то видна (CoreHub.cs)
            if (tick % 2 == 1) PollDownloads();
            if (tick % 2 == 0) CheckReminders();
            if (tick % 4 == 0) { WinThemeCheck(); GlassSysCheck(); }   // запасной опрос: обычно тему приносит сообщение Windows сразу (ThemeMessage)
            if (tick % 4 == 0)
            {
                // индикаторы микрофона и камеры — по желанию («Настройки → Приватность»), по умолчанию выключены
                bool cam = Store.Get("camDot") == "1" && CamBusy();
                if (cam != camInUse) { camInUse = cam; if (cam && !StartingUp()) Toast(((char)0xE714).ToString(), "Камера включена", null, -1, ClaudeGreen); RenderCompact(); }
                bool mic = Store.Get("micDot") == "1" && MicBusy();
                if (mic != micInUse) { micInUse = mic; if (mic && !StartingUp()) Toast("", "Микрофон используется", null, -1, new SolidColorBrush(Tokens.Palette.Orange)); }
            }

            if (timerEnd != DateTime.MinValue && timerEnd <= DateTime.Now && PomodoroNext()) { }
            else if (timerEnd != DateTime.MinValue && timerEnd <= DateTime.Now)
            {
                timerEnd = DateTime.MinValue;
                timerRinging = true;
                if (CoreHub.RemindRoute("timer", QuietNow) == "card") PlayCue();   // при «Не беспокоить» — карточка без звука
                SetTargets();
                TimerDoneCard();
            }

            string q = Store.Get("cityQuery");
            if (q != "" && unchecked(Environment.TickCount - weatherAt) > WeatherEvery(netKnown, netOnline, weatherNoLink) * 60 * 1000) RefreshWeather(q);

            RenderCompact();
            if (expanded && page == PSystem) { RenderSystem(); if (tick % 6 == 0) RefreshControl(); }
            // ширину сверяем уже после отрисовки: капсула растёт под подпись (встреча, звонок, игра) — пусть растёт сразу,
            // а не тиком позже, пока подпись уже шире капсулы
            if (!expanded && Math.Abs(sw.Target - CompactWidth()) > 0.5) SetTargets();
        }
    }
}
