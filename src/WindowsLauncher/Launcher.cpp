#include "Launcher.h"
#include <commctrl.h>
#include <filesystem>
#include <cstdio>
#include <vector>
#include <nethost.h>
#include <hostfxr.h>

#pragma comment(linker,"/manifestdependency:\"type='win32' name='Microsoft.Windows.Common-Controls' version='6.0.0.0' processorArchitecture='amd64' publicKeyToken='6595b64144ccf1df' language='*'\"")

namespace fs = std::filesystem;
constexpr int MissingHost = static_cast<int>(0x80008083u);
constexpr int MissingFramework = static_cast<int>(0x80008096u);

struct Module
{
    HMODULE handle;
    ~Module() { if (handle) FreeLibrary(handle); }
};
struct LaunchResult { bool needsRuntime; int exitCode; };

static LaunchResult Launch(const fs::path& exe)
{
    auto dll = exe.parent_path() / L"Anno1800IslandTool.UI.dll";
    for (auto file : {dll, fs::path(dll).replace_extension(L".runtimeconfig.json"), fs::path(dll).replace_extension(L".deps.json")})
        if (!fs::is_regular_file(file))
            throw Failure{Text(L"L’éditeur est incomplet. Extrayez le ZIP complet dans un dossier.",
                L"The editor is incomplete. Extract the entire ZIP into a folder.",
                L"Der Editor ist unvollständig. Entpacken Sie das gesamte ZIP in einen Ordner."), ERROR_FILE_NOT_FOUND};

    wchar_t hostPath[32768];
    size_t length = _countof(hostPath);
    int status = get_hostfxr_path(hostPath, &length, nullptr);
    if (status == MissingHost) return {true, status};
    if (status != 0) throw Failure{L"hostfxr", static_cast<DWORD>(status)};

    Module host{LoadLibraryExW(hostPath, nullptr, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32)};
    if (!host.handle) throw Failure{L"hostfxr.dll", GetLastError()};
    auto init = reinterpret_cast<hostfxr_initialize_for_dotnet_command_line_fn>(GetProcAddress(host.handle, "hostfxr_initialize_for_dotnet_command_line"));
    auto run = reinterpret_cast<hostfxr_run_app_fn>(GetProcAddress(host.handle, "hostfxr_run_app"));
    auto close = reinterpret_cast<hostfxr_close_fn>(GetProcAddress(host.handle, "hostfxr_close"));
    if (!init || !run || !close) return {true, MissingFramework};

    // Pass the same dotnet root that nethost resolved, including custom x64 installations.
    auto root = fs::path(hostPath).parent_path().parent_path().parent_path().parent_path();
    hostfxr_initialize_parameters parameters{sizeof(parameters), exe.c_str(), root.c_str()};
    std::vector<const wchar_t*> args{dll.c_str()};
    args.insert(args.end(), __wargv + 1, __wargv + __argc);
    hostfxr_handle context = nullptr;
    status = init(static_cast<int>(args.size()), args.data(), &parameters, &context);
    if (status < 0)
    {
        if (context) close(context);
        if (status == MissingFramework) return {true, status};
        throw Failure{Text(L"Impossible de charger l’éditeur.", L"The editor could not start.", L"Der Editor konnte nicht starten."),static_cast<DWORD>(status)};
    }
    int result = run(context);
    close(context);
    return {false, result};
}

static bool OfferInstall()
{
    const TASKDIALOG_BUTTON buttons[] = {
        {IDYES, Text(L"Télécharger et installer", L"Download and install", L"Herunterladen und installieren")},
        {IDCANCEL, Text(L"Fermer", L"Close", L"Schließen")}
    };
    TASKDIALOGCONFIG dialog{sizeof(dialog)};
    dialog.dwFlags = TDF_ALLOW_DIALOG_CANCELLATION | TDF_SIZE_TO_CONTENT;
    dialog.pszWindowTitle = AppTitle;
    dialog.pszMainIcon = TD_INFORMATION_ICON;
    dialog.pszMainInstruction = Text(L"Island Editor a besoin de .NET Desktop Runtime 8 (x64).",
        L"Island Editor needs .NET Desktop Runtime 8 (x64).", L"Island Editor benötigt .NET Desktop Runtime 8 (x64).");
    dialog.pszContent = Text(L"Le téléchargement provient de Microsoft. Une fois l’installation terminée, l’éditeur s’ouvrira automatiquement.",
        L"The download comes from Microsoft. The editor will open automatically after installation.",
        L"Der Download stammt von Microsoft. Nach der Installation öffnet sich der Editor automatisch.");
    dialog.pButtons = buttons;
    dialog.cButtons = _countof(buttons);
    dialog.nDefaultButton = IDCANCEL;
    int selected = IDCANCEL;
    HRESULT hr = TaskDialogIndirect(&dialog, &selected, nullptr, nullptr);
    if (FAILED(hr)) throw Failure{L"TaskDialog", static_cast<DWORD>(hr)};
    return selected == IDYES;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int)
{
    const bool helper = __argc > 1 && wcscmp(__wargv[1], L"--filedb-host") == 0;
    try
    {
        wchar_t file[32768];
        DWORD n = GetModuleFileNameW(nullptr, file, _countof(file));
        if (!n || n >= _countof(file)) throw Failure{AppTitle, ERROR_BAD_PATHNAME};
        auto result = Launch(file);
        if (!result.needsRuntime || helper) return result.exitCode;
        if (!OfferInstall()) return ERROR_CANCELLED;
        InstallDesktopRuntime();
        result = Launch(file);
        if (result.needsRuntime) throw Failure{Text(L"L’installation est terminée, mais le runtime x64 reste introuvable.",
            L"Installation finished, but the x64 runtime still cannot be found.", L"Installation abgeschlossen, die x64-Laufzeit wurde jedoch nicht gefunden."),
            static_cast<DWORD>(result.exitCode)};
        return result.exitCode;
    }
    catch (const Failure& error)
    {
        if (error.code == ERROR_CANCELLED || error.code == ERROR_INSTALL_USEREXIT) return error.code;
        wchar_t number[24];
        swprintf_s(number, L" (0x%08lX)", error.code);
        std::wstring message = std::wstring(error.message) + number;
        if (helper) fwprintf(stderr, L"%ls\n", message.c_str());
        else MessageBoxW(nullptr, message.c_str(), AppTitle, MB_OK | MB_ICONINFORMATION);
        return static_cast<int>(error.code);
    }
    catch (const std::exception&)
    {
        if (!helper) MessageBoxW(nullptr, Text(L"Impossible de lancer Island Editor.",L"Unable to start Island Editor.",L"Island Editor kann nicht gestartet werden."),AppTitle, MB_OK | MB_ICONERROR);
        return EXIT_FAILURE;
    }
}
