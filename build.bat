@echo off
setlocal

cd /d "%~dp0"

set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] Could not find .NET Framework 4.x csc.exe.
    exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /debug- /platform:anycpu /warn:4 /utf8output ^
    /win32icon:"flow-gradient-icon.ico" ^
    /reference:System.dll ^
    /reference:System.Drawing.dll ^
    /reference:System.Windows.Forms.dll ^
    /out:"Scalora.exe" ^
    "Scalora.cs"

if errorlevel 1 (
    echo [ERROR] Build failed.
    exit /b 1
)

echo [OK] Built "%~dp0Scalora.exe" successfully.
endlocal
