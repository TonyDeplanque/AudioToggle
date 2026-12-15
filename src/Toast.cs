using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace AudioToggle
{
    /// <summary>
    /// Petite fenêtre de message en bas de l'écran (bascule, erreurs, mises à jour).
    /// Indépendante des notifications Windows, qui peuvent être désactivées.
    /// </summary>
    class Toast : Form
    {
        // Dimensions en pixels logiques (affichage à 100 %), mises à l'échelle selon le DPI
        const int MaxTextWidth = 360;
        const int GlyphSize = 32;
        const int EdgePadding = 16;
        const int GlyphGap = 14;
        const int MarginAboveTaskbar = 24;

        static Toast current;

        readonly Timer timer = new Timer();
        readonly Bitmap glyph;
        readonly string title;
        readonly string subtitle;
        readonly Font titleFont = new Font("Segoe UI Semibold", 11f);
        readonly Font subtitleFont = new Font("Segoe UI", 9f);
        readonly Color textColor;
        readonly Color dimTextColor;
        readonly int pad;
        Rectangle titleRect, subtitleRect;

        /// <summary>Affiche le message (remplace celui déjà affiché). glyph : dessin de cette sortie à gauche, ou null.</summary>
        public static void Show(string title, string subtitle, Output? glyph, int durationMs)
        {
            if (current != null && !current.IsDisposed) current.Close();
            current = new Toast(title, subtitle, glyph, durationMs);
            current.Show();
        }

        Toast(string title, string subtitle, Output? glyphOutput, int durationMs)
        {
            this.title = title;
            this.subtitle = subtitle ?? "";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;

            bool light = Palette.IsLightTheme();
            BackColor = Palette.PopupBackground(light);
            textColor = Palette.Text(light);
            dimTextColor = Palette.DimText(light);

            float dpiScale;
            using (Graphics g = CreateGraphics()) dpiScale = g.DpiX / 96f;
            pad = (int)(EdgePadding * dpiScale);
            int gap = (int)(GlyphGap * dpiScale);
            int glyphSize = (int)(GlyphSize * dpiScale);
            if (glyphOutput.HasValue) glyph = IconFactory.RenderOutputGlyph(glyphOutput.Value, glyphSize, textColor);

            int maxText = (int)(MaxTextWidth * dpiScale);
            Size titleSize = TextRenderer.MeasureText(this.title, titleFont, new Size(maxText, 0), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            Size subtitleSize = this.subtitle == "" ? Size.Empty
                : TextRenderer.MeasureText(this.subtitle, subtitleFont, new Size(maxText, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            int textWidth = Math.Min(maxText, Math.Max(titleSize.Width, subtitleSize.Width));
            int lineGap = subtitleSize.IsEmpty ? 0 : (int)(2 * dpiScale);
            int textHeight = titleSize.Height + lineGap + subtitleSize.Height;
            int glyphWidth = glyph == null ? 0 : glyphSize + gap;

            int width = pad + glyphWidth + textWidth + pad;
            int height = pad + Math.Max(textHeight, glyph == null ? 0 : glyphSize) + pad;
            int textX = pad + glyphWidth;
            int textY = (height - textHeight) / 2;
            titleRect = new Rectangle(textX, textY, textWidth, titleSize.Height);
            subtitleRect = new Rectangle(textX, textY + titleSize.Height + lineGap, textWidth, subtitleSize.Height);

            // En bas au centre de l'écran où se trouve la souris, au-dessus de la barre des tâches
            Rectangle workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            Bounds = new Rectangle(workArea.Left + (workArea.Width - width) / 2,
                workArea.Bottom - height - (int)(MarginAboveTaskbar * dpiScale), width, height);

            timer.Interval = durationMs;
            timer.Tick += (s, e) => Close();
            Click += (s, e) => Close();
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
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = NativeMethods.DWMWCP_ROUND;
            try { NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); }
            catch (Exception) { }   // effet visuel facultatif (dwmapi absent) : coins carrés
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
            TextRenderer.DrawText(e.Graphics, title, titleFont, titleRect, textColor,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.Left);
            if (subtitle != "")
                TextRenderer.DrawText(e.Graphics, subtitle, subtitleFont, subtitleRect, dimTextColor,
                    TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.Left);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            titleFont.Dispose();
            subtitleFont.Dispose();
            if (glyph != null) glyph.Dispose();
            if (current == this) current = null;
            base.OnFormClosed(e);
        }

#if TESTTOOLS
        /// <summary>Enregistre le rendu du message dans une image PNG, sans l'afficher à l'écran.</summary>
        public static void RenderPreview(string path, string title, string subtitle, Output? glyph)
        {
            using (var toast = new Toast(title, subtitle, glyph, 60000))
            {
                toast.Location = new Point(-5000, -5000);
                toast.Show();
                Application.DoEvents();
                using (var bmp = new Bitmap(toast.Width, toast.Height))
                {
                    toast.DrawToBitmap(bmp, new Rectangle(0, 0, toast.Width, toast.Height));
                    bmp.Save(path, ImageFormat.Png);
                }
                toast.Close();
            }
        }
#endif
    }
}
