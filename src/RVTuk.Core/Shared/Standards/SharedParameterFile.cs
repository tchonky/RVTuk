using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RVTuk.Core.Shared.Standards
{
    public sealed class SharedParameterDefinition
    {
        public string Guid { get; set; } = "";
        public string Name { get; set; } = "";
        public string DataType { get; set; } = "";
        public string GroupName { get; set; } = "";
    }

    /// <summary>
    /// The office's shared parameter file, which the Family Browser's parameter standard and Office
    /// Standards' project parameters both take their parameters from. Reads Revit's shared parameter file (tab-separated *META/*GROUP/*PARAM text, UTF-16 or
    /// UTF-8) as text, so the window can list it without Revit. The run reads it again through
    /// Revit's own API.
    /// </summary>
    public static class SharedParameterFile
    {
        /// <summary>Where the office keeps it: the office Template folder.</summary>
        public static string OfficePath => Path.Combine(Shared.Config.AppConfig.TemplateFolderPath, "Shared Parameters-2025.txt");

        /// <summary>Throws <see cref="IOException"/> with a plain message when the file is missing or not a shared parameter file.</summary>
        public static List<SharedParameterDefinition> Read(string path)
        {
            if (!File.Exists(path)) throw new IOException($"Shared parameter file not found: {path}");
            string[] lines;
            using (var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                lines = reader.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

            var groups = new Dictionary<string, string>();
            string[]? header = null;
            var result = new List<SharedParameterDefinition>();
            foreach (var line in lines)
            {
                var cells = line.Split('\t');
                if (cells[0] == "GROUP" && cells.Length >= 3) groups[cells[1]] = cells[2];
                else if (cells[0] == "*PARAM") header = cells;
                else if (cells[0] == "PARAM" && header != null)
                {
                    string at(string column)
                    {
                        var i = Array.IndexOf(header, column);
                        return i >= 0 && i < cells.Length ? cells[i] : "";
                    }
                    result.Add(new SharedParameterDefinition
                    {
                        Guid = at("GUID"),
                        Name = at("NAME"),
                        DataType = at("DATATYPE"),
                        GroupName = groups.TryGetValue(at("GROUP"), out var g) ? g : "",
                    });
                }
            }
            if (header == null) throw new IOException($"Not a Revit shared parameter file: {path}");
            return result;
        }
    }
}
