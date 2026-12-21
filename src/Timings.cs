using System;

namespace AudioToggle
{
    /// <summary>Durées utilisées par l'app, en millisecondes sauf mention contraire.</summary>
    static class Timings
    {
        // Suivi des changements de sortie faits ailleurs (paramètres de Windows, branchement…)
        public const int StatePollInterval = 1500;

        // Sortie gardée (OutputWatch) : un changement de sortie par défaut dans les 10 s qui
        // suivent un branchement, un débranchement ou une sortie de veille vient de Windows.
        public static readonly TimeSpan WindowsSwitchDelay = TimeSpan.FromSeconds(10);
        // Plus de 10 s entre deux passages du minuteur (prévu toutes les 1,5 s) : le PC était en veille.
        public static readonly TimeSpan SleepGap = TimeSpan.FromSeconds(10);

        // Mises à jour : première vérification peu après le démarrage (le réseau n'est pas
        // toujours prêt à l'ouverture de session), puis le minuteur repasse toutes les 30 min
        // et vérifie si la dernière vérification réussie date de plus de 24 h.
        public const int FirstUpdateCheckDelay = 30 * 1000;
        public const int UpdateTimerInterval = 30 * 60 * 1000;
        public static readonly TimeSpan AutoUpdateCheckEvery = TimeSpan.FromHours(24);

        // Durée d'affichage des popups
        public const int ToastSwitch = 1800;
        public const int ToastDeviceMissing = 3000;
        public const int ToastMessage = 4000;
        public const int ToastSearching = 2500;
        public const int ToastDownloading = 120 * 1000;

        // Requêtes vers GitHub
        public const int HttpTimeout = 20 * 1000;
        public const int HttpReadWriteTimeout = 60 * 1000;

        // Envoi d'une commande à l'instance en cours : juste après son lancement, elle n'écoute
        // pas encore ; on réessaie 20 fois toutes les 100 ms (2 s en tout).
        public const int CommandSendRetries = 20;
        public const int CommandSendRetryDelay = 100;
    }
}
