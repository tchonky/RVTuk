using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Data.Sqlite;
using RVTuk.Core.FamilyBrowser.Requests;
using RVTuk.Core.Shared;
using RVTuk.Core.Shared.Standards;

namespace RVTuk.Core.DetailSheets
{
    /// <summary>One field's text in a library text: pairs, so both JSON serializers write the same keys.</summary>
    public sealed class DetailTextValue
    {
        public string Field { get; set; } = "";
        public string Value { get; set; } = "";
    }

    /// <summary>
    /// A text of the office library: the fields of an item under a name, for an Assembly Code and with no
    /// Model, since Models are each project's own (Daniel, 2026-12-22). Several may share a code. Copied
    /// into an item it stays no link: the item's text is then the item's. Read/write properties only, so
    /// both JSON serializers write the same keys.
    /// </summary>
    public sealed class DetailText
    {
        public string Id { get; set; } = "";
        public string AssemblyCode { get; set; } = "";
        public string Name { get; set; } = "";
        public List<DetailTextValue> Values { get; set; } = new List<DetailTextValue>();

        /// <summary>By <see cref="DetailField.Id"/>, trimmed as an item's; a missing field is empty.</summary>
        public string Value(string field) => (Values.FirstOrDefault(v => v.Field == field)?.Value ?? "").Trim();

        public void Set(string field, string value)
        {
            var v = Values.FirstOrDefault(x => x.Field == field);
            if (v == null) Values.Add(new DetailTextValue { Field = field, Value = value ?? "" });
            else v.Value = value ?? "";
        }

        public bool HasText() => DetailField.All.Any(f => Value(f.Id).Length > 0);

        public DetailText Copy() => new DetailText
        {
            Id = Id, AssemblyCode = AssemblyCode, Name = Name,
            Values = Values.Select(v => new DetailTextValue { Field = v.Field, Value = v.Value }).ToList(),
        };

        /// <summary>A project item's texts as a library text, for Suggest and Add: its Assembly Code, never its Model.</summary>
        public static DetailText From(DetailKey k, string name) => new DetailText
        {
            AssemblyCode = k.AssemblyCode,
            Name = (name ?? "").Trim(),
            Values = DetailField.All.Select(f => new DetailTextValue { Field = f.Id, Value = k.Value(f.Id) }).ToList(),
        };
    }

    /// <summary>A text somebody suggested: one file in <c>DB\Requests\Details</c>, for the maintainer to add or decline.</summary>
    public sealed class DetailSuggestion
    {
        /// <summary>The file's name; set when it is read.</summary>
        public string Id { get; set; } = "";
        public DetailText Text { get; set; } = new DetailText();
        /// <summary>The project item it came from, e.g. A-WN 205.</summary>
        public string From { get; set; } = "";
        public string By { get; set; } = "";
        /// <summary>UTC, ISO-8601: a string, since the two serializers write dates differently.</summary>
        public string SavedUtc { get; set; } = "";
        /// <summary>Who declined it, when, and why; written into the file the maintainer moves to Done.</summary>
        public string Declined { get; set; } = "";
    }

    /// <summary>
    /// The office library of detail texts: the table DetailText in the office standards file
    /// (<see cref="StandardsDatabase"/>), which only its maintainer can write, and the suggestions everybody
    /// else leaves in the library's <c>DB\Requests\Details</c> folder, one new file each, as Office Standards'
    /// and the Material Browser's. The maintainer's changes are saved at once, not on OK.
    /// </summary>
    public sealed class DetailLibrary
    {
        public const string RequestsFolder = "Details";
        internal const string Create = "CREATE TABLE IF NOT EXISTS DetailText (Id TEXT PRIMARY KEY, Json TEXT NOT NULL)";

        private readonly string? _db;
        private readonly string? _requests;

