@echo off
rem Compile AudioToggle.exe avec le compilateur C# fourni avec Windows (.NET Framework 4).
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

set "ICON="
if exist "%~dp0AudioToggle.ico" set ICON=/win32icon:"%~dp0AudioToggle.ico"

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 %ICON% ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Security.dll ^
  /out:"%~dp0AudioToggle.exe" "%~dp0AudioToggle.cs"
if errorlevel 1 (
  echo.
  echo La compilation a echoue.
  exit /b 1
)
echo AudioToggle.exe compile.
