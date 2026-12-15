@echo off
rem Publie une nouvelle version d'AudioToggle.
rem
rem   1. Change le numéro dans AudioToggle.cs : AssemblyVersion et AssemblyFileVersion (ex. 1.0.1.0)
rem   2. Enregistre les changements dans git (commit)
rem   3. Lance :  release.cmd "Ce qui change dans cette version"
rem
rem GitHub fabrique ensuite l'installateur et publie la release (voir .github\workflows\release.yml).
rem Les AudioToggle installés la proposeront dans les 24 h (ou tout de suite via le menu Mises à jour).
setlocal
chcp 65001 >nul
cd /d "%~dp0"

if "%~1"=="" (
  echo Indique ce qui change, par exemple :  release.cmd "Correction de la bascule au démarrage"
  exit /b 1
)

for /f %%v in ('powershell -NoProfile -Command "(Select-String -Path AudioToggle.cs -Pattern 'AssemblyVersion..(\d+\.\d+\.\d+)').Matches[0].Groups[1].Value"') do set "VERSION=%%v"
if "%VERSION%"=="" (
  echo Version introuvable dans AudioToggle.cs.
  exit /b 1
)

git diff --quiet HEAD
if errorlevel 1 (
  echo Des modifications ne sont pas encore enregistrees dans git : fais d'abord un commit.
  exit /b 1
)

git rev-parse -q --verify "refs/tags/v%VERSION%" >nul
if not errorlevel 1 (
  echo La version %VERSION% existe deja : augmente le numero dans AudioToggle.cs.
  exit /b 1
)

git tag -a "v%VERSION%" -m "%~1" || exit /b 1
git push origin HEAD || exit /b 1
git push origin "v%VERSION%" || exit /b 1

echo.
echo Version %VERSION% envoyee. GitHub fabrique l'installateur (1 a 2 minutes) :
echo   https://github.com/TonyDeplanque/AudioToggle/actions