        /// <param name="databasePath">RVTukStandards.db (<see cref="StandardsDatabase.Resolve"/>); null when no library is set on this PC.</param>
        /// <param name="libraryRoot">The library folder; null when none is set.</param>
        /// <param name="isAdmin">Whether this user can write the database: the maintainer.</param>
        public DetailLibrary(string? databasePath, string? libraryRoot, bool isAdmin, string user)
        {
            _db = databasePath;
            _requests = libraryRoot == null ? null : Path.Combine(new RequestStore(libraryRoot).Folder, RequestsFolder);
            User = user;
            IsAdmin = isAdmin && databasePath != null;
            if (IsAdmin && _requests != null)
            {
                // Only the maintainer makes the folder: Desktop Connector would not upload one a view-only user made.
                try { Directory.CreateDirectory(Path.Combine(_requests, "Done")); } catch { }
            }
            Texts = ReadAll();
            Suggestions = ReadSuggestions();
        }

        public bool IsAdmin { get; }
        public bool IsAvailable => _db != null;
        public string User { get; }
        public List<DetailText> Texts { get; }
        /// <summary>Waiting for the maintainer, oldest first.</summary>
        public List<DetailSuggestion> Suggestions { get; }

        public IEnumerable<DetailText> For(string assemblyCode) =>
            Texts.Where(t => Same(t.AssemblyCode, assemblyCode)).OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase);

        /// <summary>Why this text can't go into the library as it is, or null.</summary>
        public string? Problem(DetailText t)
        {
            if (t.AssemblyCode.Trim().Length == 0) return "A library text needs an Assembly Code.";
            if (t.Name.Trim().Length == 0) return "Give it a name.";
            if (!t.HasText()) return "It has no text: fill in at least one field.";
            var same = Texts.FirstOrDefault(x => x.Id != t.Id && Same(x.AssemblyCode, t.AssemblyCode) && Same(x.Name, t.Name));
            return same == null ? null : $"The library already has \"{same.Name}\" under {same.AssemblyCode}.";
        }

        /// <summary>The maintainer's Add or Edit, at once; a new text gets its id here. Returns why nothing was saved, or null.</summary>
        public string? Save(DetailText text)
        {
            if (!IsAdmin || _db == null) return "Only the office library's maintainer can change it.";
            var t = Trimmed(text);
            if (Problem(t) is { } problem) return problem;
            if (t.Id.Length == 0) t.Id = Guid.NewGuid().ToString("N");
            var error = Write("INSERT INTO DetailText (Id, Json) VALUES ($i, $j) ON CONFLICT(Id) DO UPDATE SET Json = excluded.Json", t.Id, Json.Write(t));
            if (error != null) return error;
            Texts.RemoveAll(x => x.Id == t.Id);
            Texts.Add(t);
            return null;
        }

        /// <summary>The maintainer's Delete, at once. Projects that copied the text keep theirs.</summary>
        public string? Delete(DetailText t)
        {
            if (!IsAdmin || _db == null) return "Only the office library's maintainer can change it.";
            var error = Write("DELETE FROM DetailText WHERE Id = $i", t.Id, null);
            if (error != null) return error;
            Texts.RemoveAll(x => x.Id == t.Id);
            return null;
        }

