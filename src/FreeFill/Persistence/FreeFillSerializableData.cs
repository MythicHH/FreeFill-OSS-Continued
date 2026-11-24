using System.Text;
using FreeFill.Data;
using ICities;
using UnityEngine;

namespace FreeFill.Persistence
{
    /// <summary>Saves the fills inside the savegame and loads them back.</summary>
    public class FreeFillSerializableData : ISerializableDataExtension
    {
        // Key of the data block and the format version.
        private const string DataId = "FreeFill";
        private const int Version = 2;

        // Game object used to read and write the block.
        private ISerializableData serializableData;

        /// <summary>Remembers the serialization service.</summary>
        public void OnCreated(ISerializableData serializedData)
        {
            serializableData = serializedData;
        }

        /// <summary>Drops the serialization service.</summary>
        public void OnReleased()
        {
            serializableData = null;
        }

        /// <summary>
        /// Loads the fills of the savegame (an empty list when there is no data or it is
        /// unreadable).
        /// </summary>
        public void OnLoadData()
        {
            RegionManager.Reset();

            byte[] data = serializableData.LoadData(DataId);
            if (data == null || data.Length == 0)
                return;

            try
            {
                var doc = new System.Xml.XmlDocument();
                doc.LoadXml(Encoding.UTF8.GetString(data));
                string verStr = doc.DocumentElement != null ? doc.DocumentElement.GetAttribute("version") : string.Empty;
                int ver;
                if (!string.IsNullOrEmpty(verStr) && int.TryParse(verStr, out ver) && ver != Version)
                    Log.Warning($"save version {ver} != code version {Version}; attempting best-effort load.");
                RegionXmlIO.Load(doc.DocumentElement, RegionManager.Regions);
            }
            catch (System.Exception e)
            {
                Log.Exception(e);
                Log.Error("failed to load FreeFill data.");
            }
        }

        /// <summary>Writes the fills into the savegame and a recovery file next to the game.</summary>
        public void OnSaveData()
        {
            try
            {
                var doc = new System.Xml.XmlDocument();
                var root = doc.CreateElement("FreeFill");
                root.SetAttribute("version", Version.ToString());
                doc.AppendChild(root);

                RegionXmlIO.Save(root, RegionManager.Regions);

                byte[] data = Encoding.UTF8.GetBytes(doc.OuterXml);
                serializableData.SaveData(DataId, data);
            }
            catch (System.Exception e)
            {
                Log.Exception(e);
                Log.Error("failed to save FreeFill data.");

                TryWriteRecoveryFile();
            }
        }

        /// <summary>
        /// Writes a timestamped XML copy of the fills so they can be recovered when the savegame
        /// cannot hold them.
        /// </summary>
        private static void TryWriteRecoveryFile()
        {
            try
            {
                string gameRoot = System.IO.Path.GetDirectoryName(
                    System.IO.Path.GetDirectoryName(Application.dataPath));
                string dir = System.IO.Path.Combine(gameRoot, "FreeFill");
                if (!System.IO.Directory.Exists(dir))
                    System.IO.Directory.CreateDirectory(dir);

                string file = System.IO.Path.Combine(dir,
                    $"Recovery.{System.DateTime.Now:yyyyMMdd_HHmmss}.xml");

                var doc = new System.Xml.XmlDocument();
                var root = doc.CreateElement("FreeFill");
                root.SetAttribute("version", Version.ToString());
                doc.AppendChild(root);
                RegionXmlIO.Save(root, RegionManager.Regions, false);
                doc.Save(file);
                Log.Message($"recovery file written: {file}");
            }
            catch (System.Exception e2)
            {
                Log.Exception(e2);
                Log.Error("failed to write recovery file.");
            }
        }
    }
}
