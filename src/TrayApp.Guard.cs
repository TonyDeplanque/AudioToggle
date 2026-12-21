using System;
using System.Collections.Generic;

namespace AudioToggle
{
    /// <summary>
    /// Sortie gardée : remet la sortie choisie quand Windows la change tout seul.
    ///
    /// Quand une sortie disparaît (écran éteint ou en veille, PC en veille, casque débranché…),
    /// Windows envoie le son ailleurs ; quand elle revient, il ne le remet pas toujours dessus.
    /// AudioToggle retient donc la sortie choisie (cfg.ChosenOutput) et la remet dès qu'elle est
    /// de nouveau branchée. Une sortie choisie hors d'AudioToggle (paramètres de Windows, menu du
    /// volume…) devient la sortie choisie. Qui a changé la sortie : voir OutputWatch.
    /// Option « Remettre la sortie si Windows la change » (cfg.KeepChosenOutput).
    /// </summary>
    partial class TrayApp
    {
        OutputWatch watch;
        bool restoreFailed;   // dernier essai raté : on ne réessaie que quand quelque chose bouge

        void StartGuard()
        {
            watch = new OutputWatch(AudioApi.GetDefaultOutputId(ERole.eConsole),
                AudioApi.GetActiveOutputIds() ?? new HashSet<string>(), DateTime.UtcNow);
            // Rien de retenu (première fois, ou version précédente) : on garde la sortie actuelle.
            // Sinon, la sortie retenue sera remise au premier passage si Windows l'a changée
            // pendant qu'AudioToggle ne tournait pas (écran pas encore prêt au démarrage…).
            if (cfg.ChosenOutput == Output.Other) SetChosenOutput(OutputOfRepaired(watch.DefaultId));
        }

        /// <summary>Repart de la sortie actuelle, qui devient la sortie choisie (après un changement des réglages).</summary>
        void ResetGuard()
        {
            HashSet<string> active = AudioApi.GetActiveOutputIds() ?? new HashSet<string>();
            watch.Reset(AudioApi.GetDefaultOutputId(ERole.eConsole), active, DateTime.UtcNow);
            SetChosenOutput(OutputOfRepaired(watch.DefaultId));
        }

        void SetChosenOutput(Output output)
        {
            if (cfg.ChosenOutput == output) return;
            cfg.ChosenOutput = output;
            SaveConfig();
        }

        /// <summary>L'utilisateur vient de passer sur cette sortie avec AudioToggle.</summary>
        void RememberChoice(Output target)
        {
            SetChosenOutput(target);
            restoreFailed = false;
            watch.NoteOwnSwitch(AudioApi.GetDefaultOutputId(ERole.eConsole));
        }

        /// <summary>Appelé par le minuteur : remet la sortie choisie si Windows l'a changée tout seul.</summary>
        void GuardOutput()
        {
            // La sortie par défaut d'abord : Windows la change APRÈS avoir vu une sortie apparaître
            // ou disparaître. Lues dans cet ordre, on voit toujours la cause en même temps que l'effet.
            string current = AudioApi.GetDefaultOutputId(ERole.eConsole);
            HashSet<string> active = AudioApi.GetActiveOutputIds();
            if (active == null) return;   // Windows ne répond pas : on verra au prochain passage
            string previous = watch.DefaultId;
            DefaultChange change = watch.Observe(current, active, DateTime.UtcNow);
            if (!cfg.KeepChosenOutput || !cfg.IsComplete) return;

            // Chercher une sortie revenue sous un nouvel identifiant seulement quand quelque chose
            // a bougé : ça passe en revue toutes les sorties, trop long pour chaque passage.
            bool somethingMoved = change != DefaultChange.None || watch.DevicesChanged;
            Output output = somethingMoved ? OutputOfRepaired(current) : OutputOf(current);

            if (change == DefaultChange.ByUser)
            {
                Log.Write("Sortie changée hors d'AudioToggle : " + Describe(previous) + " -> " + Describe(current) + ", c'est elle qu'on garde");
                SetChosenOutput(output);
                return;
            }
            if (change == DefaultChange.ByWindows)
                Log.Write("Sortie changée par Windows (sortie branchée ou débranchée, ou sortie de veille) : " + Describe(previous) + " -> " + Describe(current));

            Output chosen = cfg.ChosenOutput;
            if (chosen == Output.Other || output == chosen) return;
            if (restoreFailed && !somethingMoved) return;
            if (somethingMoved) RepairDevice(chosen);
            string id = cfg.IdOf(chosen);
            if (!AudioApi.IsActive(id)) return;   // pas encore revenue : on la remettra dès qu'elle sera branchée
            RestoreChosenOutput(chosen, id);
        }

        void RestoreChosenOutput(Output chosen, string id)
        {
            try { AudioApi.SetDefaultOutput(id, cfg.IncludeCommunications); }
            catch (Exception ex)
            {
                // Pas de nouvel essai toutes les 1,5 s (ni d'erreur affichée à chaque fois)
                restoreFailed = true;
                ShowError("Impossible de remettre la sortie audio", ex);
                return;
            }
            restoreFailed = false;
            watch.NoteOwnSwitch(AudioApi.GetDefaultOutputId(ERole.eConsole));
            Log.Write(Texts.Label(chosen) + " remis : « " + cfg.NameOf(chosen) + " »");
            if (cfg.ShowNotifications) Toast.Show(Texts.Label(chosen) + " remis", cfg.NameOf(chosen), chosen, Timings.ToastSwitch);
            UpdateState(true);
        }

        void ToggleKeepChosenOutput()
        {
            cfg.KeepChosenOutput = !cfg.KeepChosenOutput;
            if (cfg.KeepChosenOutput) ResetGuard();   // on garde la sortie actuelle
            SaveConfig();
        }

        /// <summary>Nom d'une sortie pour le journal.</summary>
        static string Describe(string id)
        {
            return id == null ? "aucune" : "« " + (AudioApi.GetDeviceName(id) ?? id) + " »";
        }
    }
}
