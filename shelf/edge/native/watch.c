// Small, idle-only counterpart to IconLease.Watch. This process never hides
// a window. It can only undo the GUI's tagged change after the GUI exits.
#define WIN32_LEAN_AND_MEAN
#define UNICODE
#define _UNICODE
#ifndef _WIN32_WINNT
#define _WIN32_WINNT 0x0601
#endif
#include <windows.h>
#include <tlhelp32.h>
#include <stdint.h>
#include <wchar.h>

static const wchar_t tag[] = L"QingXun.Desktop.159D22E2.OriginalList";
static const HANDLE marker = (HANDLE)(UINT_PTR)0x159d22e2;
static const wchar_t relative[] = L"\\shelf\\edge\\QingXun.DesktopWatch.exe";

typedef struct {
    DWORD explorer;
    HWND shell, host, view, list;
} Target;

static DWORD owner(HWND h) {
    DWORD id = 0;
    if (!h || !GetWindowThreadProcessId(h, &id)) return 0;
    return id;
}

static BOOL matches(const Target *t) {
    return t->shell == GetShellWindow() && owner(t->shell) == t->explorer &&
        owner(t->host) == t->explorer && owner(t->view) == t->explorer &&
        owner(t->list) == t->explorer && GetParent(t->view) == t->host &&
        GetParent(t->list) == t->view &&
        FindWindowExW(t->host, NULL, L"SHELLDLL_DefView", NULL) == t->view &&
        FindWindowExW(t->view, NULL, L"SysListView32", NULL) == t->list;
}

static BOOL owned(const Target *t) {
    return matches(t) && GetPropW(t->list, tag) == marker;
}

// 0 = no custom region, 1 = our exact region, 2 = other, -1 = unknown.
static int region(HWND list) {
    HRGN actual = CreateRectRgn(0, 0, 0, 0);
    HRGN ours = CreateRectRgn(-13747, -8253, -13746, -8252);
    int result = -1;
    if (actual && ours)
        result = GetWindowRgn(list, actual) == ERROR ? 0 : EqualRgn(actual, ours) ? 1 : 2;
    if (actual) DeleteObject(actual);
    if (ours) DeleteObject(ours);
    return result;
}

static BOOL restore(const Target *t) {
    if (!owned(t)) return TRUE;
    int r = region(t->list);
    if (r < 0) return FALSE;
    if (r == 1 && !SetWindowRgn(t->list, NULL, TRUE)) return FALSE;
    if (owned(t) && !IsWindowEnabled(t->list)) EnableWindow(t->list, TRUE);
    if (owned(t) && IsWindowEnabled(t->list) && region(t->list) != 1)
        RemovePropW(t->list, tag);
    return !owned(t);
}

static BOOL parentMatches(DWORD expected) {
    DWORD self = GetCurrentProcessId(), a = 0, b = 0;
    if (!ProcessIdToSessionId(self, &a) || !ProcessIdToSessionId(expected, &b) || a != b) return FALSE;
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap == INVALID_HANDLE_VALUE) return FALSE;
    PROCESSENTRY32W e = {0};
    e.dwSize = sizeof(e);
    BOOL ok = FALSE;
    if (Process32FirstW(snap, &e)) do {
        if (e.th32ProcessID == self) { ok = e.th32ParentProcessID == expected; break; }
    } while (Process32NextW(snap, &e));
    CloseHandle(snap);
    return ok;
}

static BOOL verifyParent(HANDLE process, uint64_t ticks) {
    FILETIME created, exited, kernel, user;
    if (!GetProcessTimes(process, &created, &exited, &kernel, &user)) return FALSE;
    uint64_t stamp = ((uint64_t)created.dwHighDateTime << 32) | created.dwLowDateTime;
    if (stamp + UINT64_C(504911232000000000) != ticks) return FALSE;
    wchar_t parent[MAX_PATH], here[MAX_PATH];
    DWORD len = MAX_PATH;
    if (!QueryFullProcessImageNameW(process, 0, parent, &len)) return FALSE;
    DWORD n = GetModuleFileNameW(NULL, here, MAX_PATH);
    wchar_t *slash = wcsrchr(parent, L'\\');
    return n && n < MAX_PATH && slash && n == (size_t)(slash - parent) + wcslen(relative)
        && !_wcsnicmp(parent, here, slash - parent) && !_wcsicmp(here + (slash - parent), relative);
}

