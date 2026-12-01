#include "Launcher.h"
#include <filesystem>
#include <shlobj.h>
#include <shellapi.h>
#include <wininet.h>
#include <wintrust.h>
#include <softpub.h>
#include <wincrypt.h>
#include <wrl/client.h>

namespace fs = std::filesystem;
using Microsoft::WRL::ComPtr;
static constexpr auto InstallerUrl = L"https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe";

struct KernelHandle
{
    HANDLE value;
    ~KernelHandle() { if (value && value != INVALID_HANDLE_VALUE) CloseHandle(value); }
};
struct InternetHandle
{
    HINTERNET value;
    ~InternetHandle() { if (value) InternetCloseHandle(value); }
};
struct ComApartment
{
    HRESULT hr = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    ~ComApartment() { if (SUCCEEDED(hr)) CoUninitialize(); }
};

struct TemporaryInstaller
{
    fs::path folder, file;
    TemporaryInstaller()
    {
        GUID guid{};
        if (FAILED(CoCreateGuid(&guid))) throw Failure{L"CoCreateGuid", ERROR_GEN_FAILURE};
        wchar_t id[40];
        StringFromGUID2(guid, id, _countof(id));
        folder = fs::temp_directory_path() / (std::wstring(L"IslandEditor-") + id);
        file = folder / L"windowsdesktop-runtime-win-x64.exe";
        if (!CreateDirectoryW(folder.c_str(), nullptr)) throw Failure{L"Temp", GetLastError()};
    }
    ~TemporaryInstaller() { DeleteFileW(file.c_str()); RemoveDirectoryW(folder.c_str()); }
};

static void Download(const fs::path& file)
{
    const auto error = Text(L"Échec du téléchargement du runtime Microsoft.", L"Could not download the Microsoft runtime.", L"Die Microsoft-Laufzeit konnte nicht heruntergeladen werden.");
    ComPtr<IProgressDialog> progress;
    if (SUCCEEDED(CoCreateInstance(CLSID_ProgressDialog, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&progress))))
    {
        progress->SetTitle(AppTitle);
        progress->SetLine(1, Text(L"Téléchargement de .NET Desktop Runtime 8 (x64)…",L"Downloading .NET Desktop Runtime 8 (x64)…",L".NET Desktop Runtime 8 (x64) wird heruntergeladen…"), FALSE, nullptr);
        progress->StartProgressDialog(nullptr, nullptr, PROGDLG_AUTOTIME | PROGDLG_NOMINIMIZE, nullptr);
    }
    struct StopProgress { IProgressDialog* dialog; ~StopProgress(){ if (dialog) dialog->StopProgressDialog(); } } stop{progress.Get()};

    InternetHandle connection{InternetOpenW(L"Island Editor", INTERNET_OPEN_TYPE_PRECONFIG, nullptr, nullptr, 0)};
    if (!connection.value) throw Failure{error, GetLastError()};
    InternetHandle remote{InternetOpenUrlW(connection.value, InstallerUrl, nullptr, 0,
        INTERNET_FLAG_SECURE | INTERNET_FLAG_NO_CACHE_WRITE | INTERNET_FLAG_RELOAD | INTERNET_FLAG_NO_UI, 0)};
    if (!remote.value) throw Failure{error, GetLastError()};
    DWORD status = 0, size = sizeof(status);
    if (!HttpQueryInfoW(remote.value, HTTP_QUERY_STATUS_CODE | HTTP_QUERY_FLAG_NUMBER, &status, &size, nullptr))
        throw Failure{error, GetLastError()};
    if (status != HTTP_STATUS_OK) throw Failure{error, status};
    DWORD total = 0;
    size = sizeof(total);
    HttpQueryInfoW(remote.value, HTTP_QUERY_CONTENT_LENGTH | HTTP_QUERY_FLAG_NUMBER, &total, &size, nullptr);
    KernelHandle output{CreateFileW(file.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, nullptr)};
    if (output.value == INVALID_HANDLE_VALUE) throw Failure{error, GetLastError()};
    BYTE buffer[65536];
    ULONGLONG received = 0;
    for (;;)
    {
        if (progress && progress->HasUserCancelled()) throw Failure{error, ERROR_CANCELLED};
        DWORD read = 0, written = 0;
        if (!InternetReadFile(remote.value, buffer, sizeof(buffer), &read)) throw Failure{error, GetLastError()};
        if (!read) break;
        if (!WriteFile(output.value, buffer, read, &written, nullptr)) throw Failure{error, GetLastError()};
        if (written != read) throw Failure{error, ERROR_WRITE_FAULT};
        received += written;
        if (progress && total) progress->SetProgress64(received, total);
    }
    if (!received || (total && received != total)) throw Failure{error, ERROR_HANDLE_EOF};
}

