#if TESTTOOLS
// Outils de vérification, compilés seulement dans la version de test : build.cmd test
// (AudioToggleTest.exe). Exemple : AudioToggleTest.exe --list
//
// Ils tournent avant la vérification « une seule instance » : ils ne touchent pas à
// l'AudioToggle installé et en cours d'exécution.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AudioToggle
{
    static class TestTools
    {
        static readonly ERole[] Roles = { ERole.eConsole, ERole.eMultimedia, ERole.eCommunications };
        static readonly int[] AppIconFileSizes = { 16, 20, 24, 32, 40, 48, 64, 256 };

        /// <summary>Exécute l'outil demandé ; false si les arguments ne sont pas un outil de test.</summary>
        public static bool Run(string[] args)
        {
            if (args.Length == 0 || !args[0].StartsWith("--")) return false;
            try { Console.OutputEncoding = Encoding.UTF8; } catch (Exception) { }   // console sans UTF-8 : accents abîmés, sans gravité
            Application.EnableVisualStyles();   // avant de créer la moindre fenêtre
            switch (args[0])
            {
                case "--list": ListDevices(); return true;
                case "--find": FindByName(args[1]); return true;
                case "--noop-set": ReapplyDefaults(); return true;
                case "--guard-test": GuardTest(); return true;
                case "--watch": Watch(args.Length > 1 ? int.Parse(args[1]) : 60); return true;
                case "--icons": WriteIconPreview(args[1]); return true;
                case "--ico": WriteAppIconFile(args[1]); return true;
                case "--check-update": CheckUpdate(); return true;
                case "--download-update": DownloadUpdate(); return true;
                case "--overlay-test": OverlayTest(args[1]); return true;
                case "--popup": WritePopupPreviews(args[1], args[2]); return true;
                case "--form": WriteFormPreview(new SettingsForm(new Config()), args[1]); return true;
                case "--prompt": WriteFormPreview(new UpdatePromptForm(FakeRelease()), args[1]); return true;
            }
            return false;
        }

        /// <summary>Liste les sorties et la sortie par défaut de chaque rôle.</summary>
        static void ListDevices()
        {
            foreach (AudioDevice d in AudioApi.GetOutputDevices())
                Console.WriteLine("{0} | {1}", d.Active ? "actif  " : "absent ", d.Name);
            foreach (ERole role in Roles)
            {
                string id = AudioApi.GetDefaultOutputId(role);
                Console.WriteLine("Défaut {0}: {1}", role, id == null ? "(aucun)" : AudioApi.GetDeviceName(id));
            }
        }

        /// <summary>Id de la sortie branchée qui porte ce nom (ce que fait AudioToggle quand Windows change un identifiant).</summary>
        static void FindByName(string name)
        {
            string id = AudioApi.FindActiveOutputByName(name);
            Console.WriteLine(id ?? "(aucune, ou plusieurs)");
        }

        /// <summary>Réapplique pour chaque rôle la sortie DÉJÀ par défaut : vérifie IPolicyConfig sans rien changer.</summary>
        static void ReapplyDefaults()
        {
            foreach (ERole role in Roles)
            {
                string id = AudioApi.GetDefaultOutputId(role);
                if (id == null) { Console.WriteLine("{0}: aucun périphérique", role); continue; }
                int hr = AudioApi.SetDefaultForRole(id, role);
                string after = AudioApi.GetDefaultOutputId(role);
                Console.WriteLine("{0}: hr=0x{1:X8} inchangé={2}", role, hr, after == id);
            }
        }

        /// <summary>
        /// Vérifie OutputWatch (qui a changé la sortie ?) sur des situations jouées d'avance,
        /// sans toucher au son. Code de sortie 1 en cas d'échec.
        /// </summary>
        static void GuardTest()
        {
            DateTime t = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            HashSet<string> both = Ids("ecran", "casque");
            HashSet<string> headsetOnly = Ids("casque");
            int failures = 0;
            OutputWatch w;

            w = new OutputWatch("ecran", both, t);
            failures += Expect("rien ne bouge", w.Observe("ecran", both, t.AddSeconds(1.5)), DefaultChange.None);

            w = new OutputWatch("ecran", both, t);
            w.Observe("ecran", both, t.AddSeconds(1.5));
            failures += Expect("choisie dans Windows", w.Observe("casque", both, t.AddSeconds(3)), DefaultChange.ByUser);

            w = new OutputWatch("ecran", both, t);
            failures += Expect("écran éteint", w.Observe("casque", headsetOnly, t.AddSeconds(1.5)), DefaultChange.ByWindows);

            w = new OutputWatch("casque", headsetOnly, t);
            failures += Expect("écran rallumé", w.Observe("casque", both, t.AddSeconds(1.5)), DefaultChange.None);
            failures += Expect("Windows bascule 5 s après", w.Observe("ecran", both, t.AddSeconds(6.5)), DefaultChange.ByWindows);

            w = new OutputWatch("casque", headsetOnly, t);
            w.Observe("casque", both, t.AddSeconds(1.5));
            w.Observe("casque", both, t.AddSeconds(9));
            failures += Expect("changée 15 s après un branchement", w.Observe("ecran", both, t.AddSeconds(16.5)), DefaultChange.ByUser);

            w = new OutputWatch("ecran", both, t);
            failures += Expect("sortie de veille (2 h)", w.Observe("casque", both, t.AddHours(2)), DefaultChange.ByWindows);

            w = new OutputWatch("ecran", both, t);
            failures += Expect("horloge reculée", w.Observe("casque", both, t.AddMinutes(-1)), DefaultChange.ByWindows);

            w = new OutputWatch("ecran", both, t);
            failures += Expect("plus aucune sortie", w.Observe(null, Ids(), t.AddSeconds(1.5)), DefaultChange.ByWindows);

            w = new OutputWatch("ecran", both, t);
            w.NoteOwnSwitch("casque");
            failures += Expect("bascule par AudioToggle", w.Observe("casque", both, t.AddSeconds(1.5)), DefaultChange.None);

            w = new OutputWatch("ecran", both, t);
            failures += Expect("majuscules ignorées", w.Observe("ECRAN", Ids("ECRAN", "CASQUE"), t.AddSeconds(1.5)), DefaultChange.None);

            Console.WriteLine(failures == 0 ? "Tout est bon." : failures + " échec(s).");
            Environment.ExitCode = failures == 0 ? 0 : 1;
        }

        static HashSet<string> Ids(params string[] ids)
        {
            return new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        }

        static int Expect(string what, DefaultChange got, DefaultChange expected)
        {
            Console.WriteLine("{0} {1} : {2}", got == expected ? "ok    " : "ÉCHEC ", what, got == expected ? got.ToString() : got + " au lieu de " + expected);
            return got == expected ? 0 : 1;
        }

        /// <summary>
        /// Affiche en direct, pendant ce nombre de secondes, les sorties branchées ou débranchées
        /// et qui change la sortie par défaut (comme AudioToggle le voit), sans rien changer.
        /// </summary>
        static void Watch(int seconds)
        {
            var w = new OutputWatch(AudioApi.GetDefaultOutputId(ERole.eConsole), AudioApi.GetActiveOutputIds() ?? Ids(), DateTime.UtcNow);
            Console.WriteLine("{0:HH:mm:ss}  sortie par défaut : {1}", DateTime.Now, DeviceLabel(w.DefaultId));
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end)
            {
                Thread.Sleep(Timings.StatePollInterval);
                string current = AudioApi.GetDefaultOutputId(ERole.eConsole);
                HashSet<string> active = AudioApi.GetActiveOutputIds();
                if (active == null) { Console.WriteLine("Windows ne répond pas"); continue; }
                DefaultChange change = w.Observe(current, active, DateTime.UtcNow);
                if (w.DevicesChanged)
                    Console.WriteLine("{0:HH:mm:ss}  sorties branchées : {1}", DateTime.Now, string.Join(", ", new List<string>(active).ConvertAll(DeviceLabel)));
                if (change != DefaultChange.None)
                    Console.WriteLine("{0:HH:mm:ss}  sortie par défaut -> {1} ({2})", DateTime.Now, DeviceLabel(current),
                        change == DefaultChange.ByWindows ? "par Windows : AudioToggle remettrait la sortie choisie" : "par l'utilisateur : elle devient la sortie choisie");
            }
        }

        static string DeviceLabel(string id)
        {
            return id == null ? "(aucune)" : AudioApi.GetDeviceName(id) ?? id;
        }

        /// <summary>Interroge GitHub et affiche la dernière release.</summary>
        static void CheckUpdate()
        {
            Console.WriteLine("Version installée : " + Updater.FormatVersion(Updater.CurrentVersion));
            try
            {
                ReleaseInfo r = Updater.GetLatest();
                if (r == null) Console.WriteLine("Aucune release publiée.");
                else Console.WriteLine("Dernière release : {0} ({1}) asset={2} taille={3} sha256={4}",
                    Updater.FormatVersion(r.Version), r.Tag, r.AssetName, r.AssetSize, r.Sha256 ?? "-");
            }
            catch (Exception ex) { Console.WriteLine("Erreur : " + ex.Message); }
            Console.WriteLine("Tag v2.10 -> " + Updater.ParseTag("v2.10") + " ; 1.0.1 > 1.0.0 : " + (Updater.ParseTag("v1.0.1") > Updater.ParseTag("v1.0.0")));
        }

        /// <summary>Télécharge et vérifie l'installateur de la dernière release, sans le lancer, puis le supprime.</summary>
        static void DownloadUpdate()
        {
            try
            {
                ReleaseInfo r = Updater.GetLatest();
                if (r == null) { Console.WriteLine("Aucune release publiée."); return; }
                string path = Updater.Download(r);
                Console.WriteLine("Téléchargé et vérifié : {0} ({1} octets)", path, new FileInfo(path).Length);

                r.Sha256 = null;
                try { Updater.Download(r); Console.WriteLine("ÉCHEC : téléchargement accepté sans empreinte"); }
                catch (UpdateException ex) { Console.WriteLine("Sans empreinte : refusé (« " + ex.Message + " »)"); }
            }
            catch (Exception ex) { Console.WriteLine("Erreur : " + ex.Message); }
            finally { Updater.DeleteOldDownloads(); }
        }

        static ReleaseInfo FakeRelease()
        {
            return new ReleaseInfo
            {
                Version = new Version(9, 9, 9),
                Tag = "v9.9.9",
                Notes = "Correction de la bascule au démarrage.\nNouvelle option dans le menu.",
            };
        }

        /// <summary>Affiche un vrai bouton de barre des tâches 3,5 s et capture le bas de l'écran.</summary>
        static void OverlayTest(string pngPath)
        {
            var button = new TaskbarButton();
            button.Show();
            using (var set = IconSet.Create(Output.Headset))
            {
                button.SetState(set.Button, set.Overlay, "test", "AudioToggle TEST");
                Console.WriteLine("init : " + button.InitError + " | apartment=" + Thread.CurrentThread.GetApartmentState());
                Console.WriteLine("après SetState : " + button.LastOverlayResult);
                var timer = new System.Windows.Forms.Timer { Interval = 3500 };
                timer.Tick += (s, e) =>
                {
                    Console.WriteLine("après 3,5 s : " + button.LastOverlayResult);
                    Rectangle screen = Screen.PrimaryScreen.Bounds;
                    using (var bmp = new Bitmap(screen.Width, 48))
                    {
                        using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(screen.Left, screen.Bottom - 48, 0, 0, bmp.Size);
                        bmp.Save(pngPath, ImageFormat.Png);
                    }
                    timer.Stop();
                    button.ForceClose();
                    Application.ExitThread();
                };
                timer.Start();
                Application.Run();
            }
        }

        static void WritePopupPreviews(string switchPng, string missingPng)
        {
            Toast.RenderPreview(switchPng, "Casque", "Haut-parleurs (Logitech PRO X Wireless Gaming Headset)", Output.Headset);
            Toast.RenderPreview(missingPng, "Casque non connecté", "« Casque (Q53) » n'est pas branché ou est désactivé.", Output.Headset);
        }

        /// <summary>Rendu d'une fenêtre dans une image PNG, sans l'afficher à l'écran.</summary>
        static void WriteFormPreview(Form form, string pngPath)
        {
            using (form)
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-5000, -5000);
                form.ShowInTaskbar = false;
                form.Show();
                Application.DoEvents();
                using (var bmp = new Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(pngPath, ImageFormat.Png);
                }
                form.Close();
            }
        }

        /// <summary>Planche des icônes (zone de notification sur fond sombre et clair, et icône de l'app), agrandie 4 fois.</summary>
        static void WriteIconPreview(string pngPath)
        {
            int[] sizes = { 16, 20, 24, 32 };
            Output[] outputs = { Output.Speakers, Output.Headset, Output.Other };
            const int cell = 40;
            const int zoom = 4;
            int cols = sizes.Length * outputs.Length + 1;
            using (var img = new Bitmap(cols * cell, 2 * cell, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(img))
                {
                    for (int row = 0; row < 2; row++)
                    {
                        bool light = row == 1;
                        using (var background = new SolidBrush(light ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32)))
                            g.FillRectangle(background, 0, row * cell, img.Width, cell);
                        int col = 0;
                        foreach (int size in sizes)
                            foreach (Output output in outputs)
                            {
                                Color color = Palette.Tray(light, output == Output.Other);
                                using (Bitmap b = IconFactory.RenderOutputGlyph(output, size, color))
                                    g.DrawImageUnscaled(b, col * cell + (cell - size) / 2, row * cell + (cell - size) / 2);
                                col++;
                            }
                        using (Bitmap appIcon = IconFactory.RenderAppIcon(32))
                            g.DrawImageUnscaled(appIcon, col * cell + 4, row * cell + 4);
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
                    big.Save(pngPath, ImageFormat.Png);
                }
            }
        }

        /// <summary>Fichier AudioToggle.ico (icône de l'exe et de l'installateur), images PNG de 16 à 256 px.</summary>
        static void WriteAppIconFile(string icoPath)
        {
            var images = new List<byte[]>();
            foreach (int size in AppIconFileSizes)
                using (Bitmap bmp = IconFactory.RenderAppIcon(size))
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    images.Add(ms.ToArray());
                }

            using (FileStream fs = File.Create(icoPath))
                IcoFile.Write(fs, AppIconFileSizes, images);
        }
    }
}
#endif
