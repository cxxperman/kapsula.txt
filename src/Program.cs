// Kapsula — «остров» для Windows. Часть исходного кода: Program.cs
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
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            WebFiles.Hook();   // библиотеки встроенного браузера лежат внутри exe
            // TLS 1.2 — один раз на весь процесс, до всех ключей и запросов. Kapsula.exe собирается без указания версии .NET,
            // и без этой строки разрешены только SSL3 и TLS 1.0: запрос, который не включил TLS 1.2 сам (обложки iTunes),
            // работал бы, только если раньше успел кто-то другой. Прежние присваивания в модулях ставят то же самое
            System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072;
            // Падение в фоновом потоке закрывает программу — пусть хотя бы останется запись в журнале
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject));
                Store.LogError("падение", ex);
            };
            // запись сцен для README (Scenes.cs): настройки — только во временной папке, настоящие не трогаются
            if (Array.IndexOf(args, "--record") >= 0 && Environment.GetEnvironmentVariable("KAPSULA_TEST_STORE") == null) { Environment.Exit(GifScenes.Relaunch(args)); return; }
            // установка и удаление драйвера камеры: этот процесс запущен с правами администратора
            if (args.Length == 3 && args[0] == "--camsender")
            {
                Store.Load();
                var sa = new Application();
                sa.Startup += delegate { PhoneRtc.TestSender(int.Parse(args[1]), args[2]); };
                sa.Run();
                return;
            }
            // поднять версию llama.cpp для Qwen: свежий выпуск, его архивы и суммы — перенести в LocalAi.cs (LlamaTag, EngineFiles)
            if (args.Length == 2 && args[0] == "--qwenengines") { var o = new System.Text.StringBuilder(); o.AppendLine("wanted " + QwenLocal.WantedEngine() + ", pinned " + QwenLocal.LlamaTag); foreach (string k in new string[] { "vulkan", "cuda-12", "cuda-13" }) { string t, u, s, r, rs; try { QwenLocal.LatestEngine(k, out t, out u, out s, out r, out rs); o.AppendLine(k + ": " + t + "\r\n  " + u + "\r\n  " + s + (r != null ? "\r\n  " + r + "\r\n  " + rs : "")); } catch (Exception ex) { o.AppendLine(k + ": " + ex.Message); } } System.IO.File.WriteAllText(args[1], o.ToString()); return; }
            if (args.Length == 3 && args[0] == "--weathertest") { Store.Load(); System.IO.File.WriteAllText(args[2], Weather.Test(args[1])); return; }
            if (args.Length == 3 && args[0] == "--spectest")
            {
                // проверка: слушаем только указанный плеер 6 секунд и пишем, что услышали
                var o = new System.Text.StringBuilder();
                o.AppendLine("pid " + AppVolume.SessionPid(args[1]) + ", пик плеера " + AppVolume.SessionPeak(args[1], 0).ToString("0.00"));
                Spectrum.Player = args[1];
                var bands = new double[24]; int ok = 0, total = 0; double sum = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 6000) { total++; if (Spectrum.Read(bands)) { ok++; foreach (double v in bands) sum += v; } System.Threading.Thread.Sleep(100); }
                o.AppendLine("спектр получен " + ok + " из " + total + ", средняя высота " + (ok > 0 ? (sum / ok / bands.Length).ToString("0.00") : "-"));
                System.IO.File.WriteAllText(args[2], o.ToString()); return;
            }
            if (args.Length == 3 && args[0] == "--qwentest") { Store.Load(); Environment.Exit(QwenLocal.Test(args[1], args[2])); return; }
            if (args.Length >= 3 && args[0] == "--uiaprobe")
            {
                var ua = new Application();
                ua.Startup += delegate { UiaRate.Probe(args[1], args[2], args.Length > 3 ? int.Parse(args[3]) : 8, args.Length > 4 && args[4] == "press"); };
                ua.Run();
                return;
            }
            if (args.Length == 2 && args[0] == "--camprobe")
            {
                var pa = new Application();
                pa.Startup += delegate { PhoneCam.Probe(args[1]); };
                pa.Run();
                return;
            }
            if (args.Length == 2 && args[0] == "--camsetup") { Environment.Exit(PhoneCam.RunSetup(args[1] == "install")); return; }
            // «Отправить → Полка kapsula.txt» из Проводника: в аргументах только пути. Работающая копия (любой версии с полкой
            // из «Отправить») кладёт их на полку (ShelfSend.cs), а этот запуск сразу выходит. Работающей нет — запускаемся сами
            // и кладём файлы после старта.
            // Проверочный запуск без своей копии рядом сам не запускается: он только передаёт
            List<string> sendFiles = ShelfSend.Paths(args);
            if (sendFiles != null && (ShelfSend.Deliver(sendFiles) || Store.Test)) return;
            bool created = true;
            Mutex mutex = null;
            // Проверочные снимки (--capturable): пробная копия работает рядом с основной и никого не закрывает.
            // Основная скрыта от снимков экрана, так что в кадр попадает только пробная.
            bool sideBySide = Array.IndexOf(args, "--capturable") >= 0 || Array.IndexOf(args, "--record") >= 0;
            if (!sideBySide)
            {
                // Работающая копия запущена с правами администратора, а эта — нет: такой мьютекс открыть нельзя
                // (UnauthorizedAccessException). Копия уже есть, но ни дождаться её мьютекса, ни закрыть её эта не может
                try { mutex = new Mutex(true, "Kapsula_single_instance", out created); }
                catch (UnauthorizedAccessException) { created = false; mutex = null; }
            }
            if (!created)
            {
                // Файлы из «Отправить», а работающая копия их пока не взяла: она ещё запускается — ждём её окно до трёх
                // секунд. Из-за файлов никого не закрываем и не перезапускаем. Прежняя копия за это время закрылась
                // (мьютекс освободился) — запускаемся сами, файлы лягут на полку после старта. Не взяла и не закрылась
                // (зависла или это старая версия без полки из «Отправить») — говорим об этом, а не теряем файлы молча
                if (sendFiles != null)
                {
                    bool freed = false;
                    for (int t = 0; t < 10 && !freed; t++)
                    {
                        Thread.Sleep(300);
                        if (ShelfSend.Deliver(sendFiles)) return;
                        if (mutex != null)
                        {
                            try { freed = mutex.WaitOne(0); }
                            catch (AbandonedMutexException) { freed = true; }   // прежнюю копию закрыли без выхода — мьютекс всё равно наш
                        }
                    }
                    if (!freed)
                    {
                        Store.LogNote("полка", "файлы из «Отправить» не переданы: работающая kapsula.txt не отвечает или в ней нет полки из «Отправить»");
                        MessageBox.Show("Не удалось положить файлы на полку: kapsula.txt пока не отвечает. Попробуйте ещё раз через минуту.", "kapsula.txt", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }
                else if (mutex == null)
                {
                    Store.LogNote("запуск", "kapsula.txt уже работает с правами администратора — эта копия без них не может её закрыть и не запускается");
                    return;
                }
                else
                {
                    // «--wait» передаёт сама Kapsula при перезапуске после обновления: ждём, пока прежняя копия закроется.
                    // Уже работает другая копия. Если она старее — это прошлая версия из другой папки: закрываем её и запускаемся сами.
                    bool waitArg = Array.IndexOf(args, "--wait") >= 0;
                    if (!waitArg && !Takeover.CloseOlder()) return;
                    // После обновления прежняя копия закрывается сама, и это бывает небыстро — ждём до минуты. Не дождались —
                    // запись в журнале, а не молчаливый выход
                    int waitMs = waitArg ? 60000 : 10000;
                    try
                    {
                        if (!mutex.WaitOne(waitMs))
                        {
                            Store.LogError("запуск", new Exception((waitArg ? "после обновления прежняя копия" : "прежняя копия") + " не закрылась за " + waitMs / 1000 + " с — эта не запустилась"));
                            return;
                        }
                    }
                    catch (AbandonedMutexException) { }
                }
            }

            // Анимации WPF по умолчанию идут на 60 кадрах — поднимаем до частоты монитора.
            int hz = Native.RefreshRate();
            Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata(hz));

            // для проверочных снимков: рисовать без видеокарты (KAPSULA_SOFTWARE=1)
            if (Environment.GetEnvironmentVariable("KAPSULA_SOFTWARE") == "1") System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            Store.Load();
            var app = new Application();
            Glass.Tooltips(app.Resources);   // подсказки — стекло, как в macOS
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                e.Handled = true;
                // через общий журнал: та же ошибка из таймера окна (два раза в секунду) пишется раз в час, со счётчиком
                Store.LogError("окно", e.Exception);
            };
            for (int k = 0; k + 1 < args.Length; k++) { int sn; if (args[k] == "--season" && int.TryParse(args[k + 1], out sn)) PetView.TestSeason = sn; }   // до создания окна: зверьки одеваются при постройке
            var w = new IslandWindow();
            bool plain = true;   // обычный запуск, без проверочных ключей — только тогда ищем обновления
            // запуск из «Отправить» — обычный запуск: пути не ключи, файлы лягут на полку, когда окно будет готово
            if (sendFiles != null) { w.PendingShelf = sendFiles; args = new string[0]; }
            for (int i = 0; i < args.Length; i++)
            {
                double y; int n;
                if (args[i] == "--updatefeed" && i + 1 < args.Length) { Updater.FeedOverride = args[i + 1]; i++; continue; }
                // нас перезапустило автообновление: «Что нового» сверяет версии само (IslandWindow.StartNews) — обновление мог
                // поставить и core.txt, без этого ключа
                if (args[i] == "--updated") continue;
                if (args[i] == "--noapi") { Updater.SkipApi = true; continue; }
                if (args[i] != "--wait") plain = false;
                if (args[i] == "--capturable") w.Capturable = true;
                if (args[i] == "--mini") w.ForceOpen = -2;
                if (args[i] == "--demo") w.Demo = true;
                if (args[i] == "--steamtest") { w.TestSteam = true; SteamBridge.Logging = true; }
                if (args[i] == "--replytest") w.TestReply = true;
                if (args[i] == "--hinttest" && i + 1 < args.Length) w.TestHint = args[i + 1];
                if (args[i] == "--character" && i + 1 < args.Length) w.TestCharacter = args[i + 1];
                if (args[i] == "--mood" && i + 1 < args.Length) w.TestMood = args[i + 1];
                if (args[i] == "--fstest") { w.Demo = true; w.TestFs = true; }
                if (args[i] == "--lyrictest") w.TestLyrics = true;
                if (args[i] == "--notetest") w.TestNote = true;
                if (args[i] == "--gamertest") w.TestGamer = true;
                if (args[i] == "--edittab" && i + 1 < args.Length) w.TestEditTab = args[i + 1];
                if (args[i] == "--ridertest" && i + 1 < args.Length) w.TestRider = args[i + 1];   // путь зверька-попутчика — в файл
                if (args[i] == "--settings") w.TestSettings = true;
                if (args[i] == "--settingstop") { w.TestSettings = true; w.TestSettingsTop = true; }
                if (args[i] == "--settingsscroll" && i + 1 < args.Length) double.TryParse(args[i + 1], out w.TestSettingsScroll);
                if (args[i] == "--settingstab" && i + 1 < args.Length) { w.TestSettings = true; w.TestSettingsTab = args[i + 1]; }
                if (args[i] == "--settingsdump" && i + 1 < args.Length) { w.TestSettings = true; w.TestSettingsDump = args[i + 1]; }   // снимки всех разделов настроек в папку, потом выход
                if (args[i] == "--bt") w.TestBt = true;
                if (args[i] == "--chattest") w.TestChat = true;
                if (args[i] == "--notif") w.ShowNotifications = true;   // только на этот запуск
                if (args[i] == "--eyetest") w.TestEyes = true;
                if (args[i] == "--rectest") { w.TestRec = true; w.ForceOpen = -3; }
                if (args[i] == "--color" && i + 1 < args.Length) w.PreviewOnly(args[i + 1]);
                if (args[i] == "--scale" && i + 1 < args.Length) w.PreviewScale(args[i + 1]);
                if (args[i] == "--card") { w.TestCard = true; w.ForceOpen = -3; }
                if (args[i] == "--opacity" && i + 1 < args.Length && double.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y)) w.ApplyOpacity(y);
                if (args[i] == "--chatlong") { w.TestChat = true; w.TestChatLong = true; }
                if (args[i] == "--claudetest" && i + 1 < args.Length) { w.TestClaude = args[i + 1]; w.ForceOpen = -3; ClaudeBridge.ForceOn = true; ClaudeBridge.Start(); if (args[i + 1] == "stopnow") ClaudeBridge.RequestStop(null); }
                if (args[i] == "--pet" && i + 1 < args.Length && int.TryParse(args[i + 1], out n)) { w.TestPet = n; w.ForceOpen = -3; ClaudeBridge.ForceOn = true; }
                if (args[i] == "--budstest" && i + 1 < args.Length && int.TryParse(args[i + 1], out n)) { w.TestBuds = n; w.ForceOpen = -3; }
                if (args[i] == "--chiptest" && i + 1 < args.Length && int.TryParse(args[i + 1], out n)) w.TestChip = n;
                if (args[i] == "--glass") { w.GlassOn = true; w.ApplyEffectiveTheme(); }
                if (args[i] == "--glassdump" && i + 1 < args.Length) { w.GlassOn = true; w.TestGlassDump = args[i + 1]; w.Demo = true; w.ForceOpen = 0; }
                if (args[i] == "--slidetest") { w.TestSlide = true; w.Demo = true; w.ForceOpen = 0; }
                if (args[i] == "--welcome") { w.TestWelcome = true; w.ForceOpen = -3; }
                if (args[i] == "--newstest") { w.TestNews = true; w.ForceOpen = -3; }   // карточка «Что нового» без обновления
                if (args[i] == "--homeclips") { w.TestHomeClips = true; w.ApplyHomeLayout(); }
                if (args[i] == "--hideapps" && i + 1 < args.Length) w.TestHideApps = args[i + 1];
                if (args[i] == "--democard" && i + 1 < args.Length) { w.TestCard = true; w.TestDemoCard = args[i + 1]; w.ForceOpen = -3; }
                if (args[i] == "--cmd" && i + 1 < args.Length) { w.TestCmd = args[i + 1]; w.ForceOpen = -3; }
                if (args[i] == "--gamelite") w.TestGameLite = true;
                if (args[i] == "--unreadtest" && i + 1 < args.Length) w.TestUnread = args[i + 1];   // непрочитанное «Discord,Steam» — для значков на панели задач
                // библиотека программ: --library [запрос], --libraryhalf (перетекание стоит на середине), --libraryrun запрос («Enter» на первом пункте)
                if (args[i] == "--library") { w.TestLibrary = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : ""; w.ForceOpen = -3; }
                if (args[i] == "--librarymenu") { w.TestLibrary = ""; w.TestLibMenu = true; w.ForceOpen = -3; }
                if (args[i] == "--libraryhalf") { w.TestLibrary = ""; w.TestLibHalf = true; w.ForceOpen = -3; }
                if (args[i] == "--libraryrun" && i + 1 < args.Length) { w.TestLibrary = args[++i]; w.TestLibRun = true; w.ForceOpen = -3; }
                if (args[i] == "--ducktest") Ai.ForceDuck = true;
                if (args[i] == "--duckask" && i + 1 < args.Length) { Ai.ForceDuck = true; w.TestDuckAsk = args[i + 1]; w.ForceOpen = 4; }
                if (args[i] == "--camtest") PhoneCam.TestPattern(w);
                if (args[i] == "--camserve") PhoneCam.Start(w);
                if (args[i] == "--emote" && i + 1 < args.Length) w.TestEmote = args[i + 1];
                if (args[i] == "--steamdltest") w.Loaded += delegate
                {
                    double pct = 5; var st = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                    st.Tick += delegate { pct = Math.Min(100, pct + 2.5); if (pct >= 100) { st.Stop(); w.SteamDownload("0", "", 0, 0, false, null); } else w.SteamDownload("570", "Dota 2", pct, 24e6, false, null); };
                    st.Start();
                };
                if (args[i] == "--qrtest") w.Loaded += delegate { w.Dispatcher.BeginInvoke(new Action(delegate { PhoneCam.Start(w); PhoneCam.ShowQr(); }), System.Windows.Threading.DispatcherPriority.ApplicationIdle); };
                if (args[i] == "--timerdone") { w.TestTimerDone = true; w.ForceOpen = -3; }
                if (args[i] == "--traymenu") { w.TestTray = true; w.ForceOpen = -3; }
                if (args[i] == "--quiettest") w.TestQuiet = true;
                if (args[i] == "--ducktoggle") { Ai.ForceDuck = true; w.TestDuckToggle = true; w.ForceOpen = 4; }
                if (args[i] == "--season" && i + 1 < args.Length && int.TryParse(args[i + 1], out n)) PetView.TestSeason = n;
                if (args[i] == "--pill") w.ForceOpen = -3;
                if (args[i] == "--record" && i + 1 < args.Length) { w.RecDir = args[++i]; w.Demo = true; w.Capturable = true; w.ForceOpen = -3; w.Left = -32000; w.Top = -32000; w.LiquidOn = true; w.GlassOn = false; w.ApplyEffectiveTheme(); }   // сцена в кадры PNG (Scenes.cs): окно за краем экрана, край пляшет под выдуманный звук, «матовое стекло» экран за островом не снимает
                if (args[i] == "--scene" && i + 1 < args.Length) w.RecScene = args[++i];
                if (args[i] == "--y" && i + 1 < args.Length && double.TryParse(args[i + 1], out y)) { w.Top = y; w.TestDY = y; }
                if (args[i] == "--open" && i + 1 < args.Length && int.TryParse(args[i + 1], out n)) w.ForceOpen = n;
            }
            w.Plain = plain;
            w.Show();
            if (plain) { Updater.Start(w); System.Threading.ThreadPool.QueueUserWorkItem(delegate { Takeover.FixAutostart(); }); }
            // Связь с core.txt (общие настройки dev.txt). В проверочных запусках — только если задан порт проверочного хаба.
            if (plain || CoreHub.TestPort > 0) CoreHub.Start(w);
            // Моды Windhawk в explorer (Explorer.cs). В проверочных запусках — только со своими именами (KAPSULA_TEST_BRIDGE)
            if (plain || ExplorerBridge.Suffix != null) w.ExplorerStart();
            app.Run();
            GC.KeepAlive(mutex);
        }
    }
}
