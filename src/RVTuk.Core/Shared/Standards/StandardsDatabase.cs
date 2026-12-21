using System;
using System.IO;
using Microsoft.Data.Sqlite;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.MaterialBrowser;

namespace RVTuk.Core.Shared.Standards
{
    /// <summary>
    /// The office standards file, <c>RVTukStandards.db</c>, beside the families' RVTuk.db in the
    /// library's <c>.DB</c> folder: the master standards (MaterialLibrary, patterns and all), the
    /// line style of each (MaterialLineStyle), and later the system family types. One file for all
    /// of them, apart from the families (Daniel, 2026-12-20), so a standards edit no longer makes
    /// Desktop Connector upload, and every PC fetch, the families' file with its thumbnails.
    /// </summary>
    public static class StandardsDatabase
    {
        public const string FileName = "RVTukStandards.db";

        /// <summary>
        /// The file the material tools read and write. The first time the maintainer gets here,
        /// the two tables are copied out of RVTuk.db into a new RVTukStandards.db. Until that has
        /// happened (a view-only user, or a copy that failed), RVTuk.db itself is returned, so
        /// nobody's standards vanish in between. The tables are left in RVTuk.db, where add-ins
        /// built before the split still read them.
        /// </summary>
        public static string Resolve(string familiesDatabasePath)
        {
            var standards = Path.Combine(Path.GetDirectoryName(familiesDatabasePath)!, FileName);
            if (File.Exists(standards) || !HasMaterialTables(familiesDatabasePath)) return standards;
            // Only the maintainer makes it: Desktop Connector would not upload a view-only user's file.
            if (!LibraryCache.CanWrite(familiesDatabasePath)) return familiesDatabasePath;

            var temp = standards + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var c = StandardsDatabase.Open(temp, SqliteOpenMode.ReadWriteCreate))
                {
                    Exec(c, "ATTACH DATABASE $old AS old", familiesDatabasePath);
                    Exec(c, MaterialLibrary.Create);
                    Exec(c, MaterialLineStyleStore.Create);
                    using var tx = c.BeginTransaction();
                    foreach (var table in new[] { "MaterialLibrary", "MaterialLineStyle" })
                        if (HasTable(c, "old", table))
                            Exec(c, $"INSERT INTO main.{table} SELECT * FROM old.{table}", null, tx);
                    tx.Commit();
                }
                // Whole, then in place: Desktop Connector never sees a half-written file.
                File.Move(temp, standards);
                return standards;
            }
            catch (Exception e) when (e is SqliteException || e is IOException || e is UnauthorizedAccessException)
            {
                try { File.Delete(temp); } catch { }
                return File.Exists(standards) ? standards : familiesDatabasePath;
            }
        }

        /// <summary>A connection to a library database, pooling off so Dispose lets the file go.</summary>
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

        private static bool HasMaterialTables(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                using var c = StandardsDatabase.Open(path, SqliteOpenMode.ReadOnly);
                return HasTable(c, "main", "MaterialLibrary") || HasTable(c, "main", "MaterialLineStyle");
            }
            catch (SqliteException) { return false; }
        }

        private static bool HasTable(SqliteConnection c, string schema, string table)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT 1 FROM {schema}.sqlite_master WHERE type = 'table' AND name = $t";
            cmd.Parameters.AddWithValue("$t", table);
            return cmd.ExecuteScalar() != null;
        }

        private static void Exec(SqliteConnection c, string sql, string? old = null, SqliteTransaction? tx = null)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            if (old != null) cmd.Parameters.AddWithValue("$old", old);
            cmd.ExecuteNonQuery();
        }
    }
}