        /// <summary>One statement on the file; a locked or unwritable file is a message, so the window and its unsaved edits stay.</summary>
        private string? Write(string sql, string id, string? json)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_db)!);
                using var c = StandardsDatabase.Open(_db!, SqliteOpenMode.ReadWriteCreate);
                Exec(c, "PRAGMA busy_timeout=5000;");
                Exec(c, Create);
                using var cmd = c.CreateCommand();
                cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("$i", id);
                if (json != null) cmd.Parameters.AddWithValue("$j", json);
                cmd.ExecuteNonQuery();
                return null;
            }
            catch (Exception e) when (e is SqliteException || e is IOException || e is UnauthorizedAccessException)
            {
                return "The office library could not be saved: " + e.Message;
            }
        }

        /// <summary>Everybody else's Suggest: a new file the maintainer finds under Requests.</summary>
        /// <param name="from">The project item the text came from, e.g. A-WN 205.</param>
        public string? Suggest(DetailText text, string from)
        {
            if (_requests == null || !Directory.Exists(_requests))
                return "The library has no DB\\Requests\\Details folder yet. Its maintainer makes it by opening Detail Sheets once.";
            var t = Trimmed(text);
            t.Id = Guid.NewGuid().ToString("N");
            if (Problem(t) is { } problem) return problem;
            var s = new DetailSuggestion { Text = t, From = from, By = User, SavedUtc = DateTime.UtcNow.ToString("o") };
            try
            {
                var id = RequestStore.NewId(User, DateTime.UtcNow);
                var bytes = Encoding.UTF8.GetBytes(Json.Write(s));
                using (var stream = new FileStream(Path.Combine(_requests, id + ".json"), FileMode.CreateNew, FileAccess.Write))
                    stream.Write(bytes, 0, bytes.Length);
                s.Id = id;
                Suggestions.Add(s);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return "The suggestion could not be written: " + e.Message;
            }
            return null;
        }

        /// <summary>The maintainer's Add: into the library, then the file to Done. Its id is kept, so trying again after a failed move adds it once.</summary>
        public string? Accept(DetailSuggestion s)
        {
            if (s.Text.Id.Length == 0) s.Text.Id = Guid.NewGuid().ToString("N");
            var error = Save(s.Text);
            if (error != null) return error;
            var moved = MoveToDone(s, null);
            return moved == null ? null : "It is in the office library now. " + moved;
        }

        /// <summary>The maintainer's Decline: the reason goes into the file, which goes to Done.</summary>
        public string? Decline(DetailSuggestion s, string reason)
        {
            if (!IsAdmin) return "Only the office library's maintainer can answer suggestions.";
            if (string.IsNullOrWhiteSpace(reason)) return "Say why it is declined: whoever suggested it will look for the reason.";
            return MoveToDone(s, reason.Trim());
        }

        private string? MoveToDone(DetailSuggestion s, string? declined)
        {
            try
            {
                if (_requests != null)
                {
                    var from = Path.Combine(_requests, s.Id + ".json");
                    var to = Path.Combine(_requests, "Done", s.Id + ".json");
                    if (File.Exists(from))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                        if (File.Exists(to)) File.Delete(to);
                        if (declined != null)
                        {
                            s.Declined = "Declined by " + User + ", " + DateTime.UtcNow.ToString("yyyy-MM-dd") + ": " + declined;
                            File.WriteAllText(to, Json.Write(s), Encoding.UTF8);
                            File.Delete(from);
                        }
                        else File.Move(from, to);
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return "The request file could not be moved to Done: " + e.Message;
            }
            Suggestions.Remove(s);
            return null;
        }

        private static DetailText Trimmed(DetailText text)
        {
            var t = text.Copy();
            t.AssemblyCode = t.AssemblyCode.Trim();
            t.Name = t.Name.Trim();
            foreach (var v in t.Values) v.Value = (v.Value ?? "").Trim();
            return t;
        }

        private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

        // ── Reading ─────────────────────────────────────────────────────────

        /// <summary>No file, no table yet or a half-synced file: an empty library, never an error.</summary>
        private List<DetailText> ReadAll()
        {
            var result = new List<DetailText>();
            if (_db == null || !File.Exists(_db)) return result;
            try
            {
                using var c = StandardsDatabase.Open(_db, SqliteOpenMode.ReadOnly);
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT Json FROM DetailText";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    // A row no serializer reads is left out, never the reason the window won't open.
                    DetailText? t;
                    try { t = Json.Read<DetailText>(r.GetString(0)); }
                    catch { continue; }
                    if (t != null && t.Id.Length > 0) result.Add(t);
                }
            }
            catch (SqliteException)
            {
            }
            return result;
        }

        /// <summary>A file Desktop Connector has only half fetched is skipped, and read next time.</summary>
        private List<DetailSuggestion> ReadSuggestions()
        {
            var result = new List<DetailSuggestion>();
            if (_requests == null || !Directory.Exists(_requests)) return result;
            string[] files;
            try { files = Directory.GetFiles(_requests, "*.json"); }
            catch { return result; }
            foreach (var f in files.OrderBy(x => x, StringComparer.Ordinal))
            {
                DetailSuggestion? s;
                try { s = Json.Read<DetailSuggestion>(File.ReadAllText(f, Encoding.UTF8)); }
                catch { continue; }
                if (s?.Text == null) continue;
                s.Id = Path.GetFileNameWithoutExtension(f);
                result.Add(s);
            }
            return result;
        }

        private static void Exec(SqliteConnection c, string sql)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
