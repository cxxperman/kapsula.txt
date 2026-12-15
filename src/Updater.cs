// Kapsula — «остров» для Windows. Часть исходного кода: Updater.cs
// Автообновление из релизов GitHub.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace Kapsula
{
    // Раз в несколько часов спрашивает у GitHub список релизов. Если есть версия новее — скачивает Kapsula.exe,
    // сверяет контрольную сумму SHA-256 и подменяет файл программы. Новая версия включается после перезапуска.
    // Кроме запроса списка релизов и самого файла, в сеть ничего не уходит: ни настроек, ни идентификаторов.
    static class Updater
    {
        // Репозиторий на GitHub в виде «владелец/название». Если оставить пустым — автообновление выключено.
        public const string Repo = "cxxperman/kapsula.txt";

        // Только для проверки на своём компьютере: адрес вида http://127.0.0.1:порт/..., отдающий тот же JSON, что GitHub.
        public static string FeedOverride;

        static IslandWindow island;

        public static Version Current { get { return System.Reflection.Assembly.GetExecutingAssembly().GetName().Version; } }
        public static string CurrentText { get { Version v = Current; return v.Major + "." + v.Minor + "." + v.Build; } }
        // IsNullOrEmpty, а не Repo != "": сравнение постоянной сборщик считает заранее и ругается на недостижимую вторую половину
        public static bool Configured { get { return !string.IsNullOrEmpty(Repo) || FeedOverride != null; } }
        public static bool Enabled { get { return Configured && Store.Get("autoUpdate") != "0"; } }

        // Ключ --noapi: для проверки запасного пути, как будто GitHub не отдал список релизов.
        public static bool SkipApi;

        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static volatile bool manual, installed, checking;
        static volatile string status = "";

        // Чем кончилась последняя проверка — показывается в настройках, чтобы было видно, работает ли обновление.
        public static string StatusText { get { return status; } }
        // Проверка идёт (или нажали кнопку и она вот-вот начнётся): в настройках — «Проверяю…», а не прошлый итог
        public static bool Checking { get { return checking || manual; } }
        // Новая версия уже скачана и лежит на месте старой: кнопка проверки теперь перезапускает Kapsula
        public static bool Ready { get { return installed; } }
        // «Проверено в 14:05: у вас последняя версия.», «Не удалось проверить в 14:05: …» — время после глагола, без двух двоеточий подряд
        static void SetStatus(string text) { SetStatus("Проверено в ", text); }
        static void SetStatus(string prefix, string text)
        {
            text = (text ?? "").Trim().TrimEnd('.', ' ');
            // текст ошибки Windows («Невозможно соединиться…») идёт после двоеточия — со строчной буквы
            if (text.Length > 1 && char.IsUpper(text[0]) && char.IsLower(text[1])) text = char.ToLower(text[0]) + text.Substring(1);
            status = prefix + DateTime.Now.ToString("HH:mm") + (text.Length > 0 ? ": " + text + "." : ".");
        }
        static void Say(string text) { if (island != null) island.Dispatcher.BeginInvoke(new Action(delegate { island.UpdateToast(text); })); }

        // Почему не вышло — своими словами. Текст исключений .NET без языкового пакета английский («The remote name could
        // not be resolved…»): он только в error.log (Store.LogError). Свои отказы проверки (тип Exception) уже по-русски.
        // Начало — со строчной буквы: SetStatus сделал бы из «GitHub …» «gitHub …»
        static string FailText(Exception ex)
        {
            var web = ex as System.Net.WebException;
            if (web != null)
            {
                if (web.Status != System.Net.WebExceptionStatus.ProtocolError) return "нет связи с GitHub";
                int code = 0;
                try { var hr = web.Response as System.Net.HttpWebResponse; if (hr != null) code = (int)hr.StatusCode; } catch { }   // ответ уже закрыт — без номера
                return "сервер GitHub ответил ошибкой" + (code > 0 ? " " + code : "");
            }
            if (ex is UnauthorizedAccessException) return "нет прав на запись в папку программы";
            if (ex is System.IO.IOException) return "не получилось заменить файл программы";
            return ex.GetType() == typeof(Exception) ? ex.Message : "непонятный ответ GitHub";
        }

        // Кнопка «Проверить обновления»: не ждём очередного часа. Новая версия уже скачана — перезапуск.
        public static void CheckNow()
        {
            if (!Configured) return;
            if (installed) { island.RestartForUpdate(); return; }
            if (!started) return;   // проверочный запуск без автообновления: проверять некому, «Проверяю…» не повисает
            manual = true;
            wake.Set();
        }

        static volatile bool started;

        static string ExePath { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }

        public static void Start(IslandWindow w)
        {
            island = w;
            // Прошлая версия остаётся рядом под именем Kapsula.old.exe, пока работает; при следующем запуске убираем её.
            try { string old = System.IO.Path.ChangeExtension(ExePath, ".old.exe"); if (System.IO.File.Exists(old)) System.IO.File.Delete(old); } catch { }
            if (!Configured) return;
            started = true;
            var t = new Thread(delegate()
            {
                wake.WaitOne(FeedOverride != null ? 2000 : 20000);
                int fails = 0;
                while (true)
                {
                    int wait = 60 * 60 * 1000;   // проверяем раз в час
                    bool byHand = manual;
                    // core.txt на связи — обновлениями занимается он (показывает их и сам ставит). Иначе оба
                    // меняют один и тот же файл, и один из них падает на полпути. Проверка по кнопке — всегда.
                    bool auto = Enabled && !CoreHub.Online;
                    if (auto || byHand) checking = true;   // сначала «идёт проверка», потом сбрасываем нажатие — «Проверяю…» не мигает
                    manual = false;
                    if (auto || byHand)
                    {
                        try
                        {
                            if (Check()) { checking = false; break; }
                            fails = 0;
                            SetStatus("у вас последняя версия");
                            if (byHand) Say("У вас последняя версия — " + CurrentText);
                        }
                        catch (Exception ex)
                        {
                            // Сразу после включения компьютера сети часто ещё нет — первые попытки повторяем через пару минут.
                            if (fails == 0 || byHand) Store.LogError("обновление", ex);
                            fails++;
                            if (fails <= 5) wait = 2 * 60 * 1000;
                            SetStatus("Не удалось проверить в ", FailText(ex));
                            if (byHand) Say("Не удалось проверить обновления");
                            // ответ с ошибкой (403 — лимит GitHub, 5xx) держит одно из двух соединений к адресу до сборки
                            // мусора, и следующие запросы ждали бы его — закрываем, когда FailText уже прочитал код ответа
                            var we = ex as System.Net.WebException;
                            if (we != null && we.Response != null) try { we.Response.Close(); } catch { }
                        }
                        checking = false;
                    }
                    wake.WaitOne(wait);
                }
                SetStatus("Новая версия скачана в ", "включится после перезапуска");
                // Новая версия уже на диске. Перезапускаемся сами, как только это никому не помешает.
                int idleNeeded = FeedOverride != null ? 0 : 120000;
                while (true)
                {
                    Thread.Sleep(FeedOverride != null ? 3000 : 15000);
                    if (!Enabled) continue;
                    try
                    {
                        bool ok = (bool)island.Dispatcher.Invoke(new Func<bool>(delegate { return island.CanRestartNow(idleNeeded); }));
                        if (ok) { island.Dispatcher.Invoke(new Action(delegate { island.RestartForUpdate(); })); return; }
                    }
                    catch (Exception ex) { Store.LogError("перезапуск после обновления", ex); return; }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        // ---- «Что нового»: при первом запуске новой версии — один раз — карточка с двумя-тремя пунктами (IslandWindow.StartNews).
        // Пункты свои на каждый выпуск: короткие (строка карточки — до 46 знаков, проверяет tests.ps1) и только о том, что
        // в программе уже есть. У версии без пунктов — просто «kapsula.txt обновлена до …». Список встроен: без сети всё то же.
        // Подняли номер в version.txt — допишите сюда пункты этой версии, свежие — первыми (tests.ps1 не пропустит выпуск без них)
        static readonly string[][] NewsList =
        {
            new[] { "0.9.8", "Библиотека программ с поиском при наборе", "Открывается словом «программы» в строке команд", "Остров встаёт вровень с полосой dock.txt" },
        };

        // Пункты для версии вида «0.9.8»; для версии без пунктов — null
        public static string[] News(string version)
        {
            foreach (string[] n in NewsList)
            {
                if (n[0] != version) continue;
                var r = new string[n.Length - 1];
                Array.Copy(n, 1, r, 0, r.Length);
                return r;
            }
            return null;
        }

        // Версия с самыми свежими пунктами — для проверочного показа (ключ --newstest)
        public static string LatestNews { get { return NewsList.Length > 0 ? NewsList[0][0] : null; } }

        // Текст карточки: по пункту на строку
        public static string NewsText(string[] news)
        {
            if (news == null || news.Length == 0) return "";
            return "• " + string.Join("\n• ", news);
        }

        // Показать ли «Что нового»: эта версия новее последней увиденной (seenVersion). Обновление мог поставить и core.txt —
        // без ключа --updated, поэтому сверяются версии. Первый запуск на компьютере — не обновление. Увиденной нет, а настройки
        // есть — обновились с версии, которая её ещё не запоминала
        public static bool NewsDue(string seen, string current, bool fresh)
        {
            Version c, s;
            if (fresh || !TryParseVersion(current, out c)) return false;
            return !TryParseVersion(seen, out s) || c > s;
        }

        // «v0.2.1», «0.2.1-alpha», «0.2» → версия. Всё после дефиса отбрасывается.
        public static bool TryParseVersion(string tag, out Version v)
        {
            v = null;
            if (tag == null) return false;
            string s = tag.Trim().TrimStart('v', 'V');
            int dash = s.IndexOf('-');
            if (dash >= 0) s = s.Substring(0, dash);
            string[] parts = s.Split('.');
            if (parts.Length < 2 || parts.Length > 3) return false;
            int[] n = new int[3];
            for (int i = 0; i < parts.Length; i++)
                if (!int.TryParse(parts[i], out n[i]) || n[i] < 0 || n[i] > 65000) return false;
            v = new Version(n[0], n[1], n[2], 0);
            return true;
        }

        // Выбирает из ответа GitHub самый новый релиз, в котором есть файл Kapsula.exe.
        // sha — контрольная сумма из поля digest; если её нет, shaUrl — адрес файла Kapsula.exe.sha256.
        public static bool PickRelease(string json, out Version version, out string url, out string sha, out string shaUrl)
        {
            version = null; url = null; sha = null; shaUrl = null;
            object root = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.DeserializeObject(json);
            var releases = new List<object>();
            if (root is object[]) releases.AddRange((object[])root); else releases.Add(root);
            foreach (object r in releases)
            {
                var rel = r as Dictionary<string, object>;
                if (rel == null) continue;
                object draft;
                if (rel.TryGetValue("draft", out draft) && draft is bool && (bool)draft) continue;
                object tag, assets;
                Version v;
                if (!rel.TryGetValue("tag_name", out tag) || !TryParseVersion(tag as string, out v)) continue;
                if (version != null && v <= version) continue;
                if (!rel.TryGetValue("assets", out assets) || !(assets is object[])) continue;
                string u = null, h = null, hu = null;
                foreach (object a in (object[])assets)
                {
                    var asset = a as Dictionary<string, object>;
                    if (asset == null) continue;
                    object name, link, digest;
                    asset.TryGetValue("name", out name);
                    asset.TryGetValue("browser_download_url", out link);
                    asset.TryGetValue("digest", out digest);
                    string nm = (name as string ?? "").ToLowerInvariant();
                    if (nm == "kapsula.exe")
                    {
                        u = link as string;
                        string d = digest as string ?? "";
                        if (d.StartsWith("sha256:")) h = d.Substring(7).Trim().ToLowerInvariant();
                    }
                    else if (nm == "kapsula.exe.sha256") hu = link as string;
                }
                if (u == null) continue;
                version = v; url = u; sha = h; shaUrl = hu;
            }
            return version != null;
        }

        // Запасной путь без списка релизов: номер версии из version.txt, файлы — по известным адресам релиза.
        static bool FindDirect(out Version v, out string url, out string shaUrl)
        {
            url = null; shaUrl = null;
            string text = System.Text.Encoding.ASCII.GetString(Get("https://raw.githubusercontent.com/" + Repo + "/main/version.txt"));
            if (!TryParseVersion(text, out v)) return false;
            string tag = "v" + v.Major + "." + v.Minor + "." + v.Build;
            url = "https://github.com/" + Repo + "/releases/download/" + tag + "/Kapsula.exe";
            shaUrl = url + ".sha256";
            return true;
        }

        // Откуда можно качать файл обновления: только релизы своего репозитория по https (с --updatefeed — только этот
        // компьютер). Сверяется адрес в том виде, в каком его запросит загрузка: «..» и «\» Uri уже разобрал. По началу
        // строки «…/releases/download/../../чужой/…» прошёл бы и привёл в другой репозиторий. «%2e%2e» сервер может
        // прочитать как «..» — такой адрес тоже не годится
        static bool AllowedUrl(string url)
        {
            Uri u;
            if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            if (Uri.UnescapeDataString(u.AbsolutePath).Contains("..")) return false;
            if (FeedOverride != null) return url.StartsWith("http://127.0.0.1:", StringComparison.Ordinal) && u.Host == "127.0.0.1";
            return u.AbsoluteUri.StartsWith("https://github.com/" + Repo + "/releases/download/", StringComparison.Ordinal);
        }

        // С ограничением времени, как загрузка погоды (Services.cs): у WebClient его нет, и подвисшее соединение держало бы
        // «Проверяю…» в настройках до 100 секунд на ответ и до 5 минут на чтение. 15 секунд — на ответ, 30 — на каждое
        // чтение (не на весь файл: медленная сеть файл всё равно докачает)
        static byte[] Get(string url)
        {
            System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072;
            var rq = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
            rq.UserAgent = "Kapsula-Updater";
            rq.Accept = url.Contains("api.github.com") ? "application/vnd.github+json" : "*/*";
            rq.Timeout = 15000; rq.ReadWriteTimeout = 30000;
            using (var r = rq.GetResponse())
            using (var s = r.GetResponseStream())
            using (var ms = new System.IO.MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        static string Sha256(byte[] data)
        {
            using (var s = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(s.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        // true — новая версия поставлена, проверять дальше незачем
        static bool Check()
        {
            string feed = FeedOverride ?? "https://api.github.com/repos/" + Repo + "/releases?per_page=10";
            if (FeedOverride != null && !feed.StartsWith("http://127.0.0.1:")) return false;
            Version v; string url, sha, shaUrl;
            try
            {
                if (SkipApi) throw new System.Net.WebException("список релизов отключён ключом --noapi");
                string json = System.Text.Encoding.UTF8.GetString(Get(feed));
                if (!PickRelease(json, out v, out url, out sha, out shaUrl)) return false;
            }
            catch (System.Net.WebException we)
            {
                // GitHub ограничивает число запросов списка релизов с одного адреса (общий Wi-Fi, VPN, мобильная сеть),
                // а где-то этот адрес недоступен вовсе. Тогда узнаём версию по файлу version.txt в репозитории.
                if (FeedOverride != null) throw;   // ответ закроет Start, когда прочитает его код
                if (we.Response != null) try { we.Response.Close(); } catch { }   // ответ с ошибкой (403 — лимит) держит одно из двух соединений к адресу до сборки мусора
                if (!FindDirect(out v, out url, out shaUrl)) return false;
                sha = null;
            }
            if (v <= Current) return false;
            if (!AllowedUrl(url)) throw new Exception("неожиданный адрес файла: " + url);

            if (sha == null && shaUrl != null && AllowedUrl(shaUrl))
            {
                string text = System.Text.Encoding.ASCII.GetString(Get(shaUrl)).Trim();
                if (text.Length >= 64) sha = text.Substring(0, 64).ToLowerInvariant();
            }
            if (sha == null || sha.Length != 64) throw new Exception("у релиза " + v + " нет контрольной суммы, обновление пропущено");

            byte[] data = Get(url);
            if (data.Length < 50000 || data.Length > 100 * 1024 * 1024 || data[0] != 'M' || data[1] != 'Z') throw new Exception("скачанный файл не похож на программу");
            if (Sha256(data) != sha) throw new Exception("контрольная сумма не совпала, обновление отброшено");

            string exe = ExePath;
            // Пока мы работали, core.txt перенёс kapsula.txt в общую папку dev.txt: нашего файла на прежнем месте нет.
            // Подменять нечего — новая версия придёт через core.txt или при следующем запуске.
            if (!System.IO.File.Exists(exe)) throw new Exception("kapsula.txt перенесли в другую папку — обновление после перезапуска");
            string fresh = System.IO.Path.ChangeExtension(exe, ".new.exe");
            string old = System.IO.Path.ChangeExtension(exe, ".old.exe");
            System.IO.File.WriteAllBytes(fresh, data);
            // Версия внутри файла должна быть новее нашей: иначе мы бы «обновлялись» по кругу.
            Version inside = System.Reflection.AssemblyName.GetAssemblyName(fresh).Version;
            if (inside <= Current) { System.IO.File.Delete(fresh); throw new Exception("в релизе " + v + " лежит файл версии " + inside); }

            // Работающую программу нельзя перезаписать, но можно переименовать — так и подменяем.
            if (System.IO.File.Exists(old)) System.IO.File.Delete(old);
            System.IO.File.Move(exe, old);
            try { System.IO.File.Move(fresh, exe); }
            catch { System.IO.File.Move(old, exe); throw; }

            installed = true;
            string text2 = inside.Major + "." + inside.Minor + "." + inside.Build;
            if (island != null) island.Dispatcher.BeginInvoke(new Action(delegate { island.UpdateInstalled(text2); }));
            return true;
        }

        public static void Restart()
        {
            try { System.Diagnostics.Process.Start(ExePath, "--wait --updated"); } catch (Exception ex) { Store.LogError("перезапуск", ex); return; }
            System.Windows.Application.Current.Shutdown();
        }
    }
}
