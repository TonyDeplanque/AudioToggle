using System;
using System.IO;

namespace AudioToggle
{
    /// <summary>
    /// Noms et emplacements partagés par toute l'app.
    /// Les valeurs marquées « Miroir » sont recopiées dans d'autres fichiers : modifier partout.
    /// </summary>
    static class AppInfo
    {
        public const string Name = "AudioToggle";

        // Miroir : installer\AudioToggle.iss (RepoOwner, RepoName), README.md, skill publier-mise-a-jour
        public const string RepoOwner = "TonyDeplanque";
        public const string RepoName = "AudioToggle";
        public const string RepoUrl = "https://github.com/" + RepoOwner + "/" + RepoName;

        // Début du nom de l'installateur joint aux releases (AudioToggle-Setup-X.Y.Z.exe).
        // Miroir : installer\AudioToggle.iss (InstallerPrefix), .github\workflows\release.yml
        public const string InstallerPrefix = "AudioToggle-Setup";

        // Une seule instance à la fois. Miroir : installer\AudioToggle.iss (AppMutexName)
        public const string MutexName = @"Local\AudioToggle.SingleInstance";

        /// <summary>Réglages et journal (%APPDATA%\AudioToggle). Miroir : installer\AudioToggle.iss, README.md</summary>
        public static string SettingsFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name); }
        }

        /// <summary>Icônes du menu du bouton (%LOCALAPPDATA%\AudioToggle). Miroir : installer\AudioToggle.iss</summary>
        public static string CacheFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name); }
        }

        /// <summary>Installateurs téléchargés (%TEMP%\AudioToggle-Update), vidé peu après le démarrage suivant.</summary>
        public static string DownloadFolder
        {
            get { return Path.Combine(Path.GetTempPath(), Name + "-Update"); }
        }
    }
}
