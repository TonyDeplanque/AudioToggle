namespace AudioToggle
{
    /// <summary>Sortie audio active, du point de vue d'AudioToggle.</summary>
    enum Output
    {
        Speakers,   // les « haut-parleurs » choisis dans les réglages
        Headset,    // le « casque » choisi dans les réglages
        Other,      // une autre sortie, ou aucune
    }

    /// <summary>Textes affichés à plusieurs endroits (menu, menu du bouton, réglages, popups).</summary>
    static class Texts
    {
        public const string Speakers = "Haut-parleurs";
        public const string Headset = "Casque";
        public const string OtherOutput = "Sortie";
        public const string NotChosen = "(non choisi)";
        public const string ChooseDevices = "Choisir les périphériques…";
        public const string WindowsSoundSettings = "Paramètres son de Windows";
        public const string StartWithWindows = "Lancer au démarrage de Windows";

        public static string Label(Output output)
        {
            switch (output)
            {
                case Output.Speakers: return Speakers;
                case Output.Headset: return Headset;
                default: return OtherOutput;
            }
        }
    }
}
