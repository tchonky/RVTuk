using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.Shared.Graphics;

namespace RVTuk.Core.MaterialBrowser
{
    /// <summary>
    /// The office's line style for one material, kept by material name so every project draws
    /// it the same: the style Wall Finishes draws the material's lines on, and how that style looks
    /// when a project does not have it yet. A pattern is kept by name, since ids differ per project.
    /// </summary>
    public sealed class MaterialLineStyle
    {
        public string MaterialName { get; set; } = "";
        public string StyleName { get; set; } = "";
        /// <summary>The line pattern's name; null for solid.</summary>
        public string? PatternName { get; set; }
        public Rgb? Colour { get; set; }
    }

    /// <summary>
    /// Reads and writes <see cref="MaterialLineStyle"/>s in the office standards file
    /// (<see cref="Shared.Standards.StandardsDatabase"/>, on the ACC cloud), table MaterialLineStyle. Each call opens and
    /// closes its own connection, so the file is never held open against Desktop Connector.
    /// </summary>
    public static class MaterialLineStyleStore
    {
        internal const string Create = @"CREATE TABLE IF NOT EXISTS MaterialLineStyle (
            MaterialName TEXT NOT NULL PRIMARY KEY COLLATE NOCASE,
            StyleName    TEXT NOT NULL,
            PatternName  TEXT,
            Colour       INTEGER)";

        /// <summary>
        /// Every entry, by material name (case ignored). Empty when the database is missing,
        /// unreadable or has no table yet: the callers then fall back to <c>_DP-Mat &lt;name&gt;</c>.
        /// </summary>
        public static Dictionary<string, MaterialLineStyle> ReadAll(string databasePath)
        {
            var result = new Dictionary<string, MaterialLineStyle>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(databasePath)) return result;
            try
            {
                using var c = Open(databasePath, SqliteOpenMode.ReadOnly);
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT MaterialName, StyleName, PatternName, Colour FROM MaterialLineStyle";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    result[r.GetString(0)] = new MaterialLineStyle
                    {
                        MaterialName = r.GetString(0),
                        StyleName = r.GetString(1),
                        PatternName = r.IsDBNull(2) ? null : r.GetString(2),
                        Colour = r.IsDBNull(3) ? null : FromInt(r.GetInt64(3)),
                    };
                }
            }
            catch (SqliteException)
            {
                // No table yet, or a half-synced file: nothing known.
            }
            return result;
        }

        /// <summary>Adds or replaces these entries, in one transaction. Throws when the database cannot be written.</summary>
        public static void Save(string databasePath, IEnumerable<MaterialLineStyle> styles)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
            using var c = Open(databasePath, SqliteOpenMode.ReadWriteCreate);
            using (var pragma = c.CreateCommand())
            {
                pragma.CommandText = "PRAGMA busy_timeout=5000;";
                pragma.ExecuteNonQuery();
            }
            using (var create = c.CreateCommand())
            {
                create.CommandText = Create;
                create.ExecuteNonQuery();
            }
            using var tx = c.BeginTransaction();
            foreach (var s in styles)
            {
                using var cmd = c.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT INTO MaterialLineStyle (MaterialName, StyleName, PatternName, Colour)
                    VALUES ($m, $s, $p, $c)
                    ON CONFLICT(MaterialName) DO UPDATE SET
                        StyleName = excluded.StyleName, PatternName = excluded.PatternName, Colour = excluded.Colour";
                cmd.Parameters.AddWithValue("$m", s.MaterialName);
                cmd.Parameters.AddWithValue("$s", s.StyleName);
                cmd.Parameters.AddWithValue("$p", (object?)s.PatternName ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$c", s.Colour == null ? DBNull.Value : (object)ToInt(s.Colour));
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }

        internal static SqliteConnection Open(string path, SqliteOpenMode mode)
        {
            SqliteNative.EnsureLoaded();
            // Pooling off, so Dispose really lets the file go (see BrowserRepository.OpenRead).
            var c = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = mode,
                Pooling = false,
            }.ToString());
            c.Open();
            return c;
        }

        private static long ToInt(Rgb c) => (c.R << 16) | (c.G << 8) | c.B;
        private static Rgb FromInt(long v) => new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }
}
