// Kapsula — «остров» для Windows. Часть исходного кода: Phone.cs
// Телефон как пульт: маленький веб-сервер только в домашней сети. Телефон открывает страницу по QR-коду
// (в адресе — случайный ключ), а дальше управляет музыкой, громкостью, слайдами, курсором и забирает файлы с полки.
// По умолчанию выключено; включается в настройках. Без ключа сервер отвечает «нет доступа». В сети, которую Windows
// считает общественной, включается только с вашего разрешения — его спрашивают один раз для каждой сети (NetsKey).
// Через 20 минут без запросов выключается сам — до следующего показа QR-кода.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kapsula
{
    static class Phone
    {
        // 42075: с 0.6.1 порт 42073 занят звонками Discord (плагин Kapsula в Discord обращается туда), и пульт
        // с ними не уживался — кто запускался вторым, тот не работал. После переезда пульт открывают по QR-коду заново.
        public const int Port = 42075;
        static TcpListener listener;
        static IslandWindow island;
        static readonly List<string> shared = new List<string>();
        public static bool Running { get { return listener != null; } }

        // Секретные ключи ссылок из QR-кодов. У пульта и у камеры (PhoneCam.KeyName) — свои: ссылка пульта, попавшая
        // не туда, не пускает чужое видео в «Kapsula Camera», и наоборот
        public const string KeyName = "phoneToken";
        public static string Key { get { return Secret(KeyName); } }
        static string Token { get { return Key; } }
        static readonly object keyLock = new object();

        // Ключ из настроек по имени; нет или испорчен — новый, и он сразу сохраняется
        public static string Secret(string name)
        {
            lock (keyLock)
            {
                string t = Store.Get(name), ok = SecretOr(t);
                if (ok != t) Store.Set(name, ok);
                return ok;
            }
        }

        // Новая ссылка: старый ключ сразу перестаёт подходить
        public static void Renew(string name) { lock (keyLock) Store.Set(name, SecretOr(null)); }

        // Сохранённый ключ годится (не короче 16 знаков) — он и остаётся; иначе — новый случайный, 24 знака
        public static string SecretOr(string saved)
        {
            if (saved != null && saved.Length >= 16) return saved;
            var b = new byte[12];
            using (var r = System.Security.Cryptography.RandomNumberGenerator.Create()) r.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        // Пульт выключается сам после 20 минут без запросов — порт не висит открытым сутками. Снова включается по
        // «Показать QR-код» в настройках и по «На телефон» на острове (ShowQr). Камера — через 10 минут без телефона
        public const int IdleMs = 20 * 60 * 1000;
        static int lastUse;      // Environment.TickCount: запуск, показ QR-кода или запрос с верным ключом
        static string qrShown;   // ссылка в QR-коде на острове: пульт выключился — этот код больше не показываем

        // Пора закрывать сервер для телефона: подключений (busy) нет, а с last прошло не меньше limitMs.
        // Время — Environment.TickCount, разность считается с переполнением
        public static bool Idle(int last, int now, int busy, int limitMs)
        {
            return busy <= 0 && unchecked(now - last) >= limitMs;
        }

        // Пульт включён в настройках, но не работает только из-за общественной сети (Start или Tick). Tick проверяет сеть
        // снова и, когда Windows сочтёт её частной, включает пульт сам: сразу после входа в Windows сеть ещё «определяется»
        // и числится общественной. Снимается при запуске и при выключении (Stop)
        static bool netOff;
        static int netBusy;      // проверка сети из Tick идёт в фоне

        // Раз в 30 секунд из острова: пульт 20 минут без дела — выключаем; сеть стала общественной — выключаем;
        // пульт стоит из-за сети, а она стала частной — включаем
        public static void Tick()
        {
            var w = island;
            if (w == null) return;
            if (Running && Idle(lastUse, Environment.TickCount, 0, IdleMs))
            {
                Stop();
                w.HideQrFor(qrShown);
                return;
            }
            if (!Running && !(netOff && Store.Get("phoneRemote") == "1")) return;
            // Сеть — в фоне: служба списка сетей Windows при смене сети отвечает не сразу, а остров замирать не должен
            if (Interlocked.CompareExchange(ref netBusy, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    // вопрос про общественную сеть отсюда не задаём никогда — только по действию человека (Enable, ShowQr)
                    string netName, netIds;
                    string why = NetBlock(out netName, out netIds);
                    w.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        // пока проверяли, пульт могли выключить или включить — решаем по тому, что сейчас
                        if (Running)
                        {
                            if (why == null) return;
                            Stop();
                            Error = why;
                            netOff = true;
                            w.HideQrFor(qrShown);
                        }
                        else if (netOff && Store.Get("phoneRemote") == "1") Open(w, why);
                    }));
                }
                catch { }
                finally { Interlocked.Exchange(ref netBusy, 0); }
            });
        }

        // Адрес компьютера в домашней сети (192.168.x.x, 10.x.x.x, 172.16–31.x.x)
        public static string LanIp()
        {
            string adapter;
            return LanAddress(out adapter);
        }

        // То же и сетевой адаптер этого адреса (NetworkInterface.Id, вида {GUID}) — по нему ищется сеть в Windows (NetCategory)
        public static string LanAddress(out string adapter)
        {
            string best = null;
            adapter = null;
            foreach (var a in LanList())
            {
                best = a.Value; adapter = a.Key;
                if (best.StartsWith("192.")) break;   // 192.168.x.x — первым: это почти всегда домашний роутер
            }
            return best;
        }

        // Все адаптеры с адресом домашней сети (NetworkInterface.Id). Пульт слушает их все, поэтому и сеть проверяется у всех
        public static List<string> LanAdapters()
        {
            var r = new List<string>();
            foreach (var a in LanList()) if (!r.Contains(a.Key)) r.Add(a.Key);
            return r;
        }

        // Адаптеры с адресом домашней сети и шлюзом, без виртуальных и VPN: id адаптера и адрес — по порядку Windows
        static List<KeyValuePair<string, string>> LanList()
        {
            var r = new List<KeyValuePair<string, string>>();
            try
            {
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    string desc = (ni.Description + ni.Name).ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("hyper-v") || desc.Contains("vpn") || desc.Contains("wsl")) continue;
                    var props = ni.GetIPProperties();
                    if (props.GatewayAddresses.Count == 0) continue;
                    foreach (var a in props.UnicastAddresses)
                    {
                        if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        byte[] b = a.Address.GetAddressBytes();
                        if (b[0] == 192 && b[1] == 168 || b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31) r.Add(new KeyValuePair<string, string>(ni.Id, a.Address.ToString()));
                    }
                }
            }
            catch { }
            return r;
        }

        // ---- сеть в Windows: частная (дом, работа) или общественная (кафе, гостиница, вокзал)
        // Почему пульт нельзя включить; null — можно. Пульт слушает все адаптеры, а ноутбук бывает одновременно дома по кабелю
        // и в Wi-Fi гостиницы — поэтому нельзя, если хоть один адаптер с адресом домашней сети — в общественной.
        // Общественные сети, в которых вы разрешили пульт (NetsKey), считаются частными. name — имя общественной сети,
        // ids — общественные сети, которые вы ещё не разрешали (NetScan). Сети нет или Windows не ответила — не мешаем
        static string NetBlock(out string name, out string ids)
        {
            name = null; ids = null;
            List<string> adapters = LanAdapters();
            if (adapters.Count == 0) return null;   // сети нет — об этом скажет ShowQr
            int cat = NetScan(adapters, Store.Get(NetsKey), out name, out ids);
            return NetBlockText(cat, name);
        }

        // Общественные сети, в которых вы разрешили пульт: GUID сетей Windows (INetwork.GetNetworkId) через запятую.
        // Не имя: имя сети любой может назвать «Дом», а GUID у каждой сети свой
        public const string NetsKey = "phoneNets";

        // Вопрос перед включением пульта в общественной сети, которую вы ещё не разрешали (AllowNet)
        public static string NetAskText(string name)
        {
            bool named = !string.IsNullOrEmpty(name);
            return "Windows считает " + (named ? "сеть «" + name + "»" : "эту сеть") + " общественной — в ней к пульту могут подключиться и чужие устройства рядом, " +
                "а защищает его только секретная ссылка из QR-кода. Включить пульт в " + (named ? "этой сети" : "ней") + "?\n\n" +
                "Ответите «Да» — kapsula.txt запомнит эту сеть и больше не спросит. Если это ваша домашняя сеть, её можно сделать частной: " +
                "«Параметры» → «Сеть и Интернет» → свойства сети → «Частная сеть».";
        }

        // Список разрешённых сетей из настроек: GUID в одном виде (строчные, без скобок), без повторов, пустых и испорченных.
        // Разделитель — запятая; «|», «;» и пробел тоже понимаем
        public static List<string> NetIds(string list)
        {
            var r = new List<string>();
            if (string.IsNullOrEmpty(list)) return r;
            foreach (string s in list.Split(new[] { ',', '|', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Guid g;
                if (!Guid.TryParse(s.Trim(), out g) || g == Guid.Empty) continue;
                string id = g.ToString("D");
                if (!r.Contains(id)) r.Add(id);
            }
            return r;
        }

        // Сеть id есть среди разрешённых (list)
        public static bool NetAllowed(string list, string id)
        {
            List<string> one = NetIds(id);
            return one.Count == 1 && NetIds(list).Contains(one[0]);
        }

        // Разрешённые сети после «Да»: к прежним (list) добавлены новые (ids), без повторов
        public static string NetAllow(string list, string ids)
        {
            List<string> r = NetIds(list);
            foreach (string id in NetIds(ids)) if (!r.Contains(id)) r.Add(id);
            return string.Join(",", r);
        }

        // Спросить про общественную сеть (NetAskText) — только по действию человека: при запуске и из Tick не спрашиваем.
        // «Да» — запоминаем сети ids (NetsKey), дальше они как частные. owner — окно, над которым вопрос; null — без окна
        static bool AllowNet(Window owner, string name, string ids)
        {
            string text = NetAskText(name);
            MessageBoxResult r = owner != null
                ? MessageBox.Show(owner, text, "kapsula.txt", MessageBoxButton.YesNo, MessageBoxImage.Question)
                : MessageBox.Show(text, "kapsula.txt", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return false;
            Store.Set(NetsKey, NetAllow(Store.Get(NetsKey), ids));
            return true;
        }

        // Тип сети для нескольких адаптеров: общественная (0), если хоть один в ней, — иначе тип первого найденного;
        // have — что уже набрали (-1 — пока ничего), next — тип следующего адаптера
        public static int Stricter(int have, int next)
        {
            if (have == 0 || next == 0) return 0;
            return have < 0 ? next : have;
        }

        // category — NLM_NETWORK_CATEGORY: 0 — общественная, 1 — частная, 2 — сеть домена; -1 — не узнали
        public static string NetBlockText(int category, string name)
        {
            if (category != 0) return null;
            return "Windows считает сеть" + (string.IsNullOrEmpty(name) ? "" : " «" + name + "»") + " общественной — в такой сети пульт не включается. " +
                "Если это ваша домашняя сеть, сделайте её частной: «Параметры» → «Сеть и Интернет» → свойства сети → «Частная сеть».";
        }

        // Тип сети, к которой подключён адаптер (NetworkInterface.Id), и её имя — у службы списка сетей Windows
        // (INetworkListManager); -1 — адаптер не нашёлся или служба не ответила
        public static int NetCategory(string adapter, out string name)
        {
            return NetCategories(new List<string> { adapter }, out name);
        }

        // То же для нескольких адаптеров (Stricter): общественная, если хоть один в ней, и имя этой сети
        public static int NetCategories(List<string> adapters, out string name)
        {
            string ids;
            return NetScan(adapters, null, out name, out ids);
        }

        // То же, но общественные сети из allowed (NetsKey — в них вы разрешили пульт) считаются частными. ids — общественные
        // сети, которые вы ещё не разрешали (GUID через запятую); null — таких нет или Windows не назвала GUID хоть одной из них:
        // тогда запомнить разрешение не выйдет, и пульт в этой сети не включается, как раньше.
        // Объекты службы освобождаются сразу, а не ждут сборщика мусора: проверка идёт раз в 30 секунд, пока пульт работает
        public static int NetScan(List<string> adapters, string allowed, out string name, out string ids)
        {
            name = null; ids = null;
            var want = new List<Guid>();
            foreach (string a in adapters) { try { want.Add(new Guid(a)); } catch { } }
            if (want.Count == 0) return -1;
            List<string> ok = NetIds(allowed);
            var open = new List<string>();   // общественные сети, которые вы ещё не разрешали
            bool unnamed = false;            // у такой сети Windows не назвала GUID
            int cat = -1;
            object nlm = null;
            IEnumNetworkConnections list = null;
            try
            {
                nlm = new NetworkListManagerClass();
                list = ((INetworkListManager)nlm).GetNetworkConnections();
                // до конца списка, а не до первой общественной: разрешать нужно все сразу, иначе пульт выключит следующая
                for (int i = 0; i < 64; i++)
                {
                    INetworkConnection c;
                    int got;
                    if (list.Next(1, out c, out got) != 0 || got != 1 || c == null) break;
                    INetwork n = null;
                    try
                    {
                        if (!want.Contains(c.GetAdapterId())) continue;
                        n = c.GetNetwork();
                        int next = n.GetCategory();
                        if (next == 0)
                        {
                            string id = null;
                            try { Guid g = n.GetNetworkId(); if (g != Guid.Empty) id = g.ToString("D"); } catch { }
                            if (id != null && ok.Contains(id)) next = 1;   // вы разрешили пульт в этой сети — как частная
                            else if (id == null) unnamed = true;
                            else if (!open.Contains(id)) open.Add(id);
                        }
                        int now = Stricter(cat, next);
                        if (now != cat) { cat = now; name = null; try { name = n.GetName(); } catch { } }
                    }
                    finally { Shell.Release(n); Shell.Release(c); }
                }
            }
            catch { }
            finally { Shell.Release(list); Shell.Release(nlm); }
            if (cat == 0 && !unnamed && open.Count > 0) ids = string.Join(",", open);
            return cat;
        }

        // Служба списка сетей Windows (netlistmgr.h). Методы — строго в порядке таблицы, до последнего нужного
        [ComImport, Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")]
        class NetworkListManagerClass { }

        [ComImport, Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetworkListManager
        {
            [return: MarshalAs(UnmanagedType.IUnknown)] object GetNetworks(int flags);
            [return: MarshalAs(UnmanagedType.IUnknown)] object GetNetwork(Guid id);
            IEnumNetworkConnections GetNetworkConnections();
        }

        [ComImport, Guid("DCB00006-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IEnumNetworkConnections
        {
            [return: MarshalAs(UnmanagedType.IUnknown)] object NewEnum();   // _NewEnum: не нужен, но занимает место в таблице
            [PreserveSig] int Next(int count, out INetworkConnection item, out int fetched);
        }

        [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetworkConnection
        {
            INetwork GetNetwork();
            short IsConnectedToInternet();
            short IsConnected();
            int GetConnectivity();
            Guid GetConnectionId();
            Guid GetAdapterId();
        }

        [ComImport, Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface INetwork
        {
            [return: MarshalAs(UnmanagedType.BStr)] string GetName();
            void SetName([MarshalAs(UnmanagedType.BStr)] string name);
            [return: MarshalAs(UnmanagedType.BStr)] string GetDescription();
            void SetDescription([MarshalAs(UnmanagedType.BStr)] string text);
            Guid GetNetworkId();
            int GetDomainType();
            [return: MarshalAs(UnmanagedType.IUnknown)] object GetNetworkConnections();
            void GetTimeCreatedAndConnected(out uint createdLow, out uint createdHigh, out uint connectedLow, out uint connectedHigh);
            short IsConnectedToInternet();
            short IsConnected();
            int GetConnectivity();
            int GetCategory();
        }

        public static string Url()
        {
            string ip = LanIp();
            return ip == null ? null : "http://" + ip + ":" + Port + "/?k=" + Token;
        }

        // Запуск без вопросов — при запуске kapsula.txt: в общественной сети, которую вы не разрешали, пульт просто не стартует
        public static void Start(IslandWindow w)
        {
            island = w;
            if (listener != null) return;
            string name, ids;
            Open(w, NetBlock(out name, out ids));
        }

        // Включение по действию человека (переключатель в настройках): в общественной сети, которую вы ещё не разрешали, —
        // сначала вопрос (AllowNet) над окном owner. false — вы ответили «Нет»: почему пульт не включился, говорить уже не нужно
        public static bool Enable(IslandWindow w, Window owner)
        {
            island = w;
            if (listener != null) return true;
            string name, ids;
            string net = NetBlock(out name, out ids);
            if (net != null && ids != null)
            {
                if (!AllowNet(owner, name, ids)) { Open(w, net); return false; }
                net = null;
            }
            Open(w, net);
            return true;
        }

        // Запуск, когда сеть уже проверена: net — почему в этой сети нельзя (NetBlock), null — можно
        static void Open(IslandWindow w, string net)
        {
            island = w;
            if (listener != null) return;
            int port = Port, p;
            if (int.TryParse(Environment.GetEnvironmentVariable("KAPSULA_PHONE_PORT"), out p) && p > 0) port = p;   // проверки рядом с вашей Kapsula
            // в общественной сети (кафе, гостиница), которую вы не разрешали, пульт не включается: телефон с ним — любой
            // посетитель. Tick проверит снова и включит пульт, когда Windows сочтёт сеть частной
            if (net != null) { Error = net; netOff = true; return; }
            netOff = false;
            lastUse = Environment.TickCount;
            try
            {
                listener = new TcpListener(IPAddress.Any, port);
                listener.Start();
                var t = new Thread(Loop) { IsBackground = true, Name = "Phone" };
                t.Start();
                Error = null;
            }
            catch (Exception ex) { listener = null; Error = StartError("порт", port, ex); Store.LogError("Телефон: сервер", ex); }
        }

        // Почему пульт не запустился (StartError) — карточка вместо QR-кода; null — запустился или ещё не запускали
        public static string Error;

        // Почему сервер для телефона (пульт или камера) не запустился и что делать — текст карточки вместо QR-кода.
        // step — на каком шаге упало: «порт», «сертификат», «общая память» (память кадров камеры) или «сервер»
        public static string StartError(string step, int port, Exception ex)
        {
            var se = ex as SocketException;
            if (se != null && se.SocketErrorCode == SocketError.AddressAlreadyInUse)
                return "Порт " + port + " занят другой программой. Закройте её или перезагрузите компьютер и попробуйте ещё раз.";
            if (se != null)
                return "Windows не дала открыть порт " + port + ": он занят или зарезервирован системой. Перезагрузите компьютер и попробуйте ещё раз.";
            // «Отказано в доступе» при открытии памяти кадров: её создала программа с другими правами (например, kapsula.txt
            // от имени администратора), а держит открытой драйвер камеры в чужой программе. Кто именно — не узнать; помогает
            // закрыть программы с камерой
            if (step == "общая память" && ex is UnauthorizedAccessException)
                return "Память кадров камеры занята — закройте Discord, Zoom, OBS и попробуйте ещё раз.";
            if (step == "общая память")
                return "Не удалось открыть память кадров камеры. Закройте Discord, Zoom, OBS и попробуйте ещё раз.";
            if (step == "сертификат")
                return "Не удалось создать сертификат для защищённой связи с телефоном. Попробуйте ещё раз.";
            return "Не удалось запустить сервер для телефона. Попробуйте ещё раз.";
        }

        public static void Stop()
        {
            netOff = false;   // выключили — сами не включаемся, даже когда сеть станет частной
            try { if (listener != null) listener.Stop(); } catch { }
            listener = null;
        }

        static void Loop()
        {
            var l = listener;
            while (l != null && listener == l)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); } catch { return; }
                // только домашняя сеть и сам компьютер
                if (!FromLan(c.Client.RemoteEndPoint)) { c.Close(); continue; }
                ThreadPool.QueueUserWorkItem(delegate { Serve(c); });
            }
        }

        // Подключение из домашней сети или с самого компьютера: 127.x, 10.x, 192.168.x, 172.16–31.x. Адрес IPv6 вида
        // ::ffff:192.168.1.5 — тот же IPv4. Так пускают и пульт, и камера (PhoneCam.Loop); адреса нет — чужой
        public static bool FromLan(EndPoint remote)
        {
            var ep = remote as IPEndPoint;
            byte[] b = ep == null ? new byte[4] : ep.Address.MapToIPv4().GetAddressBytes();
            return b[0] == 127 || b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] <= 31;
        }

        static void Serve(TcpClient c)
        {
            try
            {
                c.ReceiveTimeout = 5000; c.SendTimeout = 15000;
                var s = c.GetStream();
                string head = ReadHead(s);
                if (head == null) return;
                int sp1 = head.IndexOf(' '), sp2 = sp1 < 0 ? -1 : head.IndexOf(' ', sp1 + 1);
                if (sp2 < 0) return;
                string target = head.Substring(sp1 + 1, sp2 - sp1 - 1);
                string path = target, query = "";
                int q = target.IndexOf('?');
                if (q >= 0) { path = target.Substring(0, q); query = target.Substring(q + 1); }
                var args = new Dictionary<string, string>();
                foreach (string kv in query.Split('&'))
                {
                    int e = kv.IndexOf('=');
                    if (e > 0) args[kv.Substring(0, e)] = Uri.UnescapeDataString(kv.Substring(e + 1).Replace('+', ' '));
                }
                string key;
                if (!args.TryGetValue("k", out key) || key != Token) { Send(s, 403, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Нет доступа: откройте страницу по QR-коду из kapsula.txt")); return; }
                lastUse = Environment.TickCount;   // пульт в деле: страница на телефоне спрашивает /stats каждые 2,5 секунды
                if (path == "/") { Send(s, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page())); var iw = island; if (iw != null) iw.Dispatcher.BeginInvoke(new Action(iw.HideQrInIsland)); return; }
                if (path == "/stats") { Send(s, 200, "application/json", Encoding.UTF8.GetBytes(Stats())); return; }
                if (path == "/file")
                {
                    int i;
                    string f = null;
                    lock (shared) if (args.ContainsKey("i") && int.TryParse(args["i"], out i) && i >= 0 && i < shared.Count) f = shared[i];
                    if (f == null || !System.IO.File.Exists(f)) { Send(s, 404, "text/plain", new byte[0]); return; }
                    SendFile(s, f);
                    return;
                }
                if (path == "/do")
                {
                    string a; args.TryGetValue("a", out a);
                    string v; args.TryGetValue("v", out v);
                    Do(a ?? "", v ?? "");
                    Send(s, 200, "text/plain", Encoding.UTF8.GetBytes("ok"));
                    return;
                }
                Send(s, 404, "text/plain", new byte[0]);
            }
            catch { }
            finally { try { c.Close(); } catch { } }
        }

        // Заголовок запроса целиком, до пустой строки. Текст с телефона едет в адресе (кириллица — 6 байт на букву)
        // и может прийти несколькими пакетами, поэтому одного чтения мало. Больше 32 КБ не читаем.
        static string ReadHead(System.IO.Stream s)
        {
            var got = new System.IO.MemoryStream();
            var buf = new byte[8192];
            while (got.Length < 32768)
            {
                int n;
                try { n = s.Read(buf, 0, buf.Length); }
                catch (System.IO.IOException) { if (got.Length == 0) throw; break; }   // остаток так и не пришёл — разбираем то, что есть
                if (n <= 0) break;
                got.Write(buf, 0, n);
                byte[] b = got.GetBuffer();
                int len = (int)got.Length;
                bool end = false;
                for (int i = Math.Max(3, len - n); i < len && !end; i++) end = b[i] == '\n' && b[i - 1] == '\r' && b[i - 2] == '\n' && b[i - 3] == '\r';
                if (end) break;
            }
            return got.Length == 0 ? null : Encoding.UTF8.GetString(got.GetBuffer(), 0, (int)got.Length);
        }

        static void Send(System.IO.Stream s, int code, string type, byte[] body)
        {
            string h = "HTTP/1.1 " + code + (code == 200 ? " OK" : code == 403 ? " Forbidden" : " Not Found") + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length +
                "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(h);
            s.Write(hb, 0, hb.Length);
            s.Write(body, 0, body.Length);
        }

        static void SendFile(System.IO.Stream s, string f)
        {
            var fi = new System.IO.FileInfo(f);
            string name = Uri.EscapeDataString(fi.Name);
            string h = "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: " + fi.Length + "\r\nContent-Disposition: attachment; filename*=UTF-8''" + name + "\r\nConnection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(h);
            s.Write(hb, 0, hb.Length);
            using (var fs = System.IO.File.OpenRead(f)) fs.CopyTo(s);
        }

        // ---- команды с телефона
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; public int pad1, pad2; }
        [StructLayout(LayoutKind.Explicit)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public MOUSEINPUT mi; [FieldOffset(8)] public KEYBDINPUT ki; }
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] inputs, int size);

        static void Mouse(int dx, int dy, uint flags, uint data)
        {
            var i = new INPUT { type = 0 };
            i.mi.dx = dx; i.mi.dy = dy; i.mi.flags = flags; i.mi.data = data;
            SendInput(1, new INPUT[] { i }, Marshal.SizeOf(typeof(INPUT)));
        }

        static void TypeText(string text)
        {
            var list = new List<INPUT>();
            foreach (char ch in text)
            {
                if (ch == '\n') { list.Add(KeyIn(0x0D, (char)0, 0)); list.Add(KeyIn(0x0D, (char)0, 2)); continue; }
                list.Add(KeyIn(0, ch, 4)); list.Add(KeyIn(0, ch, 4 | 2));   // KEYEVENTF_UNICODE
            }
            if (list.Count > 0) SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        static INPUT KeyIn(ushort vk, char ch, uint flags)
        {
            var i = new INPUT { type = 1 };
            i.ki.vk = vk; i.ki.scan = ch; i.ki.flags = flags;
            return i;
        }

        static readonly string[] GameBlocked = { "move", "click", "rclick", "scroll", "type", "key", "slidenext", "slideprev" };

        static void Do(string a, string v)
        {
            int x = 0, y = 0;
            string[] xy = v.Split(',');
            if (xy.Length == 2) { int.TryParse(xy[0], out x); int.TryParse(xy[1], out y); }
            // Во время игры телефон не двигает курсор и не нажимает клавиши: античит мог бы принять такие
            // нажатия от программы за макрос. Музыка, громкость, блокировка и файлы работают как обычно.
            if (island != null && island.InGame && Array.IndexOf(GameBlocked, a) >= 0)
            {
                island.Dispatcher.BeginInvoke(new Action(delegate { island.PhoneInputBlocked(); }));
                return;
            }
            switch (a)
            {
                case "play": island.Dispatcher.BeginInvoke(new Action(delegate { island.PhoneMedia(0xB3); })); break;
                case "next": island.Dispatcher.BeginInvoke(new Action(delegate { island.PhoneMedia(0xB0); })); break;
                case "prev": island.Dispatcher.BeginInvoke(new Action(delegate { island.PhoneMedia(0xB1); })); break;
                case "volup": Native.MediaKey(0xAF); Native.MediaKey(0xAF); break;
                case "voldown": Native.MediaKey(0xAE); Native.MediaKey(0xAE); break;
                case "mute": Native.MediaKey(0xAD); break;
                case "slidenext": Native.Key(0x27, false); Native.Key(0x27, true); break;
                case "slideprev": Native.Key(0x25, false); Native.Key(0x25, true); break;
                case "move": Mouse(Math.Max(-200, Math.Min(200, x)), Math.Max(-200, Math.Min(200, y)), 0x0001, 0); break;
                case "click": Mouse(0, 0, 0x0002, 0); Mouse(0, 0, 0x0004, 0); break;
                case "rclick": Mouse(0, 0, 0x0008, 0); Mouse(0, 0, 0x0010, 0); break;
                case "scroll": Mouse(0, 0, 0x0800, (uint)(-y * 4)); break;
                case "type": if (v.Length > 0 && v.Length <= 2000) TypeText(v); break;
                case "key":
                    {
                        byte vk = v == "enter" ? (byte)0x0D : v == "back" ? (byte)0x08 : v == "esc" ? (byte)0x1B : v == "tab" ? (byte)0x09 : v == "space" ? (byte)0x20 : (byte)0;
                        if (vk != 0) { Native.Key(vk, false); Native.Key(vk, true); }
                        break;
                    }
                case "pet": island.Dispatcher.BeginInvoke(new Action(island.PhonePetTap)); break;   // погладили зверька на экране телефона
                case "lock": Native.LockWorkStation(); break;
                case "sleep": Native.SetSuspendState(false, false, false); break;
                case "shutdown": try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown", "/s /t 30") { CreateNoWindow = true, UseShellExecute = false }); } catch { } break;
                case "cancelshutdown": try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown", "/a") { CreateNoWindow = true, UseShellExecute = false }); } catch { } break;
            }
        }

        static ulong lastIdle, lastTotal;
        static string Stats()
        {
            double cpu = 0;
            Native.FILETIME i, k, u;
            if (Native.GetSystemTimes(out i, out k, out u))
            {
                ulong idle = Native.ToU64(i), total = Native.ToU64(k) + Native.ToU64(u);
                if (lastTotal != 0 && total > lastTotal) cpu = 1.0 - (double)(idle - lastIdle) / (total - lastTotal);
                lastIdle = idle; lastTotal = total;
            }
            var m = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX)) };
            Native.GlobalMemoryStatusEx(ref m);
            string track = "";
            try { track = island.Dispatcher.Invoke(new Func<string>(island.PhoneTrack)) as string ?? ""; } catch { }
            // имена для ссылок — с «…» в середине, чтобы в две строки влезало и расширение; целиком — в подсказку
            var files = new StringBuilder(); var full = new StringBuilder();
            lock (shared)
                for (int n = 0; n < shared.Count; n++)
                {
                    string name = System.IO.Path.GetFileName(shared[n]);
                    files.Append(n > 0 ? "," : "").Append(Json(Ui.MiddleEllipsis(name, 56)));
                    full.Append(n > 0 ? "," : "").Append(Json(name));
                }
            string pet = "";   // что делает зверёк на острове — на пульте он такой же
            try { pet = island.Dispatcher.Invoke(new Func<string>(island.PhonePetMood)) as string ?? ""; } catch { }
            return "{\"cpu\":" + Math.Round(cpu * 100) + ",\"ram\":" + m.dwMemoryLoad + ",\"track\":" + Json(track) + ",\"files\":[" + files + "],\"full\":[" + full + "],\"pet\":" + Json(pet) + "}";
        }

        static string Json(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char ch in s ?? "")
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < 32 || ch == '<' || ch == '>') sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }

        static string Page()
        {
            return @"<!doctype html><html lang=ru><head><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1,user-scalable=no'>
<title>kapsula.txt</title><style>
:root{color-scheme:dark}*{box-sizing:border-box;-webkit-tap-highlight-color:transparent}
body{margin:0;background:#0b0b0d;color:#f2f2f5;font:15px system-ui,-apple-system,Segoe UI,sans-serif;padding:14px 16px 40px}
h1{font-size:20px;margin:6px 0 2px}.sub{color:#8a8a93;font-size:13px;margin-bottom:14px}
.tabs{display:grid;grid-template-columns:repeat(3,1fr);gap:4px;background:linear-gradient(180deg,rgba(255,255,255,.15),rgba(255,255,255,.075));border:1px solid rgba(255,255,255,.14);border-radius:18px;padding:4px;margin-bottom:14px}
.tabs b{min-width:0;text-align:center;padding:9px 6px;border-radius:14px;color:#9a9aa3;font-weight:600;font-size:13px;overflow-wrap:anywhere}
.tabs b.on{background:linear-gradient(180deg,rgba(255,255,255,.27),rgba(255,255,255,.16));box-shadow:inset 0 0 0 1px rgba(255,255,255,.2);color:#fff}
.card{background:linear-gradient(180deg,rgba(255,255,255,.15),rgba(255,255,255,.075));border:1px solid rgba(255,255,255,.14);border-radius:18px;padding:14px;margin-bottom:12px}
.row{display:flex;gap:10px}.row>*{flex:1}
button{background:linear-gradient(180deg,rgba(255,255,255,.15),rgba(255,255,255,.075));color:#f2f2f5;border:1px solid rgba(255,255,255,.14);border-radius:14px;padding:16px 8px;font:600 15px system-ui;width:100%}
button:active{background:linear-gradient(180deg,rgba(255,255,255,.22),rgba(255,255,255,.12));transform:scale(.97)}button.big{padding:26px 8px;font-size:22px}button.red{background:linear-gradient(180deg,#ff6b5e,#ff453a);color:#fff}
#pad{height:300px;border-radius:18px;background:linear-gradient(180deg,rgba(255,255,255,.15),rgba(255,255,255,.075));border:1px solid rgba(255,255,255,.14);touch-action:none;display:flex;align-items:center;justify-content:center;color:#55555d}
input{width:100%;padding:14px 18px;border-radius:999px;border:1px solid rgba(255,255,255,.14);background:rgba(255,255,255,.06);color:#fff;font-size:16px}
.track{font-weight:600;margin-bottom:10px;min-height:20px;overflow-wrap:anywhere;display:-webkit-box;-webkit-line-clamp:3;-webkit-box-orient:vertical;overflow:hidden}.bar{height:6px;border-radius:3px;background:#26262c;overflow:hidden;margin:6px 0 12px}.bar i{display:block;height:100%;background:#f2f2f5}
a.file{display:block;padding:13px;border-radius:14px;background:linear-gradient(180deg,rgba(255,255,255,.15),rgba(255,255,255,.075));border:1px solid rgba(255,255,255,.14);color:#fff;text-decoration:none;margin-bottom:6px}
a.file span{display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden;overflow-wrap:anywhere}
.sec{display:none}.sec.on{display:block}.muted{color:#77777f;font-size:13px}
h1,.sub{padding-right:64px}
#petbox{position:absolute;top:12px;right:16px;display:none;align-items:flex-start;gap:3px;cursor:pointer;padding:6px}
#petsvg svg{display:block;transform-origin:50% 100%}#petmk{font-size:15px;margin-top:-6px;min-width:12px}
.bob #petsvg svg{animation:bob .45s ease-in-out infinite alternate}.breathe #petsvg svg{animation:br 2.6s ease-in-out infinite}
.hop #petsvg svg{animation:hop .5s ease-out}
@keyframes bob{to{transform:translateY(-4px)}}@keyframes br{50%{transform:scaleY(.93)}}@keyframes hop{40%{transform:translateY(-12px) scaleY(1.06)}}
</style></head><body>
<div id=petbox onclick=petTap() title='Погладить'><span id=petsvg></span><b id=petmk></b></div>
<h1>kapsula.txt</h1><div class=sub>Пульт для компьютера · только в вашей сети</div>
<div class=tabs id=tabs><b data-s=music class=on>Музыка</b><b data-s=pad>Курсор</b><b data-s=keys>Текст</b><b data-s=slides>Слайды</b><b data-s=files>Файлы</b><b data-s=pc>Компьютер</b></div>
<div class='sec on' id=music><div class=card><div class=track id=track>—</div>
<div class=row><button onclick=d('prev')>⏮</button><button class=big onclick=d('play')>⏯</button><button onclick=d('next')>⏭</button></div></div>
<div class=card><div class=row><button onclick=d('voldown')>Тише</button><button onclick=d('mute')>Без звука</button><button onclick=d('volup')>Громче</button></div></div></div>
<div class=sec id=pad_><div id=pad>Водите пальцем · касание — клик</div><div class=row style='margin-top:10px'><button onclick=d('click')>Левая</button><button onclick=d('rclick')>Правая</button></div>
<div class=muted style='margin-top:8px'>Двумя пальцами — прокрутка</div></div>
<div class=sec id=keys><div class=card><input id=txt placeholder='Текст для компьютера' enterkeyhint=send>
<div class=row style='margin-top:10px'><button onclick=sendTxt()>Отправить</button><button onclick=d('key','enter')>Enter</button><button onclick=d('key','back')>⌫</button></div></div></div>
<div class=sec id=slides><div class=row><button class=big onclick=d('slideprev')>←</button><button class=big onclick=d('slidenext')>→</button></div></div>
<div class=sec id=files><div class=card id=filelist><div class=muted>Положите файлы на полку острова и нажмите «На телефон»</div></div></div>
<div class=sec id=pc><div class=card>Процессор <span id=cpu></span><div class=bar><i id=cpub></i></div>Память <span id=ram></span><div class=bar><i id=ramb></i></div></div>
<div class=card><div class=row><button onclick=d('lock')>Заблокировать</button><button onclick=conf('sleep','Отправить компьютер в сон?')>Сон</button></div>
<div class=row style='margin-top:10px'><button class=red onclick=conf('shutdown','Выключить компьютер через 30 секунд?')>Выключить</button><button onclick=d('cancelshutdown')>Отменить</button></div></div></div>
<script>
var K=new URLSearchParams(location.search).get('k');
function d(a,v){fetch('/do?k='+K+'&a='+a+(v!==undefined?'&v='+encodeURIComponent(v):''))}
function conf(a,t){if(confirm(t))d(a)}
function sendTxt(){var t=document.getElementById('txt');if(t.value){d('type',t.value);t.value=''}}
document.getElementById('txt').addEventListener('keydown',function(e){if(e.key==='Enter'){e.preventDefault();sendTxt()}});
document.querySelectorAll('#tabs b').forEach(function(b){b.onclick=function(){document.querySelectorAll('#tabs b').forEach(function(x){x.classList.remove('on')});b.classList.add('on');
document.querySelectorAll('.sec').forEach(function(s){s.classList.remove('on')});var s=b.dataset.s;document.getElementById(s==='pad'?'pad_':s).classList.add('on')}});
var pad=document.getElementById('pad'),lx=0,ly=0,moved=0,acc=[0,0],t0=0,two=false,q=null;
pad.addEventListener('touchstart',function(e){var t=e.touches[0];lx=t.clientX;ly=t.clientY;moved=0;t0=Date.now();two=e.touches.length>1;e.preventDefault()},{passive:false});
pad.addEventListener('touchmove',function(e){var t=e.touches[0],dx=t.clientX-lx,dy=t.clientY-ly;lx=t.clientX;ly=t.clientY;moved+=Math.abs(dx)+Math.abs(dy);
acc[0]+=dx*1.8;acc[1]+=dy*1.8;two=e.touches.length>1;if(!q)q=setTimeout(flush,30);e.preventDefault()},{passive:false});
function flush(){q=null;var x=Math.round(acc[0]),y=Math.round(acc[1]);acc=[0,0];if(!x&&!y)return;if(two)d('scroll','0,'+Math.round(y/3));else d('move',x+','+y)}
pad.addEventListener('touchend',function(e){if(moved<8&&Date.now()-t0<300)d('click');e.preventDefault()},{passive:false});
var PS=['.B.......B.','.BB.....BB.','.BBBBBBBBB.','BBBBBBBBBBB','BBBBBBBBBBB','BBBBBBBBBBB','BBBBBBBBBBB','.BBBBBBBBB.','.B.B...B.B.'];
var EY={n:[[2,4,1,2]],d:[[2,5,1,2]],r:[[2,3,2,3]],h:[[1,5,1,1],[2,4,1,1],[3,5,1,1]],c:[[1,5,3,1]]};
var EM={dance:'h',happy:'h',love:'h',party:'h',sleep:'c',night:'c',ask:'r',work:'d'};
var MK={dance:['♪','#ff9f0a'],happy:['✦','#f7c948'],love:['♥','#ff5c8a'],party:['✦','#f7c948'],sleep:['z','#77777f'],night:['z','#77777f'],ask:['!','#ff9f0a'],work:['…','#9a9aa3'],call:['●','#30d158'],rec:['●','#ff453a']};
var petNow=null,petLove=0,filesSig=null;
function petSvg(m){var s='<svg width=44 height=48 viewBox=\'0 -3 11 12\' shape-rendering=crispEdges>';
PS.forEach(function(r,y){for(var x=0;x<11;x++)if(r[x]=='B')s+='<rect x='+x+' y='+y+' width=1.03 height=1.03 fill=#f08a4b />'});
(EY[EM[m]||'n']).forEach(function(e){s+='<rect x='+e[0]+' y='+e[1]+' width='+e[2]+' height='+e[3]+' fill=#0b0b0d /><rect x='+(11-e[0]-e[2])+' y='+e[1]+' width='+e[2]+' height='+e[3]+' fill=#0b0b0d />'});
if(m=='night')[[2,0,7],[3,-1,5],[5,-2,3],[7,-3,2]].forEach(function(c){s+='<rect x='+c[0]+' y='+c[1]+' width='+c[2]+' height=1.03 fill=#4f8fe0 />'}),s+='<rect x=9 y=-3 width=1 height=2 fill=#f4f4f6 />';
return s+'</svg>'}
function pet(m){var b=document.getElementById('petbox');if(!m){b.style.display='none';return}b.style.display='flex';
if(Date.now()<petLove)m='love';if(m!==petNow){petNow=m;document.getElementById('petsvg').innerHTML=petSvg(m);
var k=MK[m]||['',''],mk=document.getElementById('petmk');mk.textContent=k[0];mk.style.color=k[1];
b.className=(m=='dance'||m=='happy'||m=='party'||m=='love')?'bob':(m=='sleep'||m=='night')?'breathe':''}}
function petTap(){d('pet');petLove=Date.now()+4000;var b=document.getElementById('petbox');petNow=null;pet('love');b.className='hop';setTimeout(function(){b.className='bob'},520)}
function poll(){fetch('/stats?k='+K).then(function(r){return r.json()}).then(function(j){
var tr=document.getElementById('track');tr.textContent=j.track||'Ничего не играет';tr.title=j.track||'';
if(j.pet!==undefined)pet(j.pet);
document.getElementById('cpu').textContent=j.cpu+'%';document.getElementById('cpub').style.width=j.cpu+'%';
document.getElementById('ram').textContent=j.ram+'%';document.getElementById('ramb').style.width=j.ram+'%';
var full=j.full||j.files,sig=JSON.stringify(full);if(sig!==filesSig){filesSig=sig;var fl=document.getElementById('filelist');fl.textContent='';
if(!j.files.length)fl.innerHTML='<div class=muted>Положите файлы на полку острова и нажмите «На телефон»</div>';
j.files.forEach(function(f,i){var a=document.createElement('a'),s=document.createElement('span');a.className='file';a.href='/file?k='+K+'&i='+i;a.title=full[i]||f;s.textContent='⬇ '+f;a.appendChild(s);fl.appendChild(a)})}
}).catch(function(){})}
poll();setInterval(poll,2500);
</script></body></html>";
        }

        // ---- полка → телефон
        public static void Share(IslandWindow w, string[] paths)
        {
            lock (shared)
            {
                shared.Clear();
                foreach (string p in paths) if (System.IO.File.Exists(p)) shared.Add(p);
            }
            ShowQr(w, shared.Count == 0 ? "Папки передать нельзя — только файлы" : null);
        }

        // Окошко с QR-кодом. Если пульт выключен — предлагаем включить. Включён, но сервер не запущен (не запустился или
        // выключился сам после 20 минут без дела) — запускаем снова, а не вышло — вместо QR-кода причина: по коду телефон
        // открыл бы мёртвую ссылку. В общественной сети, которую вы ещё не разрешали, — сначала вопрос (AllowNet)
        public static void ShowQr(IslandWindow w, string note)
        {
            string name, ids;
            string net = NetBlock(out name, out ids);
            if (Running && net != null) Stop();   // сеть стала общественной после последней проверки (Tick)
            if (!Running)
            {
                if (Store.Get("phoneRemote") != "1")
                {
                    if (MessageBox.Show("Включить пульт с телефона?\n\nkapsula.txt откроет страницу только для устройств в вашей домашней сети и только по секретной ссылке из QR-кода. В сети, которую Windows считает общественной, пульт включается только с вашего разрешения, а через 20 минут без дела выключается сам. Windows может спросить разрешение для брандмауэра — разрешите доступ в частных сетях.\n\nВыключить можно в настройках → «Телефон».", "kapsula.txt", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    Store.Set("phoneRemote", "1");
                }
                // «Нет» — пульт не включаем и QR-кода не показываем: вы только что сами так решили
                if (net != null && ids != null)
                {
                    if (!AllowNet(null, name, ids)) { Open(w, net); return; }
                    net = null;
                }
                Open(w, net);
                if (!Running) { w.ShowQrInIsland(null, "Пульт с телефона не запустился", new string[] { Error ?? StartError("сервер", Port, null) }); return; }
            }
            lastUse = Environment.TickCount;   // показали код — двадцать минут считаются заново
            string url = Url();
            if (url == null) { MessageBox.Show("Компьютер не подключён к домашней сети — телефону не к чему подключиться.", "kapsula.txt"); return; }
            var lines = new List<string> { "Телефон — в той же сети Wi-Fi. Ссылка секретная — не пересылайте её; новую можно получить в настройках → «Телефон».", "Через 20 минут без дела пульт выключится сам — тогда покажите QR-код ещё раз." };
            lock (shared) if (shared.Count > 0) lines.Add("Файлов к передаче: " + shared.Count + " — вкладка «Файлы» на телефоне.");
            if (note != null) lines.Add(note);
            island = w;
            qrShown = url;
            w.ShowQrInIsland(url, "Пульт с телефона", lines.ToArray());
        }

        public static void NewToken() { Renew(KeyName); }
    }

    // ---- QR-код: байтовый режим, уровень коррекции L, версии 1–6 (до 134 байт — для ссылки хватает)
    static class QrMake
    {
        static readonly int[] DataCw = { 0, 19, 34, 55, 80, 108, 136 };
        static readonly int[] EcCw = { 0, 7, 10, 15, 20, 26, 18 };     // на блок
        static readonly int[] Blocks = { 0, 1, 1, 1, 1, 1, 2 };
        static readonly int[] Align = { 0, 0, 18, 22, 26, 30, 34 };

        public static bool[,] Encode(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            int ver = 0;
            for (int v = 1; v <= 6; v++) if (data.Length + 2 <= DataCw[v]) { ver = v; break; }
            if (ver == 0) throw new ArgumentException("Слишком длинный текст для QR");
            int size = 17 + ver * 4;
            // биты данных
            var bits = new List<bool>();
            Action<int, int> put = delegate(int val, int len) { for (int i = len - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0); };
            put(4, 4); put(data.Length, 8);
            foreach (byte b in data) put(b, 8);
            int cap = DataCw[ver] * 8;
            put(0, Math.Min(4, cap - bits.Count));
            while (bits.Count % 8 != 0) bits.Add(false);
            var cw = new List<byte>();
            for (int i = 0; i < bits.Count; i += 8) { int x = 0; for (int j = 0; j < 8; j++) x = x << 1 | (bits[i + j] ? 1 : 0); cw.Add((byte)x); }
            for (int p = 0; cw.Count < DataCw[ver]; p++) cw.Add(p % 2 == 0 ? (byte)0xEC : (byte)0x11);
            // блоки и коррекция ошибок, чередование
            int nb = Blocks[ver], per = DataCw[ver] / nb, ec = EcCw[ver];
            byte[] div = RsDivisor(ec);
            var blocks = new List<byte[]>(); var ecs = new List<byte[]>();
            for (int b = 0; b < nb; b++) { byte[] blk = cw.GetRange(b * per, per).ToArray(); blocks.Add(blk); ecs.Add(RsRemainder(blk, div)); }
            var all = new List<byte>();
            for (int i = 0; i < per; i++) foreach (byte[] blk in blocks) all.Add(blk[i]);
            for (int i = 0; i < ec; i++) foreach (byte[] e in ecs) all.Add(e[i]);

            var mod = new bool[size, size]; var fn = new bool[size, size];
            Action<int, int, bool> set = delegate(int x, int y, bool dark) { mod[y, x] = dark; fn[y, x] = true; };
            for (int i = 0; i < size; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); }
            Action<int, int> finder = delegate(int cx, int cy)
            {
                for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
                {
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy)), x = cx + dx, y = cy + dy;
                    if (x >= 0 && x < size && y >= 0 && y < size) set(x, y, d != 2 && d != 4);
                }
            };
            finder(3, 3); finder(size - 4, 3); finder(3, size - 4);
            if (ver >= 2)
            {
                int a = Align[ver];
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) set(a + dx, a + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }
            DrawFormat(set, size, 0);   // резервируем место
            // раскладка данных змейкой
            int bit = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool up = ((right + 1) & 2) == 0;
                        int y = up ? size - 1 - vert : vert;
                        if (fn[y, x] || bit >= all.Count * 8) continue;
                        mod[y, x] = ((all[bit >> 3] >> (7 - (bit & 7))) & 1) != 0;
                        bit++;
                    }
            }
            // маска: выбираем с наименьшим штрафом
            int bestMask = 0; long bestScore = long.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                ApplyMask(mod, fn, size, m); DrawFormat(set, size, m);
                long sc = Penalty(mod, size);
                if (sc < bestScore) { bestScore = sc; bestMask = m; }
                ApplyMask(mod, fn, size, m);
            }
            ApplyMask(mod, fn, size, bestMask); DrawFormat(set, size, bestMask);
            return mod;
        }

        static void DrawFormat(Action<int, int, bool> set, int size, int mask)
        {
            int data = 1 << 3 | mask;   // уровень L = 01
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;
            Func<int, bool> g = delegate(int i) { return ((bits >> i) & 1) != 0; };
            for (int i = 0; i <= 5; i++) set(8, i, g(i));
            set(8, 7, g(6)); set(8, 8, g(7)); set(7, 8, g(8));
            for (int i = 9; i < 15; i++) set(14 - i, 8, g(i));
            for (int i = 0; i < 8; i++) set(size - 1 - i, 8, g(i));
            for (int i = 8; i < 15; i++) set(8, size - 15 + i, g(i));
            set(8, size - 8, true);
        }

        static void ApplyMask(bool[,] mod, bool[,] fn, int size, int m)
        {
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    if (fn[y, x]) continue;
                    bool inv;
                    switch (m)
                    {
                        case 0: inv = (x + y) % 2 == 0; break;
                        case 1: inv = y % 2 == 0; break;
                        case 2: inv = x % 3 == 0; break;
                        case 3: inv = (x + y) % 3 == 0; break;
                        case 4: inv = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: inv = x * y % 2 + x * y % 3 == 0; break;
                        case 6: inv = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: inv = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (inv) mod[y, x] = !mod[y, x];
                }
        }

        // упрощённый штраф: длинные ряды одного цвета, квадраты 2×2, баланс тёмного и светлого
        static long Penalty(bool[,] m, int size)
        {
            long p = 0; int dark = 0;
            for (int y = 0; y < size; y++)
            {
                int runX = 1, runY = 1;
                for (int x = 0; x < size; x++)
                {
                    if (m[y, x]) dark++;
                    if (x > 0) { if (m[y, x] == m[y, x - 1]) { runX++; if (runX == 5) p += 3; else if (runX > 5) p++; } else runX = 1; }
                    if (x > 0) { if (m[x, y] == m[x - 1, y]) { runY++; if (runY == 5) p += 3; else if (runY > 5) p++; } else runY = 1; }
                    if (x > 0 && y > 0 && m[y, x] == m[y - 1, x] && m[y, x] == m[y, x - 1] && m[y, x] == m[y - 1, x - 1]) p += 3;
                }
            }
            int total = size * size;
            p += Math.Abs(dark * 20 - total * 10) / total * 10;
            return p;
        }

        static byte Mul(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((y >> i) & 1) * x; }
            return (byte)z;
        }

        static byte[] RsDivisor(int degree)
        {
            var r = new byte[degree]; r[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++) { r[j] = Mul(r[j], root); if (j + 1 < degree) r[j] ^= r[j + 1]; }
                root = Mul(root, 2);
            }
            return r;
        }

        static byte[] RsRemainder(byte[] data, byte[] div)
        {
            var r = new byte[div.Length];
            foreach (byte b in data)
            {
                int factor = b ^ r[0];
                Array.Copy(r, 1, r, 0, r.Length - 1); r[r.Length - 1] = 0;
                for (int i = 0; i < r.Length; i++) r[i] ^= Mul(div[i], factor);
            }
            return r;
        }

        // Картинка: scale точек на модуль, поля в 4 модуля
        public static BitmapSource Render(string text, int scale)
        {
            bool[,] m = Encode(text);
            int n = m.GetLength(0), full = (n + 8) * scale;
            var px = new byte[full * full];
            for (int i = 0; i < px.Length; i++) px[i] = 255;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (m[y, x])
                        for (int dy = 0; dy < scale; dy++)
                            for (int dx = 0; dx < scale; dx++) px[((y + 4) * scale + dy) * full + (x + 4) * scale + dx] = 0;
            var bmp = BitmapSource.Create(full, full, 96, 96, PixelFormats.Gray8, null, px, full);
            bmp.Freeze();
            return bmp;
        }
    }
}
