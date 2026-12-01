// ==WindhawkMod==
// @id              devtxt-kapsula-badges
// @name            dev.txt: kapsula.txt badges on the taskbar
// @name:ru-RU      dev.txt: значки kapsula.txt на панели задач
// @description     Unread badges from kapsula.txt (Discord, Steam) on taskbar buttons
// @description:ru-RU Значки непрочитанного из kapsula.txt (Discord, Steam) на кнопках панели задач
// @version         1.0
// @author          dev.txt
// @include         explorer.exe
// @architecture    x86-64
// @compilerOptions -lole32 -loleaut32 -lruntimeobject -luser32 -ladvapi32
// @license         MIT
// ==/WindhawkMod==

// ==WindhawkModReadme==
/*
# dev.txt: kapsula.txt badges on the taskbar

Shows the unread counters of kapsula.txt (the dev.txt "island" app) on the
Windows 11 taskbar: a dot or a number in the bottom right corner of the
Discord and Steam buttons, the same as on the island.

- Works only while kapsula.txt is running and its setting "Значки
  непрочитанного на панели задач" is on. Otherwise no badges are shown.
- The mod only reads what kapsula.txt shares in the named memory
  `Local\devtxt.kapsula.badges`; it never waits on kapsula.txt.
- A badge appears on a button the next time the taskbar updates that button
  (for example, when a window opens, gets focus or flashes).

---

# dev.txt: значки kapsula.txt на панели задач

Показывает счётчики непрочитанного kapsula.txt на панели задач Windows 11:
точку или число в правом нижнем углу кнопок Discord и Steam — то же, что на
острове.

- Работает, только пока kapsula.txt запущена и в ней включено «Значки
  непрочитанного на панели задач». Иначе значков нет.
- Мод только читает то, что kapsula.txt выкладывает в именованную память
  `Local\devtxt.kapsula.badges`, и никогда её не ждёт.
- На кнопке значок появляется, когда панель задач в следующий раз обновит эту
  кнопку (окно открылось, получило фокус или мигает).
*/
// ==/WindhawkModReadme==

// ==WindhawkModSettings==
/*
- debugLog: false
  $name: Debug log
  $description: Log badge data and button matching to the mod log
*/
// ==/WindhawkModSettings==

// Данные (src/Explorer.cs в репозитории kapsula.txt): память Local\devtxt.kapsula.badges —
//   0: uint32 версия в начале записи, 4: uint32 версия в конце записи (seqlock), 8: uint32 count,
//   12: до 32 записей по 524 байта { wchar_t key[260] — имя exe в нижнем регистре или AUMID; int32 value }.
//   value: −1 — точка, 0 — нет, больше нуля — число. Событие Local\devtxt.kapsula.badges.changed (автосброс).
// Данные недоверенные: все границы проверяются. Поток мода ждёт событие, копирует снимок и через DispatcherQueue
// потока панели задач обновляет кнопки. На потоке explorer никто ничего не ждёт.

#include <windhawk_utils.h>
#include <windows.h>
#include <inspectable.h>

#undef GetCurrentTime   // мешает заголовкам XAML

#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Automation.h>
#include <winrt/Windows.UI.Xaml.Controls.h>
#include <winrt/Windows.UI.Xaml.Markup.h>
#include <winrt/Windows.UI.Xaml.Media.h>

#include <algorithm>
#include <atomic>
#include <cstring>
#include <cwctype>
#include <limits>
#include <memory>
#include <mutex>
#include <string>
#include <unordered_map>
#include <vector>

using namespace winrt::Windows::UI::Xaml;

