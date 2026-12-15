using System;
using System.Diagnostics;
using System.Threading;

namespace AudioToggle
{
    /// <summary>Mises à jour : vérification (automatique ou demandée), fenêtre de choix, téléchargement et installation.</summary>
    partial class TrayApp
    {
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        DateTime lastAutoCheckUtc = DateTime.MinValue;   // dernière vérification automatique RÉUSSIE
        bool firstUpdateTick = true;
        bool checking, installing;
        UpdatePromptForm openPrompt;

        void StartUpdateTimer()
        {
            updateTimer.Interval = Timings.FirstUpdateCheckDelay;
            updateTimer.Tick += (s, e) =>
            {
                if (firstUpdateTick)
                {
                    firstUpdateTick = false;
                    updateTimer.Interval = Timings.UpdateTimerInterval;
                    // L'installateur de la dernière mise à jour a fini depuis longtemps : on peut le supprimer
                    if (!installing) Updater.DeleteOldDownloads();
                }
                if (cfg.AutoCheckUpdates && DateTime.UtcNow - lastAutoCheckUtc >= Timings.AutoUpdateCheckEvery)
                    CheckForUpdates(false);
            };
            updateTimer.Start();
        }

        /// <summary>
        /// Exécute work sur un fil de travail, puis done (résultat ou erreur) sur le fil de
        /// l'interface, sauf si AudioToggle a été quitté entre-temps.
        /// </summary>
        void RunInBackground<T>(Func<T> work, Action<T, Exception> done)
        {
            ThreadPool.QueueUserWorkItem(workState =>
            {
                T result = default(T);
                Exception error = null;
                try { result = work(); }
                catch (Exception ex) { error = ex; }
                ui.Post(uiState => { if (!exited) done(result, error); }, null);
            });
        }

        void CheckForUpdates(bool manual)
        {
            if (checking || installing || openPrompt != null) return;
            checking = true;
            if (manual) Toast.Show(AppInfo.Name, "Recherche d'une mise à jour…", null, Timings.ToastSearching);
            RunInBackground(() => Updater.GetLatest(), (release, error) =>
            {
                checking = false;
                OnUpdateChecked(manual, release, error);
            });
        }

        void OnUpdateChecked(bool manual, ReleaseInfo release, Exception error)
        {
            string kind = manual ? "Vérification manuelle" : "Vérification auto";
            if (error != null)
            {
                Log.Error(kind, error);
                // En automatique (PC hors ligne…), on ne dérange pas : nouvel essai au prochain
                // passage du minuteur, car lastAutoCheckUtc n'est mis à jour qu'en cas de succès.
                if (manual) ShowInfo("Vérification des mises à jour impossible. " + error.Message);
                return;
            }
            if (!manual) lastAutoCheckUtc = DateTime.UtcNow;

            Version current = Updater.CurrentVersion;
            Log.Write(kind + " : installée " + Updater.FormatVersion(current)
                + ", publiée " + (release == null ? "(aucune)" : Updater.FormatVersion(release.Version)));

            if (release == null || release.Version <= current)
            {
                if (manual) ShowInfo("AudioToggle est à jour (version " + Updater.FormatVersion(current) + ").");
                return;
            }
            if (!manual && cfg.SkippedVersion == Updater.FormatVersion(release.Version)) return;

            UpdatePromptForm.Choice choice;
            try
            {
                using (openPrompt = new UpdatePromptForm(release))
                {
                    openPrompt.ShowDialog();
                    choice = openPrompt.Result;
                }
            }
            finally { openPrompt = null; }
            if (exited) return;   // quitté pendant que la fenêtre était ouverte

            if (choice == UpdatePromptForm.Choice.Skip)
            {
                cfg.SkippedVersion = Updater.FormatVersion(release.Version);
                SaveConfig();
            }
            else if (choice == UpdatePromptForm.Choice.Install)
            {
                InstallUpdate(release);
            }
        }

        void InstallUpdate(ReleaseInfo release)
        {
            if (installing) return;
            installing = true;
            Toast.Show("Mise à jour", "Téléchargement de la version " + Updater.FormatVersion(release.Version) + "…", null, Timings.ToastDownloading);
            RunInBackground(() => Updater.Download(release), OnDownloaded);
        }

        void OnDownloaded(string installerPath, Exception error)
        {
            if (error == null) error = TryLaunchInstaller(installerPath);
            if (error == null)
            {
                ExitThread();   // l'installateur remplace l'exe, puis relance AudioToggle
                return;
            }
            installing = false;
            ShowError("La mise à jour n'a pas pu être installée", error);
        }

        static Exception TryLaunchInstaller(string path)
        {
            try
            {
                Process.Start(path, Updater.SilentInstallArgs);
                Log.Write("Installateur lancé : " + path);
                return null;
            }
            catch (Exception ex) { return ex; }
        }

        void ToggleAutoUpdate()
        {
            cfg.AutoCheckUpdates = !cfg.AutoCheckUpdates;
            SaveConfig();
        }
    }
}
