using System;
using System.IO;

#if NETFRAMEWORK
using System.Runtime.Serialization.Json;
using System.Text;
#else
using System.Text.Json;
#endif

namespace RVTuk.Core.Shared.Config
{
    public static class ConfigManager
    {
        private static readonly string ConfigDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Autodesk", "Revit", "Addins", "RVTuk");

        public static string ConfigFilePath => Path.Combine(ConfigDir, "config.json");

        public static AppConfig LoadConfig()
        {
            var config = LoadSaved();
            // The office library moved into Revit\Families on 2026-12-20, and its old root still
            // exists. An empty setting meant the old root too, when it was there (the fallback below).
            if (SamePath(config.LibraryFolderPath, AppConfig.LegacyLibraryFolderPath)
                || (string.IsNullOrWhiteSpace(config.LibraryFolderPath) && Directory.Exists(AppConfig.LegacyLibraryFolderPath)))
                MoveLibrary(config, AppConfig.LegacyLibraryFolderPath, AppConfig.DefaultLibraryFolderPath);
            // No library chosen yet, or the saved one is not on this PC: fall back to the office
            // library when Desktop Connector has it.
            if ((string.IsNullOrWhiteSpace(config.LibraryFolderPath) || !Directory.Exists(config.LibraryFolderPath))
                && Directory.Exists(AppConfig.DefaultLibraryFolderPath))
                config.LibraryFolderPath = AppConfig.DefaultLibraryFolderPath;
            return config;
        }

        private static bool SamePath(string? a, string b) =>
            string.Equals((a ?? "").Trim().TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

        /// <summary>Points the config at another library, carrying this user's favourites and
        /// database copy along (they are kept per library folder), and saves it.</summary>
        private static void MoveLibrary(AppConfig config, string oldFolder, string newFolder)
        {
            config.LibraryFolderPath = oldFolder;
            var oldLocal = config.GetLocalLibraryFolder();
            config.LibraryFolderPath = newFolder;
            var newLocal = config.GetLocalLibraryFolder();
            try
            {
                if (Directory.Exists(oldLocal) && !Directory.Exists(newLocal)) Directory.Move(oldLocal, newLocal);
                SaveConfig(config);
            }
            catch { /* tried again next time; meanwhile this session uses the new folder */ }
        }

        private static AppConfig LoadSaved()
        {
            if (!File.Exists(ConfigFilePath))
                return new AppConfig();

            try
            {
                var json = File.ReadAllText(ConfigFilePath);
#if NETFRAMEWORK
                var bytes = Encoding.UTF8.GetBytes(json);
                using var ms = new MemoryStream(bytes);
                return (AppConfig?)new DataContractJsonSerializer(typeof(AppConfig)).ReadObject(ms) ?? new AppConfig();
#else
                return JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
#endif
            }
            catch
            {
                return new AppConfig();
            }
        }

        public static void SaveConfig(AppConfig config)
        {
            Directory.CreateDirectory(ConfigDir);
#if NETFRAMEWORK
            using var ms = new MemoryStream();
            new DataContractJsonSerializer(typeof(AppConfig)).WriteObject(ms, config);
            File.WriteAllText(ConfigFilePath, Encoding.UTF8.GetString(ms.ToArray()));
#else
            var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigFilePath, json);
#endif
        }

        public static bool IsConfigured(AppConfig config) =>
            !string.IsNullOrWhiteSpace(config.LibraryFolderPath);
    }
}