namespace {

constexpr wchar_t kMemoryName[] = L"Local\\devtxt.kapsula.badges";
constexpr wchar_t kEventName[] = L"Local\\devtxt.kapsula.badges.changed";
constexpr wchar_t kBadgeName[] = L"DevTxtKapsulaBadge";
constexpr size_t kVerBeginAt = 0, kVerEndAt = 4, kCountAt = 8, kEntriesAt = 12;
constexpr size_t kKeyChars = 260, kEntrySize = kKeyChars * 2 + 4, kMaxEntries = 32;
constexpr size_t kSize = kEntriesAt + kMaxEntries * kEntrySize;
constexpr DWORD kPollMs = 2000;   // раз в столько — переоткрыть память: kapsula.txt могла закрыться или перезапуститься

std::atomic<bool> g_unloading{false};
std::atomic<bool> g_debugLog{false};
std::atomic<int> g_hookCalls{0};
std::atomic<int> g_queued{0};   // поставленные в очереди панели задач и ещё не отработавшие задачи мода

// ---- снимок данных

struct Entry {
    std::wstring key;
    int value;
};

struct Snapshot {
    std::vector<Entry> entries;
    winrt::Windows::UI::Color back{255, 0x4C, 0xC2, 0xFF};
    winrt::Windows::UI::Color text{255, 0, 0, 0};
    bool operator==(Snapshot const& o) const {
        if (entries.size() != o.entries.size()) return false;
        for (size_t i = 0; i < entries.size(); i++) {
            if (entries[i].key != o.entries[i].key || entries[i].value != o.entries[i].value) return false;
        }
        return back == o.back && text == o.text;
    }
};

std::mutex g_snapLock;
std::shared_ptr<const Snapshot> g_snap;

std::shared_ptr<const Snapshot> CurrentSnap() {
    std::lock_guard lock(g_snapLock);
    return g_snap;
}

// ---- потоки панели задач: у каждого XamlRoot своего монитора — свой поток и своя очередь

struct ThreadState {
    winrt::Windows::System::DispatcherQueue queue{nullptr};
    // дальше — только на своём потоке
    std::vector<winrt::weak_ref<FrameworkElement>> buttons;
    std::vector<winrt::weak_ref<FrameworkElement>> pending;
    std::unordered_map<DWORD, std::wstring> exeByPid;
    bool refreshQueued = false;
    bool refreshAll = false;
    bool anyBadge = false;
};

std::mutex g_statesLock;
std::vector<std::shared_ptr<ThreadState>> g_states;
thread_local ThreadState* t_state = nullptr;
thread_local bool t_stateFailed = false;

// ---- символы Taskbar.View.dll / ExplorerExtensions.dll

using UpdateVisualStates_t = void(WINAPI*)(void* pThis);
UpdateVisualStates_t TaskListButton_UpdateVisualStates_Original;
void* g_buttonVtable;
void* g_groupModelVtable;
using GetModelObject_t = HRESULT(WINAPI*)(void*, void**);
GetModelObject_t g_getTaskGroup;
using TryGetContainerModel_t = void*(WINAPI*)(void**, UIElement*);
TryGetContainerModel_t g_tryGetGroupModel;
std::atomic<bool> g_taskbarHookAttempted{false};

// Интерфейсы модели панели задач (те же IID и порядок, что в taskbar-badge-control); запрашиваются только по IID
constexpr GUID kTaskItemIid = {0xb081d9d6, 0x9b45, 0x5363, {0x8a, 0x4d, 0x85, 0x4a, 0xdd, 0x6a, 0xbe, 0x7e}};
struct TaskItemAbi : ::IInspectable {
    virtual HRESULT STDMETHODCALLTYPE get_AppId(void**) = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_UniqueId() = 0;
    virtual HRESULT STDMETHODCALLTYPE get_WindowId(HWND*) = 0;
};

constexpr GUID kTaskGroupIid = {0xa152e779, 0x93df, 0x5be2, {0xaf, 0x2c, 0xd3, 0x42, 0x45, 0x2b, 0x0c, 0xe0}};
struct TaskGroupAbi : ::IInspectable {
    virtual HRESULT STDMETHODCALLTYPE get_AppId(void**) = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_UniqueId() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_DisplayName() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_AccessibleName() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_Icon() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_OverlayIcon() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_OverlayDescription() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_Badge() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_Attention() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_Progress() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_VisualStateGet() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_VisualStatePut() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_BoundsGet() = 0;
    virtual HRESULT STDMETHODCALLTYPE unused_BoundsPut() = 0;
    virtual HRESULT STDMETHODCALLTYPE get_Items(void**) = 0;
};

std::wstring Lower(std::wstring s) {
    for (auto& c : s) c = towlower(c);
    return s;
}

// ---- чтение памяти (поток данных)

bool ReadEntries(const BYTE* view, std::vector<Entry>& out) {
    static BYTE copy[kSize];
    for (int attempt = 0; attempt < 8; attempt++) {
        auto v = reinterpret_cast<const volatile uint32_t*>(view);
        uint32_t end = v[kVerEndAt / 4];
        std::atomic_thread_fence(std::memory_order_acquire);
        memcpy(copy + kCountAt, view + kCountAt, kSize - kCountAt);
        std::atomic_thread_fence(std::memory_order_acquire);
        uint32_t begin = v[kVerBeginAt / 4];
        if (begin != end) {
            Sleep(1);
            continue;
        }
        uint32_t count;
        memcpy(&count, copy + kCountAt, 4);
        if (count > kMaxEntries) count = kMaxEntries;
        out.clear();
        for (uint32_t i = 0; i < count; i++) {
            const BYTE* at = copy + kEntriesAt + i * kEntrySize;
            wchar_t key[kKeyChars];
            memcpy(key, at, sizeof(key));
            size_t len = 0;
            while (len < kKeyChars && key[len]) len++;
            if (len == 0 || len >= kKeyChars) continue;   // без нуля в конце — запись испорчена
            int32_t value;
            memcpy(&value, at + kKeyChars * 2, 4);
            if (value == 0 || value < -1) continue;
            out.push_back({Lower(std::wstring(key, len)), value});
        }
        return true;
    }
    return false;   // kapsula.txt пишет без остановки — возьмём в следующий раз
}

// Цвет значка — как у счётчиков dock.txt: акцент Windows (на тёмной панели — светлее, на светлой — темнее),
// надпись чёрная или белая — что читается на нём лучше
void ReadColors(Snapshot& s) {
    DWORD light = 0, size = sizeof(light);
    RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
                 L"SystemUsesLightTheme", RRF_RT_REG_DWORD, nullptr, &light, &size);
    BYTE palette[32] = {};
    DWORD psize = sizeof(palette);
    bool have = RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Accent",
                             L"AccentPalette", RRF_RT_REG_BINARY, nullptr, palette, &psize) == ERROR_SUCCESS && psize >= 20;
    if (light) {
        s.back = have ? winrt::Windows::UI::Color{255, palette[16], palette[17], palette[18]} : winrt::Windows::UI::Color{255, 0x00, 0x5F, 0xB8};
    } else {
        s.back = have ? winrt::Windows::UI::Color{255, palette[4], palette[5], palette[6]} : winrt::Windows::UI::Color{255, 0x4C, 0xC2, 0xFF};
    }
    double lum = (0.2126 * s.back.R + 0.7152 * s.back.G + 0.0722 * s.back.B) / 255.0;
    s.text = lum > 0.5 ? winrt::Windows::UI::Color{255, 0, 0, 0} : winrt::Windows::UI::Color{255, 255, 255, 255};
}

