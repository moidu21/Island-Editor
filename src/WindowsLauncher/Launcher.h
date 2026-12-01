#pragma once
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <string>

constexpr auto AppTitle = L"Island Editor";
inline const wchar_t* Text(const wchar_t* fr, const wchar_t* en, const wchar_t* de)
{
    switch (PRIMARYLANGID(GetUserDefaultUILanguage()))
    {
    case LANG_FRENCH: return fr;
    case LANG_GERMAN: return de;
    default: return en;
    }
}

struct Failure { const wchar_t* message; DWORD code; };
void InstallDesktopRuntime();
