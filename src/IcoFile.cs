using System.Collections.Generic;
using System.IO;

namespace AudioToggle
{
    /// <summary>Écrit un fichier .ico à partir d'images déjà encodées (DIB ou PNG), une par taille.</summary>
    static class IcoFile
    {
        public static void Write(Stream stream, int[] sizes, IList<byte[]> images)
        {
            // Pas de using : fermer le BinaryWriter fermerait aussi le flux de l'appelant.
            var w = new BinaryWriter(stream);
            w.Write((ushort)0);              // réservé
            w.Write((ushort)1);              // type : icône
            w.Write((ushort)sizes.Length);   // nombre d'images
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte side = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);   // 0 veut dire 256 px
                w.Write(side);                // largeur
                w.Write(side);                // hauteur
                w.Write((byte)0);             // pas de palette
                w.Write((byte)0);             // réservé
                w.Write((ushort)1);           // plans
                w.Write((ushort)32);          // bits par pixel
                w.Write((uint)images[i].Length);
                w.Write((uint)offset);
                offset += images[i].Length;
            }
            foreach (byte[] image in images) w.Write(image);
            w.Flush();
        }
    }
}