// ---- кнопки (поток панели задач)

void RunRefresh(ThreadState* state);

// Поставить в очередь потока задачу мода. Счётчик g_queued даёт выгрузке дождаться, пока все они отработают
template <typename F>
bool Enqueue(ThreadState* state, F&& work) {
    if (g_unloading || !state->queue) return false;
    g_queued++;
    bool ok = false;
    try {
        ok = state->queue.TryEnqueue([work = std::forward<F>(work)]() {
            try {
                work();
            } catch (...) {
            }
            g_queued--;
        });
    } catch (...) {
        ok = false;
    }
    if (!ok) g_queued--;
    return ok;
}

void ScheduleRefresh(ThreadState* state) {
    if (state->refreshQueued) return;
    state->refreshQueued = true;
    if (!Enqueue(state, [state] { RunRefresh(state); })) state->refreshQueued = false;
}

FrameworkElement FindChildByName(FrameworkElement const& element, PCWSTR name, int depth = 0) {
    if (depth > 12) return nullptr;
    int count = Media::VisualTreeHelper::GetChildrenCount(element);
    for (int i = 0; i < count; i++) {
        auto child = Media::VisualTreeHelper::GetChild(element, i).try_as<FrameworkElement>();
        if (!child) continue;
        if (child.Name() == name) return child;
        if (auto found = FindChildByName(child, name, depth + 1)) return found;
    }
    return nullptr;
}

