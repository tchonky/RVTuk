using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RVTuk.Core.AssemblyCodeEditor
{
    /// <summary>One line of a Revit assembly code file: key, text and the key of the heading it sits under.</summary>
    public sealed class AssemblyCode
    {
        public string Key { get; set; } = "";
        public string Text { get; set; } = "";
        /// <summary>The parent's key; empty at the top level.</summary>
        public string Parent { get; set; } = "";
    }

    /// <summary>
    /// The office assembly code file, as Revit's AssemblyCodeTable reads it: one code a line, key TAB text
    /// TAB parent. Lines that are not codes (blank, comments) are kept and written back first.
    /// The file is written back in the encoding it was read in, so Revit keeps reading it as before.
    /// </summary>
    public sealed class AssemblyCodeFile
    {
        public const string FolderName = ".Template";
        public const string FileName = "KK_AssemblyCodes.txt";

        public List<AssemblyCode> Codes { get; } = new List<AssemblyCode>();
        /// <summary>Lines that are not codes, kept verbatim.</summary>
        public List<string> Other { get; } = new List<string>();
        public Encoding Encoding { get; private set; } = Encoding.Unicode;

        /// <summary>The library's .Template folder, or null when no library is known.</summary>
        public static string? FolderFor(string? libraryFolder) =>
            string.IsNullOrWhiteSpace(libraryFolder) ? null : Path.Combine(libraryFolder, FolderName);

        /// <summary>
        /// A new file is UTF-16 with a byte order mark, which Revit reads with Hebrew intact.
        /// </summary>
        public static void CreateEmpty(string path) => File.WriteAllText(path, "", Encoding.Unicode);

        public static AssemblyCodeFile Read(string path) => Parse(File.ReadAllBytes(path));

        public static AssemblyCodeFile Parse(byte[] bytes)
        {
            var file = new AssemblyCodeFile { Encoding = Detect(bytes) };
            var text = file.Encoding.GetString(bytes);
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                var parts = line.Split('\t');
                if (parts.Length < 2 || parts[0].Trim().Length == 0 || line.TrimStart().StartsWith("#"))
                {
                    if (line.Length > 0) file.Other.Add(line);
                    continue;
                }
                file.Codes.Add(new AssemblyCode
                {
                    Key = parts[0].Trim(),
                    Text = parts[1],
                    Parent = parts.Length > 2 ? parts[2].Trim() : "",
                });
            }
            return file;
        }

        public byte[] ToBytes()
        {
            var sb = new StringBuilder();
            foreach (var o in Other) sb.Append(o).Append("\r\n");
            foreach (var k in Codes)
            {
                sb.Append(k.Key).Append('\t').Append(Clean(k.Text));
                if (k.Parent.Length > 0) sb.Append('\t').Append(k.Parent);
                sb.Append("\r\n");
            }
            var body = Encoding.GetBytes(sb.ToString());
            return Encoding.GetPreamble().Concat(body).ToArray();
        }

        public void Write(string path) => File.WriteAllBytes(path, ToBytes());

        /// <summary>A tab or line break in a text would break the line apart.</summary>
        private static string Clean(string text) => text.Replace('\t', ' ').Replace("\r", "").Replace('\n', ' ');

        private static Encoding Detect(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return new UTF8Encoding(true);
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode;
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode;
            if (b.Length == 0) return Encoding.Unicode;
            try
            {
                // Without a mark: UTF-8 when it decodes as such, else the Hebrew Windows code page.
                new UTF8Encoding(false, true).GetString(b);
                return new UTF8Encoding(false);
            }
            catch (DecoderFallbackException)
            {
#if !NETFRAMEWORK
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
                return Encoding.GetEncoding(1255);
            }
        }

        /// <summary>
        /// Why the list cannot be written, or null: every key present and unique, every parent a key
        /// in the list, and no code inside itself.
        /// </summary>
        public static string? Problem(IReadOnlyList<AssemblyCode> codes)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var k in codes)
            {
                if (k.Key.Trim().Length == 0) return "A code has no key.";
                if (k.Key.Contains('\t')) return $"Key {k.Key} holds a tab.";
                if (!keys.Add(k.Key)) return $"Key {k.Key} is used twice.";
            }
            var parent = codes.ToDictionary(k => k.Key, k => k.Parent, StringComparer.Ordinal);
            foreach (var k in codes)
                if (k.Parent.Length > 0 && !keys.Contains(k.Parent)) return $"{k.Key} is under {k.Parent}, which is not in the file.";
            // Every parent is a key now, so the walk up never leaves the list.
            foreach (var k in codes)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (var p = k.Parent; p.Length > 0; p = parent[p])
                    if (!seen.Add(p) || p == k.Key) return $"{k.Key} is inside itself.";
            }
            return null;
        }

        /// <summary>Orders keys as Revit's dialog does: by their numbers, so 9 comes before 10.</summary>
        public static int CompareKeys(string a, string b)
        {
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    var na = a.Substring(si, i - si).TrimStart('0');
                    var nb = b.Substring(sj, j - sj).TrimStart('0');
                    int c = na.Length != nb.Length ? na.Length.CompareTo(nb.Length) : string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }
    }
}
