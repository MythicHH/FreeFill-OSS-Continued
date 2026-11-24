using System;
using System.IO;
using System.Linq;
using FreeFill.Data;

namespace FreeFill.Persistence
{
    /// <summary>Imports fills from a recovery file.</summary>
    public static class RecoveryImport
    {
        /// <summary>Loads the most recent recovery file as undoable additions.</summary>
        public static void ImportLatest()
        {
            try
            {
                string gameRoot = Path.GetDirectoryName(Path.GetDirectoryName(UnityEngine.Application.dataPath));
                string dir = Path.Combine(gameRoot, "FreeFill");
                if (!Directory.Exists(dir))
                {
                    Log.Warning("no recovery directory found.");
                    return;
                }

                string latest = Directory.GetFiles(dir, "Recovery.*.xml")
                    .OrderByDescending(f => f)
                    .FirstOrDefault();
                if (latest == null)
                {
                    Log.Warning("no recovery file found.");
                    return;
                }

                var doc = new System.Xml.XmlDocument();
                doc.Load(latest);
                int count = RegionXmlIO.Load(doc.DocumentElement, RegionManager.Regions, false);
                Log.Message($"imported {count} decal regions from {latest}.");
            }
            catch (Exception e)
            {
                Log.Exception(e);
                Log.Error("failed to import recovery file.");
            }
        }
    }
}
