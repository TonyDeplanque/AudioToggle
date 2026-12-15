using System;
using System.Collections.Generic;
using System.Threading;

namespace AudioToggle
{
    /// <summary>
    /// Commandes qu'on peut donner à AudioToggle en lançant l'exe avec « --nom » (ex. --headset).
    /// Sans argument : Toggle. Le menu du bouton (jump list) s'en sert.
    /// </summary>
    enum Command { Toggle, Speakers, Headset, Settings, Sound, Notify, Taskbar, AutoStart, Update, Quit }

    /// <summary>
    /// Transmission d'une commande à l'instance déjà lancée : un événement Windows nommé par
    /// commande (Local\AudioToggle.Cmd.nom), que l'instance en cours écoute.
    /// Les noms ne doivent pas changer : une nouvelle version les envoie à l'ancienne pendant
    /// une mise à jour (--quit, voir installer\AudioToggle.iss).
    /// </summary>
    static class CommandChannel
    {
        static readonly Command[] All = (Command[])Enum.GetValues(typeof(Command));

        static string Name(Command command)
        {
            return command.ToString().ToLowerInvariant();
        }

        /// <summary>Argument de ligne de commande : « --headset »…</summary>
        public static string Arg(Command command)
        {
            return "--" + Name(command);
        }

        static string EventName(Command command)
        {
            return @"Local\" + AppInfo.Name + ".Cmd." + Name(command);
        }

        /// <summary>Commande demandée dans les arguments ; Toggle si aucune n'est reconnue.</summary>
        public static Command Parse(string[] args)
        {
            Command result = Command.Toggle;
            foreach (string arg in args)
                foreach (Command command in All)
                    if (string.Equals(arg, Arg(command), StringComparison.OrdinalIgnoreCase))
                        result = command;
            return result;
        }

        /// <summary>
        /// Envoie la commande à l'instance en cours. Réessaie pendant 2 s : juste après son lancement
        /// (ou pendant sa fermeture), l'instance n'écoute pas. Renvoie false si elle n'a pas pu être jointe.
        /// </summary>
        public static bool Send(Command command)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting(EventName(command))) ev.Set();
                    return true;
                }
                catch (WaitHandleCannotBeOpenedException)
                {
                    if (attempt >= Timings.CommandSendRetries) return false;
                    Thread.Sleep(Timings.CommandSendRetryDelay);
                }
                catch (Exception ex)
                {
                    Log.Error("Envoi de la commande " + Arg(command), ex);
                    return false;
                }
            }
        }

        /// <summary>
        /// Écoute toutes les commandes : run est appelé sur le fil de l'interface (ui).
        /// Disposer le résultat arrête l'écoute.
        /// </summary>
        public static IDisposable Listen(SynchronizationContext ui, Action<Command> run)
        {
            return new Listener(ui, run);
        }

        sealed class Listener : IDisposable
        {
            readonly List<EventWaitHandle> events = new List<EventWaitHandle>();
            readonly List<RegisteredWaitHandle> waits = new List<RegisteredWaitHandle>();
            bool disposed;   // lu et écrit seulement sur le fil de l'interface

            public Listener(SynchronizationContext ui, Action<Command> run)
            {
                foreach (Command command in All)
                {
                    var ev = new EventWaitHandle(false, EventResetMode.AutoReset, EventName(command));
                    events.Add(ev);
                    waits.Add(ThreadPool.RegisterWaitForSingleObject(ev,
                        (state, timedOut) => ui.Post(uiState => { if (!disposed) run(command); }, null),
                        null, Timeout.Infinite, false));
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                foreach (RegisteredWaitHandle wait in waits) wait.Unregister(null);
                foreach (EventWaitHandle ev in events) ev.Dispose();
            }
        }
    }
}
