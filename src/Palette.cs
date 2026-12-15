using System;
using System.Drawing;
using Microsoft.Win32;

namespace AudioToggle
{
    /// <summary>Couleurs de l'app (icônes et popups), selon le thème clair ou sombre de Windows.</summary>
    static class Palette
    {
        public static readonly Color Accent = Color.FromArgb(0, 120, 212);              // bleu Windows
        public static readonly Color Inactive = Color.FromArgb(110, 110, 110);          // sortie « autre »
        public static readonly Color OverlayBackground = Color.FromArgb(32, 32, 32);    // pastille du bouton
        public static readonly Color Glyph = Color.White;                               // dessin sur fond coloré

        const int TrayDimAlpha = 120;   // icône estompée quand la sortie active n'est ni l'une ni l'autre

        /// <summary>Barre des tâches en thème clair ? (sombre par défaut si la valeur est illisible)</summary>
        public static bool IsLightTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object value = key == null ? null : key.GetValue("SystemUsesLightTheme");
                    return value is int && (int)value == 1;
                }
            }
            catch (Exception) { return false; }   // thème inconnu : on garde le sombre
        }

        public static Color Text(bool light)
        {
            return light ? Color.FromArgb(26, 26, 26) : Color.White;
        }

        public static Color DimText(bool light)
        {
            return light ? Color.FromArgb(96, 96, 96) : Color.FromArgb(200, 200, 200);
        }

        public static Color PopupBackground(bool light)
        {
            return light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(43, 43, 43);
        }

        /// <summary>Couleur de l'icône de la zone de notification.</summary>
        public static Color Tray(bool light, bool dim)
        {
            return Color.FromArgb(dim ? TrayDimAlpha : 255, Text(light));
        }
    }
}
