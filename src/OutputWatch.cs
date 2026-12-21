using System;
using System.Collections.Generic;

namespace AudioToggle
{
    /// <summary>Qui a changé la sortie par défaut depuis le dernier passage ?</summary>
    enum DefaultChange
    {
        None,        // elle n'a pas changé
        ByWindows,   // au moment d'un branchement, d'un débranchement ou d'une sortie de veille
        ByUser,      // sans rien brancher ni débrancher : paramètres de Windows, menu du volume…
    }

    /// <summary>
    /// Suit, passage après passage, la sortie par défaut et les sorties branchées, et dit qui a
    /// changé la sortie par défaut.
    ///
    /// Windows ne change la sortie par défaut de lui-même que lorsqu'une sortie disparaît (écran
    /// éteint ou en veille, casque débranché…) ou apparaît. Un changement qui suit de peu un
    /// branchement, un débranchement ou une sortie de veille vient donc de Windows ; un
    /// changement sans rien de tout ça vient de l'utilisateur.
    ///
    /// Ne parle pas à Windows : on lui donne ce qu'on a lu, avec l'heure (vérifiable avec
    /// AudioToggleTest.exe --guard-test).
    /// </summary>
    class OutputWatch
    {
        string defaultId;
        HashSet<string> activeIds;
        DateTime lastSeenUtc;
        DateTime devicesChangedUtc = DateTime.MinValue;

        public OutputWatch(string defaultId, HashSet<string> activeIds, DateTime nowUtc)
        {
            Reset(defaultId, activeIds, nowUtc);
        }

        /// <summary>Sortie par défaut au dernier passage (null : aucune).</summary>
        public string DefaultId
        {
            get { return defaultId; }
        }

        /// <summary>Une sortie a-t-elle été branchée ou débranchée au dernier passage ?</summary>
        public bool DevicesChanged { get; private set; }

        /// <summary>Repart de cet état, sans rien signaler.</summary>
        public void Reset(string defaultId, HashSet<string> activeIds, DateTime nowUtc)
        {
            this.defaultId = defaultId;
            this.activeIds = activeIds;
            lastSeenUtc = nowUtc;
            DevicesChanged = false;
        }

        public DefaultChange Observe(string defaultId, HashSet<string> activeIds, DateTime nowUtc)
        {
            DevicesChanged = !activeIds.SetEquals(this.activeIds);
            // Long trou entre deux passages (ou horloge reculée) : le PC était en veille, des
            // sorties ont pu disparaître puis revenir sans qu'on le voie.
            TimeSpan sinceLastSeen = nowUtc - lastSeenUtc;
            bool wokeUp = sinceLastSeen > Timings.SleepGap || sinceLastSeen < TimeSpan.Zero;
            if (DevicesChanged || wokeUp) devicesChangedUtc = nowUtc;

            bool changed = !string.Equals(defaultId, this.defaultId, StringComparison.OrdinalIgnoreCase);
            this.defaultId = defaultId;
            this.activeIds = activeIds;
            lastSeenUtc = nowUtc;

            if (!changed) return DefaultChange.None;
            // Plus aucune sortie : seul Windows fait ça
            if (defaultId == null || nowUtc - devicesChangedUtc < Timings.WindowsSwitchDelay) return DefaultChange.ByWindows;
            return DefaultChange.ByUser;
        }

        /// <summary>AudioToggle vient de changer lui-même la sortie par défaut : rien à signaler au prochain passage.</summary>
        public void NoteOwnSwitch(string newDefaultId)
        {
            defaultId = newDefaultId;
        }
    }
}
