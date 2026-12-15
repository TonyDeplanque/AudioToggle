// AudioToggle : bascule en un clic entre deux sorties audio (haut-parleurs / casque)
// depuis une icône dans la zone de notification de la barre des tâches Windows.
//
// Clic gauche sur l'icône  : bascule haut-parleurs <-> casque
// Clic droit               : menu (choix direct, réglages, démarrage auto, quitter)
//
// Compilation : voir build.cmd (utilise le compilateur C# fourni avec Windows, rien à installer).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("AudioToggle")]
[assembly: System.Reflection.AssemblyDescription("Bascule en un clic entre haut-parleurs et casque")]
[assembly: System.Reflection.AssemblyProduct("AudioToggle")]
[assembly: System.Reflection.AssemblyVersion("1.0.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.1.0")]

namespace AudioToggle
{
    // =====================================================================
    //  API audio de Windows (Core Audio, COM)
    // =====================================================================

    enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey
    {
        public Guid fmtid;
        public int pid;
        public PropertyKey(Guid fmtid, int pid) { this.fmtid = fmtid; this.pid = pid; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant
    {
        public ushort vt;
        public ushort r1, r2, r3;
        public IntPtr p1;
        public IntPtr p2;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    // Interface (non documentée mais stable depuis Windows 7) utilisée par Windows
    // lui-même pour changer le périphérique audio par défaut.
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    class PolicyConfigClient { }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int useDefault, IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int useDefault, IntPtr defaultPeriod, IntPtr minimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int fxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int fxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
    }

    class AudioDevice
    {
        public string Id;
        public string Name;
        public bool Active;
        public bool Missing;

        public override string ToString()
        {
            if (Missing) return Name + "  (introuvable)";
            if (!Active) return Name + "  (débranché)";
            return Name;
        }
    }

    static class AudioApi
    {
        const int DEVICE_STATE_ACTIVE = 1;
        const int DEVICE_STATE_UNPLUGGED = 8;
        const ushort VT_LPWSTR = 31;
        static readonly Guid FriendlyNameFmt = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0");

        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant pv);

        static IMMDeviceEnumerator CreateEnumerator()
        {
            return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        }

        static void Release(object o)
        {
            if (o != null) Marshal.ReleaseComObject(o);
        }

        public static List<AudioDevice> GetOutputDevices()
        {
            var list = new List<AudioDevice>();
            IMMDeviceEnumerator en = CreateEnumerator();
            IMMDeviceCollection col = null;
            try
            {
                Marshal.ThrowExceptionForHR(en.EnumAudioEndpoints(EDataFlow.eRender, DEVICE_STATE_ACTIVE | DEVICE_STATE_UNPLUGGED, out col));
                int count;
                Marshal.ThrowExceptionForHR(col.GetCount(out count));
                for (int i = 0; i < count; i++)
                {
                    IMMDevice dev;
                    if (col.Item(i, out dev) != 0) continue;
                    try
                    {
                        string id;
                        int state;
                        if (dev.GetId(out id) != 0) continue;
                        dev.GetState(out state);
                        list.Add(new AudioDevice { Id = id, Name = ReadName(dev) ?? id, Active = state == DEVICE_STATE_ACTIVE });
                    }
                    finally { Release(dev); }
                }
            }
            finally
            {
                Release(col);
                Release(en);
            }
            list.Sort(delegate(AudioDevice a, AudioDevice b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        static string ReadName(IMMDevice dev)
        {
            IPropertyStore store;
            if (dev.OpenPropertyStore(0 /* STGM_READ */, out store) != 0) return null;
            try
            {
                var key = new PropertyKey(FriendlyNameFmt, 14);
                PropVariant pv;
                if (store.GetValue(ref key, out pv) != 0) return null;
                try { return pv.vt == VT_LPWSTR ? Marshal.PtrToStringUni(pv.p1) : null; }
                finally { PropVariantClear(ref pv); }
            }
            finally { Release(store); }
        }

        /// <summary>Id du périphérique de sortie par défaut, ou null s'il n'y en a aucun.</summary>
        public static string GetDefaultOutputId(ERole role)
        {
            IMMDeviceEnumerator en = CreateEnumerator();
            try
            {
                IMMDevice dev;
                if (en.GetDefaultAudioEndpoint(EDataFlow.eRender, role, out dev) != 0) return null;
                try
                {
                    string id;
                    return dev.GetId(out id) == 0 ? id : null;
                }
                finally { Release(dev); }
            }
            finally { Release(en); }
        }

        static IMMDevice OpenDevice(IMMDeviceEnumerator en, string id)
        {
            IMMDevice dev;
            if (string.IsNullOrEmpty(id) || en.GetDevice(id, out dev) != 0) return null;
            return dev;
        }

        public static string GetDeviceName(string id)
        {
            IMMDeviceEnumerator en = CreateEnumerator();
            try
            {
                IMMDevice dev = OpenDevice(en, id);
                if (dev == null) return null;
                try { return ReadName(dev); }
                finally { Release(dev); }
            }
            finally { Release(en); }
        }

        public static bool IsActive(string id)
        {
            IMMDeviceEnumerator en = CreateEnumerator();
            try
            {
                IMMDevice dev = OpenDevice(en, id);
                if (dev == null) return false;
                try
                {
                    int state;
                    return dev.GetState(out state) == 0 && state == DEVICE_STATE_ACTIVE;
                }
                finally { Release(dev); }
            }
            finally { Release(en); }
        }

        public static int SetDefaultForRole(string id, ERole role)
        {
            var pc = (IPolicyConfig)new PolicyConfigClient();
            try { return pc.SetDefaultEndpoint(id, role); }
            finally { Release(pc); }
        }

        public static void SetDefaultOutput(string id, bool includeCommunications)
        {
            Marshal.ThrowExceptionForHR(SetDefaultForRole(id, ERole.eConsole));
            Marshal.ThrowExceptionForHR(SetDefaultForRole(id, ERole.eMultimedia));
            if (includeCommunications)
                Marshal.ThrowExceptionForHR(SetDefaultForRole(id, ERole.eCommunications));
        }
    }

    // =====================================================================
    //  Réglages (fichier texte dans %APPDATA%\AudioToggle)
    // =====================================================================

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
        // Jeton GitHub chiffré avec le compte Windows (DPAPI) : illisible sur un autre PC ou un autre compte
        public string UpdateTokenProtected = "";

        static readonly byte[] TokenEntropy = Encoding.UTF8.GetBytes("AudioToggle.GitHubToken");

        public string UpdateToken
        {
            get
            {
                if (UpdateTokenProtected == "") return "";
                try
                {
                    byte[] data = ProtectedData.Unprotect(Convert.FromBase64String(UpdateTokenProtected), TokenEntropy, DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(data);
                }
                catch { return ""; }
            }
            set
            {
                string v = (value ?? "").Trim();
                UpdateTokenProtected = v == "" ? ""
                    : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(v), TokenEntropy, DataProtectionScope.CurrentUser));
            }
        }

        public static string FolderPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AudioToggle"); }
        }

        static string FilePath
        {
            get { return Path.Combine(FolderPath, "config.ini"); }
        }

        public bool IsComplete
        {
            get { return SpeakersId != "" && HeadsetId != ""; }
        }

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
                    string k = line.Substring(0, i).Trim();
                    string v = line.Substring(i + 1).Trim();
                    switch (k)
                    {
                        case "SpeakersId": c.SpeakersId = v; break;
                        case "SpeakersName": c.SpeakersName = v; break;
                        case "HeadsetId": c.HeadsetId = v; break;
                        case "HeadsetName": c.HeadsetName = v; break;
                        case "IncludeCommunications": c.IncludeCommunications = v != "0"; break;
                        case "ShowNotifications": c.ShowNotifications = v != "0"; break;
                        case "ShowTaskbarButton": c.ShowTaskbarButton = v != "0"; break;
                        case "AutoCheckUpdates": c.AutoCheckUpdates = v != "0"; break;
                        case "SkippedVersion": c.SkippedVersion = v; break;
                        case "UpdateToken": c.UpdateTokenProtected = v; break;
                    }
                }
            }
            catch { }
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(FolderPath);
            File.WriteAllLines(FilePath, new[]
            {
                "SpeakersId=" + SpeakersId,
                "SpeakersName=" + SpeakersName,
                "HeadsetId=" + HeadsetId,
                "HeadsetName=" + HeadsetName,
                "IncludeCommunications=" + (IncludeCommunications ? "1" : "0"),
                "ShowNotifications=" + (ShowNotifications ? "1" : "0"),
                "ShowTaskbarButton=" + (ShowTaskbarButton ? "1" : "0"),
                "AutoCheckUpdates=" + (AutoCheckUpdates ? "1" : "0"),
                "SkippedVersion=" + SkippedVersion,
                "UpdateToken=" + UpdateTokenProtected,
            }, Encoding.UTF8);
        }
    }

    static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "AudioToggle";

        static string Command
        {
            get { return "\"" + Application.ExecutablePath + "\""; }
        }

        public static bool IsEnabled
        {
            get
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        string v = k == null ? null : k.GetValue(ValueName) as string;
                        return v != null && string.Equals(v, Command, StringComparison.OrdinalIgnoreCase);
                    }
                }
                catch { return false; }
            }
        }

        public static void Set(bool enabled)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (enabled) k.SetValue(ValueName, Command);
                else k.DeleteValue(ValueName, false);
            }
        }
    }

    // =====================================================================
    //  Icônes (dessinées à partir de la police d'icônes de Windows)
    // =====================================================================

    static class IconFactory
    {
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);

        const string GlyphSpeaker = "";   // « Volume »
        const string GlyphHeadset = "";   // « Headphone »
        static readonly Color Accent = Color.FromArgb(0, 120, 212);

        static FontFamily glyphFont;
        static bool glyphFontChecked;

        static FontFamily GlyphFont
        {
            get
            {
                if (!glyphFontChecked)
                {
                    glyphFontChecked = true;
                    foreach (string name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                    {
                        try { glyphFont = new FontFamily(name); break; }
                        catch (ArgumentException) { }
                    }
                }
                return glyphFont;
            }
        }

        public static bool IsTaskbarLight()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        public static Color TrayColor(bool lightTaskbar, bool dim)
        {
            int a = dim ? 120 : 255;
            return lightTaskbar ? Color.FromArgb(a, 26, 26, 26) : Color.FromArgb(a, 255, 255, 255);
        }

        const string GlyphSwap = "";      // « Switch » (deux flèches)

        static void FillGlyph(Graphics g, bool headset, RectangleF box, Color color)
        {
            FillGlyph(g, headset ? GlyphHeadset : GlyphSpeaker, headset ? "C" : "H", box, color);
        }

        static void FillGlyph(Graphics g, string glyph, string fallback, RectangleF box, Color color)
        {
            using (var path = new GraphicsPath())
            {
                FontFamily fam = GlyphFont;
                if (fam != null)
                    path.AddString(glyph, fam, (int)FontStyle.Regular, 100f, PointF.Empty, StringFormat.GenericTypographic);
                else
                    path.AddString(fallback, FontFamily.GenericSansSerif, (int)FontStyle.Bold, 100f, PointF.Empty, StringFormat.GenericTypographic);

                RectangleF b = path.GetBounds();
                if (b.Width <= 0 || b.Height <= 0) return;
                float s = Math.Min(box.Width / b.Width, box.Height / b.Height);
                using (var m = new Matrix())
                {
                    m.Translate(box.X + box.Width / 2f, box.Y + box.Height / 2f);
                    m.Scale(s, s);
                    m.Translate(-(b.X + b.Width / 2f), -(b.Y + b.Height / 2f));
                    path.Transform(m);
                }
                using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
            }
        }

        static Graphics Prepare(Bitmap bmp)
        {
            Graphics g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            return g;
        }

        public static Bitmap RenderTray(bool headset, int size, Color color)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Prepare(bmp))
            {
                float pad = size / 16f;
                FillGlyph(g, headset, new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad), color);
            }
            return bmp;
        }

        /// <summary>Icône du programme : carré bleu avec deux flèches (neutre, l'état est donné par le badge).</summary>
        public static Bitmap RenderBadge(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Prepare(bmp))
            {
                using (GraphicsPath p = RoundedRect(new RectangleF(0.5f, 0.5f, size - 1f, size - 1f), size * 0.22f))
                using (var brush = new SolidBrush(Accent))
                    g.FillPath(brush, p);
                float pad = size * 0.2f;
                FillGlyph(g, GlyphSwap, "AT", new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad), Color.White);
            }
            return bmp;
        }

        /// <summary>Petit badge rond (coin du bouton de la barre des tâches) indiquant la sortie active.</summary>
        public static Icon MakeOverlayIcon(bool headset, bool dim)
        {
            int size = SystemInformation.SmallIconSize.Width;
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Prepare(bmp))
                {
                    using (var brush = new SolidBrush(dim ? Color.FromArgb(110, 110, 110) : Color.FromArgb(32, 32, 32)))
                        g.FillEllipse(brush, 0.5f, 0.5f, size - 1f, size - 1f);
                    using (var pen = new Pen(Color.White, Math.Max(1f, size / 16f)))
                        g.DrawEllipse(pen, 0.5f, 0.5f, size - 1f, size - 1f);
                    float pad = size * 0.24f;
                    FillGlyph(g, headset, new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad), Color.White);
                }
                return ToIcon(bmp);
            }
        }

        public static Bitmap RenderBadge(int size, bool headset, bool dim)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Prepare(bmp))
            {
                using (GraphicsPath p = RoundedRect(new RectangleF(0.5f, 0.5f, size - 1f, size - 1f), size * 0.22f))
                using (var brush = new SolidBrush(dim ? Color.FromArgb(110, 110, 110) : Accent))
                    g.FillPath(brush, p);
                float pad = size * 0.2f;
                FillGlyph(g, headset, new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad), Color.White);
            }
            return bmp;
        }

        /// <summary>Icône multi-tailles (16 à 64 px) pour le bouton de la barre des tâches.</summary>
        public static Icon MakeBadgeIcon(bool headset, bool dim)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64 };
            var frames = new List<byte[]>();
            foreach (int s in sizes)
                using (Bitmap bmp = RenderBadge(s, headset, dim))
                    frames.Add(ToDib(bmp));

            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((ushort)0);
            w.Write((ushort)1);
            w.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)sizes[i]);
                w.Write((byte)sizes[i]);
                w.Write((byte)0);
                w.Write((byte)0);
                w.Write((ushort)1);
                w.Write((ushort)32);
                w.Write((uint)frames[i].Length);
                w.Write((uint)offset);
                offset += frames[i].Length;
            }
            foreach (byte[] f in frames) w.Write(f);
            w.Flush();
            ms.Position = 0;
            return new Icon(ms);
        }

        // Image d'icône au format DIB 32 bits (BITMAPINFOHEADER + pixels de bas en haut + masque)
        static byte[] ToDib(Bitmap bmp)
        {
            int s = bmp.Width;
            int maskRow = ((s + 31) / 32) * 4;
            var pixels = new byte[s * s * 4];
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, s, s), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < s; y++)
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), pixels, (s - 1 - y) * s * 4, s * 4);
            }
            finally { bmp.UnlockBits(data); }

            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(40); w.Write(s); w.Write(s * 2);
            w.Write((ushort)1); w.Write((ushort)32);
            w.Write(0); w.Write(pixels.Length + maskRow * s);
            w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            w.Write(pixels);
            w.Write(new byte[maskRow * s]);
            w.Flush();
            return ms.ToArray();
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static Icon ToIcon(Bitmap bmp)
        {
            IntPtr h = bmp.GetHicon();
            try
            {
                using (Icon tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone();
            }
            finally { DestroyIcon(h); }
        }

        public static Icon MakeTrayIcon(bool headset, bool dim)
        {
            int size = SystemInformation.SmallIconSize.Width;
            using (Bitmap bmp = RenderTray(headset, size, TrayColor(IsTaskbarLight(), dim))) return ToIcon(bmp);
        }

        public static Icon MakeAppIcon(int size)
        {
            using (Bitmap bmp = RenderBadge(size)) return ToIcon(bmp);
        }
    }

    // =====================================================================
    //  Bouton au centre de la barre des tâches
    //  (fenêtre toujours réduite : cliquer sur son bouton bascule au lieu de l'ouvrir)
    // =====================================================================

    [ComImport, Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    class TaskbarListCom { }

    // ITaskbarList4 (contient toutes les méthodes d'ITaskbarList3, que certaines versions de Windows 11 ne répondent plus)
    [ComImport, Guid("C43DC798-95D1-4BEA-9030-BB99E2983A1A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList3
    {
        [PreserveSig] int HrInit();
        [PreserveSig] int AddTab(IntPtr hwnd);
        [PreserveSig] int DeleteTab(IntPtr hwnd);
        [PreserveSig] int ActivateTab(IntPtr hwnd);
        [PreserveSig] int SetActiveAlt(IntPtr hwnd);
        [PreserveSig] int MarkFullscreenWindow(IntPtr hwnd, int fullscreen);
        [PreserveSig] int SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
        [PreserveSig] int SetProgressState(IntPtr hwnd, int flags);
        [PreserveSig] int RegisterTab(IntPtr hwndTab, IntPtr hwndMdi);
        [PreserveSig] int UnregisterTab(IntPtr hwndTab);
        [PreserveSig] int SetTabOrder(IntPtr hwndTab, IntPtr hwndInsertBefore);
        [PreserveSig] int SetTabActive(IntPtr hwndTab, IntPtr hwndMdi, int reserved);
        [PreserveSig] int ThumbBarAddButtons(IntPtr hwnd, uint count, IntPtr buttons);
        [PreserveSig] int ThumbBarUpdateButtons(IntPtr hwnd, uint count, IntPtr buttons);
        [PreserveSig] int ThumbBarSetImageList(IntPtr hwnd, IntPtr imageList);
        [PreserveSig] int SetOverlayIcon(IntPtr hwnd, IntPtr icon, [MarshalAs(UnmanagedType.LPWStr)] string description);
        [PreserveSig] int SetThumbnailTooltip(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string tip);
        [PreserveSig] int SetThumbnailClip(IntPtr hwnd, IntPtr clip);
        [PreserveSig] int SetTabProperties(IntPtr hwndTab, int flags);
    }

    class TaskbarButton : Form
    {
        const int WM_SYSCOMMAND = 0x0112;
        const int SC_RESTORE = 0xF120;
        const int SC_MAXIMIZE = 0xF030;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int RegisterWindowMessage(string name);
        static readonly int WM_TaskbarButtonCreated = RegisterWindowMessage("TaskbarButtonCreated");

        public event EventHandler ToggleRequested;
        public event EventHandler CloseRequested;
        bool ready;
        bool allowClose;
        ITaskbarList3 taskbar;
        Icon overlay;
        string overlayText;

        public TaskbarButton()
        {
            try
            {
                taskbar = (ITaskbarList3)new TaskbarListCom();
                taskbar.HrInit();
            }
            catch (Exception ex) { taskbar = null; InitError = ex.GetType().Name + ": " + ex.Message; }

            Text = "AudioToggle";
            ShowInTaskbar = true;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(200, 80);
            WindowState = FormWindowState.Minimized;
        }

        public void SetState(Icon icon, Icon overlayIcon, string overlayDescription, string text)
        {
            if (Icon != icon) Icon = icon;
            if (Text != text) Text = text;
            if (overlay != overlayIcon)
            {
                overlay = overlayIcon;
                overlayText = overlayDescription;
                ApplyOverlay();
            }
        }

        // Badge dans le coin du bouton (comme le compteur de Discord) : visible même quand
        // Windows affiche l'icône du programme au lieu de celle de la fenêtre.
        public string LastOverlayResult = "jamais appelé";
        public string InitError = "";

        void ApplyOverlay()
        {
            if (taskbar == null) { LastOverlayResult = "ITaskbarList3 indisponible"; return; }
            if (!IsHandleCreated || overlay == null) return;
            try { LastOverlayResult = string.Format("hr=0x{0:X8}", taskbar.SetOverlayIcon(Handle, overlay.Handle, overlayText)); }
            catch (Exception ex) { LastOverlayResult = ex.Message; }
        }

        public void ForceClose()
        {
            allowClose = true;
            Close();
        }

        void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ready = true;
            ApplyOverlay();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_TaskbarButtonCreated)
            {
                // Le bouton vient d'être (re)créé, ex. au redémarrage de l'Explorateur
                base.WndProc(ref m);
                ApplyOverlay();
                return;
            }
            if (m.Msg == WM_SYSCOMMAND)
            {
                int cmd = (int)(m.WParam.ToInt64() & 0xFFF0);
                if (cmd == SC_RESTORE || cmd == SC_MAXIMIZE)
                {
                    // Clic sur le bouton de la barre des tâches : on bascule, la fenêtre reste réduite
                    if (ready) Raise(ToggleRequested);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            // Si Windows a quand même restauré la fenêtre, on la réduit à nouveau
            if (ready && IsHandleCreated && WindowState != FormWindowState.Minimized)
            {
                BeginInvoke((MethodInvoker)delegate { WindowState = FormWindowState.Minimized; });
                Raise(ToggleRequested);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // « Fermer la fenêtre » depuis la barre des tâches = quitter AudioToggle
            if (!allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                BeginInvoke((MethodInvoker)delegate { Raise(CloseRequested); });
            }
            base.OnFormClosing(e);
        }
    }

    // =====================================================================
    //  Icône dans la zone de notification
    // =====================================================================

    class TrayApp : ApplicationContext
    {
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly ToolStripMenuItem miSpeakers;
        readonly ToolStripMenuItem miHeadset;
        readonly ToolStripMenuItem miAutoStart;
        readonly ToolStripMenuItem miNotify;
        readonly ToolStripMenuItem miTaskbar;
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer();

        Config cfg;
        Icon icoSpeakers, icoHeadset, icoOther;
        Icon badgeSpeakers, badgeHeadset, badgeOther;
        Icon overlaySpeakers, overlayHeadset, overlayOther;
        TaskbarButton taskbarBtn;
        string lastState;
        DateTime lastToggle = DateTime.MinValue;
        SettingsForm openSettings;
        volatile bool iconsDirty;
        bool cleanedUp;

        public TrayApp()
        {
            cfg = Config.Load();
            BuildIcons();

            miSpeakers = new ToolStripMenuItem("Haut-parleurs", null, delegate { SwitchTo(false); });
            miHeadset = new ToolStripMenuItem("Casque", null, delegate { SwitchTo(true); });
            miAutoStart = new ToolStripMenuItem("Lancer au démarrage de Windows", null, delegate { ToggleAutoStart(); });
            miNotify = new ToolStripMenuItem("Notification à chaque bascule", null, delegate { ToggleNotifications(); });
            miTaskbar = new ToolStripMenuItem("Bouton dans la barre des tâches", null, delegate { ToggleTaskbarButton(); });

            menu.Items.Add(miSpeakers);
            menu.Items.Add(miHeadset);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Choisir les périphériques…", null, delegate { ShowSettings(); }));
            menu.Items.Add(new ToolStripMenuItem("Paramètres son de Windows", null, delegate { OpenWindowsSoundSettings(); }));
            menu.Items.Add(miNotify);
            menu.Items.Add(miTaskbar);
            menu.Items.Add(miAutoStart);
            menu.Items.Add(new ToolStripSeparator());

            var miUpdates = new ToolStripMenuItem("Mises à jour");
            miUpdates.DropDownItems.Add(new ToolStripMenuItem("Version installée : " + Updater.Display(Updater.CurrentVersion)) { Enabled = false });
            miUpdates.DropDownItems.Add(new ToolStripMenuItem("Rechercher une mise à jour", null, delegate { CheckForUpdates(true); }));
            miAutoUpdate = new ToolStripMenuItem("Vérifier automatiquement", null, delegate { ToggleAutoUpdate(); });
            miUpdates.DropDownItems.Add(miAutoUpdate);
            miUpdates.DropDownItems.Add(new ToolStripMenuItem("Jeton GitHub…", null, delegate { ShowTokenForm(); }));
            menu.Items.Add(miUpdates);
            menu.Items.Add(new ToolStripMenuItem("Quitter", null, delegate { ExitThread(); }));
            menu.Opening += delegate { UpdateMenu(); };

            tray.ContextMenuStrip = menu;
            tray.MouseClick += OnTrayClick;
            UpdateState(true);
            tray.Visible = true;
            if (cfg.ShowTaskbarButton) CreateTaskbarButton();

            // Suit aussi les changements faits ailleurs (paramètres Windows, branchement…)
            poll.Interval = 1500;
            poll.Tick += delegate
            {
                if (iconsDirty)
                {
                    iconsDirty = false;
                    BuildIcons();
                    UpdateState(true);
                }
                else UpdateState(false);
            };
            poll.Start();

            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            // Relancer l'exe pendant qu'il tourne (icône épinglée, menu clic droit du bouton…)
            // envoie une commande à cette instance : « toggle » par défaut, ou --casque, --quit, etc.
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            foreach (string command in Commands)
            {
                string cmd = command;
                var ev = new EventWaitHandle(false, EventResetMode.AutoReset, EventName(cmd));
                commandEvents.Add(ev);
                commandWaits.Add(ThreadPool.RegisterWaitForSingleObject(ev, delegate
                {
                    ui.Post(delegate { if (!cleanedUp) RunCommand(cmd); }, null);
                }, null, Timeout.Infinite, false));
            }

            UpdateJumpList();

            // Mises à jour : une première vérification peu après le démarrage (le réseau
            // n'est pas toujours prêt à l'ouverture de session), puis une fois par jour.
            updateTimer.Interval = 30 * 1000;
            updateTimer.Tick += delegate
            {
                updateTimer.Interval = 30 * 60 * 1000;
                if (cfg.AutoCheckUpdates && DateTime.Now - lastAutoCheck >= TimeSpan.FromHours(24))
                    CheckForUpdates(false);
            };
            updateTimer.Start();
        }

        public static readonly string[] Commands = { "toggle", "speakers", "headset", "settings", "sound", "notify", "taskbar", "autostart", "update", "quit" };

        // ---- Mises à jour ----

        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        readonly ToolStripMenuItem miAutoUpdate;
        SynchronizationContext ui;
        DateTime lastAutoCheck = DateTime.MinValue;
        bool checking, installing, tokenWarned;
        UpdatePromptForm openPrompt;
        TokenForm openTokenForm;

        void CheckForUpdates(bool manual)
        {
            if (checking || installing || openPrompt != null) return;
            string token = cfg.UpdateToken;
            if (token == "")
            {
                if (manual) ShowTokenForm();
                return;
            }
            if (!manual) lastAutoCheck = DateTime.Now;
            checking = true;
            if (manual) SwitchPopup.ShowMessage("AudioToggle", "Recherche d'une mise à jour…", null, 2500);

            ThreadPool.QueueUserWorkItem(delegate
            {
                ReleaseInfo r = null;
                Exception error = null;
                try { r = Updater.GetLatest(token); }
                catch (Exception ex) { error = ex; }
                ui.Post(delegate
                {
                    checking = false;
                    if (!cleanedUp) OnUpdateChecked(manual, r, error);
                }, null);
            });
        }

        void OnUpdateChecked(bool manual, ReleaseInfo r, Exception error)
        {
            Version current = Updater.CurrentVersion;
            if (error != null)
            {
                Updater.Log("Vérification " + (manual ? "manuelle" : "auto") + " : erreur — " + error.Message);
                var ue = error as UpdateException;
                bool tokenProblem = ue != null && ue.TokenProblem;
                // En automatique, on ne dérange que pour un problème de jeton, et une seule fois
                if (manual || (tokenProblem && !tokenWarned))
                {
                    if (tokenProblem) tokenWarned = true;
                    Notify("Vérification des mises à jour impossible. " + error.Message
                        + (tokenProblem ? " Clic droit sur l'icône > Mises à jour > Jeton GitHub…" : ""), ToolTipIcon.Warning);
                }
                return;
            }

            Updater.Log("Vérification " + (manual ? "manuelle" : "auto") + " : installée " + Updater.Display(current)
                + ", publiée " + (r == null ? "(aucune)" : Updater.Display(r.Version)));

            if (r == null || r.Version <= current)
            {
                if (manual) Notify("AudioToggle est à jour (version " + Updater.Display(current) + ").", ToolTipIcon.Info);
                return;
            }
            if (!manual && cfg.SkippedVersion == Updater.Display(r.Version)) return;

            UpdatePromptForm.Choice choice;
            try
            {
                using (openPrompt = new UpdatePromptForm(r))
                {
                    openPrompt.ShowDialog();
                    choice = openPrompt.Result;
                }
            }
            finally { openPrompt = null; }

            if (choice == UpdatePromptForm.Choice.Skip)
            {
                cfg.SkippedVersion = Updater.Display(r.Version);
                try { cfg.Save(); } catch { }
            }
            else if (choice == UpdatePromptForm.Choice.Install)
            {
                InstallUpdate(r);
            }
        }

        void InstallUpdate(ReleaseInfo r)
        {
            if (installing) return;
            installing = true;
            string token = cfg.UpdateToken;
            SwitchPopup.ShowMessage("Mise à jour", "Téléchargement de la version " + Updater.Display(r.Version) + "…", null, 120000);

            ThreadPool.QueueUserWorkItem(delegate
            {
                string path = null;
                Exception error = null;
                try { path = Updater.Download(r, token); }
                catch (Exception ex) { error = ex; }
                ui.Post(delegate
                {
                    if (cleanedUp) return;
                    if (error == null)
                    {
                        try
                        {
                            // L'installateur ferme AudioToggle, le met à jour puis le relance.
                            Process.Start(path, "/SILENT /SUPPRESSMSGBOXES /NOCANCEL /NORESTART");
                            Updater.Log("Installateur lancé : " + path);
                            ExitThread();
                            return;
                        }
                        catch (Exception ex) { error = ex; }
                    }
                    installing = false;
                    Updater.Log("Mise à jour : erreur — " + error.Message);
                    Notify("La mise à jour n'a pas pu être installée : " + error.Message, ToolTipIcon.Error);
                }, null);
            });
        }

        void ShowTokenForm()
        {
            if (openTokenForm != null)
            {
                openTokenForm.Activate();
                return;
            }
            try
            {
                using (openTokenForm = new TokenForm(cfg))
                {
                    openTokenForm.ShowDialog();
                }
            }
            finally { openTokenForm = null; }
            tokenWarned = false;
        }

        void ToggleAutoUpdate()
        {
            cfg.AutoCheckUpdates = !cfg.AutoCheckUpdates;
            try { cfg.Save(); } catch { }
        }
        readonly List<EventWaitHandle> commandEvents = new List<EventWaitHandle>();
        readonly List<RegisteredWaitHandle> commandWaits = new List<RegisteredWaitHandle>();

        public static string EventName(string command)
        {
            return @"Local\AudioToggle.Cmd." + command;
        }

        public void RunCommand(string command)
        {
            switch (command)
            {
                case "toggle": Toggle(); break;
                case "speakers": SwitchTo(false); break;
                case "headset": SwitchTo(true); break;
                case "settings": ShowSettings(); break;
                case "sound": OpenWindowsSoundSettings(); break;
                case "notify": ToggleNotifications(); break;
                case "taskbar": ToggleTaskbarButton(); break;
                case "autostart": ToggleAutoStart(); break;
                case "update": CheckForUpdates(true); break;
                case "quit": ExitThread(); break;
            }
        }

        void UpdateJumpList()
        {
            try { JumpList.Update(cfg, AutoStart.IsEnabled); } catch { }
        }

        public void ShowSettingsIfNeeded()
        {
            if (!cfg.IsComplete) ShowSettings();
        }

        void BuildIcons()
        {
            Icon a = icoSpeakers, b = icoHeadset, c = icoOther;
            icoSpeakers = IconFactory.MakeTrayIcon(false, false);
            icoHeadset = IconFactory.MakeTrayIcon(true, false);
            icoOther = IconFactory.MakeTrayIcon(false, true);
            if (badgeSpeakers == null)
            {
                badgeSpeakers = IconFactory.MakeBadgeIcon(false, false);
                badgeHeadset = IconFactory.MakeBadgeIcon(true, false);
                badgeOther = IconFactory.MakeBadgeIcon(false, true);
                overlaySpeakers = IconFactory.MakeOverlayIcon(false, false);
                overlayHeadset = IconFactory.MakeOverlayIcon(true, false);
                overlayOther = IconFactory.MakeOverlayIcon(false, true);
            }
            if (a != null) a.Dispose();
            if (b != null) b.Dispose();
            if (c != null) c.Dispose();
        }

        void CreateTaskbarButton()
        {
            if (taskbarBtn != null) return;
            taskbarBtn = new TaskbarButton();
            taskbarBtn.ToggleRequested += delegate { RequestToggle(); };
            taskbarBtn.CloseRequested += delegate { ExitThread(); };
            taskbarBtn.Show();
            UpdateState(true);
        }

        void DestroyTaskbarButton()
        {
            if (taskbarBtn == null) return;
            taskbarBtn.ForceClose();
            taskbarBtn.Dispose();
            taskbarBtn = null;
        }

        void ToggleTaskbarButton()
        {
            cfg.ShowTaskbarButton = !cfg.ShowTaskbarButton;
            try { cfg.Save(); } catch { }
            if (cfg.ShowTaskbarButton) CreateTaskbarButton();
            else DestroyTaskbarButton();
            UpdateJumpList();
        }

        void RequestToggle()
        {
            // Un double-clic par réflexe ne doit pas basculer deux fois
            if ((DateTime.Now - lastToggle).TotalMilliseconds < SystemInformation.DoubleClickTime) return;
            lastToggle = DateTime.Now;
            Toggle();
        }

        void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            // Passage thème clair/sombre : on redessine les icônes (fait par le minuteur, sur le bon thread)
            iconsDirty = true;
        }

        void OnTrayClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            RequestToggle();
        }

        static bool SameId(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        static string CurrentId()
        {
            try { return AudioApi.GetDefaultOutputId(ERole.eConsole); }
            catch { return null; }
        }

        void Toggle()
        {
            if (!cfg.IsComplete) { ShowSettings(); return; }
            // Haut-parleurs -> casque ; casque (ou autre sortie) -> haut-parleurs
            SwitchTo(SameId(CurrentId(), cfg.SpeakersId));
        }

        void SwitchTo(bool headset)
        {
            if (!cfg.IsComplete) { ShowSettings(); return; }
            string id = headset ? cfg.HeadsetId : cfg.SpeakersId;
            string name = headset ? cfg.HeadsetName : cfg.SpeakersName;

            if (!AudioApi.IsActive(id))
            {
                SwitchPopup.ShowMessage(headset ? "Casque non connecté" : "Haut-parleurs non connectés",
                    string.Format("« {0} » n'est pas branché ou est désactivé.", name), headset, 3000);
                return;
            }
            try
            {
                AudioApi.SetDefaultOutput(id, cfg.IncludeCommunications);
                if (cfg.ShowNotifications)
                    SwitchPopup.ShowMessage(headset ? "Casque" : "Haut-parleurs", name, headset, 1800);
            }
            catch (Exception ex)
            {
                Notify("Impossible de changer la sortie audio : " + ex.Message, ToolTipIcon.Error);
            }
            UpdateState(true);
        }

        void UpdateState(bool force)
        {
            string cur = CurrentId();
            string state = cur == null ? "none"
                : SameId(cur, cfg.HeadsetId) ? "headset"
                : SameId(cur, cfg.SpeakersId) ? "speakers"
                : "other|" + cur;
            if (!force && state == lastState) return;
            lastState = state;

            string name, label;
            Icon badge, overlay;
            if (state == "headset") { tray.Icon = icoHeadset; badge = badgeHeadset; overlay = overlayHeadset; name = cfg.HeadsetName; label = "Casque"; }
            else if (state == "speakers") { tray.Icon = icoSpeakers; badge = badgeSpeakers; overlay = overlaySpeakers; name = cfg.SpeakersName; label = "Haut-parleurs"; }
            else
            {
                tray.Icon = icoOther;
                badge = badgeOther;
                overlay = overlayOther;
                name = cur == null ? "aucune" : (SafeName(cur) ?? "inconnue");
                label = "Sortie";
            }
            if (taskbarBtn != null)
                taskbarBtn.SetState(badge, overlay, label, label + " : " + name + "  (clic pour basculer)");

            // Info-bulle limitée à 63 caractères par Windows
            string hint = cfg.IsComplete ? "Clic : basculer" : "Clic : configurer";
            tray.Text = Truncate("Sortie : " + name, 63 - hint.Length - 1) + "\n" + hint;
        }

        static string SafeName(string id)
        {
            try { return AudioApi.GetDeviceName(id); }
            catch { return null; }
        }

        static string Truncate(string s, int max)
        {
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }

        static string MenuText(string s)
        {
            return s.Replace("&", "&&");
        }

        void UpdateMenu()
        {
            UpdateState(true);
            miSpeakers.Text = "Haut-parleurs : " + MenuText(cfg.SpeakersName == "" ? "(non choisi)" : cfg.SpeakersName);
            miHeadset.Text = "Casque : " + MenuText(cfg.HeadsetName == "" ? "(non choisi)" : cfg.HeadsetName);
            miSpeakers.Checked = lastState == "speakers";
            miHeadset.Checked = lastState == "headset";
            miSpeakers.Enabled = cfg.IsComplete;
            miHeadset.Enabled = cfg.IsComplete;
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
            try
            {
                using (openSettings = new SettingsForm(cfg))
                {
                    openSettings.ShowDialog();
                }
            }
            finally { openSettings = null; }
            UpdateState(true);
            UpdateJumpList();
        }

        void ToggleAutoStart()
        {
            try { AutoStart.Set(!AutoStart.IsEnabled); }
            catch (Exception ex) { Notify("Impossible de modifier le démarrage automatique : " + ex.Message, ToolTipIcon.Error); }
            UpdateJumpList();
        }

        static void OpenWindowsSoundSettings()
        {
            try { Process.Start("ms-settings:sound"); }
            catch
            {
                try { Process.Start("control.exe", "mmsys.cpl"); } catch { }
            }
        }

        void Notify(string text, ToolTipIcon icon)
        {
            // Les notifications Windows peuvent être désactivées : on utilise notre propre popup
            SwitchPopup.ShowMessage("AudioToggle", text, null, 4000);
        }

        void ToggleNotifications()
        {
            cfg.ShowNotifications = !cfg.ShowNotifications;
            try { cfg.Save(); } catch { }
            UpdateJumpList();
        }

        void Cleanup()
        {
            if (cleanedUp) return;
            cleanedUp = true;
            poll.Stop();
            poll.Dispose();
            updateTimer.Stop();
            updateTimer.Dispose();
            foreach (RegisteredWaitHandle w in commandWaits) w.Unregister(null);
            foreach (EventWaitHandle ev in commandEvents) ev.Dispose();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            DestroyTaskbarButton();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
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

    // =====================================================================
    //  Fenêtre de choix des périphériques
    // =====================================================================

    class SettingsForm : Form
    {
        readonly Config cfg;
        readonly ComboBox cbSpeakers = new ComboBox();
        readonly ComboBox cbHeadset = new ComboBox();
        readonly CheckBox chkComm = new CheckBox();
        readonly CheckBox chkAuto = new CheckBox();
        readonly CheckBox chkNotify = new CheckBox();

        static readonly string[] HeadsetWords =
        {
            "casque", "headset", "headphone", "écouteur", "ecouteur", "earphone", "earbud", "buds", "airpods",
        };

        public SettingsForm(Config cfg)
        {
            this.cfg = cfg;
            Text = "AudioToggle — choix des sorties audio";
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            TopMost = true;
            try { Icon = IconFactory.MakeAppIcon(32); } catch { }

            float scale;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            int width = (int)(400 * scale);
            int gap = (int)(10 * scale);

            List<AudioDevice> devices;
            try { devices = AudioApi.GetOutputDevices(); }
            catch (Exception ex)
            {
                devices = new List<AudioDevice>();
                MessageBox.Show("Impossible de lister les périphériques audio : " + ex.Message, "AudioToggle",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            AddIfMissing(devices, cfg.SpeakersId, cfg.SpeakersName);
            AddIfMissing(devices, cfg.HeadsetId, cfg.HeadsetName);

            var root = new TableLayoutPanel();
            root.ColumnCount = 1;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.AutoSize = true;
            root.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            root.Location = Point.Empty;
            root.Padding = new Padding((int)(16 * scale), (int)(14 * scale), (int)(16 * scale), (int)(12 * scale));

            root.Controls.Add(new Label
            {
                Text = "Choisis tes deux sorties audio. Ensuite, un clic sur l'icône dans la barre des tâches passe de l'une à l'autre.",
                AutoSize = true,
                MaximumSize = new Size(width, 0),
                Margin = new Padding(0, 0, 0, gap + gap / 2),
            });

            root.Controls.Add(MakeLabel("Sans casque (haut-parleurs, écran…) :"));
            SetupCombo(cbSpeakers, devices, width, gap);
            root.Controls.Add(cbSpeakers);

            root.Controls.Add(MakeLabel("Casque :"));
            SetupCombo(cbHeadset, devices, width, gap);
            root.Controls.Add(cbHeadset);

            chkComm.Text = "Basculer aussi la sortie « communications » (Discord, Teams…)";
            chkComm.AutoSize = true;
            chkComm.Checked = cfg.IncludeCommunications;
            chkComm.Margin = new Padding(0, gap / 2, 0, 2);
            root.Controls.Add(chkComm);

            chkNotify.Text = "Afficher une notification à chaque bascule";
            chkNotify.AutoSize = true;
            chkNotify.Checked = cfg.ShowNotifications;
            chkNotify.Margin = new Padding(0, 2, 0, 2);
            root.Controls.Add(chkNotify);

            chkAuto.Text = "Lancer AudioToggle au démarrage de Windows";
            chkAuto.AutoSize = true;
            chkAuto.Checked = AutoStart.IsEnabled;
            chkAuto.Margin = new Padding(0, 2, 0, 0);
            root.Controls.Add(chkAuto);

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, gap * 2, 0, 0),
            };
            var minButton = new Size((int)(90 * scale), 0);
            var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = minButton };
            var ok = new Button { Text = "Enregistrer", AutoSize = true, MinimumSize = minButton };
            ok.Click += OnSave;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            root.Controls.Add(buttons);

            Controls.Add(root);
            AcceptButton = ok;
            CancelButton = cancel;

            SelectInitial(devices);
        }

        static Label MakeLabel(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(0, 0, 0, 3) };
        }

        void SetupCombo(ComboBox cb, List<AudioDevice> devices, int width, int gap)
        {
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            cb.Width = width;
            cb.Margin = new Padding(0, 0, 0, gap);
            int dropWidth = width;
            foreach (AudioDevice d in devices)
            {
                cb.Items.Add(d);
                dropWidth = Math.Max(dropWidth, TextRenderer.MeasureText(d.ToString(), Font).Width + SystemInformation.VerticalScrollBarWidth + 8);
            }
            cb.DropDownWidth = dropWidth;
        }

        static void AddIfMissing(List<AudioDevice> devices, string id, string name)
        {
            if (id == "" || IndexOf(devices, id) >= 0) return;
            devices.Add(new AudioDevice { Id = id, Name = name == "" ? id : name, Active = false, Missing = true });
        }

        static int IndexOf(List<AudioDevice> devices, string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            return devices.FindIndex(delegate(AudioDevice d) { return string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase); });
        }

        static bool LooksLikeHeadset(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            foreach (string w in HeadsetWords)
                if (n.Contains(w)) return true;
            return false;
        }

        void SelectInitial(List<AudioDevice> devices)
        {
            int speakers = IndexOf(devices, cfg.SpeakersId);
            int headset = IndexOf(devices, cfg.HeadsetId);

            // Première utilisation : on devine ce qu'on peut
            if (headset < 0)
                headset = devices.FindIndex(delegate(AudioDevice d) { return d.Active && LooksLikeHeadset(d.Name); });

            if (speakers < 0)
            {
                string cur = null;
                try { cur = AudioApi.GetDefaultOutputId(ERole.eConsole); } catch { }
                speakers = IndexOf(devices, cur);
                if (speakers == headset) speakers = -1;
                for (int i = 0; speakers < 0 && i < devices.Count; i++)
                    if (i != headset && devices[i].Active && !LooksLikeHeadset(devices[i].Name)) speakers = i;
            }

            cbSpeakers.SelectedIndex = speakers;
            cbHeadset.SelectedIndex = headset == speakers ? -1 : headset;
        }

        void OnSave(object sender, EventArgs e)
        {
            var speakers = cbSpeakers.SelectedItem as AudioDevice;
            var headset = cbHeadset.SelectedItem as AudioDevice;
            if (speakers == null || headset == null)
            {
                MessageBox.Show(this, "Choisis un périphérique dans les deux listes.", "AudioToggle", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (speakers.Id == headset.Id)
            {
                MessageBox.Show(this, "Choisis deux périphériques différents.", "AudioToggle", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            cfg.SpeakersId = speakers.Id;
            cfg.SpeakersName = speakers.Name;
            cfg.HeadsetId = headset.Id;
            cfg.HeadsetName = headset.Name;
            cfg.IncludeCommunications = chkComm.Checked;
            cfg.ShowNotifications = chkNotify.Checked;
            try
            {
                cfg.Save();
                if (chkAuto.Checked != AutoStart.IsEnabled) AutoStart.Set(chkAuto.Checked);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Impossible d'enregistrer les réglages : " + ex.Message, "AudioToggle", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    // =====================================================================
    //  Menu du clic droit sur le bouton de la barre des tâches (« jump list »)
    //  Chaque entrée relance l'exe avec une commande, transmise à l'instance en cours.
    // =====================================================================

    [ComImport, Guid("77F10CF0-3DB5-4966-B520-B7C54FD35ED6")]
    class DestinationListCom { }

    [ComImport, Guid("2D3468C1-36A7-43B6-AC24-D3F02FD9607A")]
    class EnumerableObjectCollectionCom { }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLinkCom { }

    [ComImport, Guid("6332DEBF-87B5-4670-90C0-5E57B408A49E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICustomDestinationList
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);
        void BeginList(out uint minSlots, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object removed);
        void AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string category, [MarshalAs(UnmanagedType.Interface)] IObjectArray items);
        void AppendKnownCategory(int category);
        void AddUserTasks([MarshalAs(UnmanagedType.Interface)] IObjectArray tasks);
        void CommitList();
        void GetRemovedDestinations(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object removed);
        void DeleteList([MarshalAs(UnmanagedType.LPWStr)] string appId);
        void AbortList();
    }

    [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObjectArray
    {
        void GetCount(out uint count);
        void GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object obj);
    }

    [ComImport, Guid("5632B1A4-E38A-400A-928A-D4CD63230295"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObjectCollection
    {
        void GetCount(out uint count);
        void GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object obj);
        void AddObject([MarshalAs(UnmanagedType.Interface)] object obj);
        void AddFromArray([MarshalAs(UnmanagedType.Interface)] IObjectArray source);
        void RemoveObjectAt(uint index);
        void Clear();
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, int flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
        void Resolve(IntPtr hwnd, int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    static class JumpList
    {
        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PropVariant pv);

        static readonly Guid IID_IObjectArray = new Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9");
        static readonly PropertyKey PKEY_Title = new PropertyKey(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2);
        static readonly PropertyKey PKEY_Separator = new PropertyKey(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 6);

        public static void Update(Config cfg, bool autoStart)
        {
            string exe = Application.ExecutablePath;
            string iconDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioToggle");
            Directory.CreateDirectory(iconDir);
            string icoSpeakers = SaveIcon(iconDir, "speakers.ico", false);
            string icoHeadset = SaveIcon(iconDir, "headset.ico", true);
            string sndVol = Path.Combine(Environment.SystemDirectory, "SndVol.exe");

            var tasks = (IObjectCollection)new EnumerableObjectCollectionCom();
            tasks.AddObject(MakeTask(exe, "--speakers", "Haut-parleurs", cfg.SpeakersName, icoSpeakers));
            tasks.AddObject(MakeTask(exe, "--headset", "Casque", cfg.HeadsetName, icoHeadset));
            tasks.AddObject(MakeSeparator());
            tasks.AddObject(MakeTask(exe, "--settings", "Choisir les périphériques…", "", exe));
            tasks.AddObject(MakeTask(exe, "--sound", "Paramètres son de Windows", "", sndVol));
            tasks.AddObject(MakeTask(exe, "--notify",
                cfg.ShowNotifications ? "Désactiver la notification à chaque bascule" : "Activer la notification à chaque bascule", "", exe));
            tasks.AddObject(MakeTask(exe, "--autostart",
                autoStart ? "Ne plus lancer au démarrage de Windows" : "Lancer au démarrage de Windows", "", exe));
            tasks.AddObject(MakeSeparator());
            tasks.AddObject(MakeTask(exe, "--quit", "Quitter AudioToggle", "", exe));

            var list = (ICustomDestinationList)new DestinationListCom();
            try
            {
                uint slots;
                object removed;
                Guid iid = IID_IObjectArray;
                list.BeginList(out slots, ref iid, out removed);
                list.AddUserTasks((IObjectArray)tasks);
                list.CommitList();
                if (removed != null) Marshal.ReleaseComObject(removed);
            }
            finally
            {
                Marshal.ReleaseComObject(list);
                Marshal.ReleaseComObject(tasks);
            }
        }

        static string SaveIcon(string dir, string file, bool headset)
        {
            string path = Path.Combine(dir, file);
            try
            {
                using (Icon icon = IconFactory.MakeBadgeIcon(headset, false))
                using (FileStream fs = File.Create(path))
                    icon.Save(fs);
                return path;
            }
            catch { return Application.ExecutablePath; }
        }

        static object MakeTask(string exe, string args, string title, string description, string iconPath)
        {
            var link = (IShellLinkW)new ShellLinkCom();
            link.SetPath(exe);
            link.SetArguments(args);
            link.SetWorkingDirectory(Path.GetDirectoryName(exe));
            link.SetIconLocation(iconPath, 0);
            if (description != "") link.SetDescription(description);
            SetProperty(link, PKEY_Title, title);
            return link;
        }

        static object MakeSeparator()
        {
            var link = (IShellLinkW)new ShellLinkCom();
            var store = (IPropertyStore)link;
            var key = PKEY_Separator;
            var pv = new PropVariant { vt = 11 /* VT_BOOL */, p1 = new IntPtr(0xFFFF) };
            store.SetValue(ref key, ref pv);
            store.Commit();
            return link;
        }

        static void SetProperty(object link, PropertyKey key, string value)
        {
            var store = (IPropertyStore)link;
            var pv = new PropVariant { vt = 31 /* VT_LPWSTR */, p1 = Marshal.StringToCoTaskMemUni(value) };
            try
            {
                store.SetValue(ref key, ref pv);
                store.Commit();
            }
            finally { PropVariantClear(ref pv); }
        }
    }

    // =====================================================================
    //  Popup de bascule (indépendant des notifications Windows)
    // =====================================================================

    class SwitchPopup : Form
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        static SwitchPopup current;

        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Bitmap glyph;
        readonly string title;
        readonly string subtitle;
        readonly Font titleFont;
        readonly Font subFont;
        readonly Color fg;
        readonly Color fgDim;
        readonly int pad, gap;
        Rectangle titleRect, subRect;

        /// <summary>Affiche le popup (remplace celui déjà affiché). glyphHeadset : null = pas d'icône.</summary>
        public static void ShowMessage(string title, string subtitle, bool? glyphHeadset, int durationMs)
        {
            if (current != null && !current.IsDisposed) current.Close();
            current = new SwitchPopup(title, subtitle, glyphHeadset, durationMs);
            current.Show();
        }

        SwitchPopup(string title, string subtitle, bool? glyphHeadset, int durationMs)
        {
            this.title = title;
            this.subtitle = subtitle ?? "";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;

            bool light = IconFactory.IsTaskbarLight();
            BackColor = light ? Color.FromArgb(249, 249, 249) : Color.FromArgb(43, 43, 43);
            fg = light ? Color.FromArgb(26, 26, 26) : Color.White;
            fgDim = light ? Color.FromArgb(96, 96, 96) : Color.FromArgb(200, 200, 200);

            float scale;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            pad = (int)(16 * scale);
            gap = (int)(14 * scale);
            titleFont = new Font("Segoe UI Semibold", 11f);
            subFont = new Font("Segoe UI", 9f);

            int glyphSize = (int)(32 * scale);
            if (glyphHeadset.HasValue) glyph = IconFactory.RenderTray(glyphHeadset.Value, glyphSize, fg);

            int maxText = (int)(360 * scale);
            Size ts = TextRenderer.MeasureText(this.title, titleFont, new Size(maxText, 0), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            Size ss = this.subtitle == "" ? Size.Empty
                : TextRenderer.MeasureText(this.subtitle, subFont, new Size(maxText, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            int textW = Math.Min(maxText, Math.Max(ts.Width, ss.Width));
            int lineGap = ss.IsEmpty ? 0 : (int)(2 * scale);
            int textH = ts.Height + lineGap + ss.Height;
            int glyphW = glyph == null ? 0 : glyphSize + gap;

            int w = pad + glyphW + textW + pad;
            int h = pad + Math.Max(textH, glyph == null ? 0 : glyphSize) + pad;
            int textX = pad + glyphW;
            int textY = (h - textH) / 2;
            titleRect = new Rectangle(textX, textY, textW, ts.Height);
            subRect = new Rectangle(textX, textY + ts.Height + lineGap, textW, ss.Height);

            // En bas au centre de l'écran où se trouve la souris, au-dessus de la barre des tâches
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            Bounds = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Bottom - h - (int)(24 * scale), w, h);

            timer.Interval = durationMs;
            timer.Tick += delegate { Close(); };
            Click += delegate { Close(); };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080 /* WS_EX_TOOLWINDOW */ | 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000008 /* WS_EX_TOPMOST */;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Coins arrondis (Windows 11 ; ignoré sur Windows 10)
            int round = 2;
            try { DwmSetWindowAttribute(Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, 4); } catch { }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (glyph != null)
                e.Graphics.DrawImageUnscaled(glyph, pad, (Height - glyph.Height) / 2);
            TextRenderer.DrawText(e.Graphics, title, titleFont, titleRect, fg,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.Left);
            if (subtitle != "")
                TextRenderer.DrawText(e.Graphics, subtitle, subFont, subRect, fgDim,
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.Left);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            titleFont.Dispose();
            subFont.Dispose();
            if (glyph != null) glyph.Dispose();
            if (current == this) current = null;
            base.OnFormClosed(e);
        }

#if TESTTOOLS
        public static void RenderPreview(string path, string title, string subtitle, bool? headset)
        {
            using (var p = new SwitchPopup(title, subtitle, headset, 60000))
            {
                p.Location = new Point(-5000, -5000);
                p.Show();
                Application.DoEvents();
                using (var bmp = new Bitmap(p.Width, p.Height))
                {
                    p.DrawToBitmap(bmp, new Rectangle(0, 0, p.Width, p.Height));
                    bmp.Save(path, ImageFormat.Png);
                }
                p.Close();
            }
        }
#endif
    }

    // =====================================================================
    //  Mises à jour (releases GitHub du dépôt privé, lues avec un jeton)
    // =====================================================================

    class ReleaseInfo
    {
        public Version Version;
        public string Tag;
        public string Notes;
        public string PageUrl;
        public string AssetName;
        public string AssetUrl;
        public long AssetSize;
        public string Sha256;   // null si GitHub ne le fournit pas
    }

    class UpdateException : Exception
    {
        public readonly bool TokenProblem;
        public UpdateException(string message, bool tokenProblem) : base(message) { TokenProblem = tokenProblem; }
    }

    static class Updater
    {
        public const string Owner = "TonyDeplanque";
        public const string Repo = "AudioToggle";
        public const string TokenPageUrl = "https://github.com/settings/personal-access-tokens/new";
        const string ApiBase = "https://api.github.com/repos/" + Owner + "/" + Repo;
        const string AssetPrefix = "AudioToggle-Setup";

        public static string RepoUrl
        {
            get { return "https://github.com/" + Owner + "/" + Repo; }
        }

        public static Version CurrentVersion
        {
            get { return Normalize(typeof(Updater).Assembly.GetName().Version); }
        }

        public static string Display(Version v)
        {
            return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
        }

        static Version Normalize(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        /// <summary>« v1.2.3 » -> 1.2.3 ; null si le nom n'est pas un numéro de version.</summary>
        public static Version ParseTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string t = tag.Trim().TrimStart('v', 'V');
            Version v;
            if (t.IndexOf('.') < 0) t += ".0";
            return Version.TryParse(t, out v) ? Normalize(v) : null;
        }

        // ---- Journal (%APPDATA%\AudioToggle\update.log), sans jamais y écrire le jeton ----

        static readonly object logLock = new object();

        public static void Log(string message)
        {
            try
            {
                lock (logLock)
                {
                    string path = Path.Combine(Config.FolderPath, "update.log");
                    Directory.CreateDirectory(Config.FolderPath);
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > 200 * 1024) fi.Delete();
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }

        // ---- Requêtes HTTP ----

        static HttpWebRequest Create(string url, string token, string accept)
        {
            // TLS 1.2 obligatoire pour GitHub (pas activé par défaut pour une app .NET 4.0)
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "AudioToggle/" + Display(CurrentVersion);
            req.Accept = accept;
            req.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            if (!string.IsNullOrEmpty(token)) req.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            req.Timeout = 20000;
            req.ReadWriteTimeout = 60000;
            return req;
        }

        static int StatusOf(WebException ex)
        {
            var r = ex.Response as HttpWebResponse;
            return r == null ? 0 : (int)r.StatusCode;
        }

        static string GetJson(string url, string token)
        {
            HttpWebRequest req = Create(url, token, "application/vnd.github+json");
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static Exception Translate(WebException ex)
        {
            int status = StatusOf(ex);
            if (status == 401)
                return new UpdateException("GitHub refuse le jeton : il a sans doute expiré ou été mal copié.", true);
            if (status == 403)
                return new UpdateException("GitHub refuse l'accès : le jeton n'a pas le droit de lire le dépôt (permission « Contents » en lecture).", true);
            if (status == 404)
                return new UpdateException("Le jeton n'a pas accès au dépôt " + Owner + "/" + Repo + ".", true);
            if (status != 0)
                return new UpdateException("GitHub a répondu avec une erreur (" + status + ").", false);
            return new UpdateException("Impossible de joindre GitHub : " + ex.Message, false);
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v != null ? Convert.ToString(v) : null;
        }

        /// <summary>Dernière version publiée, ou null s'il n'y en a encore aucune. Lève UpdateException.</summary>
        public static ReleaseInfo GetLatest(string token)
        {
            string json;
            try { json = GetJson(ApiBase + "/releases/latest", token); }
            catch (WebException ex)
            {
                if (StatusOf(ex) != 404) throw Translate(ex);
                // 404 : soit aucune release, soit pas d'accès au dépôt. On distingue les deux.
                try { GetJson(ApiBase, token); }
                catch (WebException ex2) { throw Translate(ex2); }
                return null;
            }

            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new UpdateException("Réponse de GitHub illisible.", false);

            var r = new ReleaseInfo
            {
                Tag = Str(root, "tag_name"),
                Notes = Str(root, "body") ?? "",
                PageUrl = Str(root, "html_url") ?? RepoUrl + "/releases",
            };
            r.Version = ParseTag(r.Tag);
            if (r.Version == null) throw new UpdateException("La dernière release (« " + r.Tag + " ») n'a pas un numéro de version valide.", false);

            object assets;
            if (root.TryGetValue("assets", out assets) && assets is object[])
            {
                foreach (object o in (object[])assets)
                {
                    var a = o as Dictionary<string, object>;
                    string name = Str(a, "name");
                    if (name == null || !name.StartsWith(AssetPrefix, StringComparison.OrdinalIgnoreCase)
                        || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    r.AssetName = Path.GetFileName(name);
                    r.AssetUrl = Str(a, "url");
                    long size;
                    if (long.TryParse(Str(a, "size"), out size)) r.AssetSize = size;
                    string digest = Str(a, "digest");
                    if (digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                        r.Sha256 = digest.Substring(7).ToLowerInvariant();
                    break;
                }
            }
            return r;
        }

        /// <summary>Télécharge l'installateur dans %TEMP% et vérifie son empreinte. Renvoie son chemin.</summary>
        public static string Download(ReleaseInfo r, string token)
        {
            if (r.AssetUrl == null)
                throw new UpdateException("La version " + Display(r.Version) + " ne contient pas d'installateur.", false);

            string folder = Path.Combine(Path.GetTempPath(), "AudioToggle-Update");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, r.AssetName);

            try
            {
                // Le fichier d'un dépôt privé : l'API répond par une redirection vers une adresse
                // de téléchargement temporaire, qu'on suit sans renvoyer le jeton.
                HttpWebRequest req = Create(r.AssetUrl, token, "application/octet-stream");
                req.AllowAutoRedirect = false;
                var resp = (HttpWebResponse)req.GetResponse();
                int code = (int)resp.StatusCode;
                if (code >= 300 && code < 400)
                {
                    string location = resp.Headers["Location"];
                    resp.Close();
                    if (location == null || !location.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        throw new UpdateException("Adresse de téléchargement inattendue.", false);
                    resp = (HttpWebResponse)Create(location, null, "application/octet-stream").GetResponse();
                }

                using (resp)
                using (Stream input = resp.GetResponseStream())
                using (FileStream output = File.Create(path))
                using (SHA256 sha = SHA256.Create())
                {
                    var buffer = new byte[81920];
                    long total = 0;
                    int n;
                    while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, n);
                        sha.TransformBlock(buffer, 0, n, null, 0);
                        total += n;
                    }
                    sha.TransformFinalBlock(buffer, 0, 0);
                    string hash = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();

                    if (r.AssetSize > 0 && total != r.AssetSize)
                        throw new UpdateException("Le téléchargement est incomplet.", false);
                    if (r.Sha256 != null && hash != r.Sha256)
                        throw new UpdateException("Le fichier téléchargé est abîmé (empreinte différente).", false);
                    Log("Téléchargé " + r.AssetName + " (" + total + " octets, sha256 " + hash + (r.Sha256 != null ? ", vérifiée" : ", non fournie par GitHub") + ")");
                }
                return path;
            }
            catch (WebException ex)
            {
                TryDelete(path);
                throw Translate(ex);
            }
            catch
            {
                TryDelete(path);
                throw;
            }
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }

    // Fenêtre « nouvelle version disponible »
    class UpdatePromptForm : Form
    {
        public enum Choice { Later, Install, Skip }
        public Choice Result = Choice.Later;

        public UpdatePromptForm(ReleaseInfo r)
        {
            Text = "AudioToggle — mise à jour disponible";
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            TopMost = true;
            try { Icon = IconFactory.MakeAppIcon(32); } catch { }

            float scale;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            int width = (int)(380 * scale);
            int gap = (int)(10 * scale);

            var root = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding((int)(16 * scale), (int)(14 * scale), (int)(16 * scale), (int)(12 * scale)),
            };

            root.Controls.Add(new Label
            {
                Text = "La version " + Updater.Display(r.Version) + " d'AudioToggle est disponible.",
                Font = new Font(Font.FontFamily, Font.Size * 1.15f, FontStyle.Bold),
                AutoSize = true,
                MaximumSize = new Size(width, 0),
                Margin = new Padding(0, 0, 0, gap / 2),
            });
            root.Controls.Add(new Label
            {
                Text = "Tu as la version " + Updater.Display(Updater.CurrentVersion) + ". La mise à jour prend quelques secondes : AudioToggle se ferme puis se relance tout seul.",
                AutoSize = true,
                MaximumSize = new Size(width, 0),
                Margin = new Padding(0, 0, 0, gap),
            });

            string notes = (r.Notes ?? "").Trim();
            if (notes != "")
            {
                if (notes.Length > 500) notes = notes.Substring(0, 497) + "…";
                root.Controls.Add(new Label { Text = "Nouveautés :", AutoSize = true, Margin = new Padding(0, 0, 0, 3) });
                root.Controls.Add(new TextBox
                {
                    Text = notes.Replace("\r\n", "\n").Replace("\n", "\r\n"),
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Width = width,
                    Height = (int)(90 * scale),
                    Margin = new Padding(0, 0, 0, gap),
                });
            }

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, gap, 0, 0),
            };
            var minButton = new Size((int)(90 * scale), 0);
            var later = new Button { Text = "Plus tard", AutoSize = true, MinimumSize = minButton, DialogResult = DialogResult.Cancel };
            var skip = new Button { Text = "Ignorer cette version", AutoSize = true, MinimumSize = minButton };
            var install = new Button { Text = "Installer", AutoSize = true, MinimumSize = minButton };
            install.Click += delegate { Result = Choice.Install; DialogResult = DialogResult.OK; };
            skip.Click += delegate { Result = Choice.Skip; DialogResult = DialogResult.OK; };
            buttons.Controls.Add(later);
            buttons.Controls.Add(skip);
            buttons.Controls.Add(install);
            root.Controls.Add(buttons);

            Controls.Add(root);
            AcceptButton = install;
            CancelButton = later;
        }
    }

    // Fenêtre de saisie du jeton GitHub
    class TokenForm : Form
    {
        readonly Config cfg;
        readonly TextBox txt = new TextBox();
        readonly Label status = new Label();
        readonly Button test = new Button();
        readonly Button remove = new Button();

        public TokenForm(Config cfg)
        {
            this.cfg = cfg;
            Text = "AudioToggle — jeton GitHub pour les mises à jour";
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            TopMost = true;
            try { Icon = IconFactory.MakeAppIcon(32); } catch { }

            float scale;
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
            int width = (int)(440 * scale);
            int gap = (int)(10 * scale);

            var root = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding((int)(16 * scale), (int)(14 * scale), (int)(16 * scale), (int)(12 * scale)),
            };

            root.Controls.Add(new Label
            {
                Text = "Le dépôt GitHub d'AudioToggle est privé : pour voir s'il existe une nouvelle version, "
                    + "l'app a besoin d'un « jeton » GitHub en lecture seule. Il reste sur ce PC, chiffré avec ton compte Windows.",
                AutoSize = true,
                MaximumSize = new Size(width, 0),
                Margin = new Padding(0, 0, 0, gap),
            });
            root.Controls.Add(new Label
            {
                Text = "1. Clique sur le lien ci-dessous (connecte-toi à GitHub si besoin).\n"
                    + "2. Token name : AudioToggle. Expiration : la plus longue proposée.\n"
                    + "3. Repository access : « Only select repositories », puis choisis " + Updater.Repo + ".\n"
                    + "4. Permissions : ajoute « Contents » et laisse « Read-only ».\n"
                    + "5. Clique sur « Generate token », copie le jeton et colle-le ici.",
                AutoSize = true,
                MaximumSize = new Size(width, 0),
                Margin = new Padding(0, 0, 0, gap / 2),
            });

            var link = new LinkLabel { Text = "Créer un jeton sur GitHub", AutoSize = true, Margin = new Padding(0, 0, 0, gap) };
            link.LinkClicked += delegate
            {
                try { Process.Start(Updater.TokenPageUrl); } catch { }
            };
            root.Controls.Add(link);

            root.Controls.Add(new Label { Text = "Jeton :", AutoSize = true, Margin = new Padding(0, 0, 0, 3) });
            txt.Width = width;
            txt.UseSystemPasswordChar = true;
            txt.Margin = new Padding(0, 0, 0, gap / 2);
            root.Controls.Add(txt);

            status.AutoSize = true;
            status.MaximumSize = new Size(width, 0);
            status.Margin = new Padding(0, 0, 0, 0);
            status.Text = cfg.UpdateToken != "" ? "Un jeton est déjà enregistré. Colle un nouveau jeton pour le remplacer." : "Aucun jeton enregistré pour l'instant.";
            root.Controls.Add(status);

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, gap * 2, 0, 0),
            };
            var minButton = new Size((int)(90 * scale), 0);
            var close = new Button { Text = "Fermer", AutoSize = true, MinimumSize = minButton, DialogResult = DialogResult.Cancel };
            test.Text = "Tester et enregistrer";
            test.AutoSize = true;
            test.MinimumSize = minButton;
            test.Click += OnTest;
            remove.Text = "Supprimer le jeton";
            remove.AutoSize = true;
            remove.MinimumSize = minButton;
            remove.Enabled = cfg.UpdateToken != "";
            remove.Click += delegate
            {
                cfg.UpdateToken = "";
                try { cfg.Save(); } catch { }
                remove.Enabled = false;
                status.Text = "Jeton supprimé : AudioToggle ne vérifiera plus les mises à jour.";
            };
            buttons.Controls.Add(close);
            buttons.Controls.Add(test);
            buttons.Controls.Add(remove);
            root.Controls.Add(buttons);

            Controls.Add(root);
            AcceptButton = test;
            CancelButton = close;
        }

        void OnTest(object sender, EventArgs e)
        {
            string token = txt.Text.Trim();
            if (token == "")
            {
                status.Text = "Colle d'abord le jeton dans la case.";
                return;
            }
            test.Enabled = false;
            txt.Enabled = false;
            status.Text = "Test du jeton auprès de GitHub…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                string message;
                bool ok;
                try
                {
                    ReleaseInfo r = Updater.GetLatest(token);
                    ok = true;
                    message = "Jeton valide et enregistré. " + (r == null
                        ? "Aucune version n'est encore publiée sur GitHub."
                        : "Dernière version publiée : " + Updater.Display(r.Version) + " (tu as la " + Updater.Display(Updater.CurrentVersion) + ").");
                }
                catch (Exception ex)
                {
                    ok = false;
                    message = ex.Message;
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        test.Enabled = true;
                        txt.Enabled = true;
                        if (ok)
                        {
                            cfg.UpdateToken = token;
                            try { cfg.Save(); }
                            catch (Exception ex) { message = "Impossible d'enregistrer le jeton : " + ex.Message; }
                            txt.Text = "";
                            remove.Enabled = cfg.UpdateToken != "";
                        }
                        Updater.Log("Test du jeton : " + (ok ? "OK" : "échec") + " — " + message);
                        status.Text = message;
                    });
                }
                catch (InvalidOperationException) { }   // fenêtre fermée entre-temps
            });
        }
    }

    // =====================================================================
    //  Point d'entrée
    // =====================================================================

    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
#if TESTTOOLS
            if (TestTools.Run(args)) return;
#endif
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Commande demandée (--headset, --quit…) ; sans argument : basculer
            string command = "toggle";
            foreach (string a in args)
                if (a.StartsWith("--") && Array.IndexOf(TrayApp.Commands, a.Substring(2).ToLowerInvariant()) >= 0)
                    command = a.Substring(2).ToLowerInvariant();

            bool firstInstance;
            using (var mutex = new Mutex(true, @"Local\AudioToggle.SingleInstance", out firstInstance))
            {
                if (!firstInstance)
                {
                    // Déjà lancé : on transmet la commande à l'instance en cours, puis on quitte
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting(TrayApp.EventName(command))) ev.Set();
                    }
                    catch
                    {
                        MessageBox.Show("AudioToggle est déjà lancé : son icône est dans la zone de notification, à droite de la barre des tâches.",
                            "AudioToggle", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }
                if (command == "quit") return;

                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show(e.Exception.Message, "AudioToggle — erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };

                using (var app = new TrayApp())
                {
                    app.ShowSettingsIfNeeded();
                    // Lancé depuis le menu du bouton alors qu'il ne tournait pas : on exécute aussi la commande
                    if (command != "toggle") app.RunCommand(command);
                    Application.Run(app);
                }
                GC.KeepAlive(mutex);
            }
        }
    }

#if TESTTOOLS
    // Outils de vérification, compilés seulement dans la version de test (/define:TESTTOOLS)
    static class TestTools
    {
        static readonly ERole[] Roles = { ERole.eConsole, ERole.eMultimedia, ERole.eCommunications };

        public static bool Run(string[] args)
        {
            if (args.Length == 0) return false;
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            switch (args[0])
            {
                case "--list":
                    foreach (AudioDevice d in AudioApi.GetOutputDevices())
                        Console.WriteLine("{0} | {1}", d.Active ? "actif  " : "absent ", d.Name);
                    foreach (ERole r in Roles)
                    {
                        string id = AudioApi.GetDefaultOutputId(r);
                        Console.WriteLine("Défaut {0}: {1}", r, id == null ? "(aucun)" : AudioApi.GetDeviceName(id));
                    }
                    return true;

                case "--noop-set":
                    // Réapplique pour chaque rôle le périphérique DÉJÀ par défaut :
                    // vérifie que l'appel IPolicyConfig fonctionne sans rien changer.
                    foreach (ERole r in Roles)
                    {
                        string id = AudioApi.GetDefaultOutputId(r);
                        if (id == null) { Console.WriteLine("{0}: aucun périphérique", r); continue; }
                        int hr = AudioApi.SetDefaultForRole(id, r);
                        string after = AudioApi.GetDefaultOutputId(r);
                        Console.WriteLine("{0}: hr=0x{1:X8} inchangé={2}", r, hr, after == id);
                    }
                    return true;

                case "--icons":
                    WritePreview(args[1]);
                    return true;

                case "--ico":
                    WriteIco(args[1], new[] { 16, 20, 24, 32, 40, 48, 64, 256 });
                    return true;

                case "--check-update":
                    // Interroge GitHub avec le jeton enregistré (s'il y en a un) et affiche le résultat
                    Console.WriteLine("Version installée : " + Updater.Display(Updater.CurrentVersion));
                    Console.WriteLine("Jeton enregistré : " + (Config.Load().UpdateToken != "" ? "oui" : "non"));
                    try
                    {
                        ReleaseInfo r = Updater.GetLatest(Config.Load().UpdateToken);
                        if (r == null) Console.WriteLine("Aucune release publiée.");
                        else Console.WriteLine("Dernière release : {0} ({1}) asset={2} taille={3} sha256={4}",
                            Updater.Display(r.Version), r.Tag, r.AssetName, r.AssetSize, r.Sha256 ?? "-");
                    }
                    catch (Exception ex) { Console.WriteLine("Erreur : " + ex.Message); }
                    Console.WriteLine("Tag v2.10 -> " + Updater.ParseTag("v2.10") + " ; 1.0.1 > 1.0.0 : " + (Updater.ParseTag("v1.0.1") > Updater.CurrentVersion));
                    return true;

                case "--overlay-test":
                {
                    var btn = new TaskbarButton();
                    btn.Show();
                    btn.SetState(IconFactory.MakeBadgeIcon(false, false), IconFactory.MakeOverlayIcon(true, false), "test", "AudioToggle TEST");
                    Console.WriteLine("init : " + btn.InitError + " | apartment=" + Thread.CurrentThread.GetApartmentState());
                    Console.WriteLine("après SetState : " + btn.LastOverlayResult);
                    var t = new System.Windows.Forms.Timer { Interval = 3500 };
                    t.Tick += delegate
                    {
                        Console.WriteLine("après 3,5 s : " + btn.LastOverlayResult);
                        Rectangle b = Screen.PrimaryScreen.Bounds;
                        using (var bmp = new Bitmap(b.Width, 48))
                        {
                            using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Left, b.Bottom - 48, 0, 0, bmp.Size);
                            bmp.Save(args[1], ImageFormat.Png);
                        }
                        t.Stop();
                        btn.ForceClose();
                        Application.ExitThread();
                    };
                    t.Start();
                    Application.Run();
                    return true;
                }

                case "--popup":
                    Application.EnableVisualStyles();
                    SwitchPopup.RenderPreview(args[1], "Casque", "Haut-parleurs (Logitech PRO X Wireless Gaming Headset)", true);
                    SwitchPopup.RenderPreview(args[2], "Casque non connecté", "« Casque (Q53) » n'est pas branché ou est désactivé.", true);
                    return true;

                case "--form":
                    // Rendu de la fenêtre de réglages dans une image, sans l'afficher
                    Application.EnableVisualStyles();
                    using (var f = new SettingsForm(new Config()))
                    {
                        f.StartPosition = FormStartPosition.Manual;
                        f.Location = new Point(-5000, -5000);
                        f.ShowInTaskbar = false;
                        f.Show();
                        Application.DoEvents();
                        using (var bmp = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                            bmp.Save(args[1], ImageFormat.Png);
                        }
                        f.Close();
                    }
                    return true;
            }
            return false;
        }

        static void WritePreview(string path)
        {
            int[] sizes = { 16, 20, 24, 32 };
            const int cell = 40;
            const int zoom = 4;
            int cols = sizes.Length * 3 + 1;
            using (var img = new Bitmap(cols * cell, 2 * cell, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(img))
                {
                    for (int row = 0; row < 2; row++)
                    {
                        bool light = row == 1;
                        using (var bg = new SolidBrush(light ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32)))
                            g.FillRectangle(bg, 0, row * cell, img.Width, cell);
                        int c = 0;
                        foreach (int s in sizes)
                            for (int k = 0; k < 3; k++, c++)
                                using (Bitmap b = IconFactory.RenderTray(k == 1, s, IconFactory.TrayColor(light, k == 2)))
                                    g.DrawImageUnscaled(b, c * cell + (cell - s) / 2, row * cell + (cell - s) / 2);
                        using (Bitmap badge = IconFactory.RenderBadge(32))
                            g.DrawImageUnscaled(badge, c * cell + 4, row * cell + 4);
                    }
                }
                using (var big = new Bitmap(img.Width * zoom, img.Height * zoom))
                {
                    using (Graphics g2 = Graphics.FromImage(big))
                    {
                        g2.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g2.PixelOffsetMode = PixelOffsetMode.Half;
                        g2.DrawImage(img, 0, 0, big.Width, big.Height);
                    }
                    big.Save(path, ImageFormat.Png);
                }
            }
        }

        static void WriteIco(string path, int[] sizes)
        {
            var images = new List<byte[]>();
            foreach (int s in sizes)
                using (Bitmap bmp = IconFactory.RenderBadge(s))
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    images.Add(ms.ToArray());
                }

            using (FileStream fs = File.Create(path))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((ushort)0);
                w.Write((ushort)1);
                w.Write((ushort)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte dim = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                    w.Write(dim);
                    w.Write(dim);
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((ushort)1);
                    w.Write((ushort)32);
                    w.Write((uint)images[i].Length);
                    w.Write((uint)offset);
                    offset += images[i].Length;
                }
                foreach (byte[] data in images) w.Write(data);
            }
        }
    }
#endif
}
