using System;
using System.Drawing;
using System.Windows.Forms;

namespace AudioToggle
{
    /// <summary>
    /// Bouton d'AudioToggle dans la barre des tâches : une fenêtre toujours réduite, hors de
    /// l'écran. Cliquer sur son bouton bascule la sortie au lieu d'ouvrir la fenêtre.
    /// </summary>
    class TaskbarButton : Form
    {
        const int OffScreen = -32000;   // position des fenêtres réduites pour Windows
        static readonly int WM_TaskbarButtonCreated = NativeMethods.RegisterWindowMessage("TaskbarButtonCreated");

        public event EventHandler ToggleRequested;
        public event EventHandler CloseRequested;

        ITaskbarList4 taskbar;
        bool ready;
        bool allowClose;
        Icon overlay;
        string overlayText;

#if TESTTOOLS
        // Diagnostic de la pastille, affiché par l'outil de test --overlay-test
        public string InitError = "";
        public string LastOverlayResult = "jamais appelé";
#endif

        public TaskbarButton()
        {
            try
            {
                taskbar = (ITaskbarList4)new TaskbarListCom();
                taskbar.HrInit();
            }
            catch (Exception ex)
            {
                taskbar = null;   // pas de pastille, le bouton fonctionne quand même
                Log.Error("Barre des tâches (pastille)", ex);
#if TESTTOOLS
                InitError = ex.GetType().Name + ": " + ex.Message;
#endif
            }

            Text = AppInfo.Name;
            ShowInTaskbar = true;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(OffScreen, OffScreen);
            Size = new Size(200, 80);
            WindowState = FormWindowState.Minimized;
        }

        /// <summary>Met à jour l'icône, la pastille (et son texte pour l'accessibilité) et le titre du bouton.</summary>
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

        // Pastille dans le coin du bouton (comme le compteur de Discord) : visible même quand
        // Windows affiche l'icône du programme au lieu de celle de la fenêtre.
        void ApplyOverlay()
        {
#if TESTTOOLS
            if (taskbar == null) LastOverlayResult = "ITaskbarList4 indisponible";
#endif
            if (taskbar == null || !IsHandleCreated || overlay == null) return;
            try
            {
                int hr = taskbar.SetOverlayIcon(Handle, overlay.Handle, overlayText);
#if TESTTOOLS
                LastOverlayResult = string.Format("hr=0x{0:X8}", hr);
#endif
            }
            catch (Exception ex) { Log.Error("Pastille du bouton", ex); }
        }

        /// <summary>Ferme vraiment la fenêtre (sinon, la fermer depuis la barre des tâches quitte AudioToggle).</summary>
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
            if (m.Msg == NativeMethods.WM_SYSCOMMAND)
            {
                int cmd = (int)(m.WParam.ToInt64() & NativeMethods.SC_MASK);
                if (cmd == NativeMethods.SC_RESTORE || cmd == NativeMethods.SC_MAXIMIZE)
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
                BeginInvoke((MethodInvoker)(() => WindowState = FormWindowState.Minimized));
                Raise(ToggleRequested);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // « Fermer la fenêtre » depuis la barre des tâches = quitter AudioToggle
            if (!allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                BeginInvoke((MethodInvoker)(() => Raise(CloseRequested)));
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && taskbar != null)
            {
                Com.Release(taskbar);
                taskbar = null;
            }
            base.Dispose(disposing);
        }
    }
}
