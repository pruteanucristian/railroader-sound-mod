using System;
using System.IO;
using DynamicTrackAcoustics.Core;
using Newtonsoft.Json;

namespace DynamicTrackAcoustics
{
    internal static class SettingsLoader
    {
        public static AcousticsSettings Load(string path, Action<string> info, Action<string> warn)
        {
            if (!File.Exists(path))
            {
                warn(Path.GetFileName(path) + " not found, using defaults");
                return new AcousticsSettings().Normalize();
            }

            try
            {
                var json = File.ReadAllText(path);
                // Replace: arrays/dictionaries from the file replace the defaults instead of being appended;
                // Normalize() then fills anything the file left out.
                var settings = JsonConvert.DeserializeObject<AcousticsSettings>(json, new JsonSerializerSettings
                {
                    ObjectCreationHandling = ObjectCreationHandling.Replace,
                    MissingMemberHandling = MissingMemberHandling.Ignore
                });
                return (settings ?? new AcousticsSettings()).Normalize();
            }
            catch (Exception e)
            {
                warn("could not read " + Path.GetFileName(path) + ", using defaults: " + e.Message);
                return new AcousticsSettings().Normalize();
            }
        }
    }
}
