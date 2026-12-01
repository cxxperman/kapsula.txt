// ==WindhawkMod==
// @id              devtxt-kapsula-start
// @name            dev.txt: Win opens the kapsula.txt library
// @name:ru-RU      dev.txt: Win открывает библиотеку kapsula.txt
// @description     A single Win press and the Start button open the kapsula.txt app library instead of Start
// @description:ru-RU Одиночное нажатие Win и кнопка «Пуск» открывают библиотеку программ kapsula.txt вместо меню «Пуск»
// @version         1.0
// @author          dev.txt
// @include         explorer.exe
// @architecture    x86-64
// @compilerOptions -luser32
// @license         MIT
// ==/WindhawkMod==

// ==WindhawkModReadme==
/*
# dev.txt: Win opens the kapsula.txt library

A single press of the Win key and a click on the Start button open the app
library of kapsula.txt (the dev.txt "island" app) instead of the Start menu.

- Works only while kapsula.txt is running and its setting "Клавиша Win
  открывает библиотеку" is on. Otherwise Start opens as usual.
- Ctrl+Esc always opens the Windows Start menu.
- Win shortcuts (Win+E, Win+R, Win+Shift+S…) are not affected.
- If kapsula.txt can't open the library, it opens the Windows Start menu.

The mod hooks `XamlLauncher::ShowStartView` in `twinui.pcshell.dll` and asks
kapsula.txt through a window message. It never waits on kapsula.txt.

---

# dev.txt: Win открывает библиотеку kapsula.txt

Одиночное нажатие Win и щелчок по кнопке «Пуск» открывают библиотеку программ
kapsula.txt вместо меню «Пуск».

- Работает, только пока kapsula.txt запущена и в ней включено «Клавиша Win
  открывает библиотеку». Иначе «Пуск» открывается как обычно.
- Ctrl+Esc всегда открывает меню «Пуск».
- Сочетания с Win (Win+E, Win+R, Win+Shift+S…) работают как раньше.
- Если kapsula.txt не смогла открыть библиотеку, она открывает «Пуск».
*/
// ==/WindhawkModReadme==

// ==WindhawkModSettings==
/*
- winKey: true
  $name: Win key
  $description: A single Win press opens the kapsula.txt library
- startButton: true
  $name: Start button
  $description: A click on the Start button opens the kapsula.txt library
- debugLog: false
  $name: Debug log
  $description: Log every Start request (method and flags) to the mod log
*/
// ==/WindhawkModSettings==

// Связь с kapsula.txt (src/Explorer.cs в её репозитории): окно класса DevTxt.Kapsula.Bridge существует, только пока
// kapsula.txt готова открыть библиотеку. Мод шлёт ему сообщение devtxt.kapsula.library (wParam: 1 — клавиша,
// 2 — кнопка «Пуск») через PostMessageW и сразу возвращается. Окна нет или kapsula.txt зависла — родной «Пуск».

#include <windhawk_utils.h>
#include <windows.h>

#include <atomic>
#include <cwctype>
#include <string>

