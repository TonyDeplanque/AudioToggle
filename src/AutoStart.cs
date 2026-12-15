using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AudioToggle
{
    /// <summary>Lancement d'AudioToggle à l'ouverture de session (clé Run de l'utilisateur).</summary>
    static class AutoStart
    {
        // Miroir : installer\AudioToggle.iss (RunKey, RunValue, et le chemin entre guillemets)
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = AppInfo.Name;

        static string Command
        {
            get { return "\"" + Application.ExecutablePath + "\""; }
        }

        /// <summary>Le lancement automatique est-il réglé sur CET exe ? (faux en cas d'erreur)</summary>
        public static bool IsEnabled
        {
            get
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        string value = key == null ? null : key.GetValue(ValueName) as string;
                        return value != null && string.Equals(value, Command, StringComparison.OrdinalIgnoreCase);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Lecture du démarrage automatique", ex);
                    return false;
                }
            }
        }

        /// <summary>Active ou désactive le lancement automatique. Lève une exception en cas d'échec.</summary>
        public static void Set(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) key.SetValue(ValueName, Command);
                else key.DeleteValue(ValueName, false);
            }
        }
    }
}