// Нужный интерфейс модели — по vtable из символов, через объявленные объектом IID (как в taskbar-badge-control)
winrt::com_ptr<::IUnknown> QueryByVtable(::IInspectable* object, void* vtable) {
    winrt::com_ptr<::IUnknown> result;
    if (!vtable || !object) return result;
    ULONG count = 0;
    IID* iids = nullptr;
    if (FAILED(object->GetIids(&count, &iids))) return result;
    for (ULONG i = 0; i < count && i < 128; i++) {
        winrt::com_ptr<::IUnknown> candidate;
        if (SUCCEEDED(object->QueryInterface(iids[i], candidate.put_void())) && candidate &&
            *reinterpret_cast<void**>(candidate.get()) == vtable) {
            result = candidate;
            break;
        }
    }
    CoTaskMemFree(iids);
    return result;
}

std::wstring ExeOfWindow(ThreadState* state, HWND hwnd) {
    DWORD pid = 0;
    if (!GetWindowThreadProcessId(hwnd, &pid) || !pid) return {};
    auto it = state->exeByPid.find(pid);
    if (it != state->exeByPid.end()) return it->second;
    std::wstring name;
    if (HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid)) {
        wchar_t path[MAX_PATH * 2];
        DWORD len = ARRAYSIZE(path);
        if (QueryFullProcessImageNameW(process, 0, path, &len)) {
            std::wstring full(path, len);
            size_t slash = full.find_last_of(L'\\');
            name = Lower(slash == std::wstring::npos ? full : full.substr(slash + 1));
        }
        CloseHandle(process);
    }
    if (state->exeByPid.size() > 256) state->exeByPid.clear();
    state->exeByPid[pid] = name;
    return name;
}

// Что знает кнопка о своей программе: AUMID и имена exe её окон
void ReadIdentity(ThreadState* state, FrameworkElement const& button, std::vector<std::wstring>& keys) {
    if (!g_tryGetGroupModel || !g_getTaskGroup) return;
    UIElement element = button;
    winrt::com_ptr<::IUnknown> model;
    g_tryGetGroupModel(model.put_void(), &element);
    if (!model) return;
    auto inspectable = model.try_as<::IInspectable>();
    if (!inspectable) return;
    auto groupModel = QueryByVtable(inspectable.get(), g_groupModelVtable);
    if (!groupModel) return;
    winrt::com_ptr<::IUnknown> groupUnknown;
    if (FAILED(g_getTaskGroup(groupModel.get(), groupUnknown.put_void())) || !groupUnknown) return;
    winrt::com_ptr<TaskGroupAbi> group;
    if (FAILED(groupUnknown->QueryInterface(kTaskGroupIid, group.put_void())) || !group) return;
    winrt::hstring appId;
    if (SUCCEEDED(group->get_AppId(winrt::put_abi(appId))) && !appId.empty()) keys.push_back(Lower(std::wstring(appId)));
    winrt::Windows::Foundation::Collections::IVectorView<winrt::Windows::Foundation::IInspectable> items{nullptr};
    if (FAILED(group->get_Items(winrt::put_abi(items))) || !items) return;
    uint32_t n = std::min(items.Size(), 64u);
    for (uint32_t i = 0; i < n; i++) {
        auto item = items.GetAt(i);
        winrt::com_ptr<TaskItemAbi> taskItem;
        if (FAILED(static_cast<::IUnknown*>(winrt::get_abi(item))->QueryInterface(kTaskItemIid, taskItem.put_void())) || !taskItem) continue;
        HWND hwnd = nullptr;
        if (SUCCEEDED(taskItem->get_WindowId(&hwnd)) && hwnd) {
            std::wstring exe = ExeOfWindow(state, hwnd);
            if (!exe.empty() && std::find(keys.begin(), keys.end(), exe) == keys.end()) keys.push_back(exe);
        }
    }
}

// Числа важнее точки; одни точки — точка; ничего — 0
int Combine(int best, int v) {
    if (v > 0) return std::max(best, v);
    if (v == -1 && best == 0) return -1;
    return best;
}