namespace {

constexpr wchar_t kBridgeClass[] = L"DevTxt.Kapsula.Bridge";
constexpr wchar_t kLibraryMessage[] = L"devtxt.kapsula.library";
constexpr WPARAM kFromKey = 1, kFromButton = 2;

// Клавиша Win и Ctrl+Esc приходят как способ 1 с флагом 8 (так же в fullscreen-start и startpad)
constexpr int kShowMethodKeyboard = 1;
constexpr int kShowFlagKeyboard = 0x8;

// Сколько после отпускания одиночного Win вызов «Пуска» считается им
constexpr ULONGLONG kTapWindowMs = 500;

std::atomic<bool> g_winKey{true};
std::atomic<bool> g_startButton{true};
std::atomic<bool> g_debugLog{false};
std::atomic<bool> g_unloading{false};
std::atomic<int> g_hookCalls{0};
UINT g_libraryMessage;
std::atomic<HWND> g_bridge{nullptr};

// ---- одиночный Win: наблюдающий LL-хук клавиатуры на своём потоке. Ничего не глотает

HANDLE g_hookThread;
DWORD g_hookThreadId;
HANDLE g_hookReady;
bool g_keys[256];           // только поток хука
bool g_tap[2];              // [0] — левый Win, [1] — правый: нажат и пока ничего больше
std::atomic<ULONGLONG> g_lastTap{0};   // когда отпустили одиночный Win (GetTickCount64), 0 — не было

bool IsWinKey(DWORD vk) { return vk == VK_LWIN || vk == VK_RWIN; }

void ResetKeys() {
    ZeroMemory(g_keys, sizeof(g_keys));
    g_tap[0] = g_tap[1] = false;
}

LRESULT CALLBACK KeyboardProc(int code, WPARAM message, LPARAM param) {
    if (code == HC_ACTION) {
        const auto& key = *reinterpret_cast<const KBDLLHOOKSTRUCT*>(param);
        const bool down = message == WM_KEYDOWN || message == WM_SYSKEYDOWN;
        const bool up = message == WM_KEYUP || message == WM_SYSKEYUP;
        if (key.vkCode < 256 && (down || up)) {
            const bool win = IsWinKey(key.vkCode);
            const int index = key.vkCode == VK_LWIN ? 0 : 1;
            if (key.flags & LLKHF_INJECTED) {
                // чужие (и наши собственные) поддельные нажатия одиночным Win не бывают и отменяют его
                if (down) g_tap[0] = g_tap[1] = false;
            } else if (down) {
                const bool repeat = g_keys[key.vkCode];   // автоповтор: клавиша уже отмечена нажатой
                g_keys[key.vkCode] = true;
                if (win) {
                    if (!repeat) {
                        g_tap[0] = g_tap[1] = false;
                        g_tap[index] = true;
                    }
                } else {
                    g_tap[0] = g_tap[1] = false;   // любая другая клавиша — это сочетание, а не одиночный Win
                }
            } else {
                const bool wasDown = g_keys[key.vkCode];
                g_keys[key.vkCode] = false;
                if (win) {
                    if (wasDown && g_tap[index]) g_lastTap = GetTickCount64();
                    g_tap[index] = false;
                }
            }
        }
    }
    return CallNextHookEx(nullptr, code, message, param);
}

// Блокировка (Win+L) и экран UAC: отпускания туда не доходят — отметки сбрасываются
void CALLBACK DesktopSwitched(HWINEVENTHOOK, DWORD, HWND, LONG, LONG, DWORD, DWORD) {
    ResetKeys();
    g_lastTap = 0;
}

DWORD WINAPI HookThread(void*) {
    MSG msg;
    PeekMessageW(&msg, nullptr, 0, 0, PM_NOREMOVE);   // очередь сообщений — до того, как Wh_ModInit пойдёт дальше
    for (int vk = 1; vk < 256; vk++) {
        if (vk != VK_SHIFT && vk != VK_CONTROL && vk != VK_MENU) g_keys[vk] = (GetAsyncKeyState(vk) & 0x8000) != 0;
    }
    HMODULE module = nullptr;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                       reinterpret_cast<LPCWSTR>(&KeyboardProc), &module);
    HHOOK keyboard = SetWindowsHookExW(WH_KEYBOARD_LL, KeyboardProc, module, 0);
    HWINEVENTHOOK desktop = SetWinEventHook(EVENT_SYSTEM_DESKTOPSWITCH, EVENT_SYSTEM_DESKTOPSWITCH, nullptr,
                                            DesktopSwitched, 0, 0, WINEVENT_OUTOFCONTEXT);
    if (!keyboard) Wh_Log(L"Keyboard hook failed (error %lu); the Win key keeps opening Start", GetLastError());
    SetEvent(g_hookReady);
    if (keyboard) {
        while (GetMessageW(&msg, nullptr, 0, 0) > 0) {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
        UnhookWindowsHookEx(keyboard);
    }
    if (desktop) UnhookWinEvent(desktop);
    return 0;
}

// Нажатие Win засчитывается один раз: следующий вызов «Пуска» (например, Ctrl+Esc от kapsula.txt) — уже родной
bool TakeRecentTap() {
    ULONGLONG at = g_lastTap.load();
    if (!at) return false;
    ULONGLONG now = GetTickCount64();
    if (now - at > kTapWindowMs) return false;
    return g_lastTap.compare_exchange_strong(at, 0);
}

// ---- kapsula.txt: окно-приёмник

HWND FindBridge() {
    HWND hwnd = g_bridge.load();
    if (hwnd && IsWindow(hwnd)) return hwnd;
    hwnd = FindWindowW(kBridgeClass, nullptr);
    g_bridge = hwnd;
    return hwnd;
}

// Основной explorer: панель задач — наша. Пока её нет (explorer ещё запускается), не мешаем
bool OwnsTaskbar() {
    HWND tray = FindWindowW(L"Shell_TrayWnd", nullptr);
    DWORD pid = 0;
    return tray && GetWindowThreadProcessId(tray, &pid) && pid == GetCurrentProcessId();
}

// Отдать нажатие kapsula.txt. false — она не готова: тогда родной «Пуск»
bool SendToKapsula(WPARAM from) {
    if (!g_libraryMessage) return false;
    HWND hwnd = FindBridge();
    if (!hwnd || IsHungAppWindow(hwnd)) return false;
    DWORD pid = 0;
    if (!GetWindowThreadProcessId(hwnd, &pid) || !pid) return false;
    AllowSetForegroundWindow(pid);   // библиотеке нужен фокус клавиатуры
    if (!PostMessageW(hwnd, g_libraryMessage, from, 0)) {
        g_bridge = nullptr;
        return false;
    }
    return true;
}

using XamlLauncher_ShowStartView_t = HRESULT(WINAPI*)(void* pThis, int showMethod, int showFlags);
XamlLauncher_ShowStartView_t XamlLauncher_ShowStartView_Original;

HRESULT WINAPI XamlLauncher_ShowStartView_Hook(void* pThis, int showMethod, int showFlags) {
    g_hookCalls++;
    bool handled = false;
    if (!g_unloading) {
        const bool keyboard = showMethod == kShowMethodKeyboard && (showFlags & kShowFlagKeyboard);
        // клавиатура — только одиночный Win; иначе это Ctrl+Esc, и он всегда родной
        const bool tap = keyboard && TakeRecentTap();
        if (g_debugLog) Wh_Log(L"ShowStartView: method=%d, flags=0x%x, keyboard=%d, tap=%d", showMethod, showFlags, keyboard, tap);
        bool wanted = keyboard ? (tap && g_winKey) : g_startButton.load();
        if (wanted && OwnsTaskbar()) handled = SendToKapsula(keyboard ? kFromKey : kFromButton);
        if (g_debugLog && wanted) Wh_Log(L"%s", handled ? L"Sent to kapsula.txt" : L"kapsula.txt isn't ready; Windows Start");
    }
    HRESULT result = handled ? S_OK : XamlLauncher_ShowStartView_Original(pThis, showMethod, showFlags);
    g_hookCalls--;
    return result;
}

// С «Открывать папки в отдельном процессе» окна папок живут в своём explorer.exe — «Пуска» там нет
bool IsFolderWindowsProcess() {
    PCWSTR line = GetCommandLineW();
    if (!line) return false;
    std::wstring lower(line);
    for (auto& c : lower) c = towlower(c);
    return lower.find(L"/factory") != std::wstring::npos || lower.find(L"-embedding") != std::wstring::npos ||
           lower.find(L"/separate") != std::wstring::npos;
}

void LoadSettings() {
    g_winKey = Wh_GetIntSetting(L"winKey") != 0;
    g_startButton = Wh_GetIntSetting(L"startButton") != 0;
    g_debugLog = Wh_GetIntSetting(L"debugLog") != 0;
}

}  // namespace

