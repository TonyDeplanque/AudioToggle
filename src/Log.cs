using System;
using System.IO;
using System.Text;

namespace AudioToggle
{
    /// <summary>Journal de l'app : %APPDATA%\AudioToggle\AudioToggle.log (voir README.md).</summary>
    static class Log
    {
        const long MaxSize = 200 * 1024;   // au-delà, le journal repart de zéro
        static readonly object writeLock = new object();

        public static string FilePath
        {
            get { return Path.Combine(AppInfo.SettingsFolder, "AudioToggle.log"); }
        }

        public static void Write(string message)
        {
            try
            {
                lock (writeLock)
                {
                    Directory.CreateDirectory(AppInfo.SettingsFolder);
                    var file = new FileInfo(FilePath);
                    if (file.Exists && file.Length > MaxSize) file.Delete();
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (Exception)
            {
                // Le journal ne doit jamais faire échouer l'app (disque plein, fichier verrouillé…)
            }
        }

        /// <summary>Note une erreur : « contexte : erreur — Type: message ».</summary>
        public static void Error(string context, Exception ex)
        {
            Write(context + " : erreur — " + ex.GetType().Name + ": " + ex.Message);
        }
    }
}