int ValueFor(ThreadState* state, FrameworkElement const& button, Snapshot const& snap) {
    std::vector<std::wstring> keys;
    ReadIdentity(state, button, keys);
    int best = 0;
    for (auto const& k : keys)
        for (auto const& e : snap.entries)
            if (e.key == k) best = Combine(best, e.value);
    if (keys.empty()) {
        // запасной путь: подпись кнопки для экранного диктора начинается с названия программы
        std::wstring name = Lower(std::wstring(Automation::AutomationProperties::GetName(button)));
        for (auto const& e : snap.entries) {
            std::wstring bare = e.key;
            if (bare.size() > 4 && bare.compare(bare.size() - 4, 4, L".exe") == 0) bare.resize(bare.size() - 4);
            else continue;   // AUMID по подписи не сравнить
            if (name.compare(0, bare.size(), bare) == 0 &&
                (name.size() == bare.size() || name[bare.size()] == L' ' || name[bare.size()] == L',' || name[bare.size()] == L'-'))
                best = Combine(best, e.value);
        }
    }
    if (g_debugLog) {
        std::wstring all;
        for (auto const& k : keys) all += k + L" ";
        Wh_Log(L"Button keys: %s-> %d", all.c_str(), best);
    }
    return best;
}

Controls::Border FindBadge(Controls::Panel const& panel) {
    auto children = panel.Children();
    for (uint32_t i = 0; i < children.Size(); i++) {
        auto b = children.GetAt(i).try_as<Controls::Border>();
        if (b && b.Name() == kBadgeName) return b;
    }
    return nullptr;
}

Controls::Border CreateBadge() {
    auto badge = Markup::XamlReader::Load(LR"(<Border
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    x:Name="DevTxtKapsulaBadge"
    HorizontalAlignment="Right" VerticalAlignment="Bottom" IsHitTestVisible="False">
    <TextBlock FontFamily="Segoe UI Variable Text, Segoe UI" FontWeight="SemiBold" FontSize="8"
        HorizontalAlignment="Center" VerticalAlignment="Center" TextAlignment="Center" Margin="0,-1,0,0"/>
</Border>)").as<Controls::Border>();
    Controls::Canvas::SetZIndex(badge, 100);
    return badge;
}

// Вид — как SetBadge у dock.txt: число — капсула высотой 12 (от 12 в ширину, скругление 6, отступы 3), шрифт 8
// полужирный, больше 99 — «99+»; точка — круг 8. В правом нижнем углу значка
void ConfigureBadge(Controls::Border const& badge, int value, Snapshot const& snap) {
    badge.Background(Media::SolidColorBrush(snap.back));
    auto text = badge.Child().try_as<Controls::TextBlock>();
    if (value == -1) {
        if (text) text.Visibility(Visibility::Collapsed);
        badge.MinWidth(0);
        badge.Width(8);
        badge.Height(8);
        badge.Padding(Thickness{0, 0, 0, 0});
        badge.CornerRadius(CornerRadius{4, 4, 4, 4});
        badge.Margin(Thickness{0, 0, -1, -1});
    } else {
        if (text) {
            text.Visibility(Visibility::Visible);
            text.Text(value > 99 ? winrt::hstring(L"99+") : winrt::hstring(std::to_wstring(value)));
            text.Foreground(Media::SolidColorBrush(snap.text));
        }
        badge.Width(std::numeric_limits<double>::quiet_NaN());
        badge.MinWidth(12);
        badge.Height(12);
        badge.Padding(Thickness{3, 0, 3, 0});
        badge.CornerRadius(CornerRadius{6, 6, 6, 6});
        badge.Margin(Thickness{0, 0, -4, -2});
    }
    badge.Visibility(Visibility::Visible);
}

void ApplyToButton(ThreadState* state, FrameworkElement const& button, std::shared_ptr<const Snapshot> const& snap) {
    bool any = snap && !snap->entries.empty();
    if (!any && !state->anyBadge) return;   // значков нет и не было — кнопку не трогаем
    auto panel = FindChildByName(button, L"IconPanel").try_as<Controls::Panel>();
    if (!panel) return;
    auto badge = FindBadge(panel);
    int value = any ? ValueFor(state, button, *snap) : 0;
    if (value == 0) {
        if (badge) badge.Visibility(Visibility::Collapsed);
        return;
    }
    if (!badge) {
        badge = CreateBadge();
        panel.Children().Append(badge);   // один раз; дальше меняются только вид, текст и видимость
    }
    state->anyBadge = true;
    ConfigureBadge(badge, value, *snap);
}