BOOL Wh_ModInit() {
    Wh_Log(L">");
    if (IsFolderWindowsProcess()) {
        Wh_Log(L"Folder windows process: nothing to do");
        return TRUE;
    }
    LoadSettings();
    g_libraryMessage = RegisterWindowMessageW(kLibraryMessage);

    HMODULE twinui = LoadLibraryExW(L"twinui.pcshell.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!twinui) {
        Wh_Log(L"Couldn't load twinui.pcshell.dll; Start stays as it is");
        return TRUE;
    }
    // twinui.pcshell.dll
    WindhawkUtils::SYMBOL_HOOK hooks[] = {
        {
            {LR"(public: virtual long __cdecl XamlLauncher::ShowStartView(enum IMMERSIVELAUNCHERSHOWMETHOD,enum IMMERSIVELAUNCHERSHOWFLAGS))"},
            &XamlLauncher_ShowStartView_Original,
            XamlLauncher_ShowStartView_Hook,
        },
    };
    if (!WindhawkUtils::HookSymbols(twinui, hooks, ARRAYSIZE(hooks))) {
        Wh_Log(L"XamlLauncher::ShowStartView not found; Start stays as it is");
        return TRUE;
    }

    g_hookReady = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    g_hookThread = g_hookReady ? CreateThread(nullptr, 0, HookThread, nullptr, 0, &g_hookThreadId) : nullptr;
    if (g_hookThread) {
        WaitForSingleObject(g_hookReady, 5000);
    } else {
        Wh_Log(L"Couldn't start the keyboard thread; only the Start button is handled");
    }
    return TRUE;
}

void Wh_ModBeforeUninit() {
    g_unloading = true;
}

void Wh_ModUninit() {
    Wh_Log(L">");
    g_unloading = true;
    if (g_hookThread) {
        PostThreadMessageW(g_hookThreadId, WM_QUIT, 0, 0);
        WaitForSingleObject(g_hookThread, INFINITE);
        CloseHandle(g_hookThread);
        g_hookThread = nullptr;
    }
    if (g_hookReady) {
        CloseHandle(g_hookReady);
        g_hookReady = nullptr;
    }
    // дождаться, пока из обработчика «Пуска» выйдут все, кто в нём был (не дольше 2 секунд)
    for (int i = 0; i < 200 && g_hookCalls > 0; i++) Sleep(10);
}

void Wh_ModSettingsChanged() {
    LoadSettings();
}