static BOOL original(Target *t) {
    t->shell = GetShellWindow();
    t->view = GetParent(t->list);
    t->host = GetParent(t->view);
    if (!t->shell || !matches(t) || FindWindowExW(NULL, NULL, L"Progman", NULL) != t->shell)
        return FALSE;
    if (t->host != t->shell) {
        wchar_t cls[32];
        if (GetParent(t->host) || !GetClassNameW(t->host, cls, 32) || wcscmp(cls, L"WorkerW")) return FALSE;
    }
    wchar_t path[MAX_PATH], win[MAX_PATH];
    UINT n = GetWindowsDirectoryW(win, MAX_PATH);
    if (!n || n + 14 >= MAX_PATH) return FALSE;
    wcscat(win, L"\\explorer.exe");
    DWORD len = MAX_PATH;
    HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, t->explorer);
    if (!process) return FALSE;
    BOOL ok = QueryFullProcessImageNameW(process, 0, path, &len) && !_wcsicmp(path, win);
    CloseHandle(process);
    return ok && !GetPropW(t->list, tag) && IsWindowEnabled(t->list) && region(t->list) == 0;
}

static HANDLE signalFor(const wchar_t *nonce, const wchar_t *suffix, DWORD rights) {
    wchar_t name[96] = L"Local\\Shelf.Edge.Icons.";
    wcscat(name, nonce);
    wcscat(name, suffix);
    return OpenEventW(rights, FALSE, name);
}

static BOOL number(const wchar_t *s, uint64_t *out) {
    uint64_t value = 0;
    if (!*s) return FALSE;
    for (; *s; s++) {
        unsigned digit = (unsigned)(*s - L'0');
        if (digit > 9 || value > (UINT64_MAX - digit) / 10) return FALSE;
        value = value * 10 + digit;
    }
    *out = value;
    return value != 0;
}

int wmain(int argc, wchar_t **argv) {
    uint64_t pid, ticks, shell, list;
    if (argc != 7 || wcscmp(argv[1], L"--restore-watch") ||
        !number(argv[2], &pid) || pid > MAXDWORD || !number(argv[3], &ticks) ||
        !number(argv[4], &shell) || shell > MAXDWORD || !number(argv[5], &list) ||
        wcslen(argv[6]) != 32 || wcsspn(argv[6], L"0123456789abcdef") != 32) return 2;
    if (!parentMatches((DWORD)pid)) return 3;
    HANDLE gui = OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, (DWORD)pid);
    if (!gui || !verifyParent(gui, ticks)) { if (gui) CloseHandle(gui); return 3; }
    Target t = {(DWORD)shell, NULL, NULL, NULL, (HWND)(UINT_PTR)list};
    HANDLE ready = signalFor(argv[6], L".ready", EVENT_MODIFY_STATE);
    HANDLE armed = signalFor(argv[6], L".armed", SYNCHRONIZE);
    HANDLE done = signalFor(argv[6], L".done", SYNCHRONIZE);
    int result = 4;
    if (ready && armed && done && original(&t) && SetEvent(ready)) {
        HANDLE waits[2] = {done, gui};
        DWORD which = WaitForMultipleObjects(2, waits, FALSE, INFINITE);
        result = which == WAIT_FAILED ? 5 : 0;
        if (which == WAIT_OBJECT_0 + 1 && WaitForSingleObject(armed, 0) == WAIT_OBJECT_0 &&
            WaitForSingleObject(done, 0) == WAIT_TIMEOUT) {
            for (int i = 0; i < 4 && !restore(&t); i++) Sleep(40);
            if (owned(&t)) result = 6;
        }
    }
    if (ready) CloseHandle(ready);
    if (armed) CloseHandle(armed);
    if (done) CloseHandle(done);
    CloseHandle(gui);
    return result;
}
