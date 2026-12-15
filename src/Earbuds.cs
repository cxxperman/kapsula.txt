// Kapsula — «остров» для Windows. Часть исходного кода: Earbuds.cs
// Заряд наушников Apple (AirPods, AirPods Pro, AirPods Max, Beats): они сами несколько раз в секунду сообщают его
// по Bluetooth всем устройствам рядом. Kapsula только слушает эти сообщения; к наушникам она не подключается,
// ничего им не отправляет и в сеть ничего не передаёт.
using System;
using System.Collections.Generic;
using Windows.Devices.Bluetooth.Advertisement;

namespace Kapsula
{
    class EarbudsState
    {
        public string Model = "";          // «AirPods Max», «AirPods Pro»…
        public int Left = -1, Right = -1;  // заряд в процентах, -1 — неизвестно
        public int Case = -1;              // футляр
        public int Single = -1;            // у накладных наушников одна батарея
        public bool Charging, InEar;
        public int Rssi;
        public int At;                     // когда пришло последнее сообщение

        // Самый низкий из известных зарядов: по нему решаем, пора ли предупреждать
        public int Lowest
        {
            get
            {
                int m = 101;
                foreach (int v in new int[] { Single, Left, Right }) if (v >= 0 && v < m) m = v;
                return m == 101 ? -1 : m;
            }
        }

        public string Text
        {
            get
            {
                if (Single >= 0) return Single + "%" + (Charging ? " · заряжаются" : "");
                var parts = new List<string>();   // словами, как и «футляр»: «левый 80% · правый 75% · футляр 50%»
                if (Left >= 0) parts.Add("левый " + Left + "%");
                if (Right >= 0) parts.Add("правый " + Right + "%");
                if (Case >= 0) parts.Add("футляр " + Case + "%");
                return parts.Count == 0 ? "заряд неизвестен" : string.Join(" · ", parts.ToArray());
            }
        }
    }

    // Заряд подключённых Bluetooth-устройств — тот, что Windows сама узнаёт от устройства (его же она показывает
    // в «Параметрах»). Наушники сообщают его по классическому Bluetooth, мыши, клавиатуры и геймпады Xbox — по
    // Bluetooth LE; свойство у Windows одно и то же. Многие устройства его сообщают, но не все (DualSense — нет).
    static class BtBattery
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct DEVPROPKEY { public Guid fmtid; public uint pid; }

