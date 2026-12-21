using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AudioToggle
{
    /// <summary>
    /// Cœur de l'app : icône de la zone de notification, son menu, le bouton de la barre des
    /// tâches, les commandes reçues des autres lancements de l'exe. Les mises à jour sont dans
    /// TrayApp.Updates.cs.
    /// </summary>
    partial class TrayApp : ApplicationContext
    {
        const int TrayTextMax = 63;   // limite de Windows pour l'info-bulle de l'icône

        // ---- Interface ----
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        ToolStripMenuItem miSpeakers, miHeadset, miKeep, miNotify, miTaskbar, miAutoStart, miAutoUpdate;
        TaskbarButton taskbarButton;
        SettingsForm openSettings;
        Dictionary<Output, IconSet> icons;

        // ---- État ----
        Config cfg;
        bool hasState;
        Output lastOutput;
        string lastOutputId;
        readonly Stopwatch sinceLastToggle = new Stopwatch();
        volatile bool iconsDirty;
        bool exited;

        // ---- Fonctionnement ----
        readonly SynchronizationContext ui;
        readonly System.Windows.Forms.Timer statePollTimer = new System.Windows.Forms.Timer();
        IDisposable commandListener;

        public TrayApp()
        {
            // Le menu (un contrôle WinForms) a installé le contexte du fil de l'interface
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            cfg = Config.Load();
            RepairDevices();
            icons = CreateIcons();

            BuildMenu();
            UpdateState(true);
            tray.Visible = true;
            if (cfg.ShowTaskbarButton) CreateTaskbarButton();

            StartGuard();
            StartStatePolling();
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            // Relancer l'exe pendant qu'il tourne (icône épinglée, menu du bouton…) envoie une commande à cette instance
            commandListener = CommandChannel.Listen(ui, RunCommand);
            UpdateJumpList();
            StartUpdateTimer();
        }

        /// <summary>AudioToggle a-t-il été quitté ? (l'icône est alors supprimée)</summary>
        public bool Exited
        {
            get { return exited; }
        }

        /// <summary>
        /// Au lancement : demande les périphériques s'ils ne sont pas choisis, puis exécute la
        /// commande reçue (lancé depuis le menu du bouton alors qu'AudioToggle ne tournait pas).
        /// </summary>
        public void Start(Command command)
        {
            bool askedDevices = !cfg.IsComplete;
            if (askedDevices) ShowSettings();
            if (exited || command == Command.Toggle) return;
            // La fenêtre de réglages vient de s'afficher : ne pas la rouvrir aussitôt
            bool needsDevices = command == Command.Speakers || command == Command.Headset;
            if (askedDevices && (command == Command.Settings || (needsDevices && !cfg.IsComplete))) return;
            RunCommand(command);
        }

        public void RunCommand(Command command)
        {
            switch (command)
            {
                case Command.Toggle: Toggle(); break;
                case Command.Speakers: SwitchTo(Output.Speakers); break;
                case Command.Headset: SwitchTo(Output.Headset); break;
                case Command.Settings: ShowSettings(); break;
                case Command.Sound: OpenWindowsSoundSettings(); break;
                case Command.Notify: ToggleNotifications(); break;
                case Command.Taskbar: ToggleTaskbarButton(); break;
                case Command.AutoStart: ToggleAutoStart(); break;
                case Command.Update: CheckForUpdates(true); break;
                case Command.Quit: ExitThread(); break;
            }
        }

        // ---- Mise en place ----

        void BuildMenu()
        {
            miSpeakers = new ToolStripMenuItem(Texts.Speakers, null, (s, e) => SwitchTo(Output.Speakers));
            miHeadset = new ToolStripMenuItem(Texts.Headset, null, (s, e) => SwitchTo(Output.Headset));
            miKeep = new ToolStripMenuItem("Remettre la sortie si Windows la change", null, (s, e) => ToggleKeepChosenOutput())
            {
                ToolTipText = "Quand une sortie disparaît (écran en veille…), Windows envoie le son ailleurs.\nAudioToggle la remet dès qu'elle revient.",
            };
            miNotify = new ToolStripMenuItem("Notification à chaque bascule", null, (s, e) => ToggleNotifications());
            miTaskbar = new ToolStripMenuItem("Bouton dans la barre des tâches", null, (s, e) => ToggleTaskbarButton());
            miAutoStart = new ToolStripMenuItem(Texts.StartWithWindows, null, (s, e) => ToggleAutoStart());

            menu.Items.Add(miSpeakers);
            menu.Items.Add(miHeadset);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem(Texts.ChooseDevices, null, (s, e) => ShowSettings()));
            menu.Items.Add(new ToolStripMenuItem(Texts.WindowsSoundSettings, null, (s, e) => OpenWindowsSoundSettings()));
            menu.Items.Add(miKeep);
            menu.Items.Add(miNotify);
            menu.Items.Add(miTaskbar);
            menu.Items.Add(miAutoStart);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(BuildUpdatesMenu());
            menu.Items.Add(new ToolStripMenuItem("Quitter", null, (s, e) => ExitThread()));
            menu.Opening += (s, e) => UpdateMenu();
            menu.ShowItemToolTips = true;

            tray.ContextMenuStrip = menu;
            tray.MouseClick += OnTrayClick;
        }

        ToolStripMenuItem BuildUpdatesMenu()
        {
            var updates = new ToolStripMenuItem("Mises à jour");
            updates.DropDownItems.Add(new ToolStripMenuItem("Version installée : " + Updater.FormatVersion(Updater.CurrentVersion)) { Enabled = false });
            updates.DropDownItems.Add(new ToolStripMenuItem("Rechercher une mise à jour", null, (s, e) => CheckForUpdates(true)));
            miAutoUpdate = new ToolStripMenuItem("Vérifier automatiquement", null, (s, e) => ToggleAutoUpdate());
            updates.DropDownItems.Add(miAutoUpdate);
            updates.DropDownItems.Add(new ToolStripMenuItem("Page du projet sur GitHub", null, (s, e) => Open(AppInfo.RepoUrl)));
            return updates;
        }

        void StartStatePolling()
        {
            // Suit aussi les changements faits ailleurs (paramètres de Windows, branchement…)
            statePollTimer.Interval = Timings.StatePollInterval;
            statePollTimer.Tick += (s, e) =>
            {
                if (iconsDirty)
                {
                    iconsDirty = false;
                    RebuildIcons();
                }
                else
                {
                    GuardOutput();
                    UpdateState(false);
                }
            };
            statePollTimer.Start();
        }

        // ---- Icônes ----

        static Dictionary<Output, IconSet> CreateIcons()
        {
            var sets = new Dictionary<Output, IconSet>();
            foreach (Output output in (Output[])Enum.GetValues(typeof(Output)))
                sets[output] = IconSet.Create(output);
            return sets;
        }

        static void DisposeIcons(Dictionary<Output, IconSet> sets)
        {
            foreach (IconSet set in sets.Values) set.Dispose();
        }

        void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            // Passage thème clair/sombre : on redessine les icônes (fait par le minuteur, sur le bon fil)
            iconsDirty = true;
        }

        void RebuildIcons()
        {
            Dictionary<Output, IconSet> old = icons;
            icons = CreateIcons();
            UpdateState(true);    // les fenêtres prennent les nouvelles icônes…
            DisposeIcons(old);    // …avant qu'on libère les anciennes
        }

        // ---- Bascule ----

        void OnTrayClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) RequestToggle();
        }

        void RequestToggle()
        {
            // Un double-clic par réflexe ne doit pas basculer deux fois. Chronomètre plutôt que
            // l'heure : insensible au passage à l'heure d'hiver ou à un réglage de l'horloge.
            if (sinceLastToggle.IsRunning && sinceLastToggle.ElapsedMilliseconds < SystemInformation.DoubleClickTime) return;
            sinceLastToggle.Restart();
            Toggle();
        }

        Output OutputOf(string id)
        {
            if (AudioDevice.SameId(id, cfg.HeadsetId)) return Output.Headset;
            if (AudioDevice.SameId(id, cfg.SpeakersId)) return Output.Speakers;
            return Output.Other;
        }

        /// <summary>Comme OutputOf ; une sortie inconnue est peut-être l'une des deux, revenue sous un nouvel identifiant.</summary>
        Output OutputOfRepaired(string id)
        {
            Output output = OutputOf(id);
            if (output == Output.Other && id != null && RepairDevices()) output = OutputOf(id);
            return output;
        }

        void Toggle()
        {
            if (!cfg.IsComplete) { ShowSettings(); return; }
            RepairDevices();   // sinon la sortie actuelle pourrait passer pour « une autre sortie »
            // Haut-parleurs -> casque ; casque (ou autre sortie) -> haut-parleurs
            Output current = OutputOf(AudioApi.GetDefaultOutputId(ERole.eConsole));
            SwitchTo(current == Output.Speakers ? Output.Headset : Output.Speakers);
        }

        /// <summary>
        /// Windows change parfois l'identifiant d'une sortie (mise à jour du pilote de la carte
        /// graphique, écran rebranché sur un autre port…) : l'ancien disparaît ou reste
        /// « débranché », et le même périphérique revient sous un nouvel identifiant. On le
        /// retrouve alors par son nom et on enregistre le nouvel identifiant.
        /// Renvoie vrai si les réglages ont changé.
        /// </summary>
        bool RepairDevice(Output output)
        {
            string id = cfg.IdOf(output);
            if (id == "" || AudioApi.IsActive(id)) return false;
            string found = AudioApi.FindActiveOutputByName(cfg.NameOf(output));
            Output other = output == Output.Speakers ? Output.Headset : Output.Speakers;
            if (found == null || AudioDevice.SameId(found, id) || AudioDevice.SameId(found, cfg.IdOf(other))) return false;
            Log.Write(string.Format("{0} : « {1} » retrouvé sous un nouvel identifiant ({2} -> {3})",
                Texts.Label(output), cfg.NameOf(output), id, found));
            cfg.SetId(output, found);
            SaveConfig();
            return true;
        }

        bool RepairDevices()
        {
            bool speakers = RepairDevice(Output.Speakers);
            bool headset = RepairDevice(Output.Headset);
            return speakers || headset;
        }

        void SwitchTo(Output target)
        {
            if (!cfg.IsComplete) { ShowSettings(); return; }
            RepairDevice(target);
            string id = cfg.IdOf(target);
            string name = cfg.NameOf(target);

            if (!AudioApi.IsActive(id))
            {
                Toast.Show(target == Output.Headset ? "Casque non connecté" : "Haut-parleurs non connectés",
                    string.Format("« {0} » n'est pas branché ou est désactivé.", name), target, Timings.ToastDeviceMissing);
                return;
            }
            try
            {
                AudioApi.SetDefaultOutput(id, cfg.IncludeCommunications);
                RememberChoice(target);
                if (cfg.ShowNotifications) Toast.Show(Texts.Label(target), name, target, Timings.ToastSwitch);
            }
            catch (Exception ex) { ShowError("Impossible de changer la sortie audio", ex); }
            UpdateState(true);
        }

        /// <summary>Met à jour icône, bouton et info-bulle selon la sortie active (force : même si elle n'a pas changé).</summary>
        void UpdateState(bool force)
        {
            if (exited) return;   // l'icône est déjà supprimée (quitté pendant qu'une fenêtre était ouverte)
            string id = AudioApi.GetDefaultOutputId(ERole.eConsole);
            Output output = OutputOf(id);
            if (!force && hasState && output == lastOutput && id == lastOutputId) return;
            if (output == Output.Other) output = OutputOfRepaired(id);
            hasState = true;
            lastOutput = output;
            lastOutputId = id;

            string name = output != Output.Other ? cfg.NameOf(output)
                : id == null ? "aucune"
                : AudioApi.GetDeviceName(id) ?? "inconnue";
            string label = Texts.Label(output);
            IconSet set = icons[output];
            tray.Icon = set.Tray;
            if (taskbarButton != null)
                taskbarButton.SetState(set.Button, set.Overlay, label, label + " : " + name + "  (clic pour basculer)");

            string hint = cfg.IsComplete ? "Clic : basculer" : "Clic : configurer";
            tray.Text = Truncate("Sortie : " + name, TrayTextMax - hint.Length - 1) + "\n" + hint;
        }

        static string Truncate(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        // ---- Menu et réglages ----

        /// <summary>Dans un menu, « & » souligne la lettre suivante : on le double pour l'afficher tel quel.</summary>
        static string EscapeAmpersands(string s)
        {
            return s.Replace("&", "&&");
        }

        void UpdateMenu()
        {
            UpdateState(true);
            miSpeakers.Text = Texts.Speakers + " : " + EscapeAmpersands(cfg.SpeakersName == "" ? Texts.NotChosen : cfg.SpeakersName);
            miHeadset.Text = Texts.Headset + " : " + EscapeAmpersands(cfg.HeadsetName == "" ? Texts.NotChosen : cfg.HeadsetName);
            miSpeakers.Checked = hasState && lastOutput == Output.Speakers;
            miHeadset.Checked = hasState && lastOutput == Output.Headset;
            miSpeakers.Enabled = cfg.IsComplete;
            miHeadset.Enabled = cfg.IsComplete;
            miKeep.Checked = cfg.KeepChosenOutput;
            miAutoStart.Checked = AutoStart.IsEnabled;
            miNotify.Checked = cfg.ShowNotifications;
            miTaskbar.Checked = cfg.ShowTaskbarButton;
            miAutoUpdate.Checked = cfg.AutoCheckUpdates;
        }

        void ShowSettings()
        {
            if (openSettings != null)
            {
                openSettings.Activate();
                return;
            }
            RepairDevices();   // pour que la fenêtre propose le bon périphérique, pas « (introuvable) »
            Config saved;
            try
            {
                using (openSettings = new SettingsForm(cfg))
                {
                    openSettings.ShowDialog();
                    saved = openSettings.Saved;
                }
            }
            finally { openSettings = null; }

            if (exited) return;   // AudioToggle a été quitté pendant que la fenêtre était ouverte
            if (saved != null)
            {
                cfg = saved;
                ResetGuard();   // les sorties ont pu changer : on garde celle qui joue maintenant
            }
            UpdateState(true);
            UpdateJumpList();
        }

        void SaveConfig()
        {
            try { cfg.Save(); }
            catch (Exception ex) { ShowError("Impossible d'enregistrer les réglages", ex); }
        }

        void ToggleNotifications()
        {
            cfg.ShowNotifications = !cfg.ShowNotifications;
            SaveConfig();
            UpdateJumpList();
        }

        void ToggleTaskbarButton()
        {
            cfg.ShowTaskbarButton = !cfg.ShowTaskbarButton;
            SaveConfig();
            if (cfg.ShowTaskbarButton) CreateTaskbarButton();
            else DestroyTaskbarButton();
            UpdateJumpList();
        }

        void ToggleAutoStart()
        {
            try { AutoStart.Set(!AutoStart.IsEnabled); }
            catch (Exception ex) { ShowError("Impossible de modifier le démarrage automatique", ex); }
            UpdateJumpList();
        }

        void UpdateJumpList()
        {
            try { JumpList.Update(cfg, AutoStart.IsEnabled); }
            catch (Exception ex) { Log.Error("Menu du bouton (jump list)", ex); }   // sans gravité : le menu garde l'ancienne version
        }

        void CreateTaskbarButton()
        {
            if (taskbarButton != null) return;
            taskbarButton = new TaskbarButton();
            taskbarButton.ToggleRequested += (s, e) => RequestToggle();
            taskbarButton.CloseRequested += (s, e) => ExitThread();
            taskbarButton.Show();
            UpdateState(true);
        }

        void DestroyTaskbarButton()
        {
            if (taskbarButton == null) return;
            taskbarButton.ForceClose();
            taskbarButton.Dispose();
            taskbarButton = null;
        }

        // ---- Programmes externes et messages ----

        static void OpenWindowsSoundSettings()
        {
            if (!Open("ms-settings:sound")) Open("control.exe", "mmsys.cpl");   // ancien panneau si besoin
        }

        static bool Open(string target, string arguments = "")
        {
            try
            {
                Process.Start(target, arguments);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Ouverture de " + target, ex);
                return false;
            }
        }

        void ShowInfo(string text)
        {
            Toast.Show(AppInfo.Name, text, null, Timings.ToastMessage);
        }

        void ShowError(string what, Exception ex)
        {
            Log.Error(what, ex);
            ShowInfo(what + " : " + ex.Message);
        }

        // ---- Fin ----

        void Cleanup()
        {
            if (exited) return;
            exited = true;
            statePollTimer.Dispose();
            updateTimer.Dispose();
            if (commandListener != null) commandListener.Dispose();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            DestroyTaskbarButton();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            DisposeIcons(icons);
        }

        protected override void ExitThreadCore()
        {
            Cleanup();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Cleanup();
            base.Dispose(disposing);
        }
    }
}
