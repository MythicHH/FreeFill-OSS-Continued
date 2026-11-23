using System;
using System.IO;
using UnityEngine;

namespace FreeFill.UI
{
    /// <summary>Loads icons embedded in the assembly.</summary>
    public static class ModIcon
    {
        /// <summary>Loads an embedded PNG by file name; null when it does not exist.</summary>
        public static Texture2D LoadEmbedded(string fileName)
        {
            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (Stream stream = asm.GetManifestResourceStream("FreeFill.Resources." + fileName))
                {
                    if (stream == null)
                        return null;

                    var bytes = new byte[stream.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = stream.Read(bytes, read, bytes.Length - read);
                        if (n <= 0)
                            break;
                        read += n;
                    }
                    if (read <= 0)
                        return null;

                    Texture2D tex = new ColossalFramework.Importers.Image(bytes).CreateTexture();
                    tex.name = "FreeFill_" + fileName;
                    return tex;
                }
            }
            catch (Exception e)
            {
                Log.Warning("embedded icon '" + fileName + "' load failed: " + e.Message);
                return null;
            }
        }
    }
}
