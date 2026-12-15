using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AudioToggle
{
    /// <summary>Les trois icônes qui représentent une sortie : zone de notification, bouton, pastille du bouton.</summary>
    sealed class IconSet : IDisposable
    {
        public Icon Tray;
        public Icon Button;
        public Icon Overlay;

        public static IconSet Create(Output output)
        {
            return new IconSet
            {
                Tray = IconFactory.MakeTrayIcon(output),
                Button = IconFactory.MakeButtonIcon(output),
                Overlay = IconFactory.MakeOverlayIcon(output),
            };
        }

        public void Dispose()
        {
            if (Tray != null) Tray.Dispose();
            if (Button != null) Button.Dispose();
            if (Overlay != null) Overlay.Dispose();
        }
    }

    /// <summary>
    /// Dessin des icônes, à partir de la police d'icônes de Windows (avec des lettres de
    /// secours si elle est absente). Vocabulaire :
    /// - icône de l'app : carré bleu avec deux flèches (fenêtres, fichier AudioToggle.ico) ;
    /// - icône du bouton : carré bleu avec le dessin de la sortie active (barre des tâches) ;
    /// - pastille : petit rond dans le coin du bouton, toujours visible ;
    /// - icône de la zone de notification : le dessin seul, couleur du thème.
    /// </summary>
    static class IconFactory
    {
        // Caractères de la police d'icônes de Windows (Segoe Fluent Icons / MDL2 Assets).
        // Écrits en \u : invisibles dans la plupart des éditeurs, donc faciles à effacer par erreur.
        const string GlyphSpeaker = "";   // « Volume »
        const string GlyphHeadset = "";   // « Headphone »
        const string GlyphSwap = "";      // « Switch » (deux flèches)

        // Lettres de secours si la police d'icônes est absente
        const string FallbackSpeaker = "H";
        const string FallbackHeadset = "C";
        const string FallbackApp = "AT";

        // Tailles du fichier d'icône du bouton (Windows choisit selon l'échelle d'affichage)
        static readonly int[] ButtonIconSizes = { 16, 20, 24, 32, 40, 48, 64 };

        const float CornerRadius = 0.22f;   // arrondi des carrés, en fraction de la taille
        const float SquarePadding = 0.2f;   // marge autour du dessin dans les carrés
        const float OverlayPadding = 0.24f; // marge autour du dessin dans la pastille

        static FontFamily glyphFont;
        static bool glyphFontChecked;

        /// <summary>Police d'icônes de Windows, ou null si aucune n'est installée.</summary>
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
                        catch (ArgumentException) { }   // police absente : on essaie la suivante
                    }
                }
                return glyphFont;
            }
        }

        static void FillOutputGlyph(Graphics g, Output output, RectangleF box, Color color)
        {
            bool headset = output == Output.Headset;
            FillGlyph(g, headset ? GlyphHeadset : GlyphSpeaker, headset ? FallbackHeadset : FallbackSpeaker, box, color);
        }

        /// <summary>Dessine le caractère, centré et agrandi au maximum dans box.</summary>
        static void FillGlyph(Graphics g, string glyph, string fallback, RectangleF box, Color color)
        {
            using (var path = new GraphicsPath())
            {
                FontFamily family = GlyphFont;
                if (family != null)
                    path.AddString(glyph, family, (int)FontStyle.Regular, 100f, PointF.Empty, StringFormat.GenericTypographic);
                else
                    path.AddString(fallback, FontFamily.GenericSansSerif, (int)FontStyle.Bold, 100f, PointF.Empty, StringFormat.GenericTypographic);

                RectangleF bounds = path.GetBounds();
                if (bounds.Width <= 0 || bounds.Height <= 0) return;
                float scale = Math.Min(box.Width / bounds.Width, box.Height / bounds.Height);
                using (var m = new Matrix())
                {
                    m.Translate(box.X + box.Width / 2f, box.Y + box.Height / 2f);
                    m.Scale(scale, scale);
                    m.Translate(-(bounds.X + bounds.Width / 2f), -(bounds.Y + bounds.Height / 2f));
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

        static RectangleF Inset(int size, float paddingFraction)
        {
            float pad = size * paddingFraction;
            return new RectangleF(pad, pad, size - 2 * pad, size - 2 * pad);
        }

        /// <summary>Dessin de la sortie seul (zone de notification, popups).</summary>
        public static Bitmap RenderOutputGlyph(Output output, int size, Color color)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Prepare(bmp))
                FillOutputGlyph(g, output, Inset(size, 1f / 16), color);
            return bmp;
        }

        static void FillSquare(Graphics g, int size, Color color)
        {
            using (GraphicsPath p = RoundedRect(new RectangleF(0.5f, 0.5f, size - 1f, size - 1f), size * CornerRadius))
            using (var brush = new SolidBrush(color))
                g.FillPath(brush, p);
        }

        /// <summary>Icône de l'app : carré bleu avec deux flèches (neutre, l'état est donné par la pastille).</summary>
        public static Bitmap RenderAppIcon(int size)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Prepare(bmp))
            {
                FillSquare(g, size, Palette.Accent);
                FillGlyph(g, GlyphSwap, FallbackApp, Inset(size, SquarePadding), Palette.Glyph);
            }
            return bmp;
        }

        /// <summary>Icône du bouton de la barre des tâches pour une sortie.</summary>
        public static Bitmap RenderButtonIcon(int size, Output output)
        {
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Prepare(bmp))
            {
                FillSquare(g, size, output == Output.Other ? Palette.Inactive : Palette.Accent);
                FillOutputGlyph(g, output, Inset(size, SquarePadding), Palette.Glyph);
            }
            return bmp;
        }

        /// <summary>Pastille ronde (coin du bouton de la barre des tâches) indiquant la sortie active.</summary>
        public static Icon MakeOverlayIcon(Output output)
        {
            int size = SystemInformation.SmallIconSize.Width;
            using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Prepare(bmp))
                {
                    using (var brush = new SolidBrush(output == Output.Other ? Palette.Inactive : Palette.OverlayBackground))
                        g.FillEllipse(brush, 0.5f, 0.5f, size - 1f, size - 1f);
                    using (var pen = new Pen(Palette.Glyph, Math.Max(1f, size / 16f)))
                        g.DrawEllipse(pen, 0.5f, 0.5f, size - 1f, size - 1f);
                    FillOutputGlyph(g, output, Inset(size, OverlayPadding), Palette.Glyph);
                }
                return ToIcon(bmp);
            }
        }

        /// <summary>Icône multi-tailles (16 à 64 px) pour le bouton de la barre des tâches.</summary>
        public static Icon MakeButtonIcon(Output output)
        {
            var frames = new List<byte[]>();
            foreach (int size in ButtonIconSizes)
                using (Bitmap bmp = RenderButtonIcon(size, output))
                    frames.Add(ToDib(bmp));

            using (var ms = new MemoryStream())
            {
                IcoFile.Write(ms, ButtonIconSizes, frames);
                ms.Position = 0;
                return new Icon(ms);   // Icon copie les données : le flux peut être fermé ensuite
            }
        }

        public static Icon MakeTrayIcon(Output output)
        {
            int size = SystemInformation.SmallIconSize.Width;
            Color color = Palette.Tray(Palette.IsLightTheme(), output == Output.Other);
            using (Bitmap bmp = RenderOutputGlyph(output, size, color)) return ToIcon(bmp);
        }

        public static Icon MakeAppIcon(int size)
        {
            using (Bitmap bmp = RenderAppIcon(size)) return ToIcon(bmp);
        }

        // Image d'icône au format DIB 32 bits (BITMAPINFOHEADER + pixels de bas en haut + masque)
        static byte[] ToDib(Bitmap bmp)
        {
            int s = bmp.Width;
            int maskRowBytes = ((s + 31) / 32) * 4;
            var pixels = new byte[s * s * 4];
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, s, s), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < s; y++)
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), pixels, (s - 1 - y) * s * 4, s * 4);
            }
            finally { bmp.UnlockBits(data); }

            using (var ms = new MemoryStream())
            {
                var w = new BinaryWriter(ms);
                w.Write(40);                // taille de l'en-tête
                w.Write(s);                 // largeur
                w.Write(s * 2);             // hauteur : image + masque
                w.Write((ushort)1);         // plans
                w.Write((ushort)32);        // bits par pixel
                w.Write(0);                 // pas de compression
                w.Write(pixels.Length + maskRowBytes * s);
                w.Write(0); w.Write(0);     // résolution
                w.Write(0); w.Write(0);     // palette
                w.Write(pixels);
                w.Write(new byte[maskRowBytes * s]);   // masque vide : la transparence vient de l'alpha
                w.Flush();
                return ms.ToArray();
            }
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
            IntPtr handle = bmp.GetHicon();
            try
            {
                using (Icon tmp = Icon.FromHandle(handle)) return (Icon)tmp.Clone();
            }
            finally { NativeMethods.DestroyIcon(handle); }
        }
    }
}
