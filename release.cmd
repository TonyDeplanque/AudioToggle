@echo off
rem Publie une nouvelle version d'AudioToggle.
rem
rem   1. Change le numero dans src\AssemblyInfo.cs : AssemblyVersion (ex. 1.0.4.0)
rem   2. Enregistre les changements dans git (commit)
rem   3. Lance :  release.cmd "Ce qui change dans cette version"
rem
rem GitHub fabrique ensuite l'installateur et publie la release (voir .github\workflows\release.yml).
rem Les AudioToggle installes la proposeront dans les 24 h (ou tout de suite via le menu Mises a jour).
setlocal
chcp 65001 >nul
cd /d "%~dp0"

if "%~1"=="" (
  echo Indique ce qui change, par exemple :  release.cmd "Correction de la bascule au démarrage"
  exit /b 1
)

for /f %%v in ('powershell -NoProfile -ExecutionPolicy Bypass -File tools\get-version.ps1') do set "VERSION=%%v"
if "%VERSION%"=="" (
  echo Version introuvable dans src\AssemblyInfo.cs.
  exit /b 1
)

git diff --quiet HEAD
if errorlevel 1 (
  echo Des modifications ne sont pas encore enregistrees dans git : fais d'abord un commit.
  exit /b 1
)

rem La version est-elle deja publiee ? On regarde sur GitHub : un tag reste en local apres
rem un envoi rate ne compte pas (il sera remplace plus bas).
git ls-remote --exit-code --tags origin "refs/tags/v%VERSION%" >nul
if %errorlevel%==0 (
  echo La version %VERSION% existe deja sur GitHub : augmente le numero dans src\AssemblyInfo.cs.
  exit /b 1
)
if not %errorlevel%==2 (
  echo Impossible de joindre GitHub : verifie la connexion, puis relance.
  exit /b 1
)

rem Le code d'abord : si cet envoi echoue, aucune version n'est encore creee.
git push origin HEAD || exit /b 1
git tag -f -a "v%VERSION%" -m "%~1" >nul || exit /b 1
git push origin "v%VERSION%"
if errorlevel 1 (
  git tag -d "v%VERSION%" >nul
  echo L'envoi de la version a echoue : rien n'est publie. Relance release.cmd.
  exit /b 1
)

echo.
echo Version %VERSION% envoyee. GitHub fabrique l'installateur (1 a 2 minutes) :
echo   https://github.com/TonyDeplanque/AudioToggle/actions
