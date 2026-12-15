using System;
using System.Drawing;
using System.Windows.Forms;

namespace AudioToggle
{
    /// <summary>
    /// Base des fenêtres de dialogue d'AudioToggle : style commun, mise à l'échelle selon le
    /// DPI, une colonne de contrôles (Root) et une rangée de boutons alignée à droite (Buttons).
    /// </summary>
    class DialogForm : Form
    {
        const int MinButtonWidth = 90;   // pixels logiques

        protected readonly float DpiScale;
        protected readonly TableLayoutPanel Root;
        protected readonly FlowLayoutPanel Buttons;
        readonly Icon appIcon;

        protected DialogForm(string title)
        {
            Text = AppInfo.Name + " — " + title;
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            TopMost = true;
            try { Icon = appIcon = IconFactory.MakeAppIcon(32); }
            catch (Exception ex) { Log.Error("Icône de fenêtre", ex); }   // la fenêtre garde l'icône par défaut

            using (Graphics g = CreateGraphics()) DpiScale = g.DpiX / 96f;

            Root = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(Px(16), Px(14), Px(16), Px(12)),
            };
            Root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            Buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
            };
        }

        /// <summary>Convertit des pixels logiques (affichage à 100 %) en pixels réels.</summary>
        protected int Px(float logicalPixels)
        {
            return (int)(logicalPixels * DpiScale);
        }

        /// <summary>Texte sur une ou plusieurs lignes (retour à la ligne à maxWidth si différent de 0).</summary>
        protected static Label MakeLabel(string text, Padding margin, int maxWidth)
        {
            return new Label { Text = text, AutoSize = true, MaximumSize = new Size(maxWidth, 0), Margin = margin };
        }

        /// <summary>Ajoute un bouton à la rangée, de droite à gauche dans l'ordre des appels.</summary>
        protected Button AddButton(string text)
        {
            var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(Px(MinButtonWidth), 0) };
            Buttons.Controls.Add(button);
            return button;
        }

        /// <summary>À appeler à la fin du constructeur : place la rangée de boutons sous les contrôles.</summary>
        protected void FinishLayout(int buttonsTopMargin)
        {
            Buttons.Margin = new Padding(0, buttonsTopMargin, 0, 0);
            Root.Controls.Add(Buttons);
            Controls.Add(Root);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && appIcon != null) appIcon.Dispose();
            base.Dispose(disposing);
        }
    }
}
