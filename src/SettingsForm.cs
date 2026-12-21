using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace AudioToggle
{
    /// <summary>Fenêtre « Choisir les périphériques… » : les deux sorties et quelques options.</summary>
    class SettingsForm : DialogForm
    {
        // Mots qui trahissent un casque dans le nom d'un périphérique (première utilisation)
        static readonly string[] HeadsetWords =
        {
            "casque", "headset", "headphone", "écouteur", "ecouteur", "earphone", "earbud", "buds", "airpods",
        };

        readonly Config cfg;
        readonly ComboBox cbSpeakers = new ComboBox();
        readonly ComboBox cbHeadset = new ComboBox();
        readonly CheckBox chkCommunications;
        readonly CheckBox chkKeep;
        readonly CheckBox chkNotify;
        readonly CheckBox chkAutoStart;

        /// <summary>Réglages enregistrés, ou null si la fenêtre a été fermée sans enregistrer.</summary>
        public Config Saved { get; private set; }

        public SettingsForm(Config cfg) : base("choix des sorties audio")
        {
            this.cfg = cfg;
            int width = Px(400);
            int gap = Px(10);
            List<AudioDevice> devices = LoadDevices();

            Root.Controls.Add(MakeLabel("Choisis tes deux sorties audio. Ensuite, un clic sur l'icône dans la barre des tâches passe de l'une à l'autre.",
                new Padding(0, 0, 0, gap + gap / 2), width));

            Root.Controls.Add(MakeLabel("Sans casque (haut-parleurs, écran…) :", new Padding(0, 0, 0, 3), 0));
            SetupCombo(cbSpeakers, devices, width, gap);
            Root.Controls.Add(cbSpeakers);

            Root.Controls.Add(MakeLabel(Texts.Headset + " :", new Padding(0, 0, 0, 3), 0));
            SetupCombo(cbHeadset, devices, width, gap);
            Root.Controls.Add(cbHeadset);

            chkCommunications = AddCheckBox("Basculer aussi la sortie « communications » (Discord, Teams…)", cfg.IncludeCommunications, new Padding(0, gap / 2, 0, 2));
            chkKeep = AddCheckBox("Remettre la sortie choisie si Windows en change tout seul", cfg.KeepChosenOutput, new Padding(0, 2, 0, 2));
            chkNotify = AddCheckBox("Afficher une notification à chaque bascule", cfg.ShowNotifications, new Padding(0, 2, 0, 2));
            chkAutoStart = AddCheckBox("Lancer AudioToggle au démarrage de Windows", AutoStart.IsEnabled, new Padding(0, 2, 0, 0));

            Button cancel = AddButton("Annuler");
            cancel.DialogResult = DialogResult.Cancel;
            Button save = AddButton("Enregistrer");
            save.Click += OnSave;
            FinishLayout(gap * 2);
            AcceptButton = save;
            CancelButton = cancel;

            SelectInitial(devices);
        }

        CheckBox AddCheckBox(string text, bool isChecked, Padding margin)
        {
            var box = new CheckBox { Text = text, AutoSize = true, Checked = isChecked, Margin = margin };
            Root.Controls.Add(box);
            return box;
        }

        /// <summary>Sorties de Windows, plus celles des réglages qui ont disparu (marquées « introuvable »).</summary>
        List<AudioDevice> LoadDevices()
        {
            List<AudioDevice> devices;
            try { devices = AudioApi.GetOutputDevices(); }
            catch (Exception ex)
            {
                Log.Error("Liste des périphériques audio", ex);
                devices = new List<AudioDevice>();
                MessageBox.Show("Impossible de lister les périphériques audio : " + ex.Message, AppInfo.Name,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            AddIfMissing(devices, cfg.SpeakersId, cfg.SpeakersName);
            AddIfMissing(devices, cfg.HeadsetId, cfg.HeadsetName);
            return devices;
        }

        void SetupCombo(ComboBox combo, List<AudioDevice> devices, int width, int gap)
        {
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.Width = width;
            combo.Margin = new Padding(0, 0, 0, gap);
            int dropWidth = width;
            foreach (AudioDevice d in devices)
            {
                combo.Items.Add(d);
                dropWidth = Math.Max(dropWidth, TextRenderer.MeasureText(d.ToString(), Font).Width + SystemInformation.VerticalScrollBarWidth + 8);
            }
            combo.DropDownWidth = dropWidth;
        }

        static void AddIfMissing(List<AudioDevice> devices, string id, string name)
        {
            if (id == "" || IndexOf(devices, id) >= 0) return;
            devices.Add(new AudioDevice { Id = id, Name = name == "" ? id : name, Active = false, Missing = true });
        }

        static int IndexOf(List<AudioDevice> devices, string id)
        {
            return devices.FindIndex(d => AudioDevice.SameId(d.Id, id));
        }

        static bool LooksLikeHeadset(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            foreach (string word in HeadsetWords)
                if (n.Contains(word)) return true;
            return false;
        }

        void SelectInitial(List<AudioDevice> devices)
        {
            int speakers = IndexOf(devices, cfg.SpeakersId);
            int headset = IndexOf(devices, cfg.HeadsetId);

            // Première utilisation : on devine ce qu'on peut
            if (headset < 0)
                headset = devices.FindIndex(d => d.Active && LooksLikeHeadset(d.Name));

            if (speakers < 0)
            {
                speakers = IndexOf(devices, AudioApi.GetDefaultOutputId(ERole.eConsole));
                if (speakers == headset) speakers = -1;
                for (int i = 0; speakers < 0 && i < devices.Count; i++)
                    if (i != headset && devices[i].Active && !LooksLikeHeadset(devices[i].Name)) speakers = i;
            }

            cbSpeakers.SelectedIndex = speakers;
            cbHeadset.SelectedIndex = headset == speakers ? -1 : headset;
        }

        void ShowInfo(string text)
        {
            MessageBox.Show(this, text, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void OnSave(object sender, EventArgs e)
        {
            var speakers = cbSpeakers.SelectedItem as AudioDevice;
            var headset = cbHeadset.SelectedItem as AudioDevice;
            if (speakers == null || headset == null) { ShowInfo("Choisis un périphérique dans les deux listes."); return; }
            if (AudioDevice.SameId(speakers.Id, headset.Id)) { ShowInfo("Choisis deux périphériques différents."); return; }

            // On modifie une copie : si l'enregistrement échoue, les réglages en cours restent intacts.
            Config draft = cfg.Clone();
            draft.SpeakersId = speakers.Id;
            draft.SpeakersName = speakers.Name;
            draft.HeadsetId = headset.Id;
            draft.HeadsetName = headset.Name;
            draft.IncludeCommunications = chkCommunications.Checked;
            draft.KeepChosenOutput = chkKeep.Checked;
            draft.ShowNotifications = chkNotify.Checked;
            try { draft.Save(); }
            catch (Exception ex)
            {
                Log.Error("Enregistrement des réglages", ex);
                MessageBox.Show(this, "Impossible d'enregistrer les réglages : " + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            Saved = draft;

            // Le démarrage automatique est réglé à part (registre) : un échec n'annule pas le reste.
            try
            {
                if (chkAutoStart.Checked != AutoStart.IsEnabled) AutoStart.Set(chkAutoStart.Checked);
            }
            catch (Exception ex)
            {
                Log.Error("Démarrage automatique", ex);
                MessageBox.Show(this, "Réglages enregistrés, mais impossible de modifier le démarrage automatique : " + ex.Message,
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
