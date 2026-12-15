// Kapsula — «остров» для Windows. Часть исходного кода: Calendar.cs
// Ближайшие события: из календаря Windows (того же, что показывает приложение «Календарь» и панель часов) и, если вы
// вставили ссылку в настройках, из календаря по ссылке в формате iCal (Google Календарь, Outlook.com и другие).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.ApplicationModel.Appointments;

namespace Kapsula
{
    // название и место — не null: без места (событие из проверки, день рождения) подсказки и список дня не падают
    // End — когда событие кончается; у выдуманных событий из проверок его нет (значение по умолчанию)
    class CalEvent { public string Subject = "", Location = ""; public DateTime Start, End; public bool AllDay; }

    // Календарь Windows читается только с этого компьютера — за ним Kapsula в сеть не ходит. Календарь по ссылке Kapsula
    // скачивает сама: раз в 15 минут и только с того адреса, который вы вставили (ссылка хранится зашифрованной Windows).
    static class Calendar
    {
        static List<CalEvent> events = new List<CalEvent>();
        static int loadedAt, running;
        public static volatile bool Failed;
        // Календарь прочитан: Windows дала к нему доступ, скачался календарь по ссылке или события подставлены проверкой.
        // Без этого остров не говорит другим приложениям «событий нет» — он просто не знает
        public static volatile bool Loaded;
        // Растёт после каждой удачной загрузки: открытая вкладка «Сегодня» по нему видит, что события дочитались
        public static int Version;
        static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

        // события каждого источника отдельно; events — они вместе (Merge)
        static List<CalEvent> winEvents = new List<CalEvent>(), feedEvents = new List<CalEvent>();
        static volatile bool winLoaded, winFailed, feedLoaded;

        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            var done = new ManualResetEvent(false);
            op.Completed = delegate { done.Set(); };
            if (!done.WaitOne(8000)) throw new TimeoutException();
            return op.GetResults();
        }

        public static List<CalEvent> Events() { lock (typeof(Calendar)) return new List<CalEvent>(events); }

        // Только для проверок (отдельная папка настроек): выдуманные события вместо настоящего календаря
        public static void TestSet(List<CalEvent> list) { if (!Store.Test) return; lock (typeof(Calendar)) events = new List<CalEvent>(list); Loaded = true; Interlocked.Increment(ref Version); }