// Вне измерения и раскладки: задача из очереди потока панели задач
void RunRefresh(ThreadState* state) {
    state->refreshQueued = false;
    if (g_unloading) return;
    auto snap = CurrentSnap();
    std::vector<winrt::weak_ref<FrameworkElement>> work;
    if (state->refreshAll) {
        work = state->buttons;
        state->pending.clear();
        state->refreshAll = false;
    } else {
        work.swap(state->pending);
    }
    for (auto& weak : work) {
        if (g_unloading) return;
        try {
            if (auto button = weak.get()) ApplyToButton(state, button, snap);
        } catch (...) {
        }
    }
}

ThreadState* StateForThisThread() {
    if (t_state) return t_state;
    if (t_stateFailed) return nullptr;
    auto queue = winrt::Windows::System::DispatcherQueue::GetForCurrentThread();
    if (!queue) {
        t_stateFailed = true;
        Wh_Log(L"No DispatcherQueue on the taskbar thread; badges are off there");
        return nullptr;
    }
    auto state = std::make_shared<ThreadState>();
    state->queue = queue;
    {
        std::lock_guard lock(g_statesLock);
        if (g_unloading) return nullptr;
        g_states.push_back(state);
    }
    t_state = state.get();
    return t_state;
}

// Кнопку обновили — запомнить её и пересчитать значок позже, в очереди (ItemsRepeater переиспользует кнопки,
// поэтому — на каждый вызов)
void Observe(void* pThis) {
    void* unknownPtr = reinterpret_cast<void**>(pThis) + 3;
    if (!g_buttonVtable || *reinterpret_cast<void**>(unknownPtr) != g_buttonVtable) return;
    winrt::Windows::Foundation::IUnknown unknown;
    winrt::copy_from_abi(unknown, unknownPtr);
    auto button = unknown.try_as<FrameworkElement>();
    if (!button) return;
    ThreadState* state = StateForThisThread();
    if (!state) return;
    void* abi = winrt::get_abi(button);
    bool known = false;
    for (size_t i = 0; i < state->buttons.size();) {
        auto b = state->buttons[i].get();
        if (!b) {
            state->buttons.erase(state->buttons.begin() + i);
            continue;
        }
        if (winrt::get_abi(b) == abi) known = true;
        i++;
    }
    winrt::weak_ref<FrameworkElement> weak = winrt::make_weak(button);
    if (!known) state->buttons.push_back(weak);
    state->pending.push_back(weak);
    ScheduleRefresh(state);
}

void WINAPI TaskListButton_UpdateVisualStates_Hook(void* pThis) {
    g_hookCalls++;
    TaskListButton_UpdateVisualStates_Original(pThis);
    if (!g_unloading) {
        try {
            Observe(pThis);
        } catch (...) {
        }
    }
    g_hookCalls--;
}

// ---- поток данных

HANDLE g_stop;
HANDLE g_dataThread;

void Broadcast() {
    std::vector<std::shared_ptr<ThreadState>> states;
    {
        std::lock_guard lock(g_statesLock);
        states = g_states;
    }
    for (auto& s : states) {
        ThreadState* state = s.get();
        Enqueue(state, [state] {
            state->refreshAll = true;
            RunRefresh(state);
        });
    }
}

