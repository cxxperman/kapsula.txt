// Kapsula — «остров» для Windows. Часть исходного кода: Scenes.cs
// Запись коротких сцен в кадры PNG для гифок в README: Kapsula.exe --record <папка> [--scene hero|library|pet].
// Данные только выдуманные (запись включает --demo): трек, обложка, список программ библиотеки, зверёк. Окно острова
// стоит далеко за краем экрана (-32000, -32000), фокус не берёт, значка у часов, сочетаний клавиш, хаба, прогулок
// зверька по окнам и сети нет. Настройки — во временной папке (без KAPSULA_TEST_STORE Kapsula перезапускает себя
// с ней), настоящая %APPDATA%\Kapsula не трогается.
// Движение настоящее: идут те же пружины, жидкий край и зверёк, что на экране; звук для края выдуманный (GifScenes.Beat),
// курсор — тоже (рисуется поверх кадра там, куда «водит» проверка поглаживания). Кадр снимается RenderTargetBitmap
// 25 раз в секунду по часам и кладётся на выдуманные обои (те же, что у dock.txt): остров прозрачный по краям, и на
// гифке он стоит у верхнего края цветного «рабочего стола». Не успел кадр — следующий номер повторяет прошлый, и
// запись идёт с той же скоростью, что и на экране; сколько таких повторов, запись печатает в конце (GifScenes.Summary).
// Это не запись экрана из «Снимков экрана» (класс Recorder в Services.cs): та пишет настоящий экран через ffmpeg.
using DevTxt;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kapsula
{
    // Чистая часть записи: имена сцен и выдуманный звук для жидкого края (проверяется в tests.ps1)
    static class GifScenes
    {
        public static readonly string[] Names = { "hero", "library", "pet" };
        public const int FrameMs = 40;   // 25 кадров в секунду

        // Имя сцены из --scene: без него — hero; незнакомое — null
        public static string SceneName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "hero";
            return Array.IndexOf(Names, name) >= 0 ? name : null;
        }

        // Выдуманный звук в момент t (секунды): бас бьёт два раза в секунду (120 ударов в минуту), верха — вчетверо
        // чаще, середина плывёт волной. Заполняет bands значениями 0…1 (от низких к высоким), как Spectrum.Read.
        public static bool Beat(double t, double[] bands)
        {
            if (bands == null || bands.Length == 0) return false;
            double kick = Pulse(t * 2, 6), hat = Pulse(t * 4 + 0.5, 11);
            int n = bands.Length;
            for (int b = 0; b < n; b++)
            {
                double u = n > 1 ? (double)b / (n - 1) : 0;
                double low = kick * (1 - u) * (1 - u);
                double mid = (0.5 + 0.5 * Math.Sin(t * 5.3 + b * 0.75)) * (1 - Math.Abs(u - 0.45) * 1.6);
                double high = hat * u;
                bands[b] = Math.Max(0, Math.Min(1, 0.08 + 0.85 * low + 0.35 * Math.Max(0, mid) + 0.5 * high));
            }
            return true;
        }

        // Общая громкость выдуманного звука в момент t: 0…1, громче всего на ударе баса
        public static double Level(double t) { return 0.35 + 0.6 * Pulse(t * 2, 6); }

        // Итог записи: сколько из frames кадров повторяют предыдущий — снимок не успел к своему времени, и на гифке
        // в этом месте рывок. Чем меньше, тем ровнее движение
        public static string Summary(int frames, int repeats)
        {
            int pct = frames > 0 ? (int)Math.Round(100.0 * repeats / frames) : 0;
            return "кадров: " + frames + ", повторяют предыдущий: " + repeats + " (" + pct + "%)";
        }

        // Удар и затухание: 1 в начале каждой доли, дальше спадает
        static double Pulse(double beats, double decay)
        {
            double ph = beats - Math.Floor(beats);
            return Math.Exp(-ph * decay);
        }

        // Без KAPSULA_TEST_STORE запись запускает саму себя ещё раз — со временной папкой настроек, чтобы не тронуть
        // настоящую. Возвращает код выхода записи.
        public static int Relaunch(string[] args)
        {
            string dir = Path.Combine(Path.GetTempPath(), "kapsula-record-" + Process.GetCurrentProcess().Id);
            try
            {
                Directory.CreateDirectory(dir);
                var sb = new System.Text.StringBuilder();
                foreach (string a in args)
                {
                    if (sb.Length > 0) sb.Append(' ');
                    sb.Append(a.Length == 0 || a.IndexOfAny(new char[] { ' ', '\t', '"' }) >= 0 ? "\"" + a.Replace("\"", "\\\"") + "\"" : a);
                }
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, sb.ToString()) { UseShellExecute = false, RedirectStandardOutput = true };
                psi.EnvironmentVariables["KAPSULA_TEST_STORE"] = dir;
                using (Process p = Process.Start(psi))
                {
                    // итог записи (GifScenes.Summary) — дальше, тому, кто запускал, байт в байт
                    using (Stream to = Console.OpenStandardOutput()) p.StandardOutput.BaseStream.CopyTo(to);
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch { return 1; }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
    }

    partial class IslandWindow
    {
        public string RecDir, RecScene;   // ключи --record папка и --scene имя
        public bool GifRec { get { return RecDir != null; } }

        readonly List<KeyValuePair<long, Action>> recEvents = new List<KeyValuePair<long, Action>>();
        int recFired;
        Func<long, Point?> recPointer;   // где в момент t нарисовать курсор (в точках острова); null — курсора нет

        // Разовое событие сцены: в момент ms от начала записи. События идут по времени, каждое — один раз.
        void RecAt(long ms, Action a)
        {
            int i = recEvents.Count;
            while (i > 0 && recEvents[i - 1].Key > ms) i--;
            recEvents.Insert(i, new KeyValuePair<long, Action>(ms, a));
        }

        // Сцена: события по времени и высота кадра (ширина — во всё окно острова). Возвращает длительность в мс.
        int RecBuild(string scene, out double height)
        {
            if (scene == "library")
            {
                // Библиотека открывается из капсулы (как по клавише Win), набирается «ntktuhfv» — в другой раскладке
                // это «телеграм», и первой находится Telegram; потом библиотека закрывается
                Rect wa = WorkDip();
                Size sz = Lib.PanelSize(wa.Width, wa.Height, Scale, BaseW - 24, BaseH - 40);
                height = Math.Min(BaseH, sz.Height + 40);
                RecAt(700, delegate { OpenLibrary(""); });
                string typed = "ntktuhfv";
                for (int i = 1; i <= typed.Length; i++)
                {
                    string part = typed.Substring(0, i);
                    RecAt(1700 + i * 140, delegate { if (state == 5) { libBox.Text = part; libBox.CaretIndex = part.Length; } });
                }
                RecAt(4100, delegate { CloseLibrary(false); });
                return 5600;
            }
            height = EH + 44;   // уголок зверька — во всю высоту панели и с запасом на тень
            if (scene == "pet")
            {
                // Уголок зверька: курсор водит по нему туда-сюда — зверёк жмурится и мурлычет, всплывают сердечки;
                // свернулись — в капсуле рядом с ним мигает сердечко
                const long strokeAt = 1700, strokeMs = 2700;
                RecAt(500, delegate { ShowPage(PPet); SetState(2); });
                RecAt(strokeAt, delegate { testStrokeFrom = Environment.TickCount; testStrokeUntil = testStrokeFrom + (int)strokeMs; });
                RecAt(4900, delegate { SetState(0); });
                recPointer = delegate(long t)
                {
                    if (t < strokeAt - 500 || t > strokeAt + strokeMs + 300 || state != 2 || page != PPet || roomPet == null) return null;
                    FrameworkElement f = roomPet.Figure;
                    if (f.ActualWidth <= 0) return null;
                    Point a;
                    try { a = f.TranslatePoint(new Point(0, 0), root); } catch { return null; }
                    double w = f.ActualWidth, h = f.ActualHeight, cx = a.X + w / 2, cy = a.Y + h * 0.35;
                    if (t < strokeAt)
                    {
                        // курсор подходит справа и замирает над зверьком
                        double u = Math.Max(0, Math.Min(1, (t - (strokeAt - 500)) / 500.0));
                        u = u * u * (3 - 2 * u);
                        return new Point(cx + (1 - u) * w * 1.6, cy + (1 - u) * h * 0.5);
                    }
                    double ph = Math.Min(strokeMs, t - strokeAt) / 1000.0;
                    return new Point(cx + Math.Sin(ph * Math.PI * 2 * 2.2) * w * 0.42, cy);
                };
                return 6400;
            }
            // Герой: капсула с музыкой, жидкий край пляшет → раскрывается в «Главную» (плеер, плитки) → обратно.
            // «Главная» ниже панели других вкладок — кадр по ней, с запасом на зверька, свесившего лапки с края
            height = 350;
            RecAt(1500, delegate { ShowPage(PHome); SetState(2); });
            RecAt(4400, delegate { SetState(0); });
            return 6000;
        }

        // Начало записи: зовётся вскоре после показа окна, когда выдуманные трек, текст и список уже на месте
        void RecStart()
        {
            string scene = GifScenes.SceneName(RecScene);
            if (scene == null) { Console.Error.WriteLine("нет такой сцены: " + RecScene + " (есть " + string.Join(", ", GifScenes.Names) + ")"); Environment.Exit(2); return; }
            string folder = RecDir;
            try
            {
                Directory.CreateDirectory(folder);
                // прежние кадры этой папки (только 0001.png и т. п.) убираются, чтобы короткая запись не смешалась с длинной
                foreach (string f in Directory.GetFiles(folder, "*.png"))
                    if (Regex.IsMatch(Path.GetFileName(f), @"^\d{4}\.png$")) File.Delete(f);
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); Environment.Exit(1); return; }

            double fh;
            int ms = RecBuild(scene, out fh);
            // кадр в полтора раза крупнее: при сжатии до ширины гифки (720 точек) буквы остаются чёткими, а точек в 1,8 раза
            // меньше, чем в двойном (2,25 против 4 на точку острова), — снимок реже опаздывает к своим 40 мс, и повторов
            // кадров (рывков на гифке) меньше
            const double k = 1.5;
            double fw = BaseW;
            int pw = (int)Math.Round(fw * k), ph = (int)Math.Round(fh * k), total = ms / GifScenes.FrameMs, written = 0, repeats = 0;
            var island = new RenderTargetBitmap(pw, ph, 96 * k, 96 * k, PixelFormats.Pbgra32);
            var frameBmp = new RenderTargetBitmap(pw, ph, 96 * k, 96 * k, PixelFormats.Pbgra32);
            Brush[] wall = RecWallpaper();
            Geometry arrow = Geometry.Parse("M0,0 L0,17 L4.1,13.1 L7,19.6 L9.8,18.4 L6.9,12 L12.4,12 Z");
            arrow.Freeze();
            var arrowPen = new Pen(Brushes.Black, 1.1) { LineJoin = PenLineJoin.Round };
            arrowPen.Freeze();
            var shadow = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0));
            shadow.Freeze();

            // сжатие в PNG — в фоне, в несколько потоков: снимок кадра на главном потоке не ждёт диска
            var queue = new BlockingCollection<KeyValuePair<byte[], int[]>>(24);
            var workers = new List<Thread>();
            Exception failure = null;
            for (int i = 0; i < Math.Max(2, Math.Min(4, Environment.ProcessorCount - 1)); i++)
            {
                var th = new Thread(delegate()
                {
                    foreach (var job in queue.GetConsumingEnumerable())
                    {
                        try
                        {
                            BitmapSource bmp = BitmapSource.Create(pw, ph, 96 * k, 96 * k, PixelFormats.Pbgra32, null, job.Key, pw * 4);
                            var enc = new PngBitmapEncoder();
                            enc.Frames.Add(BitmapFrame.Create(bmp));
                            byte[] png;
                            using (var mem = new MemoryStream()) { enc.Save(mem); png = mem.ToArray(); }
                            foreach (int n in job.Value) File.WriteAllBytes(Path.Combine(folder, n.ToString("0000") + ".png"), png);
                        }
                        catch (Exception e) { failure = e; }
                    }
                });
                th.IsBackground = true;
                th.Start();
                workers.Add(th);
            }

            var clock = Stopwatch.StartNew();
            EventHandler frame = null;
            bool done = false;
            bool pending = false;
            Action shoot = null;
            // Сам снимок — не в обработчике кадра, а в очереди окна наравне с опросом (OnPoll): иначе снимки шли бы
            // подряд на каждом кадре монитора, и опрос (курсор, поглаживание) не успевал бы ни разу
            frame = delegate
            {
                if (done) return;
                long t = clock.ElapsedMilliseconds;
                while (recFired < recEvents.Count && recEvents[recFired].Key <= t) recEvents[recFired++].Value();
                if (pending || Math.Min(total, (int)(t / GifScenes.FrameMs) + 1) <= written) return;
                pending = true;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, shoot);
            };
            shoot = delegate
            {
                pending = false;
                if (done) return;
                long t = clock.ElapsedMilliseconds;
                int due = Math.Min(total, (int)(t / GifScenes.FrameMs) + 1);
                if (due <= written) return;
                root.UpdateLayout();
                island.Clear();
                island.Render(root);
                var dv = new DrawingVisual();
                using (DrawingContext dc = dv.RenderOpen())
                {
                    var box = new Rect(0, 0, fw, fh);
                    foreach (Brush b in wall) dc.DrawRectangle(b, null, box);
                    dc.DrawImage(island, box);
                    Point? p = recPointer != null ? recPointer(t) : null;
                    if (p.HasValue)
                    {
                        dc.PushTransform(new TranslateTransform(p.Value.X + 1, p.Value.Y + 1.5));
                        dc.DrawGeometry(shadow, null, arrow);
                        dc.Pop();
                        dc.PushTransform(new TranslateTransform(p.Value.X, p.Value.Y));
                        dc.DrawGeometry(Brushes.White, arrowPen, arrow);
                        dc.Pop();
                    }
                }
                frameBmp.Clear();
                frameBmp.Render(dv);
                var px = new byte[pw * ph * 4];
                frameBmp.CopyPixels(px, pw * 4, 0);
                var numbers = new int[due - written];
                for (int i = 0; i < numbers.Length; i++) numbers[i] = written + 1 + i;
                written = due;
                repeats += numbers.Length - 1;   // все номера после первого — копии этого же снимка
                queue.Add(new KeyValuePair<byte[], int[]>(px, numbers));
                if (written < total) return;
                done = true;
                CompositionTarget.Rendering -= frame;
                queue.CompleteAdding();
                foreach (Thread th in workers) th.Join();
                if (failure != null) Console.Error.WriteLine(failure);
                // в UTF-8, как печатает сборщик в build.ps1 (/utf8output): своей консоли у Kapsula нет
                else using (var o = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false))) o.WriteLine(GifScenes.Summary(total, repeats));
                Environment.Exit(failure == null ? 0 : 1);
            };
            CompositionTarget.Rendering += frame;
            // что-то пошло не так и кадры не идут — не висим вечно
            ClaudeAfter(ms + 30000, delegate { Console.Error.WriteLine("запись не закончилась вовремя"); Environment.Exit(1); });
        }

        // Выдуманные обои — как DemoLook.Wallpaper в dock.txt: тёмная основа, сине-фиолетовый градиент и розоватое
        // свечение снизу справа. Слои рисуются по порядку на весь кадр.
        static Brush[] RecWallpaper()
        {
            var baseFill = new SolidColorBrush(Tokens.Dark.Surface);
            var grad = new LinearGradientBrush(RecAlpha(Tokens.Palette.Blue, 0.62), RecAlpha(Tokens.Palette.Purple, 0.62), 20);
            var glow = new RadialGradientBrush(RecAlpha(Tokens.Palette.Pink, 0.38), RecAlpha(Tokens.Palette.Pink, 0)) { Center = new Point(0.82, 1.05), GradientOrigin = new Point(0.82, 1.05), RadiusX = 0.55, RadiusY = 0.9 };
            var all = new Brush[] { baseFill, grad, glow };
            foreach (Brush b in all) b.Freeze();
            return all;
        }

        static Color RecAlpha(Color c, double a) { return Color.FromArgb((byte)Math.Round(a * 255), c.R, c.G, c.B); }
    }
}