static void VerifyMicrosoftInstaller(const fs::path& path, HANDLE file)
{
    WINTRUST_FILE_INFO info{sizeof(info),path.c_str(),file,nullptr};
    WINTRUST_DATA data{};
    data.cbStruct = sizeof(data);
    data.dwUIChoice = WTD_UI_NONE;
    data.dwUnionChoice = WTD_CHOICE_FILE;
    data.pFile = &info;
    data.dwStateAction = WTD_STATEACTION_VERIFY;
    data.fdwRevocationChecks = WTD_REVOKE_WHOLECHAIN;
    data.dwProvFlags = WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT;
    GUID policy = WINTRUST_ACTION_GENERIC_VERIFY_V2;
    LONG status = WinVerifyTrust(nullptr, &policy, &data);
    if (status == ERROR_SUCCESS)
    {
        auto provider = WTHelperProvDataFromStateData(data.hWVTStateData);
        auto signer = provider ? WTHelperGetProvSignerFromChain(provider, 0, FALSE, 0) : nullptr;
        auto cert = signer ? WTHelperGetProvCertFromChain(signer, 0) : nullptr;
        wchar_t publisher[256]{};
        if (!cert || !cert->pCert || !CertGetNameStringW(cert->pCert,CERT_NAME_ATTR_TYPE,0,
            const_cast<char*>(szOID_ORGANIZATION_NAME),publisher,_countof(publisher)) || wcscmp(publisher,L"Microsoft Corporation") != 0)
            status = TRUST_E_SUBJECT_NOT_TRUSTED;
    }
    data.dwStateAction = WTD_STATEACTION_CLOSE;
    WinVerifyTrust(nullptr, &policy, &data);
    if (status != ERROR_SUCCESS) throw Failure{Text(L"La signature Microsoft de l’installateur n’a pas pu être vérifiée.",
        L"The Microsoft installer signature could not be verified.",L"Die Microsoft-Signatur konnte nicht überprüft werden."),static_cast<DWORD>(status)};
}

void InstallDesktopRuntime()
{
    ComApartment com;
    TemporaryInstaller installer;
    Download(installer.file);
    // Keep the verified file locked against modification until the installer has exited.
    KernelHandle file{CreateFileW(installer.file.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr)};
    if (file.value==INVALID_HANDLE_VALUE) throw Failure{L".NET Desktop Runtime",GetLastError()};
    VerifyMicrosoftInstaller(installer.file, file.value);
    SHELLEXECUTEINFOW start{sizeof(start)};
    start.fMask = SEE_MASK_NOCLOSEPROCESS | SEE_MASK_NOASYNC | SEE_MASK_FLAG_NO_UI;
    start.lpFile = installer.file.c_str();
    start.lpParameters = L"/install /passive /norestart";
    start.lpDirectory = installer.folder.c_str();
    start.nShow = SW_SHOWNORMAL;
    const auto error = Text(L"L’installation du runtime Microsoft a échoué.",L"The Microsoft runtime installation failed.",L"Die Installation der Microsoft-Laufzeit ist fehlgeschlagen.");
    if (!ShellExecuteExW(&start)) throw Failure{error,GetLastError()};
    KernelHandle process{start.hProcess};
    DWORD code;
    if (WaitForSingleObject(process.value,INFINITE)!=WAIT_OBJECT_0 || !GetExitCodeProcess(process.value,&code))
        throw Failure{error,GetLastError()};
    if (code==ERROR_SUCCESS_REBOOT_REQUIRED || code==ERROR_SUCCESS_REBOOT_INITIATED)
        throw Failure{Text(L"Redémarrez Windows, puis rouvrez Island Editor pour terminer.",
            L"Restart Windows, then open Island Editor again.",L"Starten Sie Windows neu und öffnen Sie Island Editor erneut."),code};
    if (code!=ERROR_SUCCESS) throw Failure{error,code};
}
