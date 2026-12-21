using System;
using System.IO;
using System.Text;

namespace AudioToggle
{
    /// <summary>Réglages, enregistrés dans %APPDATA%\AudioToggle\config.ini (une ligne « clé=valeur » par réglage).</summary>
    class Config
    {
        public string SpeakersId = "";
        public string SpeakersName = "";
        public string HeadsetId = "";
        public string HeadsetName = "";
        public bool IncludeCommunications = true;
        public bool ShowNotifications = true;
        public bool ShowTaskbarButton = true;
        public bool AutoCheckUpdates = true;
        public string SkippedVersion = "";
        // Remettre la sortie choisie quand Windows la change tout seul (voir TrayApp.Guard.cs)
        public bool KeepChosenOutput = true;
        public Output ChosenOutput = Output.Other;   // Other : aucune à garder (ou pas encore choisie)

        static string FilePath
        {
            get { return Path.Combine(AppInfo.SettingsFolder, "config.ini"); }
        }

        /// <summary>Les deux périphériques sont-ils choisis ?</summary>
        public bool IsComplete
        {
            get { return SpeakersId != "" && HeadsetId != ""; }
        }

        public string IdOf(Output output)
        {
            switch (output)
            {
                case Output.Speakers: return SpeakersId;
                case Output.Headset: return HeadsetId;
                default: throw new ArgumentException("Pas de périphérique réglé pour " + output);
            }
        }

        public void SetId(Output output, string id)
        {
            switch (output)
            {
                case Output.Speakers: SpeakersId = id; break;
                case Output.Headset: HeadsetId = id; break;
                default: throw new ArgumentException("Pas de périphérique réglé pour " + output);
            }
        }

        public string NameOf(Output output)
        {
            switch (output)
            {
                case Output.Speakers: return SpeakersName;
                case Output.Headset: return HeadsetName;
                default: throw new ArgumentException("Pas de périphérique réglé pour " + output);
            }
        }

        public Config Clone()
        {
            return (Config)MemberwiseClone();
        }

        static bool ParseBool(string v) { return v != "0"; }
        static string FormatBool(bool b) { return b ? "1" : "0"; }

        static Output ParseOutput(string v)
        {
            if (v == "Speakers") return Output.Speakers;
            if (v == "Headset") return Output.Headset;
            return Output.Other;
        }

        static string FormatOutput(Output o) { return o == Output.Other ? "" : o.ToString(); }

        /// <summary>Lit les réglages ; en cas de problème, garde les valeurs par défaut (et le note dans le journal).</summary>
        public static Config Load()
        {
            var c = new Config();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string key = line.Substring(0, i).Trim();
                    string value = line.Substring(i + 1).Trim();
                    switch (key)
                    {
                        case "SpeakersId": c.SpeakersId = value; break;
                        case "SpeakersName": c.SpeakersName = value; break;
                        case "HeadsetId": c.HeadsetId = value; break;
                        case "HeadsetName": c.HeadsetName = value; break;
                        case "IncludeCommunications": c.IncludeCommunications = ParseBool(value); break;
                        case "ShowNotifications": c.ShowNotifications = ParseBool(value); break;
                        case "ShowTaskbarButton": c.ShowTaskbarButton = ParseBool(value); break;
                        case "AutoCheckUpdates": c.AutoCheckUpdates = ParseBool(value); break;
                        case "SkippedVersion": c.SkippedVersion = value; break;
                        case "KeepChosenOutput": c.KeepChosenOutput = ParseBool(value); break;
                        case "ChosenOutput": c.ChosenOutput = ParseOutput(value); break;
                    }
                }
            }
            catch (Exception ex) { Log.Error("Lecture des réglages", ex); }
            return c;
        }

        /// <summary>Enregistre les réglages. Lève une exception en cas d'échec.</summary>
        public void Save()
        {
            Directory.CreateDirectory(AppInfo.SettingsFolder);
            // On écrit d'abord un fichier temporaire, puis on remplace l'ancien : une coupure
            // pendant l'écriture ne peut pas laisser un config.ini vide ou à moitié écrit.
            string tmp = FilePath + ".tmp";
            File.WriteAllLines(tmp, new[]
            {
                "SpeakersId=" + SpeakersId,
                "SpeakersName=" + SpeakersName,
                "HeadsetId=" + HeadsetId,
                "HeadsetName=" + HeadsetName,
                "IncludeCommunications=" + FormatBool(IncludeCommunications),
                "ShowNotifications=" + FormatBool(ShowNotifications),
                "ShowTaskbarButton=" + FormatBool(ShowTaskbarButton),
                "AutoCheckUpdates=" + FormatBool(AutoCheckUpdates),
                "SkippedVersion=" + SkippedVersion,
                "KeepChosenOutput=" + FormatBool(KeepChosenOutput),
                "ChosenOutput=" + FormatOutput(ChosenOutput),
            }, Encoding.UTF8);
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
            else File.Move(tmp, FilePath);
        }
    }
}