        // Перечитать события — с запасом на месяц назад и три вперёд, для календаря во вкладке «Сегодня» (не чаще раза в пять минут).
        // Календарь по ссылке — заодно, но не чаще раза в 15 минут
        public static void Refresh(bool force)
        {
            if (Store.Test) return;   // в проверках настоящий календарь не читаем — на снимках только выдуманное
            RefreshFeed(force);
            int now = Environment.TickCount;
            if (!force && loadedAt != 0 && unchecked(now - loadedAt) < 5 * 60000) return;
            if (Interlocked.Exchange(ref running, 1) != 0) return;
            loadedAt = now | 1;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    AppointmentStore store = Wait(AppointmentManager.RequestStoreAsync(AppointmentStoreAccessType.AllCalendarsReadOnly));
                    var list = new List<CalEvent>();
                    if (store != null)
                        foreach (Appointment a in Wait(store.FindAppointmentsAsync(DateTimeOffset.Now.Date.AddDays(-40), TimeSpan.FromDays(110))))
                        {
                            if (a.IsCanceledMeeting) continue;
                            // название и место бывают пробелом или адресом в несколько строк (вставлен из почты) — одной строкой:
                            // без пустой строки под названием и без висячего «·» в подсказках; пустое название — «Без названия»
                            string subj = Regex.Replace(a.Subject ?? "", "\\s+", " ").Trim();
                            string loc = Regex.Replace(a.Location ?? "", "\\s+", " ").Trim();
                            list.Add(new CalEvent { Subject = subj.Length > 0 ? subj : "Без названия", Location = loc, Start = a.StartTime.LocalDateTime, End = a.StartTime.LocalDateTime + a.Duration, AllDay = a.AllDay });
                        }
                    lock (typeof(Calendar)) winEvents = list;
                    winLoaded = store != null;
                    winFailed = false;
                    Publish();
                }
                catch { winFailed = true; Failed = !feedLoaded; }
                finally { running = 0; }
            });
        }

        // Оба источника — в один список; что прочитано и что нет — для острова и хаба
        static void Publish()
        {
            lock (typeof(Calendar)) events = Merge(winEvents, feedEvents);
            Loaded = winLoaded || feedLoaded;
            Failed = winFailed && !feedLoaded;
            Interlocked.Increment(ref Version);
        }

        // События календаря Windows и календаря по ссылке — одним списком по времени. Одно и то же событие бывает в обоих
        // (тот же календарь Google подключён и к Windows) или дважды в файле — второй раз его не показываем
        public static List<CalEvent> Merge(List<CalEvent> win, List<CalEvent> feed)
        {
            var res = new List<CalEvent>();
            var seen = new HashSet<string>();
            foreach (CalEvent e in win) if (seen.Add(e.Subject + "|" + e.Start.Ticks)) res.Add(e);
            foreach (CalEvent e in feed) if (seen.Add(e.Subject + "|" + e.Start.Ticks)) res.Add(e);
            res.Sort(delegate(CalEvent x, CalEvent y) { return x.Start.CompareTo(y.Start); });
            return res;
        }

        // «сегодня в 15:00», «завтра в 9:30», «сегодня, весь день», «15 ноября в 10:00» — месяц всегда по-русски,
        // как и остальной остров, даже если в Windows английский или украинский формат дат
        public static string When(CalEvent e, DateTime now)
        {
            string day = e.Start.Date == now.Date ? "сегодня" : e.Start.Date == now.Date.AddDays(1) ? "завтра" : e.Start.ToString("d MMMM", Ru);
            return e.AllDay ? day + ", весь день" : day + " в " + e.Start.ToString("H:mm", Ru);
        }

        // «через 10 мин», «через 1 ч 5 мин», «сейчас»
        public static string In(DateTime start, DateTime now)
        {
            int min = (int)Math.Ceiling((start - now).TotalMinutes);
            if (min <= 0) return "сейчас";
            if (min < 60) return "через " + min + " мин";
            return "через " + (min / 60) + " ч" + (min % 60 > 0 ? " " + (min % 60) + " мин" : "");
        }

        // ================================================================ календарь по ссылке (iCal)
        // Ссылка хранится как ключ Cider (Secrets): зашифрованной Windows, под своим именем в настройках
        public const string FeedKey = "icalUrl";
        const string FeedEnv = "KAPSULA_ICAL_URL";
        static int feedAt, feedRunning;
        static string feedRaw, feedUrl = "";
        // для строки в настройках: когда календарь по ссылке скачался в последний раз и почему не скачался
        public static DateTime FeedLoadedAt = DateTime.MinValue;
        public static volatile string FeedError;

        // Ссылка расшифровывается, только когда её сменили, а не на каждом шаге острова
        public static string FeedUrl
        {
            get
            {
                string raw = Store.Get(FeedKey);
                lock (typeof(Calendar))
                {
                    if (raw != feedRaw) { feedRaw = raw; feedUrl = Secrets.GetKey(FeedKey, FeedEnv).Trim(); }
                    return feedUrl;
                }
            }
        }

        public static bool FeedSet { get { return FeedUrl.Length > 0; } }

        // Ссылку сохранили, сменили или удалили (настройки): прежние события по ссылке убираем, новые скачиваем сразу
        public static void FeedChanged()
        {
            if (Store.Test) return;   // в проверках в сеть не ходим, а выдуманные события не трогаем
            lock (typeof(Calendar)) feedEvents = new List<CalEvent>();
            feedLoaded = false; FeedLoadedAt = DateTime.MinValue; FeedError = null; feedAt = 0;
            Publish();
            RefreshFeed(true);
        }

        static void RefreshFeed(bool force)
        {
            string url = FeedUrl;
            if (url.Length == 0) return;
            int now = Environment.TickCount;
            if (!force && feedAt != 0 && unchecked(now - feedAt) < 15 * 60000) return;
            if (Interlocked.Exchange(ref feedRunning, 1) != 0) return;
            feedAt = now | 1;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool stale = false;   // пока скачивали, ссылку сменили — это уже не тот календарь
                try
                {
                    string http = FeedHttpUrl(url);
                    if (http == null) throw new InvalidDataException("это не ссылка");
                    string text = Fetch(http);
                    DateTime today = DateTime.Now.Date;
                    List<CalEvent> list = ParseIcs(text, today.AddDays(-40), today.AddDays(70), TimeZoneInfo.Local);
                    if (url != FeedUrl) { stale = true; return; }
                    lock (typeof(Calendar)) feedEvents = list;
                    feedLoaded = true; FeedLoadedAt = DateTime.Now; FeedError = null;
                    Publish();
                }
                catch (Exception ex)
                {
                    if (url == FeedUrl) FeedError = FeedReason(ex); else stale = true;
                    var we = ex as WebException;
                    if (we != null && we.Response != null) try { we.Response.Close(); } catch { }   // ответ с ошибкой держит соединение
                }
                finally { if (stale) feedAt = 0; feedRunning = 0; }   // новую ссылку скачает следующий шаг острова
            });
        }

        // Адрес для скачивания. webcal:// — так ссылки на календари часто выдают — это тот же https://. Не ссылка — null
        public static string FeedHttpUrl(string s)
        {
            s = (s ?? "").Trim();
            if (s.StartsWith("webcals://", StringComparison.OrdinalIgnoreCase)) s = "https://" + s.Substring(10);
            else if (s.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) s = "https://" + s.Substring(9);
            Uri u;
            if (!Uri.TryCreate(s, UriKind.Absolute, out u) || (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp) || u.Host.Length == 0) return null;
            return s;
        }

        // Мягкая проверка в поле настроек: ссылка всё равно сохраняется. Пусто — похоже на ссылку
        public static string UrlHint(string s)
        {
            return string.IsNullOrWhiteSpace(s) || FeedHttpUrl(s) != null ? "" : "Похоже, это не ссылка на календарь — такая ссылка начинается с «https://» или «webcal://».";
        }

        static string Fetch(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "Kapsula/" + Updater.CurrentText;
            rq.Timeout = 15000; rq.ReadWriteTimeout = 15000;
            rq.AutomaticDecompression = DecompressionMethods.GZip;
            using (var r = rq.GetResponse())
            using (var s = r.GetResponseStream())
            {
                var ms = new MemoryStream();
                var buf = new byte[65536];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    ms.Write(buf, 0, n);
                    if (ms.Length > 16L * 1024 * 1024) throw new InvalidDataException("календарь больше 16 МБ");
                }
                string text = Encoding.UTF8.GetString(ms.ToArray());
                if (text.IndexOf("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) < 0) throw new InvalidDataException("по ссылке не календарь");
                return text;
            }
        }

        // Почему календарь по ссылке не скачался — по-русски, для строки в настройках
        public static string FeedReason(Exception ex)
        {
            if (ex is InvalidDataException) return ex.Message;
            var we = ex as WebException;
            if (we != null)
            {
                var r = we.Response as HttpWebResponse;
                if (r != null)
                {
                    int code = (int)r.StatusCode;
                    return code == 401 || code == 403 || code == 404 ? "ссылка не подходит, сервер ответил " + code : "сервер ответил " + code;
                }
                if (we.Status == WebExceptionStatus.Timeout) return "сервер не ответил";
                if (we.Status == WebExceptionStatus.NameResolutionFailure || we.Status == WebExceptionStatus.ConnectFailure) return "нет связи с сервером";
                if (we.Status == WebExceptionStatus.TrustFailure || we.Status == WebExceptionStatus.SecureChannelFailure) return "нет защищённого соединения с сервером";
            }
            return "ошибка при скачивании";
        }

        // Сколько событий по ссылке ещё впереди (и идут сейчас)
        public static int FeedUpcoming(DateTime now)
        {
            int n = 0;
            lock (typeof(Calendar)) foreach (CalEvent e in feedEvents) if (e.Start >= now || e.End > now) n++;
            return n;
        }

        // Строка в настройках под ссылкой: скачался ли календарь, когда и что впереди. Пусто — ссылки нет
        public static string FeedStatus(bool set, int upcoming, DateTime loadedAt, string error, DateTime now)
        {
            if (!set) return "";
            if (loadedAt == DateTime.MinValue) return error != null ? "Не удалось загрузить: " + error + "." : "Загружаю календарь…";
            string when = loadedAt.Date == now.Date ? "в " + loadedAt.ToString("H:mm", Ru) : loadedAt.ToString("d MMMM 'в' H:mm", Ru);
            string s = "Обновлено " + when + " · впереди событий: " + upcoming + ".";
            return error != null ? s + " Обновить не удалось: " + error + "." : s;
        }

        // Разбор файла календаря (.ics) — только то, что нужно острову: начало и конец (DTSTART и DTEND: со своим часовым
        // поясом TZID, в UTC, без пояса и на весь день), название (SUMMARY) и повторы каждый день или каждую неделю (RRULE
        // с INTERVAL, BYDAY, COUNT и UNTIL). Другие повторы (раз в месяц, раз в год) — только первым событием.
        // Исключения из повторов (EXDATE) пропускаются. Перенесённый или изменённый повтор Google и Outlook пишут отдельным
        // событием с тем же UID и RECURRENCE-ID — начало повтора, который оно заменяет: этот повтор не показываем, а событие —
        // да. Отменённые события (STATUS:CANCELLED) не показываем, отменённый повтор — тоже. Одно испорченное событие не
        // мешает остальным. Возвращает события, которые задевают промежуток [from, to), во времени пояса local, по порядку
        public static List<CalEvent> ParseIcs(string text, DateTime from, DateTime to, TimeZoneInfo local)
        {
            var res = new List<CalEvent>();
            if (string.IsNullOrEmpty(text)) return res;
            if (local == null) local = TimeZoneInfo.Local;
            // длинные строки по стандарту переносятся: перевод строки и пробел (или табуляция) — склеиваем обратно
            var lines = new List<string>();
            foreach (string l in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                if (l.Length > 0 && (l[0] == ' ' || l[0] == '\t') && lines.Count > 0) lines[lines.Count - 1] += l.Substring(1);
                else lines.Add(l);
            }
            // сначала все события: замена повтора бывает в файле и раньше самого повторяющегося события
            var evs = new List<IcsEvent>();
            IcsEvent ev = null;
            int depth = 0;   // блоки внутри события (напоминание VALARM со своим SUMMARY) не читаем
            foreach (string line in lines)
            {
                string name, value, tzid;
                bool isDate;
                if (!SplitLine(line, out name, out value, out tzid, out isDate)) continue;
                if (name == "BEGIN")
                {
                    if (ev != null) depth++;
                    else if (string.Equals(value.Trim(), "VEVENT", StringComparison.OrdinalIgnoreCase)) { ev = new IcsEvent(); depth = 0; }
                    continue;
                }
                if (name == "END")
                {
                    if (ev == null) continue;
                    if (depth > 0) { depth--; continue; }
                    evs.Add(ev);
                    ev = null;
                    continue;
                }
                if (ev == null || depth > 0) continue;
                if (name == "SUMMARY") ev.Summary = Unescape(value);
                else if (name == "DTSTART") { ev.Start = value; ev.TzStart = tzid; ev.DateStart = isDate; }
                else if (name == "DTEND") { ev.End = value; ev.TzEnd = tzid; ev.DateEnd = isDate; }
                else if (name == "RRULE") ev.Rule = value;
                else if (name == "UID") ev.Uid = value.Trim();
                else if (name == "STATUS") ev.Cancelled = string.Equals(value.Trim(), "CANCELLED", StringComparison.OrdinalIgnoreCase);
                else if (name == "RECURRENCE-ID") ev.ReplacesStamp = new IcsStamp { Value = value, Tz = tzid, Date = isDate };
                else if (name == "EXDATE")
                    foreach (string v in value.Split(',')) if (v.Trim().Length > 0) ev.Skip.Add(new IcsStamp { Value = v, Tz = tzid, Date = isDate });
            }
            // повторы, которые заменены отдельными событиями (перенесены, изменены или отменены), — по UID
            var replaced = new Dictionary<string, List<IcsStamp>>();
            foreach (IcsEvent e in evs)
            {
                if (e.ReplacesStamp == null || string.IsNullOrEmpty(e.Uid)) continue;
                List<IcsStamp> l;
                if (!replaced.TryGetValue(e.Uid, out l)) { l = new List<IcsStamp>(); replaced[e.Uid] = l; }
                l.Add(e.ReplacesStamp);
            }
            foreach (IcsEvent e in evs)
            {
                if (e.Cancelled) continue;
                var skip = new List<IcsStamp>(e.Skip);
                List<IcsStamp> moved;
                if (e.ReplacesStamp == null && e.Uid != null && replaced.TryGetValue(e.Uid, out moved)) skip.AddRange(moved);
                try { AddEvent(res, e, skip, from, to, local); }
                catch { }   // испорченное событие (огромный INTERVAL, 9999 год) — без него, а календарь целиком остаётся
            }
            res.Sort(delegate(CalEvent x, CalEvent y) { return x.Start.CompareTo(y.Start); });
            return res;
        }

        // Одно событие VEVENT, как оно записано в файле
        class IcsEvent
        {
            public string Summary, Start, End, TzStart, TzEnd, Rule, Uid;
            public bool DateStart, DateEnd, Cancelled;
            public IcsStamp ReplacesStamp;                          // RECURRENCE-ID: этот повтор события с тем же UID событие заменяет
            public readonly List<IcsStamp> Skip = new List<IcsStamp>();   // EXDATE: повторы, которых нет
        }

        // Время из EXDATE или RECURRENCE-ID со своими TZID и VALUE=DATE
        class IcsStamp { public string Value, Tz; public bool Date; }

        // «ИМЯ;ПАРАМЕТР=…;…:значение» → имя (заглавными), значение, TZID и VALUE=DATE. Двоеточие и «;» в кавычках — часть параметра
        static bool SplitLine(string line, out string name, out string value, out string tzid, out bool isDate)
        {
            name = value = tzid = null; isDate = false;
            var parts = new List<string>();
            bool quoted = false;
            int from = 0, colon = -1;
            for (int i = 0; i < line.Length && colon < 0; i++)
            {
                char c = line[i];
                if (c == '"') quoted = !quoted;
                else if (!quoted && (c == ';' || c == ':'))
                {
                    parts.Add(line.Substring(from, i - from));
                    from = i + 1;
                    if (c == ':') colon = i;
                }
            }
            if (colon < 0 || parts.Count == 0) return false;
            value = line.Substring(colon + 1);
            name = parts[0].Trim().ToUpperInvariant();
            for (int i = 1; i < parts.Count; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = parts[i].Substring(0, eq).Trim().ToUpperInvariant(), v = parts[i].Substring(eq + 1).Trim().Trim('"');
                if (k == "TZID") tzid = v;
                else if (k == "VALUE" && v.ToUpperInvariant() == "DATE") isDate = true;
            }
            return name.Length > 0;
        }

        // \, \; \\ — сам знак; перевод строки — пробелом (название всё равно одной строкой)
        static string Unescape(string v)
        {
            var sb = new StringBuilder(v.Length);
            for (int i = 0; i < v.Length; i++)
            {
                char c = v[i];
                if (c == '\\' && i + 1 < v.Length) { char n = v[++i]; sb.Append(n == 'n' || n == 'N' ? ' ' : n); }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        // 20261215 — день, 20261215T100000 — время по поясу события (или без пояса), 20261215T070000Z — UTC
        static bool ParseStamp(string v, out DateTime t, out bool date, out bool utc)
        {
            t = DateTime.MinValue; date = false; utc = false;
            v = (v ?? "").Trim();
            if (v.EndsWith("Z", StringComparison.OrdinalIgnoreCase)) { utc = true; v = v.Substring(0, v.Length - 1); }
            if (v.Length == 8) { date = true; utc = false; return DateTime.TryParseExact(v, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t); }
            return DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
        }

        // skip — повторы, которых нет (EXDATE) или которые заменены отдельными событиями (RECURRENCE-ID)
        static void AddEvent(List<CalEvent> res, IcsEvent ev, List<IcsStamp> skip, DateTime from, DateTime to, TimeZoneInfo local)
        {
            DateTime s, e;
            bool sDate, sUtc, eDate, eUtc;
            if (!ParseStamp(ev.Start, out s, out sDate, out sUtc)) return;
            bool allDay = sDate || ev.DateStart;
            if (allDay) { s = s.Date; sUtc = false; }
            TimeZoneInfo zone = allDay || sUtc ? null : Zone(ev.TzStart);
            string subj = Regex.Replace(ev.Summary ?? "", "\\s+", " ").Trim();
            if (subj.Length == 0) subj = "Без названия";
            // длительность — по первому событию; у повторов она та же
            TimeSpan dur = allDay ? TimeSpan.FromDays(1) : TimeSpan.Zero;
            if (ev.End != null && ParseStamp(ev.End, out e, out eDate, out eUtc))
                dur = allDay ? e.Date - s : ToLocal(e, eUtc, eDate || ev.DateEnd ? null : Zone(ev.TzEnd), local) - ToLocal(s, sUtc, zone, local);
            if (dur < TimeSpan.Zero) dur = TimeSpan.Zero;
            if (allDay && dur < TimeSpan.FromDays(1)) dur = TimeSpan.FromDays(1);
            // пропущенные повторы — в том же времени пояса local, что и сами повторы: так совпадают и записанные в UTC,
            // и в другом поясе. Пропуск днём (VALUE=DATE) убирает повтор в этот день
            var skipAt = new HashSet<DateTime>();
            var skipDay = new HashSet<DateTime>();
            foreach (IcsStamp k in skip)
            {
                DateTime t;
                bool kDate, kUtc;
                if (!ParseStamp(k.Value, out t, out kDate, out kUtc)) continue;
                if (kDate || k.Date) skipDay.Add(t.Date);
                else skipAt.Add(allDay ? t : ToLocal(t, kUtc, kUtc ? null : Zone(k.Tz ?? ev.TzStart), local));
            }
            Action<DateTime> add = delegate(DateTime w)
            {
                DateTime st = allDay ? w : ToLocal(w, sUtc, zone, local);
                if (skipAt.Contains(st) || skipDay.Contains(allDay ? st : w.Date)) return;
                DateTime en = st + dur;
                if (st >= to || st < from && en <= from) return;
                res.Add(new CalEvent { Subject = subj, Location = "", Start = st, End = en, AllDay = allDay });
            };
            Expand(s, ev.Rule, sUtc, zone, local, from, to, add);
        }

        // Время события → время пояса local. UTC переводится; со своим поясом — по правилам этого пояса (с летним временем);
        // без пояса и с поясом, которого Windows не знает, — как есть, временем этого компьютера
        static DateTime ToLocal(DateTime w, bool utc, TimeZoneInfo zone, TimeZoneInfo local)
        {
            try
            {
                if (utc) return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(w, DateTimeKind.Utc), local);
                if (zone != null) return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(w, DateTimeKind.Unspecified), zone, local);
            }
            catch { }   // времени нет в этом поясе (час перевода на летнее)
            return DateTime.SpecifyKind(w, DateTimeKind.Unspecified);
        }

        static bool Weekday(string s, out DayOfWeek d)
        {
            d = DayOfWeek.Monday;
            switch (s)
            {
                case "MO": d = DayOfWeek.Monday; return true;
                case "TU": d = DayOfWeek.Tuesday; return true;
                case "WE": d = DayOfWeek.Wednesday; return true;
                case "TH": d = DayOfWeek.Thursday; return true;
                case "FR": d = DayOfWeek.Friday; return true;
                case "SA": d = DayOfWeek.Saturday; return true;
                case "SU": d = DayOfWeek.Sunday; return true;
            }
            return false;
        }

        // Повторы события: каждый день или каждую неделю. Время повторов — по поясу самого события (start — в нём же),
        // поэтому после перехода на летнее время встреча остаётся в 10:00
        static void Expand(DateTime start, string rrule, bool utc, TimeZoneInfo zone, TimeZoneInfo local, DateTime from, DateTime to, Action<DateTime> add)
        {
            if (string.IsNullOrEmpty(rrule)) { add(start); return; }
            string freq = "", until = null, byday = null;
            int interval = 1, count = 0;
            DayOfWeek wkst = DayOfWeek.Monday;
            bool odd = false;   // в правиле есть то, чего остров пока не понимает
            foreach (string part in rrule.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim().ToUpperInvariant(), v = part.Substring(eq + 1).Trim().ToUpperInvariant();
                switch (k)
                {
                    case "FREQ": freq = v; break;
                    case "INTERVAL": if (!int.TryParse(v, out interval) || interval < 1) interval = 1; break;
                    case "COUNT": if (!int.TryParse(v, out count) || count < 0) count = 0; break;
                    case "UNTIL": until = v; break;
                    case "BYDAY": byday = v; break;
                    case "WKST": { DayOfWeek d; if (Weekday(v, out d)) wkst = d; } break;
                    default: odd = true; break;   // BYMONTH, BYMONTHDAY, BYSETPOS и прочее
                }
            }
            List<DayOfWeek> days = null;
            if (byday != null)
            {
                days = new List<DayOfWeek>();
                foreach (string d in byday.Split(','))
                {
                    DayOfWeek w;
                    if (Weekday(d.Trim(), out w)) days.Add(w); else odd = true;   // «1MO», «-1FR» — это повторы по месяцам
                }
            }
            if (odd || freq != "DAILY" && freq != "WEEKLY") { add(start); return; }
            // UNTIL — включительно, во времени самого события
            DateTime last = DateTime.MaxValue;
            DateTime u;
            bool uDate, uUtc;
            if (until != null && ParseStamp(until, out u, out uDate, out uUtc))
            {
                if (uDate) last = u.Date.AddDays(1).AddTicks(-1);
                else if (uUtc && !utc)
                {
                    try { last = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(u, DateTimeKind.Utc), zone ?? local); }
                    catch { last = u; }
                }
                else last = u;
            }
            // окно — с запасом в двое суток: повторы ещё во времени события, а не пояса local
            DateTime lo = from.AddDays(-2), hi = to.AddDays(2);
            int made = 0;
            if (freq == "DAILY")
            {
                long k = 0;
                if (count == 0 && lo > start) k = (long)((lo - start).TotalDays / interval);   // без COUNT — сразу к окну
                for (int guard = 0; guard < 20000; guard++, k++)
                {
                    DateTime w = start.AddDays((double)k * interval);
                    if (w > last || w > hi) return;
                    if (days != null && !days.Contains(w.DayOfWeek)) continue;
                    if (count > 0 && ++made > count) return;
                    add(w);
                }
                return;
            }
            // каждую неделю: недели — от дня WKST (обычно понедельник), внутри недели — дни из BYDAY, без него — день начала
            if (days == null || days.Count == 0) days = new List<DayOfWeek> { start.DayOfWeek };
            DateTime week0 = start.Date.AddDays(-(((int)start.DayOfWeek - (int)wkst + 7) % 7));
            long n = 0;
            if (count == 0 && lo > week0) n = (long)((lo - week0).TotalDays / 7 / interval);
            for (int guard = 0; guard < 5000; guard++, n++)
            {
                DateTime ws = week0.AddDays((double)n * interval * 7);
                if (ws > last || ws > hi) return;
                for (int d = 0; d < 7; d++)
                {
                    DateTime w = ws.AddDays(d) + start.TimeOfDay;
                    if (!days.Contains(w.DayOfWeek) || w < start) continue;
                    if (w > last) return;
                    if (count > 0 && ++made > count) return;
                    add(w);
                }
            }
        }

        // ---- часовые пояса событий. Outlook пишет имена Windows (Russian Standard Time), Google — имена IANA (Europe/Moscow)
        static readonly Dictionary<string, TimeZoneInfo> zones = new Dictionary<string, TimeZoneInfo>();

        // Пояс по имени из TZID; незнакомый — null (такое время считается временем этого компьютера)
        public static TimeZoneInfo Zone(string tzid)
        {
            tzid = (tzid ?? "").Trim().Trim('"');
            if (tzid.Length == 0) return null;
            lock (zones)
            {
                TimeZoneInfo z;
                if (zones.TryGetValue(tzid, out z)) return z;
                try { z = TimeZoneInfo.FindSystemTimeZoneById(tzid); }
                catch
                {
                    string win = IanaToWindows(tzid);
                    if (win != null) try { z = TimeZoneInfo.FindSystemTimeZoneById(win); } catch { z = null; }
                }
                zones[tzid] = z;
                return z;
            }
        }

        [DllImport("icu.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        static extern int ucal_getWindowsTimeZoneID(string id, int len, StringBuilder winid, int winidCapacity, ref int status);

        // Имя IANA → имя Windows через ICU, который есть в Windows 10 1903 и новее; в старых Windows — null
        static string IanaToWindows(string iana)
        {
            try
            {
                var sb = new StringBuilder(128);
                int status = 0;
                int n = ucal_getWindowsTimeZoneID(iana, iana.Length, sb, sb.Capacity, ref status);
                return status <= 0 && n > 0 ? sb.ToString(0, n) : null;
            }
            catch { return null; }
        }
    }
}
