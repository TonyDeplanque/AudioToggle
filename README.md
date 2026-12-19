# AudioToggle

Petite application Windows qui bascule en un clic la sortie audio par défaut entre
les **haut-parleurs** et le **casque**.

- **Icône dans la zone de notification** : clic = bascule, clic droit = menu.
- **Bouton dans la barre des tâches** : clic = bascule ; une pastille montre la sortie active ;
  le clic droit propose les mêmes commandes.
- Une petite fenêtre confirme chaque bascule.
- **Mises à jour** : AudioToggle vérifie chaque jour s'il existe une nouvelle version sur GitHub
  et propose de l'installer (menu *Mises à jour*). L'installateur téléchargé est vérifié avec
  l'empreinte SHA-256 fournie par GitHub ; sans empreinte, la mise à jour est refusée.

## Installation

Télécharger `AudioToggle-Setup-x.y.z.exe` depuis la dernière
[release](https://github.com/TonyDeplanque/AudioToggle/releases) et le lancer.
Pas besoin de droits administrateur : l'app s'installe dans
`%LOCALAPPDATA%\Programs\AudioToggle`. Le désinstalleur est dans
*Paramètres > Applications*.

L'installateur n'est pas signé : Windows peut afficher « Windows a protégé votre ordinateur ».
Cliquer sur *Informations complémentaires*, puis *Exécuter quand même*.

## Compiler

Rien à installer : `build.cmd` utilise le compilateur C# fourni avec Windows
(.NET Framework 4, langage C# 5) et produit `AudioToggle.exe`.

`build.cmd test` produit `AudioToggleTest.exe`, avec des outils de vérification
(voir `src\TestTools.cs`), par exemple :

```
AudioToggleTest.exe --list                 sorties audio et sortie par défaut
AudioToggleTest.exe --find "Nom"           sortie branchée qui porte ce nom
AudioToggleTest.exe --check-update         dernière release sur GitHub
AudioToggleTest.exe --form reglages.png    rendu de la fenêtre de réglages
AudioToggleTest.exe --ico AudioToggle.ico  régénère l'icône de l'app
```

## Publier une nouvelle version

1. Changer le numéro dans `src\AssemblyInfo.cs` (`AssemblyVersion`, seul endroit à modifier).
2. Faire un commit.
3. Lancer `release.cmd "Ce qui change"`.

Le tag `vX.Y.Z` envoyé sur GitHub déclenche le workflow `.github/workflows/release.yml`. Il
compile l'app, fabrique l'installateur avec [Inno Setup](https://jrsoftware.org/isinfo.php)
(`installer/AudioToggle.iss`), puis publie la release.

## Fichiers

| Fichier | Rôle |
|---|---|
| `src\Program.cs` | point d'entrée |
| `src\TrayApp.cs`, `src\TrayApp.Updates.cs` | cœur de l'app : icône, menu, bascule, mises à jour |
| `src\AudioApi.cs`, `src\CoreAudioInterop.cs` | sorties audio de Windows |
| `src\Config.cs`, `src\AutoStart.cs` | réglages, lancement au démarrage |
| `src\CommandChannel.cs` | commandes (`--headset`, `--quit`…) transmises à l'instance en cours |
| `src\Updater.cs` | releases GitHub, téléchargement vérifié |
| `src\SettingsForm.cs`, `src\UpdatePromptForm.cs`, `src\DialogForm.cs`, `src\Toast.cs` | fenêtres |
| `src\TaskbarButton.cs`, `src\JumpList.cs`, `src\ShellInterop.cs` | bouton et menu de la barre des tâches |
| `src\IconFactory.cs`, `src\IcoFile.cs`, `src\Palette.cs` | dessin des icônes, couleurs |
| `src\AppInfo.cs`, `src\Timings.cs`, `src\Output.cs`, `src\Log.cs`, `src\NativeMethods.cs` | constantes, textes, journal, fonctions Windows |
| `src\AssemblyInfo.cs` | **numéro de version** |
| `src\TestTools.cs` | outils de vérification (`build.cmd test`) |
| `AudioToggle.ico` | icône (générée par `AudioToggleTest.exe --ico`) |
| `build.cmd` | compilation |
| `tools\get-version.ps1` | lit le numéro de version (pour `release.cmd` et le workflow) |
| `installer/AudioToggle.iss` | script de l'installateur Inno Setup |
| `release.cmd` | publie une nouvelle version |
| `.github/workflows/release.yml` | fabrication et publication automatiques sur GitHub |

Réglages de l'app : `%APPDATA%\AudioToggle\config.ini`. Journal (erreurs, mises à jour) :
`%APPDATA%\AudioToggle\AudioToggle.log`.