DWORD WINAPI DataThread(void*) {
    HANDLE mapping = nullptr, changed = nullptr;
    const BYTE* view = nullptr;
    auto closeAll = [&] {
        if (view) UnmapViewOfFile(view);
        if (mapping) CloseHandle(mapping);
        if (changed) CloseHandle(changed);
        view = nullptr;
        mapping = nullptr;
        changed = nullptr;
    };
    auto open = [&] {
        mapping = OpenFileMappingW(FILE_MAP_READ, FALSE, kMemoryName);
        if (mapping) {
            view = static_cast<const BYTE*>(MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, kSize));
            MEMORY_BASIC_INFORMATION info{};
            if (view && (!VirtualQuery(view, &info, sizeof(info)) || info.RegionSize < kSize)) {
                UnmapViewOfFile(view);   // память меньше, чем должна быть, — не наша
                view = nullptr;
            }
        }
        changed = OpenEventW(SYNCHRONIZE, FALSE, kEventName);
    };
    open();
    for (;;) {
        Snapshot next;
        if (view) {
            if (!ReadEntries(view, next.entries)) {
                auto cur = CurrentSnap();
                if (cur) next.entries = cur->entries;
            }
        }
        ReadColors(next);
        bool differs;
        {
            std::lock_guard lock(g_snapLock);
            differs = !g_snap || !(*g_snap == next);
            if (differs) g_snap = std::make_shared<const Snapshot>(std::move(next));
        }
        if (differs) {
            if (g_debugLog) {
                auto cur = CurrentSnap();
                Wh_Log(L"Badges: %zu entries", cur->entries.size());
                for (auto const& e : cur->entries) Wh_Log(L"  %s = %d", e.key.c_str(), e.value);
            }
            Broadcast();
        }
        HANDLE waits[2] = {g_stop, changed};
        DWORD r = WaitForMultipleObjects(changed ? 2 : 1, waits, FALSE, kPollMs);
        if (r == WAIT_OBJECT_0 || r == WAIT_FAILED) break;
        if (r == WAIT_TIMEOUT) {
            // свои описатели держат память живой и без kapsula.txt — закрыть и открыть заново, чтобы это заметить
            closeAll();
            open();
        }
    }
    closeAll();
    return 0;
}

// ---- подключение к Taskbar.View.dll

HMODULE TaskbarModule() {
    HMODULE module = GetModuleHandleW(L"Taskbar.View.dll");
    return module ? module : GetModuleHandleW(L"ExplorerExtensions.dll");
}

bool HookTaskbarView(HMODULE module) {
    // Taskbar.View.dll, ExplorerExtensions.dll
    WindhawkUtils::SYMBOL_HOOK hooks[] = {
        {{LR"(const winrt::impl::produce<struct winrt::Taskbar::implementation::TaskListButton,struct winrt::Taskbar::ITaskListButton>::`vftable')"},
         &g_buttonVtable},
        {{LR"(private: void __cdecl winrt::Taskbar::implementation::TaskListButton::UpdateVisualStates(void))"},
         &TaskListButton_UpdateVisualStates_Original, TaskListButton_UpdateVisualStates_Hook},
        {{LR"(const winrt::impl::produce<struct winrt::Taskbar::implementation::TaskListGroupViewModel,struct winrt::Taskbar::ITaskbarAppItemViewModel>::`vftable')"},
         &g_groupModelVtable},
        {{LR"(public: virtual int __cdecl winrt::impl::produce<struct winrt::Taskbar::implementation::TaskListGroupViewModel,struct winrt::Taskbar::ITaskbarAppItemViewModel>::get_TaskGroup(void * *))"},
         &g_getTaskGroup},
        {{LR"(struct winrt::Taskbar::TaskListGroupViewModel __cdecl TryGetItemFromContainer<struct winrt::Taskbar::TaskListGroupViewModel>(struct winrt::Windows::UI::Xaml::UIElement const &))"},
         &g_tryGetGroupModel},
    };
    if (!WindhawkUtils::HookSymbols(module, hooks, ARRAYSIZE(hooks))) {
        Wh_Log(L"Taskbar symbols not found; no badges on this Windows build");
        return false;
    }
    Wh_Log(L"Taskbar hooks ready");
    return true;
}

using LoadLibraryExW_t = decltype(&LoadLibraryExW);
LoadLibraryExW_t LoadLibraryExW_Original;

// Панель задач (XAML) может загрузиться позже мода — ловим её загрузку
HMODULE WINAPI LoadLibraryExW_Hook(LPCWSTR fileName, HANDLE file, DWORD flags) {
    HMODULE module = LoadLibraryExW_Original(fileName, file, flags);
    if (module && !g_unloading && !g_taskbarHookAttempted) {
        HMODULE taskbar = TaskbarModule();
        if (taskbar && !g_taskbarHookAttempted.exchange(true) && HookTaskbarView(taskbar)) Wh_ApplyHookOperations();
    }
    return module;
}

