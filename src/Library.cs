// Kapsula — «остров» для Windows. Часть исходного кода: Library.cs
// «Библиотека программ»: остров перетекает в большую панель с сеткой программ и поиском сразу при наборе — как вид
// «Программы» в Spotlight. Открывает её dock.txt командой хаба library.toggle (одно нажатие клавиши Win; клавишу ловит
// dock.txt, не мы), а строка острова — словом «программы» или «библиотека».
//  • Сверху — «Закреплено» (правый щелчок по плитке или Ctrl+P; порядок закрепления, в группах не повторяются),
//    потом «Недавние» — последние запущенные из библиотеки, потом группы.
//  • Программы — ярлыки меню «Пуск», программы магазина (shell:AppsFolder) и установленные игры Steam и Epic Games
//    (группа «Игры»; ярлык «Пуска» на ту же игру второй плитки не даёт). Список и значки лежат в памяти и на диске
//    (Store.Dir\library: list.txt и маленькие PNG), поэтому первое открытие мгновенное; перечитываются в фоне —
//    вскоре после запуска, а при открытии — если с прошлого раза прошло 10 минут или в «Пуске» поменялись ярлыки.
//  • Поиск нечёткий: начало названия, начало слова, подстрока, буквы по порядку. Запрос ищется как есть, в другой
//    раскладке («ntktuhfv» → «телеграм») и транслитом («телеграм» ↔ «Telegram»). Кроме программ — страницы
//    «Параметров Windows» и команды строки острова.
//  • Стрелки ходят по сетке, PageUp/PageDown — на экран, Tab — к следующему разделу, Enter запускает, Ctrl+Enter
//    открывает папку программы, Esc закрывает. Колёсико прокручивает плавно.
using DevTxt;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Kapsula
{
    // Что показывает библиотека: программа, страница «Параметров Windows» или команда острова
    class LibItem
    {
        public int Kind;   // Lib.App, Lib.Setting, Lib.Command
        public string Key = "", Name = "", Sub = "", Glyph = "";
        public string Path = "", Target = "", Aumid = "", Folder = "";   // ярлык, его цель, AUMID программы магазина, папка в «Пуске»
        public string[] Words = new string[0];                         // ключевые слова страницы параметров или команды
        public string Group = "";      // группа задана заранее (игры Steam и Epic — «Игры»); пусто — по названию (Lib.Group)
        public string Icon = "";       // откуда брать значок, если не у самого ярлыка: .ico, картинка или exe (найденный exe игры
                                       // хранится и в list.txt — при следующем сборе папку игры заново не обходим)
        public int Score;                                              // насколько подходит к запросу (Lib.Search)
        public int Runs;                                               // сколько раз запускали из библиотеки: поровну по весу — чаще выше
    }

    // Команда строки острова: одна таблица и для строки ввода, и для библиотеки
    class IslandCmd { public string Id, Title, Sub, Glyph; public string[] Keys; }

    // Кривая Fluent ease-out cubic-bezier(0, 0, 0, 1) для анимаций WPF (Lib.FluentEase); EaseIn — формула как есть
    class FluentEaseOut : EasingFunctionBase
    {
        public FluentEaseOut() { EasingMode = EasingMode.EaseIn; }
        protected override double EaseInCore(double t) { return Lib.FluentEase(t); }
        protected override Freezable CreateInstanceCore() { return new FluentEaseOut(); }
    }

    // Чистая логика библиотеки: поиск, порядок, группы, счётчики запусков. Без окон — её проверяет tests.ps1
    static class Lib
    {
        public const int App = 0, Setting = 1, Command = 2;

        // Строчные буквы, «ё» как «е»
        public static string Norm(string s)
        {
            return (s ?? "").ToLowerInvariant().Replace('ё', 'е');
        }

        // Насколько название подходит к запросу (0 — не подходит). Веса по убыванию: название начинается с запроса (1000),
        // с запроса начинается другое слово названия (800), запрос внутри слова (500, от двух букв), буквы запроса идут
        // в названии по порядку (от трёх букв): кусками от начал слов — «vsc» → «Visual Studio Code», «tele» → «Telegram»
        // (300–399), а с пропусками, но плотно — «tlgrm» → «Telegram» (100–199, только loose: так ищется лишь набранное
        // как есть, а не другая раскладка и транслит — там такие совпадения случайны). Внутри веса короткое и раннее — выше.
        public static int Match(string name, string query) { return Match(name, query, true); }

        public static int Match(string name, string query, bool loose)
        {
            string n = Norm(name), q = Norm(query).Trim();
            if (q.Length == 0 || n.Length == 0) return 0;
            if (n.StartsWith(q, StringComparison.Ordinal)) return 1000 - Math.Min(99, n.Length - q.Length);
            for (int i = n.IndexOf(q, StringComparison.Ordinal); i >= 0; i = n.IndexOf(q, i + 1, StringComparison.Ordinal))
                if (!char.IsLetterOrDigit(n[i - 1])) return 800 - Math.Min(99, i);
            if (q.Length >= 2)
            {
                int at = n.IndexOf(q, StringComparison.Ordinal);
                if (at >= 0) return 500 - Math.Min(99, at);
            }
            if (q.Length < 3 || q.Length > 16) return 0;   // длинный запрос по буквам не разбираем: перебор вырос бы слишком
            int starts = Pieces(n, q, 0, -1);
            if (starts > 0) return Math.Min(399, 300 + 20 * starts);
            if (!loose) return 0;
            // с пропусками: первая буква — начало слова, а все буквы укладываются в отрезок не длиннее двух длин запроса
            for (int s = 0; s < n.Length; s++)
            {
                if (n[s] != q[0] || s > 0 && char.IsLetterOrDigit(n[s - 1])) continue;
                int k = 1, i = s + 1;
                for (; i < n.Length && k < q.Length && i - s < 2 * q.Length; i++) if (n[i] == q[k]) k++;
                if (k == q.Length) return Math.Max(100, 199 - 10 * (i - s - q.Length));
            }
            return 0;
        }

        // Буквы запроса с k-й по порядку в названии так, что каждая стоит сразу за предыдущей или в начале слова.
        // Возвращает, сколько кусков начинается с начала слова (0 — не уложить); prev — где стоит предыдущая буква
        static int Pieces(string n, string q, int k, int prev)
        {
            if (k == q.Length) return 0;
            int best = -1;
            // сразу за предыдущей буквой
            if (prev >= 0 && prev + 1 < n.Length && n[prev + 1] == q[k])
            {
                int r = Pieces(n, q, k + 1, prev + 1);
                if (r >= 0) best = Math.Max(best, r);
            }
            // в начале какого-нибудь следующего слова
            for (int i = prev + 1; i < n.Length; i++)
            {
                if (n[i] != q[k] || i > 0 && char.IsLetterOrDigit(n[i - 1])) continue;
                int r = Pieces(n, q, k + 1, i);
                if (r >= 0) { best = Math.Max(best, r + 1); break; }
            }
            if (k == 0) return Math.Max(0, best);
            return best;
        }

        // Как ещё мог быть набран запрос: в другой раскладке и транслитом (и то и другое вместе)
        public static List<string> Variants(string query)
        {
            var res = new List<string>();
            string q = (query ?? "").Trim();
            if (q.Length == 0) return res;
            string fixd = TextTools.FixLayout(q);
            foreach (string v in new string[] { q, fixd, TextTools.Translit(q), TextTools.Translit(fixd) })
            {
                string nv = Norm(v);
                if (nv.Length > 0 && !res.Contains(nv)) res.Add(nv);
            }
            return res;
        }

        // Лучший вес пункта по всем вариантам запроса: по названию, по нему же транслитом и по ключевым словам.
        // Совпадение не с тем, что набрано, а с другой раскладкой или транслитом — чуть ниже
        public static int Score(LibItem it, List<string> variants)
        {
            int best = 0;
            string tr = TextTools.Translit(it.Name ?? "");
            for (int v = 0; v < variants.Count; v++)
            {
                int pen = v == 0 ? 0 : 30;
                string q = variants[v];
                best = Math.Max(best, Match(it.Name, q, v == 0) - pen);
                if (tr != it.Name) best = Math.Max(best, Match(tr, q, v == 0) - pen);
                foreach (string w in it.Words) best = Math.Max(best, Match(w, q, false) - pen - 10);
            }
            return best;
        }

        // Порядок результатов: программы, потом страницы параметров, потом команды; внутри — по весу, при равном весе
        // выше то, что чаще запускали из библиотеки, потом по имени
        public static int Compare(LibItem a, LibItem b)
        {
            if (a.Kind != b.Kind) return a.Kind.CompareTo(b.Kind);
            if (a.Score != b.Score) return b.Score.CompareTo(a.Score);
            if (a.Runs != b.Runs) return b.Runs.CompareTo(a.Runs);
            return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        }

        // Что найдено по запросу: не больше maxApps программ и maxOther пунктов каждого другого вида
        public static List<LibItem> Search(IList<LibItem> all, string query, int maxApps, int maxOther)
        {
            var res = new List<LibItem>();
            List<string> vars = Variants(query);
            if (vars.Count == 0) return res;
            foreach (LibItem it in all)
            {
                int s = Score(it, vars);
                if (s <= 0) continue;
                it.Score = s;
                res.Add(it);
            }
            res.Sort(Compare);
            var cut = new List<LibItem>();
            var count = new int[3];
            foreach (LibItem it in res)
            {
                int k = Math.Max(0, Math.Min(2, it.Kind));
                if (count[k] >= (k == App ? maxApps : maxOther)) continue;
                count[k]++;
                cut.Add(it);
            }
            return cut;
        }

        // Для проверок: пункт без окна и названия через «|»
        public static LibItem Item(int kind, string name, string words)
        {
            return new LibItem { Kind = kind, Name = name, Key = kind + ":" + name, Words = string.IsNullOrEmpty(words) ? new string[0] : words.Split('|') };
        }

        public static string Names(IList<LibItem> list)
        {
            var sb = new StringBuilder();
            foreach (LibItem it in list) { if (sb.Length > 0) sb.Append('|'); sb.Append(it.Name); }
            return sb.ToString();
        }

        // ------------------------------------------------------------ страницы «Параметров Windows»
        // Название, адрес ms-settings:, значок и слова, по которым страница находится (по-русски и по-английски)
        static readonly string[][] Pages =
        {
            new string[] { "Звук", "sound", "", "звук|громкость|динамики|колонки|микрофон|sound|audio|volume" },
            new string[] { "Bluetooth и устройства", "bluetooth", "", "bluetooth|блютуз|блютус|устройства|devices" },
            new string[] { "Экран", "display", "", "экран|дисплей|монитор|яркость|разрешение|display|screen|monitor|brightness" },
            new string[] { "Wi-Fi", "network-wifi", "", "wi-fi|wifi|вайфай|вай-фай|сеть|интернет|network" },
            new string[] { "Центр обновления Windows", "windowsupdate", "", "обновления|обновление|update|windows update" },
            new string[] { "Установленные приложения", "appsfeatures", "", "приложения|удалить программу|удаление программ|apps|uninstall" },
            new string[] { "Фон рабочего стола", "personalization-background", "", "фон|обои|рабочий стол|wallpaper|background" },
            new string[] { "Темы", "themes", "", "тема|темы|оформление|theme|themes" },
            new string[] { "Мышь", "mousetouchpad", "", "мышь|мышка|тачпад|сенсорная панель|курсор|mouse|touchpad" },
            new string[] { "Язык и регион", "regionlanguage", "", "клавиатура|язык|раскладка|регион|keyboard|language|region" },
            new string[] { "Уведомления", "notifications", "", "уведомления|оповещения|notifications" },
            new string[] { "Питание и спящий режим", "powersleep", "", "питание|сон|спящий режим|выключение экрана|power|sleep" },
            new string[] { "Экономия заряда", "batterysaver", "", "батарея|аккумулятор|заряд|экономия заряда|battery|battery saver" },
            new string[] { "Принтеры и сканеры", "printers", "", "принтер|принтеры|сканер|печать|printer|printers|scanner" },
            new string[] { "Память", "storagesense", "", "хранилище|диск|память|место на диске|контроль памяти|storage|disk" },
            new string[] { "Конфиденциальность и защита", "privacy", "", "конфиденциальность|приватность|разрешения|защита|privacy|permissions" },
            new string[] { "Дата и время", "dateandtime", "", "дата|время|часы|часовой пояс|date|time|clock" },
        };

        public static List<LibItem> SettingItems()
        {
            var res = new List<LibItem>();
            foreach (string[] p in Pages)
                res.Add(new LibItem { Kind = Setting, Name = p[0], Key = "ms-settings:" + p[1], Glyph = p[2], Sub = "Параметры Windows", Words = p[3].Split('|') });
            return res;
        }

        // ------------------------------------------------------------ команды строки острова
        // Те, что строка ввода показывает по своему слову (IslandWindow.UpdateCmd); подписи у камеры и записи
        // меняются по ходу дела — их уточняет сам остров (IslandCmdTitle, IslandCmdSub)
        public static readonly IslandCmd[] IslandCmds =
        {
            new IslandCmd { Id = "camera", Title = "Телефон как веб-камера", Sub = "QR-код для телефона · камера «Kapsula Camera»", Glyph = "", Keys = new string[] { "камера", "камеру", "вебкамера", "веб-камера", "webcam" } },
            new IslandCmd { Id = "lock", Title = "Заблокировать компьютер", Sub = "Система", Glyph = "", Keys = new string[] { "заблокировать", "заблокируй", "блокировка", "блокировать", "lock" } },
            new IslandCmd { Id = "theme", Title = "Переключить тёмную тему", Sub = "Система", Glyph = "", Keys = new string[] { "тема", "тёмная тема", "темная тема", "тёмный режим", "темный режим", "theme" } },
            new IslandCmd { Id = "settings", Title = "Настройки kapsula.txt", Sub = "Цвет, размер, поведение", Glyph = "", Keys = new string[] { "настройки", "настройка", "настроить", "settings", "цвет острова" } },
            new IslandCmd { Id = "light", Title = "Светлая / тёмная тема острова", Sub = "Ctrl+Alt+T", Glyph = "", Keys = new string[] { "светлая тема", "светлый режим", "light" } },
            new IslandCmd { Id = "chat", Title = "Открыть чат с нейросетью", Sub = "Ctrl+Alt+A", Glyph = "", Keys = new string[] { "чат", "claude", "клод", "ии" } },
            new IslandCmd { Id = "dictate", Title = "Диктовка: надиктовать и вставить", Sub = "Ctrl+Alt+D", Glyph = "", Keys = new string[] { "диктовка", "диктовать", "голосовой ввод", "голос", "voice" } },
            new IslandCmd { Id = "qr", Title = "Прочитать QR-код с экрана", Sub = "Ctrl+Alt+Q", Glyph = "", Keys = new string[] { "qr", "qr-код", "кьюар", "куар" } },
            new IslandCmd { Id = "record", Title = "Записать экран", Sub = "Ctrl+Alt+R", Glyph = "", Keys = new string[] { "запись экрана", "записать экран", "видеозапись", "record" } },
            new IslandCmd { Id = "snip", Title = "Снимок области", Sub = "Ctrl+Alt+S", Glyph = "", Keys = new string[] { "скриншот", "скрин", "снимок", "screenshot" } },
            new IslandCmd { Id = "color", Title = "Пипетка", Sub = "Ctrl+Alt+C", Glyph = "", Keys = new string[] { "пипетка", "цвет", "color" } },
        };

        // ------------------------------------------------------------ откуда программы
        // Ярлык из «Пуска», который не программа: удаление, справка, «прочти меня», сайт, служебные «Updater» и «Error
        // Reporter» установщиков; цель — страница, справка или текст
        static readonly System.Text.RegularExpressions.Regex HelpRx = new System.Text.RegularExpressions.Regex(
            @"(^|\s)(справка|help|documentation|документация|руководство|manual|website|веб-сайт|сайт|updater|error reporter|crash reporter|bug reporter)(\s|$)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        static readonly string[] SkipExt = { ".url", ".chm", ".txt", ".htm", ".html", ".pdf", ".rtf", ".hlp", ".md" };

        public static bool SkipShortcut(string name, string target)
        {
            if (IslandWindow.NotApp(name) || HelpRx.IsMatch(name ?? "")) return true;
            string ext = "";
            try { ext = System.IO.Path.GetExtension(target ?? "").ToLowerInvariant(); } catch { }
            return Array.IndexOf(SkipExt, ext) >= 0;
        }

        // Ключ программы — по ней считаются запуски и называются значки на диске: у ярлыка — его цель (нет цели — сам
        // ярлык), у программы магазина — AUMID
        public static string AppKey(string lnk, string target, string aumid)
        {
            if (!string.IsNullOrEmpty(aumid)) return "app:" + aumid.ToLowerInvariant();
            return "lnk:" + (string.IsNullOrEmpty(target) ? lnk ?? "" : target).ToLowerInvariant();
        }

        // Имя PNG значка на диске: 64-битный FNV-1a от ключа
        public static string IconFile(string key)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in key ?? "") { h ^= c; h *= 1099511628211UL; }
            return h.ToString("x16") + ".png";
        }

        // Размер панели по рабочей области экрана (в точках острова, до масштаба): около 720×520, не больше 60 % ширины
        // и 70 % высоты, не меньше 560×400 и не шире того, что вмещает окно острова (capW)
        public static Size PanelSize(double workW, double workH, double scale, double capW, double capH)
        {
            double k = scale > 0 ? scale : 1;
            double w = Math.Min(Math.Min(720, capW), workW * 0.6 / k);
            double h = Math.Min(Math.Min(520, capH), workH * 0.7 / k);
            return new Size(Math.Floor(Math.Max(560, w)), Math.Floor(Math.Max(400, h)));
        }

        // Аргумент query команды library.toggle: нет его или null — пустой запрос; строка — обрезанная по краям и не длиннее
        // 100 знаков; что-то другое — ошибка (false)
        public static bool QueryArg(object v, out string query)
        {
            query = "";
            if (v == null) return true;
            string s = v as string;
            if (s == null) return false;
            s = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
            query = s.Length > 100 ? s.Substring(0, 100) : s;
            return true;
        }

        // ------------------------------------------------------------ движение: остров ⇄ библиотека
        // Переход в библиотеку и обратно — в духе Fluent: плавное торможение без перелёта, открытие около 300 мс,
        // закрытие быстрее и сдержаннее — около 200 мс. Форма и слои едут на пружинах с критическим затуханием (C = 2√K):
        // такая пружина продолжает движение с того места и той скорости, где её застало повторное нажатие, и не
        // перелетает цель. Длительность — время, за которое пройдено 98 % пути
        public const double OpenMs = 300, CloseMs = 200;

        // Собственная частота пружины w (K = w², C = 2w), которая проходит 98 % пути за ms: (1 + u)·e^(−u) = 0,02 при u ≈ 5,83
        public static double CritW(double ms) { return 5.834 / (Math.Max(1, ms) / 1000.0); }

        // Какая доля пути остаётся у такой пружины, вышедшей из покоя, через t секунд: (1 + wt)·e^(−wt)
        public static double CritRemain(double w, double t) { double u = w * Math.Max(0, t); return (1 + u) * Math.Exp(-u); }

        // Пружина с критическим затуханием перелетает цель, только если уже летит к ней быстрее w·|отставание|.
        // Такую скорость срезаем до предельной — направление и плавность остаются, перелёта нет
        public static double NoOvershootV(double x, double target, double v, double w)
        {
            double e = x - target;
            if (e > 0 && v < -w * e) return -w * e;
            if (e < 0 && v > -w * e) return -w * e;
            return v;
        }

        // Кривая Fluent ease-out — cubic-bezier(0, 0, 0, 1). У неё x = s³ и y = 3s² − 2s³, поэтому y(x) = 3·x^(2/3) − 2x
        public static double FluentEase(double t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            return 3 * Math.Pow(t, 2.0 / 3.0) - 2 * t;
        }

        // Прозрачность слоя острова во время перехода по положению его пружины (0 — ушёл, 1 — на месте). Слой виден
        // только на последних 40 % пути: уходящий гаснет в первые кадры, новый проявляется, когда форма почти
        // раскрылась (или почти сжалась): двух слоёв сразу не бывает, а сетка не мелькает в узкой форме
        public static double LayerFade(double x)
        {
            double o = (x - 0.6) / 0.4;
            return o < 0 ? 0 : (o > 1 ? 1 : o);
        }

        // Масштаб содержимого библиотеки, пока растёт форма: по её ширине, чтобы края сетки не вылезали за края острова;
        // не мельче 0,75 (мельче содержимое и не видно — LayerFade)
        public static double ContentScale(double shapeW, double panelW)
        {
            if (panelW <= 0) return 1;
            double k = shapeW / panelW;
            return k < 0.75 ? 0.75 : (k > 1 ? 1 : k);
        }

        // Что сделать по команде library.toggle: Ignore, DoOpen или DoClose. sinceToggle — сколько мс прошло с прошлой
        // принятой команды, sinceAutoClose — с закрытия щелчком мимо, уходом фокуса или запуском (−1 — не было).
        // Дубль той же команды в пределах ToggleBounceMs — дребезг; быстрое «открыл — закрыл» (от 90 мс) работает.
        // Щелчок по кнопке полосы dock.txt сначала закрывает библиотеку «щелчком мимо», а через миг приходит её
        // команда — она не должна открыть библиотеку снова
        public const int Ignore = 0, DoOpen = 1, DoClose = 2;
        public const int ToggleBounceMs = 90, AutoCloseGuardMs = 300, DeactivateGuardMs = 300;

        public static int ToggleAction(bool open, int sinceToggle, int sinceAutoClose)
        {
            if (sinceToggle >= 0 && sinceToggle < ToggleBounceMs) return Ignore;
            if (!open && sinceAutoClose >= 0 && sinceAutoClose < AutoCloseGuardMs) return Ignore;
            return open ? DoClose : DoOpen;
        }

        // Окно острова потеряло фокус. Сразу после открытия это отголосок того, как библиотека забирала фокус у
        // переднего окна (LibFront), а не ваш уход — библиотеку не закрываем
        public static bool CloseOnDeactivate(int sinceOpen) { return sinceOpen < 0 || sinceOpen >= DeactivateGuardMs; }

        // Пружина формы почти дошла (меньше 1,5 точки и медленнее 60 точек в секунду): дальше — сразу на место
        public static bool TailSnap(double x, double target, double v) { return x != target && Math.Abs(x - target) < 1.5 && Math.Abs(v) < 60; }

        // Сколько мс прошло с отметки at (0 — отметки нет: −1)
        public static int Since(int at, int now) { return at == 0 ? -1 : Math.Max(0, unchecked(now - at)); }

        // Перечитывать ли список программ при открытии библиотеки. Полный сбор — сотни ярлыков, программы магазина и папки
        // игр, а набор программ меняется редко: заново — если списка ещё не собирали (scanAt = 0), с прошлого сбора прошло
        // RescanMs или отпечаток папок (LibStartStamp) стал другим — ярлык, игра или программа магазина появились или пропали.
        // Разница отметок меньше нуля — счётчик времени перевалил через край (раз в 24,9 суток): давно, перечитываем
        public const int RescanMs = 10 * 60 * 1000;
        public static bool RescanOnOpen(int scanAt, int now, long stampAtScan, long stampNow)
        {
            if (scanAt == 0) return true;
            int d = unchecked(now - scanAt);
            return d < 0 || d >= RescanMs || stampAtScan != stampNow;
        }

        // ------------------------------------------------------------ «Часто» и счётчики запусков
        // Запуски из библиотеки: «ключ*число|ключ*число». Ключи — пути и AUMID, «*» и «|» в них не бывает
        public static Dictionary<string, int> ParseRuns(string s)
        {
            var d = new Dictionary<string, int>();
            foreach (string part in (s ?? "").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = part.LastIndexOf('*'), n;
                if (i <= 0 || !int.TryParse(part.Substring(i + 1), out n) || n <= 0) continue;
                d[part.Substring(0, i)] = n;
            }
            return d;
        }

        // Обратно в строку; хранятся не больше 200 самых частых
        public static string FormatRuns(Dictionary<string, int> d)
        {
            var list = new List<KeyValuePair<string, int>>(d);
            list.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { int c = b.Value.CompareTo(a.Value); return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key); });
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count && i < 200; i++)
            {
                if (list[i].Key.IndexOf('|') >= 0 || list[i].Key.IndexOf('*') >= 0) continue;
                if (sb.Length > 0) sb.Append('|');
                sb.Append(list[i].Key).Append('*').Append(list[i].Value);
            }
            return sb.ToString();
        }

        // Ряд «Часто»: до max программ, которые чаще всего запускали из библиотеки; поровну — по имени
        public static List<LibItem> Frequent(IList<LibItem> apps, Dictionary<string, int> runs, int max)
        {
            var res = new List<LibItem>();
            foreach (LibItem it in apps) { int n; if (runs.TryGetValue(it.Key, out n) && n > 0) res.Add(it); }
            res.Sort(delegate(LibItem a, LibItem b)
            {
                int c = runs[b.Key].CompareTo(runs[a.Key]);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            if (res.Count > max) res.RemoveRange(max, res.Count - max);
            return res;
        }

        // ------------------------------------------------------------ «Закреплено» и «Недавние»
        // Закреплённые (libPins) и недавно запущенные (libRecent) — ключи программ (AppKey) через «|», по порядку.
        // Повторы и пустые пропускаются
        public static List<string> ParseKeys(string s)
        {
            var res = new List<string>();
            foreach (string part in (s ?? "").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string k = part.Trim();
                if (k.Length > 0 && !res.Contains(k)) res.Add(k);
            }
            return res;
        }

        public static string FormatKeys(IList<string> keys)
        {
            var sb = new StringBuilder();
            var seen = new HashSet<string>();
            foreach (string k in keys)
            {
                if (string.IsNullOrEmpty(k) || k.IndexOf('|') >= 0 || !seen.Add(k)) continue;
                if (sb.Length > 0) sb.Append('|');
                sb.Append(k);
            }
            return sb.ToString();
        }

        // Закрепить или открепить: новое закрепление встаёт в конец — раздел идёт в порядке закрепления
        public static List<string> TogglePin(IList<string> pins, string key)
        {
            var res = new List<string>(pins);
            if (!res.Remove(key)) res.Add(key);
            return res;
        }

        // Ключи по порядку → программы. Программы с ключом нет в списке (удалили, диск отключён) — тихо пропускается,
        // а сам ключ остаётся в настройках: вернётся программа — вернётся и закрепление
        public static List<LibItem> ByKeys(IList<LibItem> apps, IList<string> keys, int max, ICollection<string> skip)
        {
            var by = new Dictionary<string, LibItem>();
            foreach (LibItem it in apps) if (!by.ContainsKey(it.Key)) by[it.Key] = it;
            var res = new List<LibItem>();
            foreach (string k in keys)
            {
                LibItem it;
                if (res.Count >= max) break;
                if (skip != null && skip.Contains(k) || !by.TryGetValue(k, out it)) continue;
                res.Add(it);
            }
            return res;
        }

        // Запуск из библиотеки: программа встаёт первой в «Недавних»; хранятся до 20 последних (показываются 8 —
        // запас на случай, если какие-то из них пропадут)
        public const int RecentKeep = 20, RecentShow = 8;

        public static List<string> PushRecent(IList<string> recent, string key)
        {
            var res = new List<string>(recent);
            res.Remove(key);
            res.Insert(0, key);
            if (res.Count > RecentKeep) res.RemoveRange(RecentKeep, res.Count - RecentKeep);
            return res;
        }

        // Плавная прокрутка колёсиком: щелчок колеса (120) — WheelPx точек. Каждый кадр путь сокращается по экспоненте:
        // это то же торможение без перелёта, что и ease-out, и 95 % пути проходится за 200 мс (e^(−15·0,2) ≈ 0,05)
        public const double WheelPx = 100;

        public static double WheelStep(double pos, double target, double dt)
        {
            double d = target - pos;
            if (Math.Abs(d) < 0.5) return target;
            double k = 1 - Math.Exp(-15 * Math.Max(0, Math.Min(0.05, dt)));
            return pos + d * k;
        }

        // Tab — к первому пункту следующего раздела (по кругу), Shift+Tab — к началу текущего, а от него — предыдущего.
        // sections — номера первых пунктов разделов по возрастанию
        public static int NextSection(IList<int> sections, int sel, bool back, int count)
        {
            if (count <= 0) return 0;
            if (sections == null || sections.Count == 0) return back ? 0 : Math.Min(count - 1, sel);
            int cur = 0;
            for (int i = 0; i < sections.Count; i++) if (sections[i] <= sel) cur = i;
            int to;
            if (!back) to = cur + 1 < sections.Count ? sections[cur + 1] : sections[0];
            else if (sel > sections[cur]) to = sections[cur];
            else to = cur > 0 ? sections[cur - 1] : sections[sections.Count - 1];
            return Math.Max(0, Math.Min(count - 1, to));
        }

        // Программы без тех, что уже показаны выше (закреплённые не повторяются в группах)
        public static List<LibItem> Without(IList<LibItem> apps, ICollection<string> keys)
        {
            var res = new List<LibItem>();
            foreach (LibItem it in apps) if (!keys.Contains(it.Key)) res.Add(it);
            return res;
        }

        // ------------------------------------------------------------ игры и ярлыки
        static readonly System.Text.RegularExpressions.Regex SteamRx = new System.Text.RegularExpressions.Regex(@"steam://(?:rungameid|run)/(\d{1,10})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex AppLaunchRx = new System.Text.RegularExpressions.Regex(@"(?:^|\s)-applaunch\s+(\d{1,10})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // Номер игры Steam, которую запускает ярлык: steam://rungameid/<n> (или steam://run/<n>) в цели или аргументах,
        // либо steam.exe -applaunch <n>. Пусто — ярлык не про игру Steam
        public static string SteamRunId(string target, string args)
        {
            var m = SteamRx.Match((target ?? "") + " " + (args ?? ""));
            if (m.Success) return m.Groups[1].Value;
            string exe = "";
            try { exe = System.IO.Path.GetFileName(target ?? "").ToLowerInvariant(); } catch { }
            if (exe == "steam.exe") { m = AppLaunchRx.Match(args ?? ""); if (m.Success) return m.Groups[1].Value; }
            return "";
        }

        // Путь из IconLocation ярлыка («%ProgramFiles%\Foo\foo.ico,0» → «C:\Program Files\Foo\foo.ico»); «,0» и пусто — ""
        public static string IconLocPath(string loc)
        {
            string s = (loc ?? "").Trim();
            int comma = s.LastIndexOf(',');
            if (comma >= 0)
            {
                int n;
                if (int.TryParse(s.Substring(comma + 1).Trim(), out n)) s = s.Substring(0, comma);
            }
            s = s.Trim().Trim('"');
            try { return Environment.ExpandEnvironmentVariables(s); } catch { return s; }
        }

        // Программа обновилась и переехала, а ярлык смотрит на старое место — так у программ, что ставятся в профиль
        // и обновляются сами: Squirrel (FACEIT, Discord: …\FACEIT\FACEIT.exe → …\FACEIT\app-2.8.0\FACEIT.exe) и папки
        // версий (Roblox через Bloxstrap: …\Versions\version-старая\RobloxPlayerBeta.exe → …\Versions\version-новая\…).
        // Ищем файл с тем же именем в соседних папках — на уровне папки ярлыка и на уровень выше, свежий первым.
        // Файл на месте — он сам; ничего не нашлось — ""
        public static string MovedTarget(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return "";
                if (System.IO.File.Exists(path)) return path;
                string name = System.IO.Path.GetFileName(path);
                string dir = System.IO.Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(dir)) return "";
                string best = ""; DateTime bestAt = DateTime.MinValue;
                for (int up = 0; up < 2 && !string.IsNullOrEmpty(dir); up++, dir = System.IO.Path.GetDirectoryName(dir))
                {
                    if (!System.IO.Directory.Exists(dir) || System.IO.Path.GetPathRoot(dir) == dir) continue;
                    string[] subs;
                    try { subs = System.IO.Directory.GetDirectories(dir); } catch { continue; }
                    if (subs.Length > 300) continue;   // большая общая папка (Program Files): не перебираем
                    foreach (string sub in subs)
                    {
                        string f = System.IO.Path.Combine(sub, name);
                        if (!System.IO.File.Exists(f)) continue;
                        DateTime at = System.IO.File.GetLastWriteTimeUtc(f);
                        if (best.Length == 0 || at > bestAt) { best = f; bestAt = at; }
                    }
                    if (best.Length > 0) return best;
                }
            }
            catch { }
            return "";
        }

        static readonly System.Text.RegularExpressions.Regex NotGameExeRx = new System.Text.RegularExpressions.Regex(
            @"unins|uninst|setup|install|redist|vc_?redist|vcredist|dxsetup|directx|dotnet|ue4prereq|prereq|crash|report|helper|easyanticheat|battleye|^eac|launcherpatcher|updater|cleanup",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        // Какой exe в папке игры — сама игра (для значка, когда Steam своего не дал): не установщик, не отчёт об ошибках,
        // не античит; похожий названием на игру или её папку — первым, иначе самый крупный. files — путь и размер
        public static string GameExe(IList<KeyValuePair<string, long>> files, string name, string installDir)
        {
            string best = ""; int bestScore = -1; long bestSize = -1;
            foreach (var f in files)
            {
                string exe = "";
                try { exe = System.IO.Path.GetFileNameWithoutExtension(f.Key); } catch { }
                if (exe.Length == 0 || NotGameExeRx.IsMatch(exe)) continue;
                string plain = Norm(exe).Replace(" ", "").Replace("_", "").Replace("-", "");
                string n1 = Norm(name).Replace(" ", ""), n2 = Norm(installDir).Replace(" ", "");
                int score = plain.Length > 0 && (n1.StartsWith(plain) || n2.StartsWith(plain) || plain.StartsWith(n2) && n2.Length > 0) ? 1 : 0;
                if (score > bestScore || score == bestScore && f.Value > bestSize) { best = f.Key; bestScore = score; bestSize = f.Value; }
            }
            return best;
        }

        // ------------------------------------------------------------ группы
        public static readonly string[] GroupNames = { "Общение", "Игры", "Разработка", "Творчество", "Утилиты", "Другое" };

        // Слова, по которым программа попадает в группу: начало слова в названии, в имени файла программы, в AUMID
        // или в папке «Пуска» (там у установщиков свои папки: «Steam», «JetBrains», «Служебные — Windows»)
        static readonly string[][] GroupWords =
        {
            new string[] { "telegram", "discord", "whatsapp", "viber", "skype", "slack", "teams", "zoom", "signal", "thunderbird", "outlook", "почта", "mail", "messenger", "element", "mattermost", "vesktop", "ayugram", "kotatogram", "vk", "вконтакте", "контакты", "люди", "people", "phone link", "связь с телефоном", "teamspeak", "mumble" },
            new string[] { "steam", "epic games", "gog", "battle.net", "ubisoft", "ea", "origin", "riot", "minecraft", "xbox", "roblox", "playnite", "game", "games", "игры", "игра", "lutris", "heroic", "faceit", "valorant", "league of legends", "solitaire", "пасьянс" },
            new string[] { "visual studio", "code", "vscode", "jetbrains", "rider", "intellij", "pycharm", "webstorm", "clion", "goland", "datagrip", "android studio", "git", "github", "powershell", "terminal", "терминал", "командная строка", "cmd", "node", "node.js", "python", "docker", "postman", "wsl", "ubuntu", "debian", "sublime", "notepad++", "cursor", "windsurf", "claude", "fork", "wireshark", "putty", "winscp", "heidisql", "dbeaver", "insomnia", "bruno", "zed", "neovim", "vim", "emacs", "unity hub", "developer", "разработ*" },
            new string[] { "photoshop", "illustrator", "premiere", "after effects", "lightroom", "audition", "figma", "blender", "gimp", "krita", "inkscape", "paint", "obs", "obs studio", "davinci", "resolve", "audacity", "fl studio", "ableton", "reaper", "capcut", "affinity", "clip studio", "unity", "unreal", "godot", "aseprite", "clipchamp", "фотографии", "photos", "камера", "camera", "media player", "медиаплеер", "spotify", "music", "музыка", "vlc", "kdenlive", "shotcut", "handbrake", "canva", "paint.net" },
            new string[] { "7-zip", "winrar", "everything", "powertoys", "ccleaner", "калькулятор", "calculator", "блокнот", "notepad", "проводник", "explorer", "диспетчер", "task manager", "панель управления", "control panel", "параметры", "settings", "snipping", "ножницы", "cpu-z", "gpu-z", "hwinfo", "afterburner", "rufus", "revo", "sharex", "autohotkey", "служебные", "средства", "администрирование", "windows tools", "accessibility", "специальные возможности", "монитор ресурсов", "редактор реестра", "regedit", "очистка", "defrag", "дефрагментация", "восстановление", "recovery", "windows security", "безопасность windows", "часы", "clock", "notepad", "wordpad", "лупа", "magnifier", "экранная клавиатура", "on-screen keyboard", "remote desktop", "удалённ*", "подключение к удалённому рабочему столу", "dev.txt", "kapsula", "core.txt", "anydesk", "teamviewer", "bitwarden", "keepass", "1password", "qbittorrent", "utorrent", "nvidia", "amd software", "logitech", "razer", "corsair", "wallpaper engine", "translucenttb" },
        };

        // Слово (или несколько слов) целиком: «ea» находит «EA app», но не «EarTrumpet». Слово со «*» на конце — начало
        // слова: «разработ*» — «Средства разработки»
        public static bool HasWord(string text, string word)
        {
            bool stem = word.EndsWith("*");
            string w = stem ? word.Substring(0, word.Length - 1) : word;
            if (w.Length == 0 || string.IsNullOrEmpty(text)) return false;
            for (int i = text.IndexOf(w, StringComparison.Ordinal); i >= 0; i = text.IndexOf(w, i + 1, StringComparison.Ordinal))
            {
                bool startOk = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
                int end = i + w.Length;
                bool endOk = stem || end >= text.Length || !char.IsLetterOrDigit(text[end]);
                if (startOk && endOk) return true;
            }
            return false;
        }

        // Группа программы — по названию, файлу программы, AUMID и папке «Пуска»; ничего не подошло — «Другое»
        public static string Group(string name, string target, string aumid, string folder)
        {
            string n = Norm(name), f = Norm(folder), a = Norm(aumid), exe = "";
            try { exe = Norm(System.IO.Path.GetFileNameWithoutExtension(target ?? "")); } catch { }
            for (int g = 0; g < GroupWords.Length; g++)
                foreach (string w in GroupWords[g])
                    { string nw = Norm(w); if (HasWord(n, nw) || exe.Length > 0 && HasWord(exe, nw)) return GroupNames[g]; }
            // по названию не вышло — по папке установщика и по AUMID (Microsoft.WindowsCalculator…, Microsoft.ZuneMusic…)
            for (int g = 0; g < GroupWords.Length; g++)
                foreach (string w in GroupWords[g])
                {
                    string nw = Norm(w), bare = nw.TrimEnd('*').Replace(" ", "");
                    if (f.Length > 0 && HasWord(f, nw) || a.Length > 0 && bare.Length >= 4 && a.Contains(bare)) return GroupNames[g];
                }
            return GroupNames[GroupNames.Length - 1];
        }

        // Программы по группам в порядке GroupNames, внутри — по имени; пустых групп нет
        public static List<KeyValuePair<string, List<LibItem>>> Groups(IList<LibItem> apps)
        {
            var by = new Dictionary<string, List<LibItem>>();
            foreach (LibItem it in apps)
            {
                string g = it.Group.Length > 0 && Array.IndexOf(GroupNames, it.Group) >= 0 ? it.Group : Group(it.Name, it.Target, it.Aumid, it.Folder);
                List<LibItem> l;
                if (!by.TryGetValue(g, out l)) { l = new List<LibItem>(); by[g] = l; }
                l.Add(it);
            }
            var res = new List<KeyValuePair<string, List<LibItem>>>();
            foreach (string g in GroupNames)
            {
                List<LibItem> l;
                if (!by.TryGetValue(g, out l)) continue;
                l.Sort(delegate(LibItem x, LibItem y) { return string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase); });
                res.Add(new KeyValuePair<string, List<LibItem>>(g, l));
            }
            return res;
        }

        // Для проверок: группы через «;», программы в группе через «,» — «Игры:Steam,Minecraft;Утилиты:Блокнот»
        public static string GroupsText(IList<LibItem> apps)
        {
            var sb = new StringBuilder();
            foreach (var g in Groups(apps))
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(g.Key).Append(':');
                for (int i = 0; i < g.Value.Count; i++) { if (i > 0) sb.Append(','); sb.Append(g.Value[i].Name); }
            }
            return sb.ToString();
        }

        // Строка списка программ на диске и обратно: поля через табуляцию. Седьмое поле — заданная группа (игры), восьмое —
        // откуда значок (найденный exe игры). В списках прежних версий их нет — тогда группа по названию, а exe ищется заново
        public static string ToLine(LibItem it)
        {
            return string.Join("\t", new string[] { it.Key, it.Name, it.Path, it.Target, it.Aumid, it.Folder, it.Group ?? "", it.Icon ?? "" });
        }

        public static LibItem FromLine(string line)
        {
            string[] p = (line ?? "").Split('\t');
            if (p.Length < 6 || p[0].Length == 0 || p[1].Length == 0) return null;
            return new LibItem { Kind = App, Key = p[0], Name = p[1], Path = p[2], Target = p[3], Aumid = p[4], Folder = p[5], Group = p.Length > 6 ? p[6] : "", Icon = p.Length > 7 ? p[7] : "" };
        }
    }

    partial class IslandWindow
    {
        // ================================================================ библиотека программ (state 5)
        public string TestLibrary;     // ключ --library [запрос]: открыть библиотеку через пару секунд
        public bool TestLibHalf;       // ключ --libraryhalf: остановить перетекание на середине — для снимка
        public bool TestLibRun;        // ключ --libraryrun запрос: открыть и «нажать Enter» (с KAPSULA_TEST_NOLAUNCH — без запуска)
        static readonly bool LibNoLaunch = Environment.GetEnvironmentVariable("KAPSULA_TEST_NOLAUNCH") == "1";

        Grid libHost;
        ScaleTransform libScale = new ScaleTransform(1, 1);
        TextBox libBox;
        TextBlock libHint;
        ScrollViewer libScroll;
        StackPanel libList;
        double libW = 680, libH = 520;
        const double LibTileH = 100;

        List<LibItem> libApps = new List<LibItem>();                        // программы этого компьютера
        Dictionary<string, ImageSource> libIcons = new Dictionary<string, ImageSource>();
        List<LibItem> libShown = new List<LibItem>();                       // что сейчас на экране, по порядку
        List<Border> libCells = new List<Border>();
        List<List<int>> libRows = new List<List<int>>();                    // ряды сетки: номера пунктов libShown
        List<FrameworkElement> libBlocks = new List<FrameworkElement>();    // заголовки и ряды — проявляются по очереди
        int libSel;
        int libPrev;                    // что было на острове до библиотеки: туда и возвращаемся
        IntPtr libPrevFg;               // окно, в котором вы работали: Esc возвращает ему фокус
        bool libBtnDown, libFrozen, libScanning, libStamping;
        int libScanAt;
        long libStamp;                  // отпечаток папок «Пуска», игр и магазина на момент прошлого сбора (LibStartStamp, Lib.RescanOnOpen)
        int libOpenAt, libToggleAt, libAutoCloseAt;   // Environment.TickCount | 1; 0 — не было
        int libTune;                    // пружины перехода: 0 — обычные (характер анимаций), 1 — открытие, 2 — закрытие
        bool libScanPending;            // список поменялся, пока библиотека раскрывалась: перерисуем, когда встанет
        List<Image> libImgs = new List<Image>();   // значки плиток по порядку libShown (у строк списка — null)
        List<int> libSections = new List<int>();   // где начинаются разделы (группы, виды результатов) — для Tab
        bool libMenuOpen;               // открыто меню плитки: уход фокуса и щелчок мимо библиотеку не закрывают
        public bool TestLibMenu;        // ключ --librarymenu: открыть и показать меню первой плитки — для снимка

        static string LibDir { get { return System.IO.Path.Combine(Store.Dir, "library"); } }

        void BuildLibrary()
        {
            libHost = new Grid { Width = libW, Height = libH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, RenderTransform = libScale, RenderTransformOrigin = new Point(0.5, 0), Opacity = 0, IsHitTestVisible = false };
            var g = new Grid { Margin = new Thickness(20, 8, 20, 12) };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            // строка поиска — как у строки ввода острова: лупа, подсказка и поле
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.Children.Add(new TextBlock { Text = "", FontFamily = Icons, FontSize = 18, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center });
            libHint = new TextBlock { Text = "Программа или параметр Windows", Foreground = Faint, FontSize = 19, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Margin = new Thickness(2, 0, 0, 1), TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(libHint, 1); top.Children.Add(libHint);
            libBox = MakeTextBox(false);
            libBox.FontSize = 19; libBox.FontWeight = FontWeights.Light;
            // закрывающаяся библиотека (state уже не 5) ввод не принимает и разметку не трогает
            libBox.TextChanged += delegate { libHint.Visibility = libBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (state != 5) return; libSel = 0; RenderLibrary(); };
            libBox.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (LibKey(e.Key)) e.Handled = true; };
            Grid.SetColumn(libBox, 1); top.Children.Add(libBox);
            g.Children.Add(top);
            libList = new StackPanel { Margin = new Thickness(0, 2, 0, 8) };
            libScroll = new ScrollViewer { Content = libList, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Margin = new Thickness(-6, 0, -6, 0), Padding = new Thickness(6, 0, 6, 0) };
            Grid.SetRow(libScroll, 1);
            libScroll.PreviewMouseWheel += LibWheel;
            g.Children.Add(libScroll);
            libHost.Children.Add(g);
        }

        // ---- открыть и закрыть

        // Команда хаба library.toggle и повторное нажатие: закрыта — открыть (с запросом, если он есть), открыта — закрыть.
        // Возвращает, открыта ли библиотека после этого
        public bool ToggleLibrary(string query)
        {
            int now = Environment.TickCount;
            int act = Lib.ToggleAction(state == 5, Lib.Since(libToggleAt, now), Lib.Since(libAutoCloseAt, now));
            if (act == Lib.Ignore) return state == 5;
            libToggleAt = now | 1;
            if (act == Lib.DoClose) { CloseLibrary(true); return false; }
            OpenLibrary(query);
            return state == 5;
        }

        // Окно острова потеряло фокус (Deactivated): библиотека закрывается, если это не отголосок её же открытия
        bool LibDeactivated()
        {
            if (state != 5 || ForceOpen != -1) return false;
            if (libMenuOpen) return true;   // фокус ушёл к меню плитки — библиотека остаётся
            if (!Lib.CloseOnDeactivate(Lib.Since(libOpenAt, Environment.TickCount))) return true;
            CloseLibrary(false);
            return false;
        }

        public void OpenLibrary(string query)
        {
            if (state == 5)
            {
                if (!string.IsNullOrEmpty(query)) { libBox.Text = query; libBox.CaretIndex = libBox.Text.Length; }
                return;
            }
            libPrev = state;
            // из строки ввода окно, в котором вы работали, переходит к библиотеке: закрываясь, строка вернула бы ему фокус
            IntPtr fg = state == 4 && prevFg != IntPtr.Zero ? prevFg : Native.GetForegroundWindow();
            prevFg = IntPtr.Zero;
            libPrevFg = fg == hwnd ? IntPtr.Zero : fg;
            Size sz = Lib.PanelSize(WorkDip().Width, WorkDip().Height, Scale, BaseW - 24, BaseH - 40);
            libW = sz.Width; libH = sz.Height;
            libHost.Width = libW; libHost.Height = libH;
            // нижний ряд, ушедший под край, тает, а не обрезается по живому
            var mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            double fadeAt = Math.Max(0.5, 1 - 22 / Math.Max(100, libH - 72));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 0));
            mask.GradientStops.Add(new GradientStop(Colors.Black, fadeAt));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            libScroll.OpacityMask = mask;
            // разметка готова до первого кадра: сетка уже стоит в полный размер и только проявляется (LayerFade)
            libBox.IsReadOnly = false;
            libBox.Text = query ?? "";
            libBox.CaretIndex = libBox.Text.Length;
            libSel = 0;
            libScanPending = false;
            RenderLibrary();
            LibWheelStop();
            libScroll.ScrollToTop();
            libHost.UpdateLayout();
            libBtnDown = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;   // щелчок, которым открыли, — не «щелчок мимо»
            libOpenAt = Environment.TickCount | 1;
            SetState(5);   // пружины перехода (LibTune) — уже здесь, из того места и с той скоростью, где застало нажатие
            if (TestLibHalf)
            {
                // проверочный снимок середины перетекания: пружины формы и слоёв — на полпути, дальше не идут
                foreach (Spring sp in LibSprings()) { sp.X += (sp.Target - sp.X) * 0.5; sp.V = 0; }
                libFrozen = true;
                ApplyFrame();
            }
            else if (LibStill()) LibSnap();
            // клавиатура — у строки поиска. Проверочная копия фокус не забирает: вы в это время работаете
            if (!Capturable) LibFront();
            if (!GifRec) { libBox.Focus(); Keyboard.Focus(libBox); }   // запись сцены (Scenes.cs) набирает сама и фокус не трогает
            LibCascade();
            LibRescanOnOpen();
        }

        // Список перечитывается в фоне, когда форма уже раскрылась, — если пора (Lib.RescanOnOpen): прошло 10 минут или
        // поменялись ярлыки «Пуска», игры Steam и Epic или программы магазина. Отпечаток папок снимается в фоне: это обход
        // папок без чтения ярлыков (LibStartStamp)
        void LibRescanOnOpen()
        {
            if (Demo || libScanning || libStamping) return;
            int at = libScanAt;
            long was = libStamp;
            if (Lib.RescanOnOpen(at, Environment.TickCount, was, was)) { LibScanSoon(450); return; }
            libStamping = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                long now = was;
                try { now = LibStartStamp(); } catch { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    libStamping = false;
                    if (libScanAt == at && Lib.RescanOnOpen(at, Environment.TickCount, was, now))
                        LibScanSoon(Math.Max(50, 450 - Math.Max(0, Lib.Since(libOpenAt, Environment.TickCount))));
                }));
            });
        }

        // Отпечаток мест, откуда берётся список программ. Папки «Пуска» (все ярлыки) — со всеми подпапками. Без обхода
        // вглубь: steamapps каждой библиотеки Steam (появился или пропал appmanifest_*.acf), манифесты Epic Games и
        // %LOCALAPPDATA%\Packages — у каждой установленной программы магазина там своя папка, а ярлыка в «Пуске» у неё нет
        static long LibStartStamp()
        {
            var flat = new List<string>();
            try { foreach (string lib in Steam.Libraries()) flat.Add(System.IO.Path.Combine(lib, "steamapps")); } catch { }
            try { flat.Add(Epic.ManifestDir()); } catch { }
            try { flat.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages")); } catch { }
            return SourcesStamp(new string[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs), Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) }, flat.ToArray());
        }

        // Отпечаток набора папок: deep — со всеми подпапками (DirStamp), flat — только сама папка (DirTime)
        public static long SourcesStamp(string[] deep, string[] flat)
        {
            long h = 17;
            foreach (string d in deep) h = unchecked(h * 31 + DirStamp(d));
            foreach (string d in flat) h = unchecked(h * 31 + DirTime(d));
            return h;
        }

        // Время изменения одной папки, без подпапок: файл в ней появился, пропал или переименован — время другое. 0 — папки нет
        public static long DirTime(string dir)
        {
            try { return !string.IsNullOrEmpty(dir) && System.IO.Directory.Exists(dir) ? System.IO.Directory.GetLastWriteTimeUtc(dir).Ticks : 0; }
            catch { return 0; }
        }

        // Отпечаток папки со всеми подпапками (вглубь — как WalkLnk). Файл в папке появился, пропал или переименован — у неё
        // меняется время изменения, и отпечаток становится другим. Сами файлы не читаются
        public static long DirStamp(string dir)
        {
            long h = 17;
            DirStampWalk(dir, ref h, 0);
            return h;
        }

        static void DirStampWalk(string dir, ref long h, int depth)
        {
            if (depth > 6 || string.IsNullOrEmpty(dir)) return;
            string[] subs;
            try
            {
                if (!System.IO.Directory.Exists(dir)) return;
                h = unchecked(h * 31 + System.IO.Directory.GetLastWriteTimeUtc(dir).Ticks);
                subs = System.IO.Directory.GetDirectories(dir);
            }
            catch { return; }
            h = unchecked(h * 31 + subs.Length);
            foreach (string s in subs)
            {
                try { if ((System.IO.File.GetAttributes(s) & System.IO.FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                DirStampWalk(s, ref h, depth + 1);
            }
        }

        // restoreFocus — вернуть фокус окну, где вы работали (Esc, повторная команда); после запуска программы и щелчка
        // мимо он и так уходит туда, куда нужно
        void CloseLibrary(bool restoreFocus)
        {
            if (state != 5) return;
            // карточка, которая ещё не отжила своё, возвращается; остальное (музыка, звонок, встреча) видно в капсуле
            int back = libPrev == 3 && unchecked(cardUntil - Environment.TickCount) > 0 ? 3 : 0;
            IntPtr fg = restoreFocus ? libPrevFg : IntPtr.Zero;
            libPrevFg = IntPtr.Zero;
            if (!restoreFocus) libAutoCloseAt = Environment.TickCount | 1;   // щелчок мимо, уход фокуса, запуск
            libBox.IsReadOnly = true;   // закрывается — набор больше не принимается
            SetState(back);
            if (LibStill()) LibSnap();
            Keyboard.ClearFocus();
            SetNoActivate(true);
            if (fg != IntPtr.Zero) Native.SetForegroundWindow(fg);
        }

        Spring[] LibSprings()
        {
            var l = new List<Spring> { sw, sh, sr };
            l.AddRange(so);
            return l.ToArray();
        }

        // «Меньше движения» или анимации Windows выключены — панель встаёт сразу, без перетекания
        bool LibStill() { return Still; }

        void LibSnap()
        {
            foreach (Spring sp in LibSprings()) { sp.X = sp.Target; sp.V = 0; }
            ApplyFrame();
        }

        // Пружины перехода в библиотеку и обратно (зовёт SetState): mode 1 — открытие, 2 — закрытие, 0 — снова обычные
        // пружины выбранного характера анимаций. Положение и скорость остаются: прерванное движение продолжается,
        // а скорость, с которой оно перелетело бы цель, срезается (Lib.NoOvershootV). Остальные режимы острова не трогаем
        void LibTune(int mode)
        {
            libTune = mode;
            if (mode == 0) { ApplySpringMotion(MotionStyle); return; }
            double w = Lib.CritW(mode == 1 ? Lib.OpenMs : Lib.CloseMs);
            foreach (Spring sp in LibSprings()) { sp.K = w * w; sp.C = 2 * w; sp.V = Lib.NoOvershootV(sp.X, sp.Target, sp.V, w); }
        }

        bool LibSettled()
        {
            foreach (Spring sp in LibSprings()) if (sp.V != 0 || sp.X != sp.Target) return false;
            return true;
        }

        // Каждый кадр анимации (FrameStep): переход закончился — обычные пружины; список, обновившийся во время
        // раскрытия, перерисовывается, когда библиотека встала. Хвост пружины формы в последние полторы точки глазу не
        // виден, а тянется ещё треть секунды: форма встаёт на место сразу (Lib.TailSnap)
        void LibFrameCheck()
        {
            if (libTune == 0) return;
            foreach (Spring sp in new Spring[] { sw, sh, sr })
                if (Lib.TailSnap(sp.X, sp.Target, sp.V)) { sp.X = sp.Target; sp.V = 0; }
            if (!LibSettled()) return;
            if (state != 5) { LibTune(0); return; }
            if (libScanPending) { libScanPending = false; LibRerender(); }
        }

        // Перерисовать открытую библиотеку с новым списком: запрос остаётся, выбор — на том же месте, если хватает
        void LibRerender()
        {
            int keep = libSel;
            RenderLibrary();
            libSel = Math.Min(keep, Math.Max(0, libShown.Count - 1));
            LibPaint();
        }

        // Новые значки при том же списке — прямо в плитки, без перестройки сетки: ничего не прыгает
        void LibRefreshIcons()
        {
            for (int i = 0; i < libImgs.Count && i < libShown.Count; i++)
                if (libImgs[i] != null) libImgs[i].Source = LibIcon(libShown[i]);
        }

        // Проверочный снимок кадров перехода (KAPSULA_TEST_FRAMES=<папка>): каждые ~33 мс — PNG окна острова и строка
        // с положением пружин в frames.txt. Только для проверок, обычный запуск сюда не заходит
        static readonly string LibFramesDir = Environment.GetEnvironmentVariable("KAPSULA_TEST_FRAMES");
        static readonly object LibFramesLock = new object();
        int libFrameN, libFrameAt, libFrameT0;

        void LibFrameShot()
        {
            if (string.IsNullOrEmpty(LibFramesDir) || state != 5 && libTune == 0) return;
            int now = Environment.TickCount;
            if (libFrameAt != 0 && unchecked(now - libFrameAt) < 30) return;
            if (libFrameT0 == 0) libFrameT0 = now | 1;
            libFrameAt = now | 1;
            try
            {
                root.UpdateLayout();
                int pw = (int)Math.Ceiling(BaseW), ph = (int)Math.Ceiling(Math.Min(BaseH, libH + 40));
                var rt = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
                rt.Render(root);
                rt.Freeze();
                int n = libFrameN++;
                string line = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:000}\t{1}\tstate={2}\ttune={3}\tw={4:0.0}\th={5:0.0}\tr={6:0.0}\tso0={7:0.000}\tso5={8:0.000}\tlib={9:0.00}\tscale={10:0.000}\r\n",
                    n, unchecked(now - libFrameT0), state, libTune, sw.X, sh.X, sr.X, so[0].X, so[5].X, libHost.Opacity, libScale.ScaleX);
                string dir = LibFramesDir;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        System.IO.Directory.CreateDirectory(dir);
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(rt));
                        using (var fs = System.IO.File.Create(System.IO.Path.Combine(dir, "f_" + n.ToString("000") + ".png"))) enc.Save(fs);
                        lock (LibFramesLock) System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "frames.txt"), line);
                    }
                    catch { }
                });
            }
            catch { }
        }

        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        // Окно острова обычно не активируется. Библиотеке нужна клавиатура: снимаем запрет и выходим вперёд. Команда
        // пришла по хабу, а не от вашего нажатия, поэтому Windows может не отдать фокус — тогда ненадолго
        // присоединяемся к очереди ввода переднего окна (запрет вернётся при закрытии — CloseLibrary)
        void LibFront()
        {
            SetNoActivate(false);
            Activate();
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == hwnd || hwnd == IntPtr.Zero) return;
            uint ft = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, IntPtr.Zero) : 0, me = GetCurrentThreadId();
            bool joined = ft != 0 && ft != me && AttachThreadInput(me, ft, true);
            try { BringWindowToTop(hwnd); Native.SetForegroundWindow(hwnd); Activate(); }
            finally { if (joined) AttachThreadInput(me, ft, false); }
        }

        // Щелчок мимо библиотеки закрывает её (просто уход курсора — нет). Окно могло и не получить фокус — поэтому
        // смотрим на саму кнопку мыши, как игровой режим (GamerDoubleClick). Зовётся из UpdateHover
        void LibHover(double x, double y, double cx)
        {
            bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
            bool pressed = down && !libBtnDown;
            libBtnDown = down;
            if (!pressed || libMenuOpen) return;   // щелчок по меню плитки — не «мимо»
            bool inside = Math.Abs(x - cx) <= sw.X / 2 + 4 && y >= -2 && y <= sh.X + 4;
            if (!inside) CloseLibrary(false);
        }

        // ---- клавиши строки поиска

        // Стрелки — по сетке, PageUp/PageDown — на экран вверх и вниз, Ctrl+Home/Ctrl+End — к первому и последнему
        // (просто Home и End остаются строке поиска), Tab/Shift+Tab — к следующему и предыдущему разделу, Enter —
        // запустить, Ctrl+Enter — открыть папку, Ctrl+P — закрепить или открепить, Esc — закрыть
        bool LibKey(Key k)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            switch (k)
            {
                case Key.Left: LibMove(-1, 0); return true;
                case Key.Right: LibMove(1, 0); return true;
                case Key.Up: LibMove(0, -1); return true;
                case Key.Down: LibMove(0, 1); return true;
                case Key.PageUp: LibMove(0, -LibPageRows()); return true;
                case Key.PageDown: LibMove(0, LibPageRows()); return true;
                case Key.Home: if (!ctrl) return false; LibSelect(0); return true;
                case Key.End: if (!ctrl) return false; LibSelect(libShown.Count - 1); return true;
                case Key.Tab: LibSelect(Lib.NextSection(libSections, libSel, shift, libShown.Count)); return true;
                case Key.P: if (!ctrl) return false; LibTogglePin(libSel); return true;
                case Key.Enter: LibRun(libSel, ctrl); return true;
                case Key.Escape: CloseLibrary(true); return true;
            }
            return false;
        }

        // ---- плавная прокрутка колёсиком: щелчок колеса — около 100 точек, путь доезжает с торможением (Lib.WheelStep)
        double libWheelPos, libWheelTarget;
        bool libWheelOn;
        DateTime libWheelAt;

        void LibWheel(object s, MouseWheelEventArgs e)
        {
            e.Handled = true;
            double max = libScroll.ScrollableHeight;
            double from = libWheelOn ? libWheelTarget : libScroll.VerticalOffset;
            double to = Math.Max(0, Math.Min(max, from - e.Delta * Lib.WheelPx / 120.0));
            if (LibStill()) { libScroll.ScrollToVerticalOffset(to); return; }
            libWheelTarget = to;
            if (libWheelOn) return;
            libWheelOn = true;
            libWheelPos = libScroll.VerticalOffset;
            libWheelAt = DateTime.UtcNow;
            CompositionTarget.Rendering += LibWheelFrame;
        }

        void LibWheelFrame(object s, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            double dt = (now - libWheelAt).TotalSeconds;
            libWheelAt = now;
            if (state != 5) { LibWheelStop(); return; }
            libWheelPos = Lib.WheelStep(libWheelPos, libWheelTarget, dt);
            libScroll.ScrollToVerticalOffset(libWheelPos);
            if (libWheelPos == libWheelTarget) LibWheelStop();
        }

        void LibWheelStop()
        {
            if (!libWheelOn) return;
            libWheelOn = false;
            CompositionTarget.Rendering -= LibWheelFrame;
        }

        // Сколько рядов сетки помещается на экран — шаг PageUp/PageDown
        int LibPageRows() { return Math.Max(1, (int)Math.Floor((libScroll.ViewportHeight > 0 ? libScroll.ViewportHeight : libH - 72) / LibTileH)); }

        void LibSelect(int i)
        {
            if (libShown.Count == 0) return;
            libSel = Math.Max(0, Math.Min(libShown.Count - 1, i));
            LibPaint();
            LibShowSel();
        }

        // Выбранное — на экран: первый ряд — с самого верха (виден и заголовок), остальное — как раз чтобы было видно.
        // Плавная прокрутка колёсиком, если шла, останавливается: клавиатура главнее
        void LibShowSel()
        {
            if (libSel >= libCells.Count) return;
            LibWheelStop();
            bool firstRow = libRows.Count > 0 && libRows[0].Contains(libSel);
            if (firstRow) libScroll.ScrollToTop(); else libCells[libSel].BringIntoView();
        }

        // Стрелки: влево и вправо — к соседнему пункту (с переходом на соседний ряд), вверх и вниз — в тот же столбец
        // соседнего ряда (короче — на его последний пункт)
        void LibMove(int dx, int dy)
        {
            if (libShown.Count == 0) return;
            int r = 0, c = 0;
            for (int i = 0; i < libRows.Count; i++) { int at = libRows[i].IndexOf(libSel); if (at >= 0) { r = i; c = at; break; } }
            if (dx != 0) libSel = Math.Max(0, Math.Min(libShown.Count - 1, libSel + dx));
            else
            {
                int r2 = r + dy;
                if (Math.Abs(dy) > 1) r2 = Math.Max(0, Math.Min(libRows.Count - 1, r2));   // PageUp/PageDown — до края
                if (r2 < 0 || r2 >= libRows.Count) return;
                libSel = libRows[r2][Math.Min(c, libRows[r2].Count - 1)];
            }
            LibPaint();
            LibShowSel();
        }

        // ---- запуск

        void LibRun(int i, bool folder)
        {
            if (i < 0 || i >= libShown.Count) return;
            LibItem it = libShown[i];
            if (folder)
            {
                // Ctrl+Enter — папка программы: у ярлыка — папка цели (нет цели — сам ярлык), у игры Steam — её папка
                // установки; у программы магазина папки, которую можно открыть, нет — ничего не делаем
                string dir, pick;
                if (!LibFolderOf(it, out dir, out pick)) return;
                CloseLibrary(false);
                if (dir.Length > 0) LibStart("explorer.exe", "\"" + dir + "\"", "folder " + dir);
                else LibStart("explorer.exe", "/select,\"" + pick + "\"", "folder " + pick);
                return;
            }
            if (it.Kind == Lib.App)
            {
                var runs = Lib.ParseRuns(Store.Get("libRuns"));
                int n; runs.TryGetValue(it.Key, out n);
                runs[it.Key] = n + 1;
                Store.Set("libRuns", Lib.FormatRuns(runs));
                Store.Set("libRecent", Lib.FormatKeys(Lib.PushRecent(LibRecentKeys(), it.Key)));
                CloseLibrary(false);
                if (it.Aumid.Length > 0) LibStart("explorer.exe", "shell:AppsFolder\\" + it.Aumid, "run " + it.Key);
                else LibStart(it.Path, null, "run " + it.Key);
                return;
            }
            if (it.Kind == Lib.Setting) { CloseLibrary(false); LibStart(it.Key, null, "run " + it.Key); return; }
            string id = it.Key.Substring("cmd:".Length);
            CloseLibrary(false);
            if (LibNoLaunch) { LibLog("cmd " + id); return; }
            RunIslandCmd(id);
        }

        // Что открыть по «Открыть папку»: dir — папку целиком (игра Steam), иначе pick — файл, который выделить в папке.
        // false — открыть нечего (программа магазина, страница параметров, команда, ярлык-адрес)
        static bool LibFolderOf(LibItem it, out string dir, out string pick)
        {
            dir = ""; pick = "";
            if (it == null || it.Kind != Lib.App || it.Aumid.Length > 0) return false;
            if (it.Target.Length > 0 && System.IO.Directory.Exists(it.Target)) { dir = it.Target; return true; }
            pick = it.Target.Length > 0 && System.IO.File.Exists(it.Target) ? it.Target : it.Path;
            return pick.Length > 0 && pick.IndexOf("://", StringComparison.Ordinal) < 0;
        }

        // «Недавние» по порядку. Пока ряда нет (прежние версии вели только счётчики) — по числу запусков, чтобы ряд
        // не пропал после обновления
        List<string> LibRecentKeys()
        {
            string s = Store.Get("libRecent");
            if (s.Length > 0) return Lib.ParseKeys(s);
            var res = new List<string>();
            foreach (LibItem it in Lib.Frequent(libApps, Lib.ParseRuns(Store.Get("libRuns")), Lib.RecentKeep)) res.Add(it.Key);
            return res;
        }

        // Закрепить или открепить программу (Ctrl+P, меню плитки). Выбор остаётся на ней же — она могла переехать
        void LibTogglePin(int i)
        {
            if (i < 0 || i >= libShown.Count || libShown[i].Kind != Lib.App) return;
            string key = libShown[i].Key;
            Store.Set("libPins", Lib.FormatKeys(Lib.TogglePin(Lib.ParseKeys(Store.Get("libPins")), key)));
            if (state != 5) return;
            double off = libScroll.VerticalOffset;
            RenderLibrary();
            int at = libShown.FindIndex(delegate(LibItem x) { return x.Key == key; });
            libSel = at >= 0 ? at : Math.Min(i, Math.Max(0, libShown.Count - 1));
            LibPaint();
            libScroll.UpdateLayout();
            libScroll.ScrollToVerticalOffset(off);
            LibShowSel();
        }

        // Меню плитки по правому щелчку — как у файлов полки: «Закрепить» или «Открепить» и «Открыть папку»
        void LibMenu(int idx, FrameworkElement anchor, bool atCursor)
        {
            if (idx < 0 || idx >= libShown.Count) return;
            LibItem it = libShown[idx];
            if (it.Kind != Lib.App) return;
            libSel = idx;
            LibPaint();
            bool pinned = Lib.ParseKeys(Store.Get("libPins")).Contains(it.Key);
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add(pinned ? "Открепить" : "Закрепить", null, delegate { LibTogglePin(libShown.FindIndex(delegate(LibItem x) { return x.Key == it.Key; })); });
            string d, p;
            var open = menu.Items.Add("Открыть папку", null, delegate { int at = libShown.FindIndex(delegate(LibItem x) { return x.Key == it.Key; }); if (at >= 0) { libSel = at; LibRun(at, true); } });
            open.Enabled = LibFolderOf(it, out d, out p);
            DarkMenuRenderer.Apply(menu, 200, false);
            libMenuOpen = true;
            menu.Closed += delegate
            {
                libMenuOpen = false;
                // кнопка, которой закрыли меню, ещё может быть нажата — это не новый «щелчок мимо»
                libBtnDown = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
                if (state != 5) return;
                if (!Capturable && !IsActive) LibFront();
                libBox.Focus();
                Keyboard.Focus(libBox);
            };
            if (atCursor) menu.Show(System.Windows.Forms.Cursor.Position);
            else
            {
                Point at = anchor.PointToScreen(new Point(anchor.ActualWidth / 2, anchor.ActualHeight - 8));
                menu.Show(new System.Drawing.Point((int)at.X, (int)at.Y));
            }
            // остров сам поверх всех окон — меню ставим ещё выше
            if (menu.IsHandleCreated) Native.SetWindowPos(menu.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        // Запуск через оболочку Windows. С KAPSULA_TEST_NOLAUNCH=1 (проверки) — только строка в launch.log
        void LibStart(string file, string args, string log)
        {
            if (LibNoLaunch) { LibLog(log); return; }
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true };
                if (args != null) psi.Arguments = args;
                System.Diagnostics.Process.Start(psi);
            }
            catch { Toast(((char)0xE783).ToString(), "Не удалось открыть", null, -1, null); }
        }

        static void LibLog(string line)
        {
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Store.Dir, "launch.log"), line + "\r\n", Encoding.UTF8); } catch { }
        }

        // ---- команды строки острова (общая таблица Lib.IslandCmds)

        string IslandCmdTitle(IslandCmd c) { return c.Id == "record" && Recorder.Active ? "Остановить запись экрана" : c.Title; }
        string IslandCmdSub(IslandCmd c) { return c.Id == "camera" && !PhoneCam.Installed ? "установить камеру и подключить телефон" : c.Sub; }

        void RunIslandCmd(string id)
        {
            switch (id)
            {
                case "camera": OpenPhoneCam(); break;
                case "lock": Native.LockWorkStation(); break;
                case "theme": SetDarkTheme(!IsDarkTheme()); break;
                case "settings": OpenSettings(); break;
                case "light": ToggleLightDark(); break;
                case "chat": OpenChat(); break;
                case "dictate": Dictate(); break;
                case "qr": ScanQr(); break;
                case "record": ToggleRecord(false); break;
                case "snip": StartSnip(false); break;
                case "color": StartSnip(true); break;
            }
        }

        List<LibItem> LibCommandItems()
        {
            var res = new List<LibItem>();
            foreach (IslandCmd c in Lib.IslandCmds)
                res.Add(new LibItem { Kind = Lib.Command, Key = "cmd:" + c.Id, Name = IslandCmdTitle(c), Sub = IslandCmdSub(c), Glyph = c.Glyph, Words = c.Keys });
            return res;
        }

        // ---- отрисовка

        void RenderLibrary()
        {
            if (libList == null) return;
            libList.Children.Clear();
            libShown.Clear(); libCells.Clear(); libRows.Clear(); libBlocks.Clear(); libImgs.Clear(); libSections.Clear();
            string q = libBox.Text.Trim();
            if (q.Length == 0)
            {
                if (libApps.Count == 0)
                {
                    LibEmpty(libScanning || libScanAt == 0 ? "Собираем список программ…" : "Программ не нашлось", "think");
                    return;
                }
                // сверху — закреплённые в порядке закрепления, потом «Недавние» (без закреплённых), потом группы — тоже
                // без закреплённых: закреплённое не повторяется
                List<string> pins = Lib.ParseKeys(Store.Get("libPins"));
                List<LibItem> pinned = Lib.ByKeys(libApps, pins, int.MaxValue, null);
                var pinnedKeys = new HashSet<string>();
                foreach (LibItem it in pinned) pinnedKeys.Add(it.Key);
                if (pinned.Count > 0) { LibHeader("Закреплено"); LibTiles(pinned); }
                List<LibItem> recent = Lib.ByKeys(libApps, LibRecentKeys(), Lib.RecentShow, pinnedKeys);
                if (recent.Count > 0) { LibHeader("Недавние"); LibTiles(recent); }
                foreach (var gr in Lib.Groups(Lib.Without(libApps, pinnedKeys))) { LibHeader(gr.Key); LibTiles(gr.Value); }
            }
            else
            {
                var runs = Lib.ParseRuns(Store.Get("libRuns"));
                foreach (LibItem it in libApps) { int n; it.Runs = runs.TryGetValue(it.Key, out n) ? n : 0; }
                var all = new List<LibItem>(libApps);
                all.AddRange(Lib.SettingItems());
                all.AddRange(LibCommandItems());
                List<LibItem> found = Lib.Search(all, q, LibCols() * 3, 5);
                var appsFound = found.FindAll(delegate(LibItem x) { return x.Kind == Lib.App; });
                if (appsFound.Count > 0) LibTiles(appsFound);
                bool gap = appsFound.Count > 0;
                foreach (LibItem it in found)
                {
                    if (it.Kind == Lib.App) continue;
                    LibRow(it, gap);
                    gap = false;
                }
                if (found.Count == 0) { LibEmpty("Ничего не нашлось", "think"); return; }
                // разделы для Tab: программы, страницы параметров, команды
                for (int i = 0; i < libShown.Count; i++) if (i == 0 || libShown[i].Kind != libShown[i - 1].Kind) libSections.Add(i);
            }
            if (libSel >= libShown.Count) libSel = libShown.Count - 1;
            if (libSel < 0) libSel = 0;
            LibPaint();
        }

        int LibCols() { return Math.Max(4, (int)Math.Floor((libW - 40) / 80)); }

        void LibEmpty(string text, string mood)
        {
            var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            box.Children.Add(PetSpot(mood, 70, 10));
            box.Children.Add(new TextBlock { Text = text, Foreground = Dim, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center });
            libList.Children.Add(box);
            libBlocks.Add(box);
        }

        void LibHeader(string text)
        {
            var t = new TextBlock { Text = text, Foreground = Dim, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, libList.Children.Count == 0 ? 6 : 14, 0, 4) };
            libList.Children.Add(t);
            libBlocks.Add(t);
            libSections.Add(libShown.Count);   // раздел начинается со следующей плитки — для Tab
        }

        // Программы сеткой: крупный значок и подпись в две строки
        void LibTiles(List<LibItem> items)
        {
            int cols = LibCols();
            double tw = Math.Floor((libW - 40) / cols);
            StackPanel row = null;
            List<int> rowIdx = null;
            foreach (LibItem it in items)
            {
                if (row == null || rowIdx.Count >= cols)
                {
                    row = new StackPanel { Orientation = Orientation.Horizontal };
                    rowIdx = new List<int>();
                    libRows.Add(rowIdx);
                    libList.Children.Add(row);
                    libBlocks.Add(row);
                }
                int idx = libShown.Count;
                libShown.Add(it);
                rowIdx.Add(idx);
                var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                var img = new Image { Source = LibIcon(it), Width = 48, Height = 48, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                stack.Children.Add(img);
                libImgs.Add(img);
                var label = new TextBlock { Text = it.Name, FontFamily = FontFamily, Foreground = Fg, FontSize = 11.5, TextAlignment = TextAlignment.Center, Width = tw - 10, Margin = new Thickness(0, 6, 0, 0) };
                Ui.Lines(label, 2);
                stack.Children.Add(label);
                var cell = new Border { Width = tw, Height = LibTileH, CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Child = stack, Cursor = Cursors.Hand };
                if (TextCut(label, tw - 10)) cell.ToolTip = TipText(it.Name);
                LibCellEvents(cell, idx);
                cell.MouseRightButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
                cell.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; LibMenu(idx, cell, true); };
                row.Children.Add(cell);
                libCells.Add(cell);
            }
        }

        // Страница параметров или команда — строкой списка, как в строке ввода острова
        void LibRow(LibItem it, bool gapAbove)
        {
            int idx = libShown.Count;
            libShown.Add(it);
            libImgs.Add(null);
            libRows.Add(new List<int> { idx });
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Background = Tile.Badge, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = it.Glyph, FontFamily = Icons, FontSize = 14, Foreground = Fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
            var title = new TextBlock { Text = it.Name, FontFamily = FontFamily, Foreground = Fg, FontSize = 13.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 1) };
            Grid.SetColumn(title, 1); row.Children.Add(title);
            var sub = new TextBlock { Text = it.Sub, FontFamily = FontFamily, Foreground = Faint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 240, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 14, 0) };
            Grid.SetColumn(sub, 2); row.Children.Add(sub);
            var cell = new Border { MinHeight = 40, Padding = new Thickness(0, 4, 0, 4), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, gapAbove ? 10 : 0, 0, 2), Background = Brushes.Transparent, Child = row, Cursor = Cursors.Hand };
            LibCellEvents(cell, idx);
            libList.Children.Add(cell);
            libBlocks.Add(cell);
            libCells.Add(cell);
        }

        // Наведение — мягкое стекло, как у плиток; щелчок запускает
        void LibCellEvents(Border cell, int idx)
        {
            cell.MouseEnter += delegate { if (idx != libSel) cell.Background = Glass.Hover; };
            cell.MouseLeave += delegate { if (idx != libSel) cell.Background = Brushes.Transparent; };
            cell.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; libSel = idx; LibRun(idx, (Keyboard.Modifiers & ModifierKeys.Control) != 0); };
            Fx.Press(cell, 0.96);
        }

        // Выбранное — плотное стекло, под курсором — обычное
        void LibPaint()
        {
            for (int i = 0; i < libCells.Count; i++)
                libCells[i].Background = i == libSel ? (Brush)Glass.Strong : libCells[i].IsMouseOver ? (Brush)Glass.Hover : Brushes.Transparent;
        }

        // Содержимое проявляется по очереди, с небольшим подъёмом — как блоки страниц панели (Board.Cascade).
        // «Меньше движения», выключенные анимации Windows или «Блоки по очереди» — сразу
        void LibCascade()
        {
            bool still = !CascadeOn || LibStill() || libFrozen;
            var ease = new FluentEaseOut();
            for (int i = 0; i < libBlocks.Count; i++)
            {
                FrameworkElement el = libBlocks[i];
                var tt = el.RenderTransform as TranslateTransform;
                if (tt == null) { tt = new TranslateTransform(); el.RenderTransform = tt; }
                if (still || i >= 12)
                {
                    el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = 1;
                    tt.BeginAnimation(TranslateTransform.YProperty, null); tt.Y = 0;
                    continue;
                }
                // первые блоки начинают, когда содержимое уже проявляется (LayerFade), — по кривой Fluent, без перелёта
                double wait = 90 + i * 22;
                var fade = new DoubleAnimationUsingKeyFrames();
                fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait))));
                fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait + 200)), ease));
                el.BeginAnimation(UIElement.OpacityProperty, fade);
                var rise = new DoubleAnimationUsingKeyFrames();
                rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(8, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                rise.KeyFrames.Add(new DiscreteDoubleKeyFrame(8, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait))));
                rise.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait + 260)), ease));
                tt.BeginAnimation(TranslateTransform.YProperty, rise);
            }
        }

        // ---- значки

        ImageSource LibIcon(LibItem it)
        {
            ImageSource s;
            if (libIcons.TryGetValue(it.Key, out s) && s != null) return s;
            return LibLetter(it.Name, LibTint(it.Name));
        }

        static Color LibTint(string name)
        {
            Color[] tints = { Tokens.Palette.Blue, Tokens.Palette.Purple, Tokens.Palette.Red, Color.FromRgb(0x34, 0xC7, 0x8A), Color.FromRgb(0xF2, 0x8B, 0x52), Color.FromRgb(0x2A, 0x8F, 0xD8) };
            int h = 0;
            foreach (char c in name ?? "") h = h * 31 + c;
            return tints[(h & 0x7FFFFFFF) % tints.Length];
        }

        static readonly Dictionary<string, ImageSource> libLetters = new Dictionary<string, ImageSource>();

        // Значка нет (или он ещё не готов) — скруглённый квадрат с первой буквой
        static ImageSource LibLetter(string name, Color tint)
        {
            string letter = string.IsNullOrEmpty(name) ? "?" : char.ToUpper(name[0]).ToString();
            string key = letter + tint;
            ImageSource hit;
            if (libLetters.TryGetValue(key, out hit)) return hit;
            var dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                Color dark = Color.FromRgb((byte)(tint.R * 0.62), (byte)(tint.G * 0.62), (byte)(tint.B * 0.62));
                dc.DrawRoundedRectangle(new LinearGradientBrush(tint, dark, 60), null, new Rect(4, 4, 56, 56), 14, 14);
                var ft = new FormattedText(letter, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 28, Brushes.White, 1.0);
                dc.DrawText(ft, new Point((64 - ft.Width) / 2, (64 - ft.Height) / 2));
            }
            var rt = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
            rt.Render(dv);
            rt.Freeze();
            libLetters[key] = rt;
            return rt;
        }

        // ---- список программ: кэш на диске и перечитывание в фоне

        // Прошлый список и его значки — с диска, в фоне: к первому открытию всё уже в памяти
        void LibLoadCache()
        {
            if (Demo) { LibDemo(); return; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                var items = new List<LibItem>();
                var icons = new Dictionary<string, ImageSource>();
                try
                {
                    string f = System.IO.Path.Combine(LibDir, "list.txt");
                    if (System.IO.File.Exists(f))
                        foreach (string line in System.IO.File.ReadAllLines(f, Encoding.UTF8))
                        {
                            LibItem it = Lib.FromLine(line);
                            if (it == null) continue;
                            items.Add(it);
                            ImageSource ic = LibReadPng(it.Key);
                            if (ic != null) icons[it.Key] = ic;
                        }
                }
                catch (Exception ex) { Store.LogError("библиотека: список с диска", ex); }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (libApps.Count == 0 && items.Count > 0) { libApps = items; foreach (var kv in icons) libIcons[kv.Key] = kv.Value; if (state == 5) LibListChanged(); }
                    LibScanSoon(20000);   // вскоре после запуска — свежий список, не мешая старту
                }));
            });
        }

        static ImageSource LibReadPng(string key)
        {
            try
            {
                string p = System.IO.Path.Combine(LibDir, "icons", Lib.IconFile(key));
                if (!System.IO.File.Exists(p)) return null;
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.StreamSource = new System.IO.MemoryStream(System.IO.File.ReadAllBytes(p));
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        DispatcherTimer libScanTimer;

        // Список программ поменялся при открытой библиотеке. Пока она раскрывается, сетку не перестраиваем — иначе
        // она мигнёт и прыгнет посреди движения: перерисуем, когда встанет (LibFrameCheck)
        void LibListChanged()
        {
            if (libTune != 0 && !LibSettled()) { libScanPending = true; return; }
            LibRerender();
        }

        // Перечитать список через ms; уже идёт или был меньше 5 секунд назад — не нужно
        void LibScanSoon(int ms)
        {
            if (Demo) return;
            if (ms <= 0) { LibScan(); return; }
            if (libScanTimer == null)
            {
                libScanTimer = new DispatcherTimer(DispatcherPriority.Background);
                libScanTimer.Tick += delegate { libScanTimer.Stop(); LibScan(); };
            }
            libScanTimer.Interval = TimeSpan.FromMilliseconds(ms);
            libScanTimer.Stop(); libScanTimer.Start();
        }

        void LibScan()
        {
            if (libScanning || libScanAt != 0 && unchecked(Environment.TickCount - libScanAt) < 5000) return;
            libScanning = true;
            var known = new HashSet<string>(libIcons.Keys, StringComparer.OrdinalIgnoreCase);   // значки, что уже в памяти
            // exe игр, найденные прошлым сбором (или прочитанные из list.txt): папки этих игр заново не обходим
            var gameExes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (LibItem it in libApps) if (it.Icon.Length > 0 && it.Key.StartsWith("steam:", StringComparison.Ordinal)) gameExes[it.Key] = it.Icon;
            // оболочке Windows (ярлыки, shell:AppsFolder) нужен однопоточный COM — свой фоновый поток
            var t = new Thread(delegate()
            {
                List<LibItem> items = null;
                var icons = new Dictionary<string, ImageSource>();
                long stamp = 0;
                try { stamp = LibStartStamp(); } catch { }   // до сбора: ярлык, добавленный во время сбора, заметит следующее открытие
                try { items = LibCollect(known, icons, gameExes); }
                catch (Exception ex) { Store.LogError("библиотека: список программ", ex); }
                finally { EndOwnDispatcher(); }   // значки завели в потоке свой диспетчер WPF — гасим, иначе он остаётся на каждый сбор
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    libScanning = false;
                    libScanAt = Environment.TickCount | 1;
                    libStamp = stamp;
                    if (items == null) { if (state == 5 && libApps.Count == 0) RenderLibrary(); return; }
                    bool same = items.Count == libApps.Count;
                    for (int i = 0; same && i < items.Count; i++) same = Lib.ToLine(items[i]) == Lib.ToLine(libApps[i]);
                    foreach (var kv in icons) libIcons[kv.Key] = kv.Value;
                    libApps = items;
                    if (state != 5) return;
                    if (!same) LibListChanged();                   // список поменялся, пока библиотека открыта
                    else if (icons.Count > 0) LibRefreshIcons();   // тот же список, новые значки — прямо в плитки
                }));
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        // В фоновом потоке: ярлыки «Пуска» и программы магазина, новые значки — в PNG на диск и в icons
        List<LibItem> LibCollect(HashSet<string> known, Dictionary<string, ImageSource> icons, Dictionary<string, string> gameExes)
        {
            var items = new List<LibItem>();
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // игры Steam и Epic — заранее: ярлык «Пуска» на такую игру не даёт второй плитки
            List<LibItem> games = LibGames(gameExes);
            var gameIds = new HashSet<string>();
            var gameDirs = new List<string>();
            foreach (LibItem g in games)
            {
                if (g.Key.StartsWith("steam:", StringComparison.Ordinal)) gameIds.Add(g.Key.Substring(6));
                string gd = System.IO.Directory.Exists(g.Target) ? g.Target : (g.Target.Length > 0 ? System.IO.Path.GetDirectoryName(g.Target) ?? "" : "");
                if (gd.Length > 3) gameDirs.Add(gd.TrimEnd('\\') + "\\");
            }
            // WScript.Shell — свой на этот сбор и в этом потоке, в конце освобождается: поток сбора живёт недолго, и объект,
            // созданный в нём, после его конца больше не отвечал бы
            object wsh = null;
            try { wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); }
            catch (Exception ex) { Store.LogError("библиотека: ярлыки", ex); }
            try
            {
                foreach (Environment.SpecialFolder sf in new Environment.SpecialFolder[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
                {
                    string root = Environment.GetFolderPath(sf);
                    var files = new List<string>();
                    WalkLnk(root, files, 0);
                    foreach (string f in files)
                    {
                        string name = System.IO.Path.GetFileNameWithoutExtension(f);
                        string target, args, iconLoc;
                        Shell.LnkDetails(wsh, f, out target, out args, out iconLoc);
                        if (Lib.SkipShortcut(name, target)) continue;
                        string sid = Lib.SteamRunId(target, args);
                        if (sid.Length > 0 && gameIds.Contains(sid)) continue;   // ярлык на игру Steam — плитка уже есть
                        if (target.Length > 0 && gameDirs.Exists(delegate(string gd) { return target.StartsWith(gd, StringComparison.OrdinalIgnoreCase); })) continue;
                        if (!targets.Add(target.Length > 0 ? target : f)) continue;   // два ярлыка на одну программу — один
                        if (target.Length == 0 && !names.Add(name)) continue;
                        names.Add(name);
                        string dir = System.IO.Path.GetDirectoryName(f) ?? "";
                        string folder = dir.Length > root.Length ? dir.Substring(root.Length).Trim('\\') : "";
                        items.Add(new LibItem { Kind = Lib.App, Name = name, Path = f, Target = target, Folder = folder, Key = Lib.AppKey(f, target, null), Icon = LibLnkIcon(target, iconLoc) });
                    }
                }
            }
            finally { Shell.Release(wsh); }
            // Программы магазина: в shell:AppsFolder у них AUMID вида «Издатель.Программа_хэш!App». Остальные записи там —
            // те же ярлыки «Пуска», они уже есть. Объекты оболочки освобождаются сразу, а не когда-нибудь сборщиком мусора
            object sh = null, folderObj = null, list = null;
            try
            {
                Type st = Type.GetTypeFromProgID("Shell.Application");
                sh = Activator.CreateInstance(st);
                folderObj = st.InvokeMember("NameSpace", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { "shell:AppsFolder" });
                list = folderObj.GetType().InvokeMember("Items", System.Reflection.BindingFlags.InvokeMethod, null, folderObj, null);
                int count = (int)list.GetType().InvokeMember("Count", System.Reflection.BindingFlags.GetProperty, null, list, null);
                for (int i = 0; i < count; i++)
                {
                    object fi = list.GetType().InvokeMember("Item", System.Reflection.BindingFlags.InvokeMethod, null, list, new object[] { i });
                    if (fi == null) continue;
                    string name, id;
                    try
                    {
                        name = fi.GetType().InvokeMember("Name", System.Reflection.BindingFlags.GetProperty, null, fi, null) as string ?? "";
                        id = fi.GetType().InvokeMember("Path", System.Reflection.BindingFlags.GetProperty, null, fi, null) as string ?? "";
                    }
                    finally { Shell.Release(fi); }
                    if (name.Length == 0 || id.IndexOf('!') <= 0 || id.IndexOf('\\') >= 0 || IslandWindow.NotApp(name) || names.Contains(name)) continue;
                    names.Add(name);
                    items.Add(new LibItem { Kind = Lib.App, Name = name, Aumid = id, Key = Lib.AppKey(null, null, id) });
                }
            }
            catch (Exception ex) { Store.LogError("библиотека: программы магазина", ex); }
            finally { Shell.Release(list); Shell.Release(folderObj); Shell.Release(sh); }
            foreach (LibItem g in games) if (names.Add(g.Name)) items.Add(g);   // та же программа уже есть ярлыком — одна плитка
            items.Sort(delegate(LibItem a, LibItem b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });

            // значки: есть на диске — берём оттуда (их уже держит память, если список не новый), нет — достаём у оболочки
            string icoDir = System.IO.Path.Combine(LibDir, "icons");
            try { System.IO.Directory.CreateDirectory(icoDir); } catch { }
            // значки, снятые прежней версией, — заново: у ярлыков на переехавшую программу там был значок документа
            string verFile = System.IO.Path.Combine(icoDir, "version.txt");
            bool stale = true;
            try { stale = !System.IO.File.Exists(verFile) || System.IO.File.ReadAllText(verFile).Trim() != LibIconsVersion; } catch { }
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LibItem it in items)
            {
                string file = Lib.IconFile(it.Key);
                keep.Add(file);
                string p = System.IO.Path.Combine(icoDir, file);
                if (!stale && System.IO.File.Exists(p))
                {
                    if (!known.Contains(it.Key)) { ImageSource ic = LibReadPng(it.Key); if (ic != null) icons[it.Key] = ic; }
                    continue;
                }
                BitmapSource bs = null;
                if (it.Icon.Length > 0) bs = LibIconFrom(it.Icon);   // игра; ярлык на переехавшую программу
                if (bs == null && it.Path.IndexOf("://", StringComparison.Ordinal) < 0)
                {
                    // у ярлыка — его собственный значок (установщик мог указать другой, чем у файла программы); не вышло — значок цели
                    string parse = it.Aumid.Length > 0 ? "shell:AppsFolder\\" + it.Aumid : it.Path;
                    bs = Shell.ShellImage(parse, 64);
                    if (bs == null && it.Aumid.Length == 0 && it.Target.Length > 0 && System.IO.File.Exists(it.Target)) bs = Shell.ShellImage(it.Target, 64);
                }
                if (bs == null) { if (stale) try { System.IO.File.Delete(p); } catch { } continue; }
                if (bs.PixelWidth > 64)
                {
                    var tb = new TransformedBitmap(bs, new ScaleTransform(64.0 / bs.PixelWidth, 64.0 / bs.PixelHeight));
                    tb.Freeze();
                    bs = tb;
                }
                icons[it.Key] = bs;
                try
                {
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bs));
                    using (var fs = System.IO.File.Create(p)) enc.Save(fs);
                }
                catch { }
            }
            if (stale) try { System.IO.File.WriteAllText(verFile, LibIconsVersion); } catch { }
            // значки программ, которых больше нет, и сам список
            try { foreach (string old in System.IO.Directory.GetFiles(icoDir, "*.png")) if (!keep.Contains(System.IO.Path.GetFileName(old))) System.IO.File.Delete(old); } catch { }
            try
            {
                var sb = new StringBuilder();
                foreach (LibItem it in items) sb.Append(Lib.ToLine(it)).Append("\r\n");
                System.IO.File.WriteAllText(System.IO.Path.Combine(LibDir, "list.txt"), sb.ToString(), Encoding.UTF8);
            }
            catch { }
            return items;
        }

        // Значки на диске сняты этой версией правил (LibCollect): номер меняется — все снимаются заново
        const string LibIconsVersion = "2";

        // В фоновом потоке: установленные игры Steam (без служебных пакетов) и Epic Games — группа «Игры». Запуск —
        // через сам клиент (steam://rungameid/…, com.epicgames.launcher://…), папка — папка установки.
        // gameExes — exe игр, найденные прошлым сбором: файл на месте и в папке игры — её заново не обходим
        List<LibItem> LibGames(Dictionary<string, string> gameExes)
        {
            var res = new List<LibItem>();
            try
            {
                foreach (SteamGame g in Steam.Scan())
                {
                    if (!g.Installed) continue;
                    string icon = Steam.IconPath(g.Id) ?? "", was;
                    if (icon.Length == 0 && g.Dir.Length > 0)
                        icon = gameExes != null && gameExes.TryGetValue("steam:" + g.Id, out was) && was.StartsWith(g.Dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(was)
                            ? was : LibGameExe(g.Dir, g.Name, g.InstallDir);
                    res.Add(new LibItem { Kind = Lib.App, Name = g.Name, Key = "steam:" + g.Id, Path = Steam.RunUri(g.Id), Target = g.Dir, Folder = "Steam", Group = "Игры", Icon = icon });
                }
            }
            catch (Exception ex) { Store.LogError("библиотека: игры Steam", ex); }
            try
            {
                foreach (EpicGame g in Epic.Scan())
                    res.Add(new LibItem { Kind = Lib.App, Name = g.Name, Key = "epic:" + g.AppName.ToLowerInvariant(), Path = g.Uri, Target = g.Exe, Folder = "Epic Games", Group = "Игры", Icon = System.IO.File.Exists(g.Exe) ? g.Exe : "" });
            }
            catch (Exception ex) { Store.LogError("библиотека: игры Epic", ex); }
            return res;
        }

        // exe игры в папке установки (для значка, когда Steam своего не дал): сверху и до трёх уровней вглубь
        static string LibGameExe(string dir, string name, string installDir)
        {
            var files = new List<KeyValuePair<string, long>>();
            try
            {
                var level = new List<string> { dir };
                for (int depth = 0; depth < 3 && level.Count > 0 && files.Count == 0; depth++)
                {
                    var next = new List<string>();
                    foreach (string d in level)
                    {
                        try { foreach (string f in System.IO.Directory.GetFiles(d, "*.exe")) files.Add(new KeyValuePair<string, long>(f, new System.IO.FileInfo(f).Length)); } catch { }
                        try { if (next.Count < 200) next.AddRange(System.IO.Directory.GetDirectories(d)); } catch { }
                    }
                    level = next;
                }
            }
            catch { }
            return Lib.GameExe(files, name, installDir);
        }

        // Откуда значок ярлыка, если не у него самого: значок (IconLocation) или цель переехали — файл на новом месте
        // (Lib.MovedTarget). "" — значок ярлыка в порядке, берём его
        static string LibLnkIcon(string target, string iconLoc)
        {
            try
            {
                string ip = Lib.IconLocPath(iconLoc);
                if (ip.Length > 0)
                {
                    if (System.IO.File.Exists(ip)) return "";
                    string moved = Lib.MovedTarget(ip);
                    if (moved.Length > 0) return moved;
                }
                if (target.Length == 0 || System.IO.File.Exists(target) || System.IO.Directory.Exists(target)) return "";
                string found = Lib.MovedTarget(target);
                if (found.Length > 0) return found;
                // программы на Squirrel (FACEIT, Discord) ставят значок программы и на свой Update.exe рядом — он остаётся,
                // даже когда сама программа уже переехала или наполовину удалена
                string dir = System.IO.Path.GetDirectoryName(target) ?? "";
                for (int up = 0; up < 2 && dir.Length > 3; up++, dir = System.IO.Path.GetDirectoryName(dir) ?? "")
                {
                    string upd = System.IO.Path.Combine(dir, "Update.exe");
                    if (System.IO.File.Exists(upd)) return upd;
                }
                return "";
            }
            catch { return ""; }
        }

        // Значок из файла: .ico — кадр не меньше 64 точек (или самый крупный), картинка (квадратик Steam 32×32) —
        // скруглённым квадратом того же размера, что буква-заглушка, остальное (exe) — значок оболочки
        static BitmapSource LibIconFrom(string path)
        {
            try
            {
                if (!System.IO.File.Exists(path)) return null;
                string ext = (System.IO.Path.GetExtension(path) ?? "").ToLowerInvariant();
                if (ext == ".ico")
                {
                    BitmapFrame best = null;
                    using (var fs = new System.IO.MemoryStream(System.IO.File.ReadAllBytes(path)))
                    {
                        var dec = new IconBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        foreach (BitmapFrame f in dec.Frames)
                        {
                            if (best == null) { best = f; continue; }
                            bool fBig = f.PixelWidth >= 64, bBig = best.PixelWidth >= 64;
                            if (fBig && !bBig || fBig == bBig && (fBig ? f.PixelWidth < best.PixelWidth : f.PixelWidth > best.PixelWidth)
                                || f.PixelWidth == best.PixelWidth && f.Format.BitsPerPixel > best.Format.BitsPerPixel) best = f;
                        }
                    }
                    if (best == null) return null;
                    BitmapSource bs = best;
                    if (bs.Format != PixelFormats.Bgra32 && bs.Format != PixelFormats.Pbgra32) bs = new FormatConvertedBitmap(bs, PixelFormats.Bgra32, null, 0);
                    bs.Freeze();
                    return bs;
                }
                if (ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".bmp")
                {
                    var bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = new System.IO.MemoryStream(System.IO.File.ReadAllBytes(path));
                    bi.EndInit();
                    bi.Freeze();
                    var dv = new DrawingVisual();
                    RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
                    using (DrawingContext dc = dv.RenderOpen())
                    {
                        var r = new Rect(4, 4, 56, 56);
                        dc.PushClip(new RectangleGeometry(r, 12, 12));
                        dc.DrawImage(bi, r);
                        dc.Pop();
                    }
                    var rt = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
                    rt.Render(dv);
                    rt.Freeze();
                    return rt;
                }
                return Shell.ShellImage(path, 64);
            }
            catch { return null; }
        }

        // Демо (--demo): выдуманный список — стандартные программы Windows со своими значками и буквы вместо остальных
        void LibDemo()
        {
            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System), win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[][] demo =
            {
                new string[] { "Telegram", "" }, new string[] { "Discord", "" }, new string[] { "Почта", "" }, new string[] { "Zoom", "" },
                new string[] { "Steam", "" }, new string[] { "Minecraft", "" }, new string[] { "Epic Games Launcher", "" },
                new string[] { "Visual Studio Code", "" }, new string[] { "Терминал", System.IO.Path.Combine(sys, "cmd.exe") }, new string[] { "Windows PowerShell", System.IO.Path.Combine(sys, @"WindowsPowerShell\v1.0\powershell.exe") }, new string[] { "Git Bash", "" },
                new string[] { "Figma", "" }, new string[] { "Blender", "" }, new string[] { "OBS Studio", "" }, new string[] { "Paint", "" },
                new string[] { "Блокнот", System.IO.Path.Combine(sys, "notepad.exe") }, new string[] { "Калькулятор", System.IO.Path.Combine(sys, "calc.exe") }, new string[] { "Проводник", System.IO.Path.Combine(win, "explorer.exe") },
                new string[] { "Диспетчер задач", System.IO.Path.Combine(sys, "Taskmgr.exe") }, new string[] { "Панель управления", System.IO.Path.Combine(sys, "control.exe") }, new string[] { "Редактор реестра", System.IO.Path.Combine(win, "regedit.exe") },
                new string[] { "Монитор ресурсов", System.IO.Path.Combine(sys, "resmon.exe") }, new string[] { "7-Zip", "" },
                new string[] { "Firefox", "" }, new string[] { "Spotify", "" }, new string[] { "Word", "" },
            };
            var items = new List<LibItem>();
            foreach (string[] d in demo)
            {
                var it = new LibItem { Kind = Lib.App, Name = d[0], Target = d[1], Path = d[1], Key = "demo:" + d[0] };
                items.Add(it);
                if (d[1].Length > 0) { BitmapSource bs = Shell.ShellImage(d[1], 64); if (bs != null) libIcons[it.Key] = bs; }
            }
            // выдуманные игры Steam — буквами, как у настоящих игр без значка
            string[][] games = { new string[] { "900101", "Пиксельный поход" }, new string[] { "900102", "Звёздный рейс" }, new string[] { "900103", "Тихая гавань" }, new string[] { "900104", "Ночной патруль" }, new string[] { "900105", "Башни и тролли" } };
            foreach (string[] g in games)
                items.Add(new LibItem { Kind = Lib.App, Name = g[1], Key = "steam:" + g[0], Path = Steam.RunUri(g[0]), Folder = "Steam", Group = "Игры" });
            items.Sort(delegate(LibItem a, LibItem b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            libApps = items;
        }
    }
}
