using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AudioToggle
{
    /// <summary>Dernière version publiée sur GitHub.</summary>
    class ReleaseInfo
    {
        public Version Version;
        public string Tag;
        public string Notes;
        public string AssetName;   // installateur joint à la release, ou null
        public string AssetUrl;
        public long AssetSize;
        public string Sha256;      // empreinte calculée par GitHub, ou null s'il ne la fournit pas
    }

    /// <summary>Erreur de mise à jour, avec un message lisible par l'utilisateur.</summary>
    class UpdateException : Exception
    {
        public UpdateException(string message) : base(message) { }
    }

    /// <summary>Mises à jour : releases du dépôt public GitHub, sans compte ni jeton.</summary>
    static class Updater
    {
        const string ApiBase = "https://api.github.com/repos/" + AppInfo.RepoOwner + "/" + AppInfo.RepoName;
        const string GitHubApiVersion = "2022-11-28";
        const string Sha256Prefix = "sha256:";

        // TLS 1.2, obligatoire pour GitHub : la constante n'existe pas encore dans .NET 4.0
        const SecurityProtocolType Tls12 = (SecurityProtocolType)3072;

        /// <summary>
        /// Options de l'installateur : il ferme AudioToggle (--quit), le met à jour puis le relance
        /// grâce à l'entrée [Run] d'installer\AudioToggle.iss (ne jamais y ajouter skipifsilent).
        /// </summary>
        public const string SilentInstallArgs = "/SILENT /SUPPRESSMSGBOXES /NOCANCEL /NORESTART";

        public static Version CurrentVersion
        {
            get { return Normalize(typeof(Updater).Assembly.GetName().Version); }
        }

        /// <summary>« 1.2.3 »</summary>
        public static string FormatVersion(Version v)
        {
            return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
        }

        static Version Normalize(Version v)
        {
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        /// <summary>« v1.2.3 » -> 1.2.3 ; null si le nom n'est pas un numéro de version.</summary>
        public static Version ParseTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string t = tag.Trim().TrimStart('v', 'V');
            if (t.IndexOf('.') < 0) t += ".0";
            Version v;
            return Version.TryParse(t, out v) ? Normalize(v) : null;
        }

        // ---- Requêtes HTTP ----

        static HttpWebRequest CreateRequest(string url, string accept)
        {
            ServicePointManager.SecurityProtocol |= Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = AppInfo.Name + "/" + FormatVersion(CurrentVersion);
            request.Accept = accept;
            request.Headers["X-GitHub-Api-Version"] = GitHubApiVersion;
            request.Timeout = Timings.HttpTimeout;
            request.ReadWriteTimeout = Timings.HttpReadWriteTimeout;
            return request;
        }

        static int StatusOf(WebException ex)
        {
            var response = ex.Response as HttpWebResponse;
            return response == null ? 0 : (int)response.StatusCode;
        }

        static string GetJson(string url)
        {
            using (var response = (HttpWebResponse)CreateRequest(url, "application/vnd.github+json").GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        /// <summary>Traduit une erreur réseau en message compréhensible.</summary>
        static UpdateException ToUserError(WebException ex)
        {
            int status = StatusOf(ex);
            if (status == 403 || status == 429)
                return new UpdateException("GitHub limite le nombre de vérifications : réessaie dans une heure.");
            if (status == 404)
                return new UpdateException("Le dépôt " + AppInfo.RepoOwner + "/" + AppInfo.RepoName + " est introuvable sur GitHub (renommé ou redevenu privé ?).");
            if (status != 0)
                return new UpdateException("GitHub a répondu avec une erreur (" + status + ").");
            return new UpdateException("Impossible de joindre GitHub : " + ex.Message);
        }

        static string GetString(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v != null ? Convert.ToString(v) : null;
        }

        // ---- Dernière version ----

        /// <summary>Dernière version publiée, ou null s'il n'y en a encore aucune. Lève UpdateException.</summary>
        public static ReleaseInfo GetLatest()
        {
            string json;
            try { json = GetJson(ApiBase + "/releases/latest"); }
            catch (WebException ex)
            {
                if (StatusOf(ex) != 404) throw ToUserError(ex);
                // 404 : soit aucune release, soit dépôt introuvable. On distingue les deux.
                try { GetJson(ApiBase); }
                catch (WebException ex2) { throw ToUserError(ex2); }
                return null;
            }
            return ParseRelease(json);
        }

        static ReleaseInfo ParseRelease(string json)
        {
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new UpdateException("Réponse de GitHub illisible.");

            var release = new ReleaseInfo
            {
                Tag = GetString(root, "tag_name"),
                Notes = GetString(root, "body") ?? "",
            };
            release.Version = ParseTag(release.Tag);
            if (release.Version == null)
                throw new UpdateException("La dernière release (« " + release.Tag + " ») n'a pas un numéro de version valide.");

            object assets;
            if (root.TryGetValue("assets", out assets)) FindInstallerAsset(release, assets as object[]);
            return release;
        }

        /// <summary>Repère l'installateur (AudioToggle-Setup….exe) parmi les fichiers joints à la release.</summary>
        static void FindInstallerAsset(ReleaseInfo release, object[] assets)
        {
            if (assets == null) return;
            foreach (object o in assets)
            {
                var asset = o as Dictionary<string, object>;
                string name = GetString(asset, "name");
                if (name == null
                    || !name.StartsWith(AppInfo.InstallerPrefix, StringComparison.OrdinalIgnoreCase)
                    || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                release.AssetName = Path.GetFileName(name);
                release.AssetUrl = GetString(asset, "url");
                long size;
                if (long.TryParse(GetString(asset, "size"), out size)) release.AssetSize = size;
                string digest = GetString(asset, "digest");
                if (digest != null && digest.StartsWith(Sha256Prefix, StringComparison.OrdinalIgnoreCase))
                    release.Sha256 = digest.Substring(Sha256Prefix.Length).ToLowerInvariant();
                return;
            }
        }

        // ---- Téléchargement ----

        /// <summary>
        /// Télécharge l'installateur dans %TEMP%\AudioToggle-Update et vérifie son empreinte.
        /// Renvoie son chemin. Lève UpdateException (le fichier est alors supprimé).
        /// </summary>
        public static string Download(ReleaseInfo release)
        {
            if (release.AssetUrl == null)
                throw new UpdateException("La version " + FormatVersion(release.Version) + " ne contient pas d'installateur.");
            // Sans empreinte, impossible de vérifier le fichier : on refuse plutôt que d'installer à l'aveugle.
            if (release.Sha256 == null)
                throw new UpdateException("GitHub n'a pas fourni l'empreinte de l'installateur : mise à jour refusée par sécurité.");

            Directory.CreateDirectory(AppInfo.DownloadFolder);
            string path = Path.Combine(AppInfo.DownloadFolder, release.AssetName);
            bool ok = false;
            try
            {
                string hash;
                long size;
                // L'API répond par une redirection vers l'adresse de téléchargement, suivie automatiquement
                using (var response = (HttpWebResponse)CreateRequest(release.AssetUrl, "application/octet-stream").GetResponse())
                using (Stream input = response.GetResponseStream())
                using (FileStream output = File.Create(path))
                    hash = CopyAndHash(input, output, out size);

                if (release.AssetSize > 0 && size != release.AssetSize)
                    throw new UpdateException("Le téléchargement est incomplet.");
                if (hash != release.Sha256)
                    throw new UpdateException("Le fichier téléchargé est abîmé (empreinte différente).");

                Log.Write("Téléchargé " + release.AssetName + " (" + size + " octets, sha256 " + hash + ", vérifiée)");
                ok = true;
                return path;
            }
            catch (WebException ex) { throw ToUserError(ex); }
            finally { if (!ok) TryDelete(path); }
        }

        /// <summary>Copie input dans output et renvoie l'empreinte SHA-256 (hexadécimal minuscule).</summary>
        static string CopyAndHash(Stream input, Stream output, out long size)
        {
            using (SHA256 sha = SHA256.Create())
            {
                var buffer = new byte[81920];
                size = 0;
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    sha.TransformBlock(buffer, 0, n, null, 0);
                    size += n;
                }
                sha.TransformFinalBlock(buffer, 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>Supprime les installateurs déjà utilisés (appelé quand aucune mise à jour n'est en cours).</summary>
        public static void DeleteOldDownloads()
        {
            try
            {
                if (Directory.Exists(AppInfo.DownloadFolder)) Directory.Delete(AppInfo.DownloadFolder, true);
            }
            catch (Exception ex) { Log.Error("Nettoyage des installateurs téléchargés", ex); }
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) { Log.Error("Suppression de " + path, ex); }
        }
    }
}