        [System.Runtime.InteropServices.DllImport("cfgmgr32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_Size(out uint len, string filter, uint flags);
        [System.Runtime.InteropServices.DllImport("cfgmgr32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List(string filter, char[] buffer, uint len, uint flags);
        [System.Runtime.InteropServices.DllImport("cfgmgr32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int CM_Locate_DevNode(out uint devInst, string id, uint flags);
        [System.Runtime.InteropServices.DllImport("cfgmgr32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int CM_Get_DevNode_Property(uint devInst, ref DEVPROPKEY key, out uint type, byte[] buffer, ref uint size, uint flags);

        static DEVPROPKEY Key(string guid, uint pid) { return new DEVPROPKEY { fmtid = new Guid(guid), pid = pid }; }
        static readonly DEVPROPKEY KBattery = Key("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        static readonly DEVPROPKEY KConnected = Key("83DA6326-97A6-4088-9453-A1923F573B29", 15);
        static readonly DEVPROPKEY KName = Key("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly DEVPROPKEY KClass = Key("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A", 10);      // класс устройства Bluetooth
        static readonly DEVPROPKEY KClassOld = Key("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A", 4);   // он же под прежним номером

        static byte[] Prop(uint dev, DEVPROPKEY key)
        {
            uint type, size = 0;
            DEVPROPKEY k = key;
            CM_Get_DevNode_Property(dev, ref k, out type, null, ref size, 0);
            if (size == 0 || size > 4096) return null;
            var buf = new byte[size];
            return CM_Get_DevNode_Property(dev, ref k, out type, buf, ref size, 0) == 0 ? buf : null;
        }

        // Audio — у устройства есть службы звука (A2DP, громкая связь, гарнитура): наушники или колонка, а не телефон, геймпад или клавиатура.
        // Kind — что это за устройство (BtBattery.Kind): "gamepad", "mouse", "keyboard", "phone" или "" — не знаем.
        // Classic — у устройства есть узлы классического Bluetooth (BtBattery.Merge)
        public class Device { public string Name = "", Kind = ""; public int Battery = -1; public bool Connected, Audio, Classic; public uint Class; }

        // Узлы устройств одного перечислителя Windows («BTHENUM», «BTHLE»), только присутствующие
        static string[] Ids(string enumerator)
        {
            uint len;
            if (CM_Get_Device_ID_List_Size(out len, enumerator, 0x1 | 0x100) != 0 || len < 2 || len > 1000000) return new string[0];   // по перечислителю, только присутствующие
            var buf = new char[len];
            if (CM_Get_Device_ID_List(enumerator, buf, len, 0x1 | 0x100) != 0) return new string[0];
            return new string(buf).Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        // Подключённые сейчас Bluetooth-устройства (классический Bluetooth и Bluetooth LE) с зарядом, если он известен
        public static List<Device> Connected()
        {
            var list = new List<Device>();
            var byName = Groups();
            try
            {
                foreach (string id in Ids("BTHENUM")) Take(byName, id, false);
                // Bluetooth LE: мыши, клавиатуры, геймпады Xbox. Берём только узлы самих устройств (BTHLE\DEV_…), не их служб.
                // После классических: узел LE двухрежимных наушников смотрит, есть ли у них классические узлы (Merge)
                foreach (string id in Ids("BTHLE")) if (id.StartsWith("BTHLE\\DEV_", StringComparison.OrdinalIgnoreCase)) Take(byName, id, true);
            }
            catch { }
            foreach (Device d in byName.Values)
            {
                if (!d.Connected || d.Name.Length == 0) continue;
                if (AudioClass(d.Class)) d.Audio = true;   // класс «звук и видео»: наушники и колонки, даже если узел службы звука назван иначе
                d.Kind = Kind(d.Class, d.Name);
                list.Add(d);
            }
            return list;
        }

        static bool AudioClass(uint cls) { return ((cls >> 8) & 0x1F) == 0x04; }

        // Группы узлов по имени (Merge) — без учёта регистра: узел LE двухрежимных наушников бывает назван заглавными
        // («LE-BOSE QC35 II» при классическом «Bose QC35 II»), и это то же устройство, а не второе без звука
        public static Dictionary<string, Device> Groups() { return new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase); }

        static void Take(Dictionary<string, Device> byName, string id, bool le)
        {
            uint dev;
            if (CM_Locate_DevNode(out dev, id, 0) != 0) return;
            byte[] nameBytes = Prop(dev, KName);
            string name = nameBytes == null ? "" : System.Text.Encoding.Unicode.GetString(nameBytes).TrimEnd('\0');
            byte[] bat = Prop(dev, KBattery);
            byte[] con = Prop(dev, KConnected);
            bool connected = con != null && con.Length > 0 && con[0] != 0;
            int battery = bat != null && bat.Length > 0 && bat[0] <= 100 ? bat[0] : -1;
            // Служба звука видна по номеру узла: A2DP-приёмник, громкая связь, гарнитура. У телефонов, геймпадов и клавиатур их нет.
            string up = id.ToUpperInvariant();
            bool audio = !le && (up.Contains("{0000110B-") || up.Contains("{0000111E-") || up.Contains("{00001108-") || up.Contains("{00001131-"));
            byte[] cb = Prop(dev, KClass) ?? Prop(dev, KClassOld);   // класс записан у узла самого устройства, у служб его нет
            uint cls = cb != null && cb.Length >= 4 ? BitConverter.ToUInt32(cb, 0) : 0;
            Merge(byName, name, le, connected, battery, audio, cls);
        }

        // Узел устройства — в его группу. У одного устройства несколько узлов (само устройство, гарнитура, управление,
        // узел LE): склеиваем по началу имени (GroupName). Узлы LE идут после классических (Connected).
        // У двухрежимных наушников узел LE бывает «подключён», когда сами наушники играют с телефона или звук в Windows
        // отключён. Поэтому у звукового устройства с классическими узлами (служба звука или класс «звук и видео») подключено
        // ли оно, решают только классические узлы, а заряд от LE берётся, лишь когда они подключены и заряда не дали.
        // Мыши, клавиатуры и геймпады Xbox — устройства LE, и у них узел LE решает всё, даже если когда-то их подключали
        // по классическому Bluetooth.
        // Классический узел записывается в группу, даже если сам ничего не сообщает: по нему узел LE узнаёт двухрежимные
        // наушники. cls — класс устройства у этого узла, 0 — нет. Возвращает группу узла; null — узел не в счёт
        public static Device Merge(Dictionary<string, Device> byName, string name, bool le, bool connected, int battery, bool audio, uint cls)
        {
            if (le && !connected) return null;   // у отключённого устройства LE заряд мог остаться прежним — не берём его
            string key = GroupName(name);
            Device d;
            if (!byName.TryGetValue(key, out d)) { d = new Device { Name = key }; byName[key] = d; }
            if (d.Class == 0) d.Class = cls;
            if (!le) d.Classic = true;
            else if (d.Classic && (d.Audio || AudioClass(d.Class)))
            {
                if (battery >= 0 && d.Battery < 0 && d.Connected) d.Battery = battery;
                return d;
            }
            if (connected) d.Connected = true;
            if (battery >= 0) d.Battery = battery;
            if (audio) d.Audio = true;   // узел службы звука нужен ради признака, даже если сам он не «подключён»
            return d;
        }

        // Имя устройства без названия службы и пометки LE: «Sony WH-1000XM4 Hands-Free AG» и «LE_WH-1000XM4» — одно устройство.
        // У наушников Apple служба звука называется «AirPods Max - Find My» — и это те же наушники (как в BtAudio.Clean)
        public static string GroupName(string name)
        {
            string key = name ?? "";
            foreach (string cut in new string[] { " Hands-Free", " Avrcp", " AVRCP", " Stereo", " Hands-free", " - Find My" }) { int i = key.IndexOf(cut, StringComparison.OrdinalIgnoreCase); if (i > 0) key = key.Substring(0, i); }
            // у двухрежимных наушников есть ещё узел Bluetooth LE: «LE-Bose QC35 II», «LE_WH-1000XM4», «Galaxy Buds2 Pro LE»
            if (key.Length > 3 && (key.StartsWith("LE-", StringComparison.Ordinal) || key.StartsWith("LE_", StringComparison.Ordinal))) key = key.Substring(3);
            if (key.Length > 3 && key.EndsWith(" LE", StringComparison.Ordinal)) key = key.Substring(0, key.Length - 3);
            return key.Trim();
        }

        // Что это за устройство: по классу Bluetooth (у классического Bluetooth он есть), а у Bluetooth LE — по имени.
        // "gamepad", "mouse", "keyboard", "phone" или "" — не знаем (тогда значок — просто Bluetooth)
        public static string Kind(uint cls, string name)
        {
            uint major = (cls >> 8) & 0x1F, minor = (cls >> 2) & 0x3F;
            if (major == 0x05)   // периферия: клавиатура и мышь — старшие два бита младшего класса, джойстик и геймпад — младшие четыре
            {
                uint sub = minor & 0x0F, ptr = minor >> 4;
                if (sub == 1 || sub == 2) return "gamepad";
                if (ptr == 1 || ptr == 3) return "keyboard";
                if (ptr == 2) return "mouse";
            }
            if (major == 0x02) return "phone";
            if (major != 0 && major != 0x1F) return "";   // компьютер, наушники и прочее — класс известен, и это не они
            string n = (name ?? "").ToLowerInvariant();
            foreach (string w in new string[] { "controller", "gamepad", "геймпад", "джойстик", "joy-con", "dualsense", "dualshock" }) if (n.Contains(w)) return "gamepad";
            foreach (string w in new string[] { "mouse", "мышь", "trackball", "mx master", "mx anywhere", "mx ergo" }) if (n.Contains(w)) return "mouse";
            foreach (string w in new string[] { "keyboard", "клавиатура", "keys" }) if (n.Contains(w)) return "keyboard";
            return "";
        }
    }

    static class Earbuds
    {
        static BluetoothLEAdvertisementWatcher watcher;
        static EarbudsState state;
        static readonly object gate = new object();
        public static volatile string Error;
        static int lastTry;   // когда в последний раз перезапускали слушатель

        public static bool Enabled { get { return Store.Get("earbuds") != "0"; } }

        // Последнее состояние, если наушники слышно в последние 20 секунд
        public static EarbudsState Current
        {
            get
            {
                lock (gate)
                {
                    if (state == null || unchecked(Environment.TickCount - state.At) > 20000) return null;
                    return state;
                }
            }
        }

        static string ModelName(int id)
        {
            switch (id)
            {
                case 0x0220: return "AirPods";
                case 0x0F20: return "AirPods 2";
                case 0x1320: return "AirPods 3";
                case 0x1920: return "AirPods 4";
                case 0x1B20: return "AirPods 4";
                case 0x0E20: return "AirPods Pro";
                case 0x1420: return "AirPods Pro 2";
                case 0x2420: return "AirPods Pro 2";
                case 0x0A20: return "AirPods Max";
                case 0x1F20: return "AirPods Max";
                case 0x0320: return "Powerbeats 3";
                case 0x0B20: return "Powerbeats Pro";
                case 0x0520: return "BeatsX";
                case 0x0620: return "Beats Solo 3";
                case 0x0920: return "Beats Studio 3";
                case 0x1120: return "Beats Studio Buds";
                case 0x1020: return "Beats Flex";
                default: return "";
            }
        }

        static int Pct(int nibble) { return nibble <= 10 ? nibble * 10 : -1; }

        // Разбор сообщения «я рядом» от наушников Apple. data — содержимое блока производителя (без кода Apple).
        // Возвращает null, если это не оно.
        public static EarbudsState Parse(byte[] d, int rssi)
        {
            if (d == null || d.Length < 9 || d[0] != 0x07 || d[1] != 0x19) return null;
            int model = (d[3] << 8) | d[4];
            string name = ModelName(model);
            if (name.Length == 0) return null;
            int status = d[5];
            bool flipped = (status & 0x20) == 0;          // какой из двух зарядов относится к левому наушнику
            int hi = d[6] >> 4, lo = d[6] & 0x0F;
            int flags = d[7] >> 4, caseNibble = d[7] & 0x0F;
            var s = new EarbudsState { Model = name, Rssi = rssi, At = Environment.TickCount };
            if (name == "AirPods Max" || name == "Beats Solo 3" || name == "Beats Studio 3" || name == "BeatsX" || name == "Beats Flex" || name == "Powerbeats 3")
            {
                // Одна батарея: её заряд лежит в одной из двух половинок, вторая помечена как «неизвестно»
                s.Single = Pct(lo) >= 0 ? Pct(lo) : Pct(hi);
                // У AirPods Max с USB-C половинка даёт только десятки, а точный процент лежит в следующем байте.
                // Берём его, только если он согласуется с десятками (сверено на настоящих наушниках: десятки 0, байт 5 → 5%).
                if (model == 0x1F20 && d.Length > 8 && d[8] <= 100 && s.Single >= 0 && d[8] / 10 == s.Single / 10) s.Single = d[8];
                s.Charging = (flags & 0x03) != 0;
                s.InEar = (status & 0x02) != 0;
            }
            else
            {
                s.Left = Pct(flipped ? hi : lo);
                s.Right = Pct(flipped ? lo : hi);
                s.Case = Pct(caseNibble);
                s.Charging = (flags & 0x03) != 0;
                s.InEar = (status & 0x0A) != 0;
            }
            return s;
        }

        // Один текст на оба пути: слушатель остановился сам (Stopped) или не запустился (исключение в Start)
        const string Off = "Bluetooth выключен или недоступен";
        static readonly HashSet<int> logged = new HashSet<int>();   // коды ошибок запуска, уже записанные в журнал за этот сеанс

        // Обычное состояние Bluetooth, а не ошибка программы: устройство не готово (выключен, радио просыпается) или не
        // подключено. Пользователь видит его в команде «наушники», в журнал оно не пишется
        public static bool Expected(int hr)
        {
            return hr == unchecked((int)0x800710DF) || hr == unchecked((int)0x8007048F);
        }

        public static void Start()
        {
            lock (gate)
            {
                if (watcher != null || !Enabled) return;
                try
                {
                    var w = new BluetoothLEAdvertisementWatcher();
                    w.ScanningMode = BluetoothLEScanningMode.Passive;   // только слушаем
                    w.AdvertisementFilter.Advertisement.ManufacturerData.Add(new BluetoothLEManufacturerData { CompanyId = 0x004C });
                    w.Received += OnReceived;
                    w.Stopped += delegate(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs e)
                    {
                        if (e.Error != Windows.Devices.Bluetooth.BluetoothError.Success) Error = Off;
                    };
                    Error = null;   // до запуска: выключенный Bluetooth может сообщить об ошибке сразу, и её нельзя стереть
                    w.Start();
                    watcher = w;
                }
                catch (Exception ex)
                {
                    Error = Off;
                    // Повторные попытки раз в 15 секунд журнал не засоряют: каждый код ошибки — не больше раза за сеанс,
                    // а «устройство не готово» — никогда
                    if (!Expected(ex.HResult) && logged.Add(ex.HResult)) Store.LogError("наушники", ex);
                }
            }
        }

        // Слушатель сам не оживает, если Bluetooth выключали (режим «в самолёте», переключатель на острове):
        // проверяем по таймеру острова и запускаем заново, но не чаще раза в 15 секунд
        public static void EnsureRunning()
        {
            lock (gate)
            {
                if (!Enabled) return;
                try
                {
                    // сами мы его останавливаем только вместе с обнулением, так что «остановлен» здесь — значит, остановился сам
                    if (watcher != null && watcher.Status != BluetoothLEAdvertisementWatcherStatus.Aborted && watcher.Status != BluetoothLEAdvertisementWatcherStatus.Stopped) return;
                }
                catch { return; }
                int since = unchecked(Environment.TickCount - lastTry);
                if (since >= 0 && since < 15000) return;
                lastTry = Environment.TickCount;
                watcher = null; state = null;
            }
            Start();
        }

        public static void Stop()
        {
            lock (gate)
            {
                if (watcher == null) return;
                try { watcher.Stop(); } catch { }
                watcher = null; state = null;
            }
        }

        static void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs e)
        {
            try
            {
                foreach (BluetoothLEManufacturerData md in e.Advertisement.ManufacturerData)
                {
                    if (md.CompanyId != 0x004C) continue;
                    var rd = Windows.Storage.Streams.DataReader.FromBuffer(md.Data);
                    byte[] d = new byte[rd.UnconsumedBufferLength];
                    rd.ReadBytes(d);
                    EarbudsState s = Parse(d, e.RawSignalStrengthInDBm);
                    if (s == null) continue;
                    // Рядом могут быть чужие наушники: берём самые «громкие» и только те, что совсем близко
                    if (s.Rssi < -72) continue;
                    lock (gate)
                    {
                        bool fresh = state == null || unchecked(Environment.TickCount - state.At) > 6000;
                        if (fresh || s.Rssi >= state.Rssi - 8) state = s;
                    }
                }
            }
            catch { }
        }
    }
}
