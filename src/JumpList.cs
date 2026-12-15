using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AudioToggle
{
    /// <summary>
    /// Menu du clic droit sur le bouton de la barre des tâches (« jump list »).
    /// Chaque entrée relance l'exe avec une commande, transmise à l'instance en cours (CommandChannel).
    /// </summary>
    static class JumpList
    {
        static readonly PropertyKey PKEY_Title = new PropertyKey(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2);
        static readonly PropertyKey PKEY_AppUserModel_IsDestListSeparator = new PropertyKey(new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 6);

        /// <summary>Recrée le menu. Lève une exception en cas d'échec (sans gravité : l'appelant la note).</summary>
        public static void Update(Config cfg, bool autoStart)
        {
            string exe = Application.ExecutablePath;
            Directory.CreateDirectory(AppInfo.CacheFolder);
            string speakersIcon = SaveIcon("speakers.ico", Output.Speakers);
            string headsetIcon = SaveIcon("headset.ico", Output.Headset);
            string soundIcon = Path.Combine(Environment.SystemDirectory, "SndVol.exe");

            var links = new List<object>
            {
                MakeTask(exe, Command.Speakers, Texts.Speakers, cfg.SpeakersName, speakersIcon),
                MakeTask(exe, Command.Headset, Texts.Headset, cfg.HeadsetName, headsetIcon),
                MakeSeparator(),
                MakeTask(exe, Command.Settings, Texts.ChooseDevices, "", exe),
                MakeTask(exe, Command.Sound, Texts.WindowsSoundSettings, "", soundIcon),
                MakeTask(exe, Command.Notify,
                    cfg.ShowNotifications ? "Désactiver la notification à chaque bascule" : "Activer la notification à chaque bascule", "", exe),
                MakeTask(exe, Command.AutoStart,
                    autoStart ? "Ne plus lancer au démarrage de Windows" : Texts.StartWithWindows, "", exe),
                MakeSeparator(),
                MakeTask(exe, Command.Quit, "Quitter AudioToggle", "", exe),
            };

            var tasks = (IObjectCollection)new EnumerableObjectCollectionCom();
            var list = (ICustomDestinationList)new DestinationListCom();
            try
            {
                foreach (object link in links) tasks.AddObject(link);
                uint minSlots;
                object removed;
                Guid iid = typeof(IObjectArray).GUID;
                list.BeginList(out minSlots, ref iid, out removed);
                Com.Release(removed);
                list.AddUserTasks((IObjectArray)tasks);
                list.CommitList();
            }
            finally
            {
                foreach (object link in links) Com.Release(link);
                Com.Release(list);
                Com.Release(tasks);
            }
        }

        /// <summary>Enregistre l'icône du bouton pour cette sortie ; renvoie son chemin (celui de l'exe en cas d'échec).</summary>
        static string SaveIcon(string fileName, Output output)
        {
            string path = Path.Combine(AppInfo.CacheFolder, fileName);
            try
            {
                using (System.Drawing.Icon icon = IconFactory.MakeButtonIcon(output))
                using (FileStream fs = File.Create(path))
                    icon.Save(fs);
                return path;
            }
            catch (Exception ex)
            {
                Log.Error("Icône du menu du bouton", ex);
                return Application.ExecutablePath;
            }
        }

        static object MakeTask(string exe, Command command, string title, string description, string iconPath)
        {
            var link = (IShellLinkW)new ShellLinkCom();
            link.SetPath(exe);
            link.SetArguments(CommandChannel.Arg(command));
            link.SetWorkingDirectory(Path.GetDirectoryName(exe));
            link.SetIconLocation(iconPath, 0);
            if (description != "") link.SetDescription(description);
            SetTitle(link, title);
            return link;
        }

        static object MakeSeparator()
        {
            var link = (IShellLinkW)new ShellLinkCom();
            var store = (IPropertyStore)link;
            PropertyKey key = PKEY_AppUserModel_IsDestListSeparator;
            var value = new PropVariant { vt = PropVariant.VT_BOOL, p1 = new IntPtr(PropVariant.VARIANT_TRUE) };
            store.SetValue(ref key, ref value);   // codes de retour ignorés : au pire, pas de séparateur
            store.Commit();
            return link;
        }

        static void SetTitle(object link, string title)
        {
            var store = (IPropertyStore)link;
            PropertyKey key = PKEY_Title;
            var value = new PropVariant { vt = PropVariant.VT_LPWSTR, p1 = Marshal.StringToCoTaskMemUni(title) };
            try
            {
                store.SetValue(ref key, ref value);   // codes de retour ignorés : au pire, entrée sans titre
                store.Commit();
            }
            finally { NativeMethods.PropVariantClear(ref value); }
        }
    }
}
