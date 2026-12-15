using System;
using System.Drawing;
using System.Windows.Forms;

namespace AudioToggle
{
    /// <summary>Fenêtre « nouvelle version disponible ».</summary>
    class UpdatePromptForm : DialogForm
    {
        public enum Choice { Later, Install, Skip }

        const int MaxNotesLength = 500;

        readonly Font headlineFont;

        public Choice Result { get; private set; }

        public UpdatePromptForm(ReleaseInfo release) : base("mise à jour disponible")
        {
            Result = Choice.Later;
            int width = Px(380);
            int gap = Px(10);
            headlineFont = new Font(Font.FontFamily, Font.Size * 1.15f, FontStyle.Bold);

            Label headline = MakeLabel("La version " + Updater.FormatVersion(release.Version) + " d'AudioToggle est disponible.",
                new Padding(0, 0, 0, gap / 2), width);
            headline.Font = headlineFont;
            Root.Controls.Add(headline);
            Root.Controls.Add(MakeLabel("Tu as la version " + Updater.FormatVersion(Updater.CurrentVersion)
                + ". La mise à jour prend quelques secondes : AudioToggle se ferme puis se relance tout seul.",
                new Padding(0, 0, 0, gap), width));

            string notes = (release.Notes ?? "").Trim();
            if (notes != "")
            {
                if (notes.Length > MaxNotesLength) notes = notes.Substring(0, MaxNotesLength - 3) + "…";
                Root.Controls.Add(MakeLabel("Nouveautés :", new Padding(0, 0, 0, 3), 0));
                Root.Controls.Add(new TextBox
                {
                    Text = notes.Replace("\r\n", "\n").Replace("\n", "\r\n"),
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Width = width,
                    Height = Px(90),
                    Margin = new Padding(0, 0, 0, gap),
                });
            }

            Button later = AddButton("Plus tard");
            later.DialogResult = DialogResult.Cancel;
            Button skip = AddButton("Ignorer cette version");
            skip.Click += (s, e) => CloseWith(Choice.Skip);
            Button install = AddButton("Installer");
            install.Click += (s, e) => CloseWith(Choice.Install);
            FinishLayout(gap);

            // Entrée et Échap = « Plus tard » : une touche tapée par réflexe ne doit rien installer.
            AcceptButton = later;
            CancelButton = later;
            ActiveControl = later;
        }

        void CloseWith(Choice choice)
        {
            Result = choice;
            DialogResult = DialogResult.OK;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) headlineFont.Dispose();
            base.Dispose(disposing);
        }
    }
}
