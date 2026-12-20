// zig cc -municode tests/WatchSandbox.c -o .test/WatchSandbox.exe -luser32 -lgdi32
// All HWNDs belong to this test. No shell lookup, process discovery or IPC.
#define WIN32_LEAN_AND_MEAN
#ifndef _WIN32_WINNT
#define _WIN32_WINNT 0x0601
#endif
#include <windows.h>
#include <stdio.h>

static HWND rootWindow, viewWindow;

// Simulate shell classes by the captions of our hidden STATIC child windows.
// Reject NULL explicitly: FindWindowExW(NULL, ...) would enumerate other apps.
static HWND localChild(HWND parent, HWND after, LPCWSTR cls, LPCWSTR caption) {
    if (!parent || (parent != rootWindow && parent != viewWindow) ||
        after || !cls || caption) return NULL;
    return FindWindowExW(parent, NULL, L"STATIC", cls);
}

#undef UNICODE
#undef _UNICODE
#define GetShellWindow() (rootWindow)
#define FindWindowExW localChild
#define wmain watch_entry_unused
#include "../native/watch.c"
#undef wmain
#undef FindWindowExW
#undef GetShellWindow

static HWND hidden(HWND parent, LPCWSTR title) {
    return CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, L"STATIC", title,
        parent ? WS_CHILD : WS_POPUP, 0, 0, 80, 80, parent, NULL, GetModuleHandleW(NULL), NULL);
}

static BOOL clip(HWND list, BOOL foreign) {
    HRGN r = foreign ? CreateRectRgn(3, 5, 21, 33) : CreateRectRgn(-13747, -8253, -13746, -8252);
    if (!r) return FALSE;
    if (SetWindowRgn(list, r, FALSE)) return TRUE; // The HWND owns r on success.
    DeleteObject(r);
    return FALSE;
}

static BOOL foreignIntact(HWND list) {
    HRGN expected = CreateRectRgn(3, 5, 21, 33), actual = CreateRectRgn(0, 0, 1, 1);
    BOOL ok = expected && actual && GetWindowRgn(list, actual) != ERROR && EqualRgn(actual, expected);
    if (expected) DeleteObject(expected);
    if (actual) DeleteObject(actual);
    return ok;
}

#define CHECK(expr) do { \
    if (!(expr)) { fprintf(stderr, "FAIL line %d: %s\n", __LINE__, #expr); goto cleanup; } \
} while (0)

int wmain(int argc, wchar_t **argv) {
    (void)argc; (void)argv;
    int status = 1;
    HWND list = NULL, sibling = NULL;
    HANDLE other = (HANDLE)(UINT_PTR)0x2345;
    Target t = {0}, wrong;
    rootWindow = hidden(NULL, L"WatchSandbox");
    CHECK(rootWindow);
    viewWindow = hidden(rootWindow, L"SHELLDLL_DefView");
    CHECK(viewWindow);
    list = hidden(viewWindow, L"SysListView32");
    sibling = hidden(viewWindow, L"DifferentChild");
    CHECK(list && sibling && !IsWindowVisible(rootWindow) && !IsWindowVisible(list));
    t.explorer = GetCurrentProcessId();
    t.shell = t.host = rootWindow; t.view = viewWindow; t.list = list;
    CHECK(matches(&t) && !owned(&t) && region(list) == 0);

    // An exact region by itself, or a different owner marker, is insufficient.
    EnableWindow(list, FALSE);
    CHECK(clip(list, FALSE) && region(list) == 1);
    CHECK(restore(&t) && !IsWindowEnabled(list) && region(list) == 1);
    CHECK(SetPropW(list, tag, other));
    CHECK(restore(&t) && GetPropW(list, tag) == other && !IsWindowEnabled(list) && region(list) == 1);
    CHECK(SetPropW(list, tag, marker) && owned(&t));

    // A wrong PID or wrong parent must leave even a correctly tagged list alone.
    wrong = t; wrong.explorer ^= 1;
    CHECK(!matches(&wrong) && restore(&wrong) && owned(&t) && !IsWindowEnabled(list) && region(list) == 1);
    wrong = t; wrong.view = rootWindow;
    CHECK(!matches(&wrong) && restore(&wrong) && owned(&t) && !IsWindowEnabled(list) && region(list) == 1);
    EnableWindow(sibling, FALSE);
    CHECK(SetPropW(sibling, tag, marker) && clip(sibling, FALSE));
    wrong = t; wrong.list = sibling;
    CHECK(!matches(&wrong) && restore(&wrong) && GetPropW(sibling, tag) == marker &&
          !IsWindowEnabled(sibling) && region(sibling) == 1);

    CHECK(restore(&t) && IsWindowEnabled(list) && !GetPropW(list, tag) && region(list) == 0);
    CHECK(restore(&t) && IsWindowEnabled(list) && !GetPropW(list, tag) && region(list) == 0);
    // GUI exited after disabling input but before applying the region.
    CHECK(SetPropW(list, tag, marker));
    EnableWindow(list, FALSE);
    CHECK(restore(&t) && IsWindowEnabled(list) && !GetPropW(list, tag) && region(list) == 0);

    // A replacement region must survive restoration bit for bit.
    CHECK(SetPropW(list, tag, marker) && clip(list, TRUE) && region(list) == 2);
    EnableWindow(list, FALSE);
    CHECK(restore(&t) && foreignIntact(list) && !GetPropW(list, tag) && IsWindowEnabled(list));
    CHECK(!IsWindowVisible(rootWindow) && !IsWindowVisible(list) && !IsWindowVisible(sibling));
    puts("PASS hidden local windows: exact restore, retry, partial state, missing/foreign marker, wrong PID/parent/child, preserved replacement region");
    status = 0;
cleanup:
    if (sibling) RemovePropW(sibling, tag);
    if (list) RemovePropW(list, tag);
    if (rootWindow) DestroyWindow(rootWindow);
    return status;
}
