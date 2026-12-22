using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using RVTuk.Core.MaterialBrowser;
using RVTuk.Core.Shared.Standards;

namespace RVTuk.Core.FamilyBrowser.Standards
{
    /// <summary>
    /// The office's parameter standard, kept in the library database (RVTuk.db) so everyone sees
    /// the same one, table ParameterStandard. Each call opens and closes its own connection, as
    /// <see cref="MaterialLineStyleStore"/> does.
    /// </summary>
    public static class ParameterStandardStore
    {
        private const string Create = @"CREATE TABLE IF NOT EXISTS ParameterStandard (
            Guid        TEXT NOT NULL PRIMARY KEY COLLATE NOCASE,
            Name        TEXT NOT NULL,
            DataType    TEXT,
            GroupTypeId TEXT NOT NULL,
            IsInstance  INTEGER NOT NULL,
            Categories  TEXT,
            SortOrder   INTEGER NOT NULL)";

        // Category names never hold a newline, so it separates them.
        private const char Separator = '\n';

        /// <summary>The rules in order. Empty when the database is missing, unreadable or has no table yet.</summary>
        public static List<ParameterRule> ReadAll(string databasePath)
        {
            var result = new List<ParameterRule>();
            if (!File.Exists(databasePath)) return result;
            try
            {
                using var c = StandardsDatabase.Open(databasePath, SqliteOpenMode.ReadOnly);
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT Guid, Name, DataType, GroupTypeId, IsInstance, Categories FROM ParameterStandard ORDER BY SortOrder";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    result.Add(new ParameterRule
                    {
                        Guid = r.GetString(0),
                        Name = r.GetString(1),
                        DataType = r.IsDBNull(2) ? "" : r.GetString(2),
                        GroupTypeId = r.GetString(3),
                        IsInstance = r.GetInt64(4) == 1,
                        Categories = r.IsDBNull(5) ? new List<string>()
                            : r.GetString(5).Split(new[] { Separator }, StringSplitOptions.RemoveEmptyEntries).ToList(),
                    });
            }
            catch (SqliteException)
            {
                // No table yet, or a half-synced file: no standard.
            }
            return result;
        }

        /// <summary>Replaces the whole standard, in one transaction. Throws when the database cannot be written.</summary>
        public static void Save(string databasePath, IReadOnlyList<ParameterRule> rules)
        {
            using var c = StandardsDatabase.Open(databasePath, SqliteOpenMode.ReadWriteCreate);
            using (var cmd = c.CreateCommand())
            {
                cmd.CommandText = "PRAGMA busy_timeout=5000;";
                cmd.ExecuteNonQuery();
                cmd.CommandText = Create;
                cmd.ExecuteNonQuery();
            }
            using var tx = c.BeginTransaction();
            using (var del = c.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM ParameterStandard";
                del.ExecuteNonQuery();
            }
            for (var i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                using var cmd = c.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT INTO ParameterStandard (Guid, Name, DataType, GroupTypeId, IsInstance, Categories, SortOrder)
                    VALUES ($g, $n, $d, $t, $i, $c, $o)";
                cmd.Parameters.AddWithValue("$g", rule.Guid);
                cmd.Parameters.AddWithValue("$n", rule.Name);
                cmd.Parameters.AddWithValue("$d", rule.DataType);
                cmd.Parameters.AddWithValue("$t", rule.GroupTypeId);
                cmd.Parameters.AddWithValue("$i", rule.IsInstance ? 1 : 0);
                cmd.Parameters.AddWithValue("$c", rule.Categories.Count == 0 ? DBNull.Value : (object)string.Join(Separator.ToString(), rule.Categories));
                cmd.Parameters.AddWithValue("$o", i);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }
}
