// AudioToggle : bascule en un clic la sortie audio par défaut entre haut-parleurs et casque.
//
// - Icône dans la zone de notification : clic = bascule, clic droit = menu.
// - Bouton dans la barre des tâches : clic = bascule ; une pastille montre la sortie active ;
//   son clic droit (jump list) propose les mêmes commandes.
// - Relancer l'exe pendant qu'il tourne transmet une commande (--headset, --quit…, voir CommandChannel).
// - Mises à jour depuis les releases GitHub (TrayApp.Updates.cs, Updater.cs).
//
// Compilation : build.cmd (compilateur C# 5 fourni avec Windows, rien à installer).

using System;
using System.Threading;
using System.Windows.Forms;

namespace AudioToggle
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
#if TESTTOOLS
            if (TestTools.Run(args)) return;
#endif
            try { NativeMethods.SetProcessDPIAware(); }
            catch (Exception) { }   // Windows trop ancien : affichage simplement moins net
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Command command = CommandChannel.Parse(args);
            bool firstInstance;
            using (new Mutex(true, AppInfo.MutexName, out firstInstance))
            {
                if (!firstInstance)
                {
                    SendToRunningInstance(command);
                    return;
                }
                if (command == Command.Quit) return;   // rien à quitter

                Application.ThreadException += (s, e) =>
                {
                    Log.Error("Erreur inattendue", e.Exception);
                    MessageBox.Show(e.Exception.Message, AppInfo.Name + " — erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Plantage : " + e.ExceptionObject);

                using (var app = new TrayApp())
                {
                    app.Start(command);
                    // Quitté pendant la fenêtre de réglages du premier lancement : ne pas tourner sans icône
                    if (!app.Exited) Application.Run(app);
                }
            }
        }

        /// <summary>AudioToggle tourne déjà : on lui transmet la commande, puis on s'arrête.</summary>
        static void SendToRunningInstance(Command command)
        {
            // --quit (installateur) : si l'instance ne répond pas, c'est qu'elle est déjà en train de se fermer
            if (CommandChannel.Send(command) || command == Command.Quit) return;
            MessageBox.Show("AudioToggle est déjà lancé : son icône est dans la zone de notification, à droite de la barre des tâches.",
                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
