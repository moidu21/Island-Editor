@echo off
setlocal
call "%~1" >nul
if errorlevel 1 exit /b 1
rc /nologo /i "." /fo Launcher.res "%~dp0Launcher.rc"
if errorlevel 1 exit /b 1
cl /nologo /EHsc /O2 /MT /utf-8 /std:c++17 /W4 /DUNICODE /D_UNICODE /I"%~2" "%~dp0Launcher.cpp" "%~dp0RuntimeInstaller.cpp" Launcher.res /Fe:Launcher.exe /link /SUBSYSTEM:WINDOWS /MANIFEST:EMBED /DYNAMICBASE /NXCOMPAT "%~2\nethost.lib" user32.lib ole32.lib shell32.lib comctl32.lib wininet.lib wintrust.lib crypt32.lib advapi32.lib
exit /b %errorlevel%
