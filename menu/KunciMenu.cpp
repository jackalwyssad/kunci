#define UNICODE
#define _UNICODE
#include <windows.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include <shellapi.h>

// Windows activates this command in a COM surrogate. The desktop app owns
// validation, the password form, and all file operations.
static const GUID commandId = {0x79250239, 0xc6fc, 0x449d, {0x9a,0x90,0x02,0xba,0x16,0x7a,0x35,0x46}};
static const wchar_t menuKey[] = L"Software\\Classes\\Directory\\shell\\Kunci.Folder";
static LONG references = 0;

static bool enabled() {
    wchar_t owner[32];
    DWORD size = sizeof(owner);
    return RegGetValueW(HKEY_CURRENT_USER, menuKey, L"KunciOwner", RRF_RT_REG_SZ,
                        nullptr, owner, &size) == ERROR_SUCCESS &&
           lstrcmpW(owner, L"Kunci.Desktop.1") == 0;
}

// The command has no selection-specific state. A single object can serve
// concurrent calls. Only the outstanding COM references pin this DLL.
class FolderCommand final : public IExplorerCommand {
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** result) override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (iid != IID_IUnknown && iid != IID_IExplorerCommand) return E_NOINTERFACE;
        *result = static_cast<IExplorerCommand*>(this);
        AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&references); }
    ULONG STDMETHODCALLTYPE Release() override { return InterlockedDecrement(&references); }

    HRESULT STDMETHODCALLTYPE GetTitle(IShellItemArray*, PWSTR* title) override {
        return SHStrDupW(L"Kunci folder ini", title);
    }
    HRESULT STDMETHODCALLTYPE GetIcon(IShellItemArray*, PWSTR* icon) override {
        *icon = nullptr;
        wchar_t location[1024];
        DWORD size = sizeof(location);
        if (RegGetValueW(HKEY_CURRENT_USER, menuKey, L"Icon", RRF_RT_REG_SZ,
                         nullptr, location, &size) != ERROR_SUCCESS) return E_NOTIMPL;
        return SHStrDupW(location, icon);
    }
    HRESULT STDMETHODCALLTYPE GetToolTip(IShellItemArray*, PWSTR* tip) override {
        *tip = nullptr;
        return E_NOTIMPL;
    }
    HRESULT STDMETHODCALLTYPE GetCanonicalName(GUID* id) override {
        *id = commandId;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override {
        DWORD count = 0;
        bool single = !items || (SUCCEEDED(items->GetCount(&count)) && count == 1);
        *state = single && enabled() ? ECS_ENABLED : ECS_HIDDEN;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE Invoke(IShellItemArray* items, IBindCtx*) override {
        EXPCMDSTATE state;
        GetState(items, FALSE, &state);
        if (!items || state != ECS_ENABLED) return E_INVALIDARG;
        IShellItem* item = nullptr;
        HRESULT hr = items->GetItemAt(0, &item);
        if (FAILED(hr)) return hr;
        PWSTR path = nullptr;
        hr = item->GetDisplayName(SIGDN_FILESYSPATH, &path);
        item->Release();
        if (FAILED(hr)) return hr;
        // Resolve the application's existing per-user folder verb. No command
        // interpreter is involved, even for names with shell metacharacters.
        SHELLEXECUTEINFOW launch = {};
        launch.cbSize = sizeof(launch);
        launch.fMask = SEE_MASK_CLASSNAME | SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI;
        launch.lpClass = L"Directory";
        launch.lpVerb = L"Kunci.Folder";
        launch.lpFile = path;
        launch.nShow = SW_SHOWNORMAL;
        if (!ShellExecuteExW(&launch)) hr = HRESULT_FROM_WIN32(GetLastError());
        CoTaskMemFree(path);
        return hr;
    }
    HRESULT STDMETHODCALLTYPE GetFlags(EXPCMDFLAGS* flags) override {
        *flags = ECF_DEFAULT;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE EnumSubCommands(IEnumExplorerCommand** commands) override {
        *commands = nullptr;
        return E_NOTIMPL;
    }
};
static FolderCommand command;

class Factory final : public IClassFactory {
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** result) override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (iid != IID_IUnknown && iid != IID_IClassFactory) return E_NOINTERFACE;
        *result = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&references); }
    ULONG STDMETHODCALLTYPE Release() override { return InterlockedDecrement(&references); }
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID iid, void** result) override {
        if (outer) return CLASS_E_NOAGGREGATION;
        return command.QueryInterface(iid, result);
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL lock) override {
        if (lock) AddRef();
        else Release();
        return S_OK;
    }
};
static Factory factory;

extern "C" __declspec(dllexport) HRESULT WINAPI DllGetClassObject(REFCLSID cls, REFIID iid, void** result) {
    if (cls != commandId) return CLASS_E_CLASSNOTAVAILABLE;
    return factory.QueryInterface(iid, result);
}
extern "C" __declspec(dllexport) HRESULT WINAPI DllCanUnloadNow() {
    return InterlockedCompareExchange(&references, 0, 0) == 0 ? S_OK : S_FALSE;
}
