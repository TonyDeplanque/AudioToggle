using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AudioToggle
{
    class AudioDevice
    {
        public string Id;
        public string Name;
        public bool Active;
        public bool Missing;   // choisi dans les réglages mais absent de Windows

        public override string ToString()
        {
            if (Missing) return Name + "  (introuvable)";
            if (!Active) return Name + "  (débranché)";
            return Name;
        }

        /// <summary>Deux identifiants désignent-ils le même périphérique ? (faux si le premier est vide)</summary>
        public static bool SameId(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Accès aux sorties audio de Windows.
    ///
    /// Règle des erreurs :
    /// - les lectures ponctuelles (GetDefaultOutputId, GetActiveOutputIds, GetDeviceName, IsActive,
    ///   FindActiveOutputByName) ne lèvent jamais d'exception : elles renvoient null ou false si
    ///   Windows ne répond pas ;
    /// - GetOutputDevices et SetDefaultOutput lèvent une exception en cas d'échec, pour que
    ///   l'appelant puisse l'afficher.
    /// </summary>
    static class AudioApi
    {
        static IMMDeviceEnumerator CreateEnumerator()
        {
            return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
        }

        public static List<AudioDevice> GetOutputDevices()
        {
            var list = new List<AudioDevice>();
            IMMDeviceEnumerator enumerator = CreateEnumerator();
            IMMDeviceCollection collection = null;
            try
            {
                Marshal.ThrowExceptionForHR(enumerator.EnumAudioEndpoints(EDataFlow.eRender,
                    CoreAudio.DEVICE_STATE_ACTIVE | CoreAudio.DEVICE_STATE_UNPLUGGED, out collection));
                int count;
                Marshal.ThrowExceptionForHR(collection.GetCount(out count));
                for (int i = 0; i < count; i++)
                {
                    IMMDevice device;
                    if (collection.Item(i, out device) != CoreAudio.S_OK) continue;
                    try
                    {
                        string id;
                        int state;
                        if (device.GetId(out id) != CoreAudio.S_OK) continue;
                        bool active = device.GetState(out state) == CoreAudio.S_OK && state == CoreAudio.DEVICE_STATE_ACTIVE;
                        list.Add(new AudioDevice { Id = id, Name = ReadName(device) ?? id, Active = active });
                    }
                    finally { Com.Release(device); }
                }
            }
            finally
            {
                Com.Release(collection);
                Com.Release(enumerator);
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        static string ReadName(IMMDevice device)
        {
            IPropertyStore store;
            if (device.OpenPropertyStore(CoreAudio.STGM_READ, out store) != CoreAudio.S_OK) return null;
            try
            {
                PropertyKey key = CoreAudio.PKEY_Device_FriendlyName;
                PropVariant value;
                if (store.GetValue(ref key, out value) != CoreAudio.S_OK) return null;
                try { return value.vt == PropVariant.VT_LPWSTR ? Marshal.PtrToStringUni(value.p1) : null; }
                finally { NativeMethods.PropVariantClear(ref value); }
            }
            finally { Com.Release(store); }
        }

        /// <summary>Id de la sortie par défaut pour ce rôle, ou null (aucune sortie, ou Windows ne répond pas).</summary>
        public static string GetDefaultOutputId(ERole role)
        {
            try
            {
                IMMDeviceEnumerator enumerator = CreateEnumerator();
                try
                {
                    IMMDevice device;
                    if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, role, out device) != CoreAudio.S_OK) return null;
                    try
                    {
                        string id;
                        return device.GetId(out id) == CoreAudio.S_OK ? id : null;
                    }
                    finally { Com.Release(device); }
                }
                finally { Com.Release(enumerator); }
            }
            catch (Exception) { return null; }   // lecture : jamais d'exception (voir la règle)
        }

        /// <summary>
        /// Ids des sorties branchées, ou null (Windows ne répond pas). Lecture rapide, sans les
        /// noms : faite à chaque passage du minuteur.
        /// </summary>
        public static HashSet<string> GetActiveOutputIds()
        {
            try
            {
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                IMMDeviceEnumerator enumerator = CreateEnumerator();
                IMMDeviceCollection collection = null;
                try
                {
                    int count;
                    if (enumerator.EnumAudioEndpoints(EDataFlow.eRender, CoreAudio.DEVICE_STATE_ACTIVE, out collection) != CoreAudio.S_OK
                        || collection.GetCount(out count) != CoreAudio.S_OK) return null;
                    for (int i = 0; i < count; i++)
                    {
                        IMMDevice device;
                        if (collection.Item(i, out device) != CoreAudio.S_OK) continue;
                        try
                        {
                            string id;
                            if (device.GetId(out id) == CoreAudio.S_OK) ids.Add(id);
                        }
                        finally { Com.Release(device); }
                    }
                }
                finally
                {
                    Com.Release(collection);
                    Com.Release(enumerator);
                }
                return ids;
            }
            catch (Exception) { return null; }   // lecture : jamais d'exception (voir la règle)
        }

        /// <summary>Nom affiché du périphérique, ou null.</summary>
        public static string GetDeviceName(string id)
        {
            return ReadDevice<string>(id, ReadName, null);
        }

        /// <summary>Le périphérique est-il branché et activé ?</summary>
        public static bool IsActive(string id)
        {
            return ReadDevice<bool>(id, device =>
            {
                int state;
                return device.GetState(out state) == CoreAudio.S_OK && state == CoreAudio.DEVICE_STATE_ACTIVE;
            }, false);
        }

        /// <summary>
        /// Id de la seule sortie branchée qui porte exactement ce nom, ou null (aucune, plusieurs,
        /// ou Windows ne répond pas).
        /// </summary>
        public static string FindActiveOutputByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            List<AudioDevice> devices;
            try { devices = GetOutputDevices(); }
            catch (Exception) { return null; }   // lecture : jamais d'exception (voir la règle)
            List<AudioDevice> matches = devices.FindAll(d => d.Active && string.Equals(d.Name, name, StringComparison.Ordinal));
            return matches.Count == 1 ? matches[0].Id : null;
        }

        /// <summary>Ouvre le périphérique et lit une information ; fallback s'il est introuvable ou en cas d'erreur.</summary>
        static T ReadDevice<T>(string id, Func<IMMDevice, T> read, T fallback)
        {
            if (string.IsNullOrEmpty(id)) return fallback;
            try
            {
                IMMDeviceEnumerator enumerator = CreateEnumerator();
                try
                {
                    IMMDevice device;
                    if (enumerator.GetDevice(id, out device) != CoreAudio.S_OK) return fallback;
                    try { return read(device); }
                    finally { Com.Release(device); }
                }
                finally { Com.Release(enumerator); }
            }
            catch (Exception) { return fallback; }   // lecture : jamais d'exception (voir la règle)
        }

        /// <summary>Change la sortie par défaut pour un seul rôle. Renvoie le code de Windows (0 = succès).</summary>
        public static int SetDefaultForRole(string id, ERole role)
        {
            var policy = (IPolicyConfig)new PolicyConfigCom();
            try { return policy.SetDefaultEndpoint(id, role); }
            finally { Com.Release(policy); }
        }

        /// <summary>Change la sortie par défaut (jeux, musique… et, si demandé, communications). Lève une exception en cas d'échec.</summary>
        public static void SetDefaultOutput(string id, bool includeCommunications)
        {
            Marshal.ThrowExceptionForHR(SetDefaultForRole(id, ERole.eConsole));
            Marshal.ThrowExceptionForHR(SetDefaultForRole(id, ERole.eMultimedia));
            if (includeCommunications)
                Marshal.ThrowExceptionForHR(SetDefaultForRole(id, ERole.eCommunications));
        }
    }
}
