// Version d'AudioToggle : c'est le SEUL endroit à modifier pour publier une nouvelle version.
//
// - tools\get-version.ps1 la lit (pour release.cmd et le workflow GitHub) ;
// - le compilateur en fait aussi la version du fichier AudioToggle.exe (pas besoin
//   d'AssemblyFileVersion), que lit l'installateur.
//
// Format : X.Y.Z.0 (le dernier nombre reste toujours à 0).

[assembly: System.Reflection.AssemblyTitle("AudioToggle")]
[assembly: System.Reflection.AssemblyDescription("Bascule en un clic entre haut-parleurs et casque")]
[assembly: System.Reflection.AssemblyProduct("AudioToggle")]
[assembly: System.Reflection.AssemblyVersion("1.0.4.0")]
