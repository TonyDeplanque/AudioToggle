# AudioToggle

Petite application Windows qui bascule en un clic la sortie audio par défaut entre
les **haut-parleurs** et le **casque**.

- **Icône dans la zone de notification** : clic = bascule, clic droit = menu.
- **Bouton dans la barre des tâches** : clic = bascule ; un badge montre la sortie active ;
  le clic droit propose les mêmes commandes.
- Une petite fenêtre confirme chaque bascule.
- **Mises à jour** : AudioToggle vérifie chaque jour s'il existe une nouvelle version sur GitHub
  et propose de l'installer (menu *Mises à jour*).

## Installation

Télécharger `AudioToggle-Setup-x.y.z.exe` depuis la dernière
[release](https://github.com/TonyDeplanque/AudioToggle/releases) et le lancer.
Pas besoin de droits administrateur : l'app s'installe dans
`%LOCALAPPDATA%\Programs\AudioToggle`. Le désinstalleur est dans
*Paramètres > Applications*.

L'installateur n'est pas signé : Windows peut afficher « Windows a protégé votre ordinateur ».
Cliquer sur *Informations complémentaires*, puis *Exécuter quand même*.

### Mises à jour (dépôt privé)

Le dépôt est privé, donc l'app a besoin d'un jeton GitHub en lecture seule pour voir les
nouvelles versions. Clic droit sur l'icône > *Mises à jour* > *Jeton GitHub…* : la fenêtre
explique comment le créer (*fine-grained token*, dépôt AudioToggle uniquement,
permission *Contents* en *Read-only*). Le jeton est chiffré avec le compte Windows
dans `%APPDATA%\AudioToggle\config.ini`.

## Compiler

Rien à installer : `build.cmd` utilise le compilateur C# fourni avec Windows
(.NET Framework 4) et produit `AudioToggle.exe`.

## Publier une nouvelle version

1. Changer le numéro dans `AudioToggle.cs` (`AssemblyVersion` et `AssemblyFileVersion`).
2. Faire un commit.
3. Lancer `release.cmd "Ce qui change"`.

Le tag `vX.Y.Z` envoyé sur GitHub déclenche le workflow `.github/workflows/release.yml`. Il
compile l'app, fabrique l'installateur avec [Inno Setup](https://jrsoftware.org/isinfo.php)
(`installer/AudioToggle.iss`), puis publie la release.

## Fichiers

| Fichier | Rôle |
|---|---|
| `AudioToggle.cs` | tout le code de l'application |
| `AudioToggle.ico` | icône (générée par la version de test : `/define:TESTTOOLS`, option `--ico`) |
| `build.cmd` | compilation |
| `installer/AudioToggle.iss` | script de l'installateur Inno Setup |
| `release.cmd` | publie une nouvelle version |
| `.github/workflows/release.yml` | fabrication et publication automatiques sur GitHub |

Réglages de l'app : `%APPDATA%\AudioToggle\config.ini`. Journal des mises à jour :
`%APPDATA%\AudioToggle\update.log`.
