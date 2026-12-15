using System;
using System.Runtime.InteropServices;

namespace AudioToggle
{
    /// <summary>Fonctions de Windows appelées directement (P/Invoke), et leurs constantes.</summary>
    static class NativeMethods
    {
        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(ref PropVariant pv);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr handle);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string name);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        // DwmSetWindowAttribute : coins arrondis (Windows 11, ignoré sur Windows 10)
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;

        // Messages et styles de fenêtre
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_RESTORE = 0xF120;
        public const int SC_MAXIMIZE = 0xF030;
        public const int SC_MASK = 0xFFF0;   // les 4 bits de poids faible sont réservés à Windows
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
    }

    /// <summary>Aide pour les objets COM (interfaces Windows) créés par l'app.</summary>
    static class Com
    {
        /// <summary>Libère tout de suite un objet COM (sans attendre le ramasse-miettes). Accepte null.</summary>
        public static void Release(object o)
        {
            if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
        }
    }
}
