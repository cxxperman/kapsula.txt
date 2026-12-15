// Kapsula — «остров» для Windows. Часть исходного кода: Integrations.cs
// Связь с другими программами: Discord (через Vencord) и Steam.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Kapsula
{
    // ================================================================ Discord
    // В Vencord есть встроенный плагин XSOverlay: он сам отправляет уведомления о сообщениях и звонках программе
    // на этом же компьютере (ws://127.0.0.1:42070). Kapsula слушает этот порт и показывает их карточками.
    // В Discord при этом ничего не меняется и ничего не устанавливается; канал односторонний — команд в Discord нет.
    static class DiscordBridge
    {
        public const int Port = 42070;
        public static event Action<string, string, byte[]> Notified;   // заголовок, текст, аватар (или null)
        public static volatile string Error;                            // почему не слушаем, если не слушаем
        static int clients;
        public static int Clients { get { return clients; } }
        static System.Net.HttpListener listener;
        static readonly object gate = new object();
        public static bool Listening { get { return listener != null; } }   // порт открыт — Discord может подключиться

        static string Roaming(string name) { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), name); }

        public static bool VencordFound
        {
            get { return System.IO.Directory.Exists(Roaming("Vencord")) || System.IO.Directory.Exists(Roaming("vesktop")) || System.IO.Directory.Exists(Roaming("Equicord")); }
        }

        public static bool Enabled { get { return VencordFound && Store.Get("discordVencord") != "0"; } }

        // Включён ли в Vencord плагин XSOverlay. Читаем файл настроек Vencord, ничего в нём не меняя.
        public static bool XsOverlayEnabled
        {
            get
            {
                try
                {
                    string f = System.IO.Path.Combine(Roaming("Vencord"), @"settings\settings.json");
                    return System.IO.File.Exists(f) && XsOverlayOn(System.IO.File.ReadAllText(f));
                }
                catch { return false; }
            }
        }

        public static bool XsOverlayOn(string settingsJson)
        {
            return Regex.IsMatch(settingsJson ?? "", "\"XSOverlay\"\\s*:\\s*\\{[^{}]*\"enabled\"\\s*:\\s*true");
        }

        public static void Start()
        {
            lock (gate)
            {
                if (listener != null || !Enabled) return;
                try
                {
                    var l = new System.Net.HttpListener();
                    l.Prefixes.Add("http://127.0.0.1:" + Port + "/");   // только этот компьютер, снаружи порт не виден
                    l.Start();
                    listener = l;
                    Error = null;
                }
                catch (Exception) { Error = "порт " + Port + " занят другой программой"; return; }
                var t = new Thread(Loop);
                t.IsBackground = true;
                t.Start(listener);
            }
        }

        public static void Stop()
        {
            lock (gate)
            {
                if (listener == null) return;
                try { listener.Close(); } catch { }
                listener = null;
            }
        }

        static void Loop(object o)
        {
            var l = (System.Net.HttpListener)o;
            while (true)
            {
                System.Net.HttpListenerContext ctx;
                try { ctx = l.GetContext(); } catch { return; }
                // Подключиться к локальному порту может и страница в браузере. Принимаем только сам Discord.
                if (!ctx.Request.IsWebSocketRequest || !OriginAllowed(ctx.Request.Headers["Origin"]))
                {
                    try { ctx.Response.StatusCode = 403; ctx.Response.Close(); } catch { }
                    continue;
                }
                var c = ctx;
                var t = new Thread(delegate() { Serve(c); });
                t.IsBackground = true;
                t.Start();
            }
        }

        public static bool OriginAllowed(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return true;   // не браузер: обычная программа на этом же компьютере
            Uri u;
            if (!Uri.TryCreate(origin, UriKind.Absolute, out u)) return false;
            string h = u.Host.ToLowerInvariant();
            return h == "discord.com" || h.EndsWith(".discord.com") || h == "discordapp.com" || h.EndsWith(".discordapp.com");
        }

        static void Serve(System.Net.HttpListenerContext ctx)
        {
            System.Net.WebSockets.WebSocket ws = null;
            bool counted = false;
            try
            {
                ws = ctx.AcceptWebSocketAsync(null).Result.WebSocket;
                Interlocked.Increment(ref clients); counted = true;
                var buf = new byte[16384];
                var ms = new System.IO.MemoryStream();
                while (ws.State == System.Net.WebSockets.WebSocketState.Open)
                {
                    var r = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result;
                    if (r.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                    ms.Write(buf, 0, r.Count);
                    if (ms.Length > 4 * 1024 * 1024) break;   // аватар в сообщении — десятки килобайт, больше быть не должно
                    if (!r.EndOfMessage) continue;
                    string json = Encoding.UTF8.GetString(ms.ToArray());
                    ms.SetLength(0);
                    string title, text; byte[] icon;
                    if (Parse(json, out title, out text, out icon))
                    {
                        var h = Notified;
                        if (h != null) h(title, text, icon);
                    }
                }
            }
            catch { }
            finally
            {
                if (counted) Interlocked.Decrement(ref clients);
                try { if (ws != null) ws.Dispose(); } catch { }
            }
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v != null ? v.ToString() : "";
        }

        // XSOverlay размечает упоминания тегами вида <color=#7289da>@имя</color> — убираем их.
        public static string Clean(string s, int max)
        {
            s = Regex.Replace(s ?? "", "<[^<>]{1,60}>", "");
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            if (s.Length <= max) return s;
            int n = max;
            if (n > 0 && char.IsHighSurrogate(s[n - 1])) n--;   // эмодзи (пара половинок-суррогатов) пополам не режем
            return s.Substring(0, n).TrimEnd() + "…";
        }

        // XSOverlay дописывает к тексту пометки по-английски: « [image: IMG_1234.png] », « [attachment: отчёт.pdf] »,
        // « [sticker] », « [embed] », а сообщение без текста называет «sent a sticker» или «sent message embed(s)».
        // Переводим до обрезки (иначе останется половина «[image: …]»). С заглавной — только сами пометки, текст человека не трогаем.
        static string RuContent(string s)
        {
            int pics = 0;
            var files = new List<string>();
            // имя файла может само содержать «]»: пометка кончается «]» в конце текста или перед следующей такой же пометкой
            s = Regex.Replace(s, @"\s*\[(image|attachment): (.*?)\](?=\s*$|\s+\[(?:image|attachment): )", delegate(Match m)
            {
                if (m.Groups[1].Value == "image") pics++; else files.Add(m.Groups[2].Value.Trim());
                return "";
            });
            bool sticker = Regex.IsMatch(s, @"\s\[sticker\](?=\s|$)");
            s = Regex.Replace(s, @"\s+\[(?:sticker|embed)\](?=\s|$)", "").Trim();   // «[embed]» — превью ссылки, сама ссылка уже в тексте
            bool embed = s == "sent message embed(s)";
            if (s == "sent a sticker") { sticker = true; s = ""; }
            if (embed) s = "";
            var parts = new List<string>();
            if (s.Length > 0) parts.Add(s);
            if (sticker) parts.Add("стикер");
            if (pics > 0)
            {
                int m10 = pics % 10, m100 = pics % 100;
                parts.Add(pics == 1 ? "картинка" : pics.ToString() + (char)0xA0 + (m10 == 1 && m100 != 11 ? "картинка" : m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? "картинки" : "картинок"));
            }
            foreach (string f in files) parts.Add("файл " + Ui.MiddleEllipsis(f, 40));
            if (parts.Count == 0 && embed) parts.Add("вложение");
            string r = string.Join(" · ", parts.ToArray());
            if (s.Length == 0 && r.Length > 0) r = char.ToUpper(r[0]) + r.Substring(1);   // «Картинка», «Файл отчёт.pdf», «Стикер»
            return r;
        }

        // Разбирает сообщение плагина XSOverlay: конверт { command: "SendNotification", jsonData: "<JSON уведомления>" }.
        public static bool Parse(string json, out string title, out string text, out byte[] icon)
        {
            title = null; text = null; icon = null;
            try
            {
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
                var env = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (env == null || Str(env, "command") != "SendNotification") return false;
                var n = ser.DeserializeObject(Str(env, "jsonData")) as Dictionary<string, object>;
                if (n == null) return false;
                string rt = Str(n, "title"), rx = Str(n, "content");
                if (rx == "Incoming call")
                {
                    // звонок: в заголовке «<имя> is calling you...» — остаётся имя (у личного звонка его нет — будет «Discord»)
                    rt = Regex.Replace(rt, @"\s*is calling you\.*\s*$", "");
                    rx = "Входящий звонок";
                }
                else if (rt == "Hello from Vendor!" && rx.StartsWith("This is a test notification", StringComparison.Ordinal))
                {
                    rt = ""; rx = "Проверочное уведомление — всё работает";   // кнопка проверки в настройках XSOverlay
                }
                else rx = RuContent(rx);
                // у беседы без названия в заголовке пустые скобки «()»; ответ на сообщение помечен « (reply)» в конце
                rt = Regex.Replace(Regex.Replace(rt, @"\s*\(\s*\)", ""), @"\s*\(reply\)\s*$", " · ответ");
                title = Clean(rt, 80);
                text = Clean(rx, 300);
                if (title == "" && text == "") return false;
                if (title == "") { title = "Discord"; }
                object b64;
                if (n.TryGetValue("useBase64Icon", out b64) && b64 is bool && (bool)b64)
                {
                    try { byte[] data = Convert.FromBase64String(Str(n, "icon")); if (data.Length > 100 && data.Length < 2 * 1024 * 1024) icon = data; } catch { }
                }
                return true;
            }
            catch { return false; }
        }
    }

    // ============================================== Локальный канал для плагинов
    // Небольшой WebSocket-сервер только для этого компьютера (127.0.0.1). К нему подключается плагин Kapsula,
    // работающий внутри другой программы, и передаёт события; обратно можно отправлять команды.
    class LocalWsServer
    {
        readonly int port;
        readonly Func<string, bool> originOk;
        readonly Action<string> onMessage;
        System.Net.HttpListener listener;
        readonly List<System.Net.WebSockets.WebSocket> sockets = new List<System.Net.WebSockets.WebSocket>();
        public string Error;
        public int Clients { get { lock (sockets) return sockets.Count; } }

        public LocalWsServer(int port, Func<string, bool> originOk, Action<string> onMessage)
        {
            this.port = port; this.originOk = originOk; this.onMessage = onMessage;
        }

        public bool Start()
        {
            if (listener != null) return true;
            try
            {
                var l = new System.Net.HttpListener();
                l.Prefixes.Add("http://127.0.0.1:" + port + "/");
                l.Start();
                listener = l;
                Error = null;
            }
            catch (Exception) { Error = "порт " + port + " занят другой программой"; return false; }
            var t = new Thread(Loop);
            t.IsBackground = true;
            t.Start(listener);
            return true;
        }

        public void Stop()
        {
            var l = listener; listener = null;
            try { if (l != null) l.Close(); } catch { }
        }

        void Loop(object o)
        {
            var l = (System.Net.HttpListener)o;
            while (true)
            {
                System.Net.HttpListenerContext ctx;
                try { ctx = l.GetContext(); } catch { return; }
                if (!ctx.Request.IsWebSocketRequest || !originOk(ctx.Request.Headers["Origin"]))
                {
                    try { ctx.Response.StatusCode = 403; ctx.Response.Close(); } catch { }
                    continue;
                }
                var c = ctx;
                var t = new Thread(delegate() { Serve(c); });
                t.IsBackground = true;
                t.Start();
            }
        }

        void Serve(System.Net.HttpListenerContext ctx)
        {
            System.Net.WebSockets.WebSocket ws = null;
            try
            {
                ws = ctx.AcceptWebSocketAsync(null).Result.WebSocket;
                lock (sockets) sockets.Add(ws);
                var buf = new byte[16384];
                var ms = new System.IO.MemoryStream();
                while (ws.State == System.Net.WebSockets.WebSocketState.Open)
                {
                    var r = ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None).Result;
                    if (r.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                    ms.Write(buf, 0, r.Count);
                    if (ms.Length > 4 * 1024 * 1024) break;
                    if (!r.EndOfMessage) continue;
                    string text = Encoding.UTF8.GetString(ms.ToArray());
                    ms.SetLength(0);
                    try { onMessage(text); } catch (Exception ex) { Store.LogError("канал плагина", ex); }
                }
            }
            catch { }
            finally
            {
                if (ws != null) { lock (sockets) sockets.Remove(ws); try { ws.Dispose(); } catch { } }
            }
        }

        // Команда всем подключённым плагинам (на будущее: кнопки на карточках)
        public void Broadcast(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            System.Net.WebSockets.WebSocket[] all;
            lock (sockets) all = sockets.ToArray();
            foreach (var ws in all)
            {
                try { lock (ws) ws.SendAsync(new ArraySegment<byte>(data), System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None).Wait(2000); } catch { }
            }
        }
    }

    // ===================================================== Steam через Millennium
    // Плагин Kapsula для Millennium работает внутри клиента Steam и присылает сюда его события.
    // Пока это пробная версия: события только записываются в файл, чтобы по ним сделать карточки.
    static class SteamBridge
    {
        public const int Port = 42071;
        static LocalWsServer server;
        public static event Action<Dictionary<string, object>> Received;

        public static string PluginsDir()
        {
            string s = Steam.Dir();
            if (s == null) return null;
            string m = System.IO.Path.Combine(s, "millennium");
            return System.IO.Directory.Exists(m) ? System.IO.Path.Combine(m, "plugins") : null;
        }

        public static bool MillenniumFound { get { return PluginsDir() != null; } }
        public static bool PluginInstalled { get { string d = PluginsDir(); return d != null && System.IO.File.Exists(System.IO.Path.Combine(d, @"kapsula\plugin.json")); } }
        public static int Clients { get { return server == null ? 0 : server.Clients; } }
        public static string Error { get { return server == null ? null : server.Error; } }
        public static string LogPath { get { return System.IO.Path.Combine(Store.Dir, "steam-plugin.log"); } }

        public static bool OriginAllowed(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return true;
            Uri u;
            return Uri.TryCreate(origin, UriKind.Absolute, out u) && u.Host.ToLowerInvariant() == "steamloopback.host";
        }

        // ---- установка плагина: его файлы лежат внутри Kapsula.exe
        static string Resource(string name)
        {
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                using (var r = new System.IO.StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        public static string VersionOf(string pluginJson)
        {
            var m = Regex.Match(pluginJson ?? "", "\"version\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        public static string BundledVersion { get { return VersionOf(Resource("Kapsula.millennium.plugin.json")); } }

        public static string InstalledVersion
        {
            get
            {
                try { string d = PluginsDir(); return d == null ? "" : VersionOf(System.IO.File.ReadAllText(System.IO.Path.Combine(d, @"kapsula\plugin.json"))); }
                catch { return ""; }
            }
        }

        // Кладёт плагин в папку Millennium. Включить его в самом Millennium человек должен сам.
        public static bool InstallPlugin()
        {
            if (!WritePluginFiles()) return false;
            Start();
            return true;
        }

        static bool WritePluginFiles()
        {
            try
            {
                string d = PluginsDir(), json = Resource("Kapsula.millennium.plugin.json"), js = Resource("Kapsula.millennium.index.js");
                if (d == null || json == null || js == null) return false;
                string root = System.IO.Path.Combine(d, "kapsula"), dist = System.IO.Path.Combine(root, @".millennium\Dist");
                System.IO.Directory.CreateDirectory(dist);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dist, "index.js"), js, new UTF8Encoding(false));
                System.IO.File.WriteAllText(System.IO.Path.Combine(root, "plugin.json"), json, new UTF8Encoding(false));
                return true;
            }
            catch (Exception ex) { Store.LogError("установка плагина Steam", ex); return false; }
        }

        public static bool RemovePlugin()
        {
            try
            {
                string d = PluginsDir();
                if (d == null) return false;
                string root = System.IO.Path.Combine(d, "kapsula");
                if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true);
                Stop();   // уведомления выключили — и уже загруженный в Steam плагин больше ничего не присылает
                return true;
            }
            catch (Exception ex) { Store.LogError("удаление плагина Steam", ex); return false; }
        }

        // Плагин уже стоит, а в новой Kapsula он новее — обновляем файлы. Новая версия загрузится при следующем запуске Steam.
        public static void UpdatePluginIfOlder()
        {
            try
            {
                if (!PluginInstalled) return;
                string have = InstalledVersion, want = BundledVersion;
                if (want != "" && have != want) WritePluginFiles();   // только файлы: приёмник запускает тот, кто нас вызвал
            }
            catch { }
        }

        // У уведомлений свой переключатель — плагин; от «Steam · бета» (игры) они не зависят
        public static void Start()
        {
            if (server != null || !Steam.Found || !PluginInstalled) return;   // без плагина порт не открываем
            UpdatePluginIfOlder();
            server = new LocalWsServer(Port, OriginAllowed, OnMessage);
            server.Start();
        }

        public static void Stop()
        {
            if (server == null) return;
            server.Stop();
            server = null;
        }

        static readonly object logGate = new object();
        public static bool Logging;   // запись всего, что прислал плагин, в файл: только для отладки (ключ --steamtest)

        public static void Send(string json) { if (server != null) server.Broadcast(json); }

        // Сообщаем плагину настройку: прятать ли всплывающее окно самого Steam, раз уведомление показал остров.
        public static void SendConfig()
        {
            Send("{\"cmd\":\"config\",\"hideToasts\":" + (Store.Get("steamHideToasts") != "0" ? "true" : "false") + "}");
        }

        // Значок уведомления качаем только с серверов Steam
        public static bool IconAllowed(string url)
        {
            Uri u;
            if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out u) || u.Scheme != "https") return false;
            string h = u.Host.ToLowerInvariant();
            return h.EndsWith(".steamstatic.com") || h.EndsWith(".steampowered.com");
        }

        // Адреса, которые Kapsula готова открыть по клику на карточке: только steam:// и без «опасных» символов.
        public static bool SteamUrlAllowed(string url)
        {
            return url != null && url.Length < 600 && Regex.IsMatch(url, "^steam://[A-Za-z0-9/_%.:?&=+~@,-]+$", RegexOptions.IgnoreCase);
        }

        // Ссылка входа в игру друга: лобби, запуск с подключением или Remote Play
        public static bool InviteUrlAllowed(string url)
        {
            return SteamUrlAllowed(url) && Regex.IsMatch(url, "^steam://(joinlobby|rungame|remoteplay/connect)/\\d", RegexOptions.IgnoreCase);
        }

        public static byte[] FetchIcon(string url)
        {
            if (!IconAllowed(url)) return null;
            try
            {
                System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072;
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                req.Timeout = 4000; req.ReadWriteTimeout = 4000; req.UserAgent = "Kapsula";
                using (var resp = req.GetResponse())
                using (var s = resp.GetResponseStream())
                using (var ms = new System.IO.MemoryStream())
                {
                    var buf = new byte[8192]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 2 * 1024 * 1024) return null; }
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        // Названия видов уведомлений, как их называет сам Steam, по-русски. Незнакомый или пустой вид — просто
        // «Уведомление»: внутреннее английское имя Steam на карточку не попадает, а «Steam» и так на значке карточки.
        public static string KindName(string kind)
        {
            switch ((kind ?? "").ToLowerInvariant())
            {
                case "friend message": return "Сообщение";
                case "friend invite": return "Заявка в друзья";
                case "friend invite rollup": return "Заявки в друзья";
                case "friend online": return "Друг в сети";
                case "friend ingame": case "friend in-game": case "friend in game": return "Друг в игре";
                case "achievement": return "Достижение";
                case "download complete": return "Загрузка завершена";
                case "screenshot": return "Снимок экрана";
                case "group chat message": return "Сообщение в группе";
                case "group chat mention": return "Упоминание в группе";
                case "trade offer": return "Предложение обмена";
                case "gift": return "Подарок";
                case "wishlist": return "Список желаемого";
                case "incoming voice chat": return "Голосовой вызов";
                default: return "Уведомление";
            }
        }

        static void OnMessage(string json)
        {
            if (Logging) lock (logGate)
            {
                try
                {
                    var fi = new System.IO.FileInfo(LogPath);
                    if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                    System.IO.File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss") + " " + json + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
            var d = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.DeserializeObject(json) as Dictionary<string, object>;
            var h = Received;
            if (d != null && h != null) h(d);
        }
    }

    // ================================================================== Steam
    class SteamGame
    {
        public string Id = "", Name = "", InstallDir = "", Dir = "";   // папка в steamapps\common и полный путь к ней (Scan)
        public int State;                 // 4 — установлена полностью
        public bool Ready { get { return State == 4; } }
        // Установлена целиком (флаг 4), даже если ждёт обновления (6) или оно уже идёт (518): запускать можно
        public bool Installed { get { return (State & 4) != 0; } }
    }

    // Всё берётся из папки Steam и реестра на этом компьютере: без входа в аккаунт, без ключей и без сети.
    static class Steam
    {
        public static string Dir()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    string p = k == null ? null : k.GetValue("SteamPath") as string;
                    if (string.IsNullOrEmpty(p)) return null;
                    p = p.Replace('/', '\\');
                    return System.IO.Directory.Exists(p) ? p : null;
                }
            }
            catch { return null; }
        }

        public static bool Found { get { return Dir() != null; } }
        public static bool Enabled { get { return Store.Get("steam") != "0" && Found; } }

        // Номер игры, запущенной через Steam прямо сейчас (0 — ничего не запущено)
        public static int RunningAppId()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    object v = k == null ? null : k.GetValue("RunningAppID");
                    return v is int ? (int)v : 0;
                }
            }
            catch { return 0; }
        }

        static string Field(string text, string key)
        {
            var m = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"") : "";
        }

        // Папки библиотек из файла steamapps\libraryfolders.vdf
        public static List<string> LibraryPaths(string vdf)
        {
            var list = new List<string>();
            foreach (Match m in Regex.Matches(vdf ?? "", "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase))
            {
                string p = m.Groups[1].Value.Replace("\\\\", "\\");
                if (!list.Contains(p)) list.Add(p);
            }
            return list;
        }

        // Служебный пакет Steam, а не игра: общие библиотеки (Steamworks Common Redistributables), Proton и Steam Linux
        // Runtime — их не запускают. SteamVR — настоящая программа, она остаётся
        public static bool IsTool(string id, string name)
        {
            string low = (name ?? "").Trim().ToLowerInvariant();
            return id == "228980" || low.StartsWith("steamworks") || low.StartsWith("proton") || low.StartsWith("steam linux runtime") || low.Contains("redistributable");
        }

        // Одна игра из файла appmanifest_*.acf; null — если это не игра (служебные пакеты Steam)
        public static SteamGame ParseManifest(string acf)
        {
            var g = new SteamGame { Id = Field(acf, "appid"), Name = Field(acf, "name"), InstallDir = Field(acf, "installdir") };
            if (g.Id == "" || g.Name == "" || IsTool(g.Id, g.Name)) return null;
            int.TryParse(Field(acf, "StateFlags"), out g.State);
            return g;
        }

        // Все библиотеки Steam: папка самого Steam и папки из libraryfolders.vdf. Пусто — Steam не установлен
        public static List<string> Libraries()
        {
            var libs = new List<string>();
            string dir = Dir();
            if (dir == null) return libs;
            libs.Add(dir);
            try
            {
                string vdf = System.IO.Path.Combine(dir, @"steamapps\libraryfolders.vdf");
                if (System.IO.File.Exists(vdf))
                    foreach (string p in LibraryPaths(System.IO.File.ReadAllText(vdf)))
                        if (!libs.Exists(delegate(string x) { return string.Equals(x, p, StringComparison.OrdinalIgnoreCase); })) libs.Add(p);
            }
            catch { }
            return libs;
        }

        public static List<SteamGame> Scan()
        {
            var games = new List<SteamGame>();
            List<string> libs = Libraries();
            if (libs.Count == 0) return games;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string lib in libs)
            {
                try
                {
                    string apps = System.IO.Path.Combine(lib, "steamapps");
                    if (!System.IO.Directory.Exists(apps)) continue;
                    // время и размер файла приходят вместе со списком папки — отдельно файлы не открываются
                    foreach (System.IO.FileInfo fi in new System.IO.DirectoryInfo(apps).EnumerateFiles("appmanifest_*.acf"))
                    {
                        try
                        {
                            seen.Add(fi.FullName);
                            SteamGame g = Manifest(fi.FullName, fi.LastWriteTimeUtc, fi.Length);
                            if (g != null && !games.Exists(delegate(SteamGame x) { return x.Id == g.Id; })) games.Add(g);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            // манифесты, которых больше нет (игру удалили, диск с библиотекой отключили), из памяти — тоже
            lock (manifests)
            {
                var gone = new List<string>();
                foreach (string p in manifests.Keys) if (!seen.Contains(p)) gone.Add(p);
                foreach (string p in gone) manifests.Remove(p);
            }
            games.Sort(delegate(SteamGame a, SteamGame b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return games;
        }

        // Разобранные appmanifest_*.acf: путь → (время изменения, размер, игра или null — не игра). Scan идёт раз в 15 секунд
        // и при сборе библиотеки, а меняются манифесты редко (установка, обновление, загрузка) — заново читаются только они
        class ManifestMemo { public DateTime Write; public long Length; public SteamGame Game; }
        static readonly Dictionary<string, ManifestMemo> manifests = new Dictionary<string, ManifestMemo>(StringComparer.OrdinalIgnoreCase);

        // Игра из манифеста path: тот же файл (время изменения и размер не поменялись) — из памяти, иначе — с диска.
        // Отдаётся копия: прочитанное в памяти никто не изменит. null — не игра
        public static SteamGame Manifest(string path, DateTime writeUtc, long length)
        {
            ManifestMemo m;
            lock (manifests)
                if (!manifests.TryGetValue(path, out m) || m.Write != writeUtc || m.Length != length) m = null;
            if (m == null)
            {
                SteamGame g = ParseManifest(System.IO.File.ReadAllText(path));
                if (g != null && g.InstallDir.Length > 0) g.Dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path), "common", g.InstallDir);
                m = new ManifestMemo { Write = writeUtc, Length = length, Game = g };
                lock (manifests) manifests[path] = m;
            }
            SteamGame c = m.Game;
            return c == null ? null : new SteamGame { Id = c.Id, Name = c.Name, InstallDir = c.InstallDir, Dir = c.Dir, State = c.State };
        }

        // Значок игры из кэша библиотеки Steam на диске (маленькая квадратная картинка). null — если его там нет.
        public static byte[] IconBytes(string appid)
        {
            try
            {
                string dir = Dir();
                if (dir == null || !Regex.IsMatch(appid ?? "", "^\\d{1,10}$")) return null;
                string cache = System.IO.Path.Combine(dir, @"appcache\librarycache");
                string folder = System.IO.Path.Combine(cache, appid);
                if (System.IO.Directory.Exists(folder))
                    foreach (string f in System.IO.Directory.GetFiles(folder, "*.jpg"))
                        if (Regex.IsMatch(System.IO.Path.GetFileNameWithoutExtension(f), "^[0-9a-f]{40}$")) return System.IO.File.ReadAllBytes(f);
                string old = System.IO.Path.Combine(cache, appid + "_icon.jpg");   // так значки лежали в старых версиях Steam
                if (System.IO.File.Exists(old)) return System.IO.File.ReadAllBytes(old);
            }
            catch { }
            return null;
        }

        // Откуда взять значок игры для библиотеки, лучшее первым: значок, который Steam кладёт для ярлыков
        // (steam\games\<хеш>.ico — в нём есть и 256 точек), потом квадратная картинка 32×32 из appcache\librarycache
        // (у новых версий Steam — <appid>\<хеш>.jpg, у старых — <appid>_icon.jpg). Хеш у обоих один. null — нет ни того ни другого
        public static string IconPath(string appid)
        {
            try
            {
                string dir = Dir();
                if (dir == null || !Regex.IsMatch(appid ?? "", "^\\d{1,10}$")) return null;
                string cache = System.IO.Path.Combine(dir, @"appcache\librarycache");
                string folder = System.IO.Path.Combine(cache, appid);
                if (System.IO.Directory.Exists(folder))
                    foreach (string f in System.IO.Directory.GetFiles(folder, "*.jpg"))
                    {
                        string hash = System.IO.Path.GetFileNameWithoutExtension(f);
                        if (!Regex.IsMatch(hash, "^[0-9a-f]{40}$")) continue;
                        string ico = System.IO.Path.Combine(dir, @"steam\games\" + hash + ".ico");
                        return System.IO.File.Exists(ico) ? ico : f;
                    }
                string old = System.IO.Path.Combine(cache, appid + "_icon.jpg");
                if (System.IO.File.Exists(old)) return old;
            }
            catch { }
            return null;
        }

        public static string RunUri(string id) { return "steam://rungameid/" + id; }

        public static void Launch(string id)
        {
            try { System.Diagnostics.Process.Start(RunUri(id)); } catch { }
        }
    }

    // ================================================================== Epic Games
    class EpicGame { public string Name = "", Dir = "", Exe = "", Uri = "", AppName = ""; }

    // Установленные игры Epic Games Launcher — по его файлам на диске (ProgramData\Epic\EpicGamesLauncher\Data\Manifests\*.item):
    // без входа в аккаунт и без сети. Нет папки — нет и игр
    static class Epic
    {
        // Адрес запуска через Epic Games Launcher: com.epicgames.launcher://apps/<пространство>%3A<товар>%3A<игра>?action=launch&silent=true
        public static string LaunchUri(string ns, string item, string app)
        {
            return "com.epicgames.launcher://apps/" + Uri.EscapeDataString(ns ?? "") + "%3A" + Uri.EscapeDataString(item ?? "") + "%3A" + Uri.EscapeDataString(app ?? "") + "?action=launch&silent=true";
        }

        static string Str(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) && v is string ? (string)v : ""; }
        static bool Flag(Dictionary<string, object> d, string key, bool def) { object v; return d.TryGetValue(key, out v) && v is bool ? (bool)v : def; }

        // Одна игра из файла .item (JSON); null — не игра: дополнение, служебный пакет, незаконченная установка, нечего запускать
        public static EpicGame ParseItem(string json)
        {
            Dictionary<string, object> d = null;
            try { d = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json ?? "") as Dictionary<string, object>; } catch { }
            if (d == null) return null;
            string name = Str(d, "DisplayName"), dir = Str(d, "InstallLocation").Replace('/', '\\'), exe = Str(d, "LaunchExecutable").Replace('/', '\\');
            string ns = Str(d, "CatalogNamespace"), item = Str(d, "CatalogItemId"), app = Str(d, "AppName");
            if (name == "" || dir == "" || exe == "" || ns == "" || item == "" || app == "") return null;
            if (Flag(d, "bIsIncompleteInstall", false) || !Flag(d, "bIsExecutable", true)) return null;
            object cats;
            if (d.TryGetValue("AppCategories", out cats) && cats is object[])
                foreach (object c in (object[])cats) { string cs = c as string; if (cs == "addons" || cs == "hidden" || cs == "plugins") return null; }
            string full;
            try { full = System.IO.Path.Combine(dir, exe.TrimStart('\\')); } catch { return null; }
            return new EpicGame { Name = name, Dir = dir, Exe = full, AppName = app, Uri = LaunchUri(ns, item, app) };
        }

        // Папка манифестов: по файлу .item на каждую установленную игру
        public static string ManifestDir()
        {
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
        }

        public static List<EpicGame> Scan()
        {
            var games = new List<EpicGame>();
            try
            {
                string dir = ManifestDir();
                if (!System.IO.Directory.Exists(dir)) return games;
                foreach (string f in System.IO.Directory.GetFiles(dir, "*.item"))
                {
                    try
                    {
                        EpicGame g = ParseItem(System.IO.File.ReadAllText(f, Encoding.UTF8));
                        if (g != null && System.IO.Directory.Exists(g.Dir) && !games.Exists(delegate(EpicGame x) { return x.AppName == g.AppName; })) games.Add(g);
                    }
                    catch { }
                }
            }
            catch { }
            return games;
        }
    }
}