bool IsFolderWindowsProcess() {
    PCWSTR line = GetCommandLineW();
    if (!line) return false;
    std::wstring lower = Lower(line);
    return lower.find(L"/factory") != std::wstring::npos || lower.find(L"-embedding") != std::wstring::npos ||
           lower.find(L"/separate") != std::wstring::npos;
}

bool g_active;

}  // namespace

BOOL Wh_ModInit() {
    Wh_Log(L">");
    g_debugLog = Wh_GetIntSetting(L"debugLog") != 0;
    if (IsFolderWindowsProcess()) {
        Wh_Log(L"Folder windows process: nothing to do");
        return TRUE;
    }
    if (HMODULE taskbar = TaskbarModule()) {
        g_taskbarHookAttempted = true;
        if (!HookTaskbarView(taskbar)) return TRUE;
    } else {
        HMODULE kernelBase = GetModuleHandleW(L"kernelbase.dll");
        auto loadLibraryExW = kernelBase ? reinterpret_cast<LoadLibraryExW_t>(GetProcAddress(kernelBase, "LoadLibraryExW")) : nullptr;
        if (!loadLibraryExW) return TRUE;
        WindhawkUtils::SetFunctionHook(loadLibraryExW, LoadLibraryExW_Hook, &LoadLibraryExW_Original);
    }
    g_stop = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    g_dataThread = g_stop ? CreateThread(nullptr, 0, DataThread, nullptr, 0, nullptr) : nullptr;
    if (!g_dataThread) Wh_Log(L"Couldn't start the data thread; no badges");
    g_active = true;
    return TRUE;
}

void Wh_ModAfterInit() {
    // панель могла загрузиться между проверкой в Wh_ModInit и включением хука LoadLibraryExW
    if (g_active && !g_taskbarHookAttempted) {
        if (HMODULE taskbar = TaskbarModule()) {
            if (!g_taskbarHookAttempted.exchange(true) && HookTaskbarView(taskbar)) Wh_ApplyHookOperations();
        }
    }
}

void Wh_ModBeforeUninit() {
    g_unloading = true;
}

void Wh_ModUninit() {
    Wh_Log(L">");
    g_unloading = true;
    if (g_dataThread) {
        SetEvent(g_stop);
        WaitForSingleObject(g_dataThread, INFINITE);
        CloseHandle(g_dataThread);
        g_dataThread = nullptr;
    }
    if (g_stop) {
        CloseHandle(g_stop);
        g_stop = nullptr;
    }
    // убрать свои значки из кнопок — на потоках панели задач; ждём не дольше 3 секунд
    std::vector<std::shared_ptr<ThreadState>> states;
    {
        std::lock_guard lock(g_statesLock);
        states = g_states;
    }
    for (auto& s : states) {
        ThreadState* state = s.get();
        if (!state->queue) continue;
        g_queued++;
        bool ok = false;
        try {
            ok = state->queue.TryEnqueue([state] {
                try {
                    for (auto& weak : state->buttons) {
                        auto button = weak.get();
                        if (!button) continue;
                        auto panel = FindChildByName(button, L"IconPanel").try_as<Controls::Panel>();
                        if (!panel) continue;
                        auto children = panel.Children();
                        for (uint32_t i = children.Size(); i > 0; i--) {
                            auto b = children.GetAt(i - 1).try_as<Controls::Border>();
                            if (b && b.Name() == kBadgeName) children.RemoveAt(i - 1);
                        }
                    }
                } catch (...) {
                }
                state->buttons.clear();
                state->pending.clear();
                g_queued--;
            });
        } catch (...) {
        }
        if (!ok) g_queued--;
    }
    for (int i = 0; i < 300 && (g_queued > 0 || g_hookCalls > 0); i++) Sleep(10);
    if (g_queued > 0) Wh_Log(L"Taskbar thread didn't answer in time; leaving");
    {
        std::lock_guard lock(g_statesLock);
        g_states.clear();
    }
    std::lock_guard lock(g_snapLock);
    g_snap.reset();
}

void Wh_ModSettingsChanged() {
    g_debugLog = Wh_GetIntSetting(L"debugLog") != 0;
}
