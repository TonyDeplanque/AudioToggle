@echo off
rem Compile AudioToggle avec le compilateur C# fourni avec Windows (.NET Framework 4, langage C# 5).
rem
rem   build.cmd        ->  AudioToggle.exe      (version distribuee)
rem   build.cmd test   ->  AudioToggleTest.exe  (avec les outils de verification de src\TestTools.cs)
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

set "OUT=AudioToggle.exe"
set "TARGET=/target:winexe"
set "DEFINE="
if /i "%~1"=="test" (
  set "OUT=AudioToggleTest.exe"
  set "TARGET=/target:exe"
  set "DEFINE=/define:TESTTOOLS"
)

set "ICON="
if exist "%~dp0AudioToggle.ico" set ICON=/win32icon:"%~dp0AudioToggle.ico"

"%CSC%" /nologo %TARGET% /optimize+ /codepage:65001 %DEFINE% %ICON% ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll ^
  /out:"%~dp0%OUT%" "%~dp0src\*.cs"
if errorlevel 1 (
  echo.
  echo La compilation a echoue.
  exit /b 1
)
echo %OUT% compile.
