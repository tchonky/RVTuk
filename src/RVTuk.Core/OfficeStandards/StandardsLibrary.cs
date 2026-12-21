using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Data.Sqlite;
using RVTuk.Core.FamilyBrowser.Requests;
using RVTuk.Core.Shared;
using RVTuk.Core.Shared.Standards;

namespace RVTuk.Core.OfficeStandards
{
    /// <summary>A suggestion waiting for the maintainer: the suggested type first, then what it draws with that the office lacked.</summary>
    public sealed class StandardSuggestion
    {
        public StandardSuggestion(string id, List<StandardType> types)
        {
            Id = id;
            Types = types;
        }

        public string Id { get; }
        public List<StandardType> Types { get; }
        public StandardType Type => Types[0];
    }

    /// <summary>
    /// The office's standard types: the table StandardType in the office standards file
    /// (<see cref="StandardsDatabase"/>), which only its maintainer can write, and the suggestions
    /// everybody else leaves in the library's <c>.Requests\Standards</c> folder, one new file each,
    /// as the Material Browser's. The library never holds a type that names a pattern it lacks, so
    /// Get can always make what a type draws with.
    /// </summary>
    public sealed class StandardsLibrary
    {
        public const string RequestsFolder = "Standards";
        internal const string Create = @"CREATE TABLE IF NOT EXISTS StandardType (
            Kind TEXT NOT NULL,
            Name TEXT NOT NULL COLLATE NOCASE,
            Json TEXT NOT NULL,
            PRIMARY KEY (Kind, Name))";

        private readonly string? _db;
        private readonly string? _requests;
        private readonly string _user;

        /// <param name="databasePath">RVTukStandards.db (<see cref="StandardsDatabase.Resolve"/>); null when no library is set on this PC.</param>
        /// <param name="libraryRoot">The library folder; null when none is set.</param>
        /// <param name="isAdmin">Whether this user can write the database: the maintainer.</param>
        public StandardsLibrary(string? databasePath, string? libraryRoot, bool isAdmin, string user)
        {
            _db = databasePath;
            _requests = libraryRoot == null ? null : Path.Combine(new RequestStore(libraryRoot).Folder, RequestsFolder);
            _user = user;
            IsAdmin = isAdmin && databasePath != null;
            if (IsAdmin && _requests != null)
            {
                // Only the maintainer makes the folder: Desktop Connector would not upload one a view-only user made.
                try { Directory.CreateDirectory(Path.Combine(_requests, "Done")); } catch { }
            }
            Types = ReadAll();
            Suggestions = ReadSuggestions();
        }

        public bool IsAdmin { get; }
        public bool IsAvailable => _db != null;
        public List<StandardType> Types { get; }
        /// <summary>Suggestions waiting for the maintainer, everybody's: a row shows its own as Suggested.</summary>
        public List<StandardSuggestion> Suggestions { get; }
        public string User => _user;

        public IEnumerable<StandardType> Of(string kind) => Types.Where(t => t.Kind == kind);

        public StandardType? Find(string kind, string name) =>
            Types.FirstOrDefault(t => t.Kind == kind && StandardsComparer.Key(t.Name) == StandardsComparer.Key(name));

        // ── The maintainer's writing ────────────────────────────────────────

        /// <summary>
        /// Add, Update, an edit, a rename or Add all: every type checked first, then all saved in
        /// one transaction. <c>Was</c> is the name the type had in the library, when it is being
        /// renamed: that name goes to its former names, and the library's types that named it
        /// follow. Returns why nothing was saved, or null.
        /// </summary>
        public string? Save(IReadOnlyList<(StandardType Type, string? Was)> changes)
        {
            if (!IsAdmin || _db == null) return "Only the office library's maintainer can change it.";
            var saved = changes.Select(c => (Type: c.Type.Copy(), c.Was)).ToList();
            foreach (var (t, _) in saved) t.Name = t.Name.Trim();

            foreach (var (t, was) in saved)
            {
                var kind = StandardKind.Find(t.Kind);
                if (kind == null) return "\"" + t.Kind + "\" is not a kind of standard this version knows.";
                if (t.Name.Length == 0) return "A " + kind.Noun + " needs a name.";
                foreach (var f in kind.Fields)
                {
                    var error = FieldRules.Check(f, t.Get(f.Name));
                    if (error != null) return t.Name + ": " + error;
                }
                var other = Find(t.Kind, t.Name);
                if (other != null && StandardsComparer.Key(other.Name) != StandardsComparer.Key(was ?? t.Name))
                    return "The office library already has a " + kind.Noun + " called " + other.Name + ".";
                if (saved.Count(x => x.Type.Kind == t.Kind && StandardsComparer.Key(x.Type.Name) == StandardsComparer.Key(t.Name)) > 1)
                    return t.Name + " is listed twice.";
            }

            // A rename moves the old name to the former names, and the types that drew with it follow.
            var renames = saved.Where(x => x.Was != null && x.Was.Trim() != x.Type.Name).ToList();
            foreach (var (t, was) in renames)
            {
                var old = was!.Trim();
                if (StandardsComparer.Key(old) != StandardsComparer.Key(t.Name))
                    t.FormerNames.Insert(0, old);
                t.FormerNames = t.FormerNames.Where(n => StandardsComparer.Key(n) != StandardsComparer.Key(t.Name))
                    .GroupBy(StandardsComparer.Key).Select(g => g.First()).ToList();
                // This save's own types, and the library's that it does not replace.
                var users = saved.Select(x => x.Type).ToList();
                users.AddRange(Types.Where(x => !saved.Any(s => s.Type.Kind == x.Kind
                    && (StandardsComparer.Key(s.Type.Name) == StandardsComparer.Key(x.Name)
                        || (s.Was != null && StandardsComparer.Key(s.Was) == StandardsComparer.Key(x.Name))))));
                foreach (var user in users)
                {
                    var userKind = StandardKind.Find(user.Kind);
                    if (userKind == null) continue;
                    // One copy a type, however many of its fields name the old pattern.
                    var mine = saved.Any(x => ReferenceEquals(x.Type, user)) ? user : null;
                    foreach (var f in userKind.Fields)
                    {
                        var r = FieldRules.Reference(f, user.Get(f.Name));
                        if (r == null || r.Value.Kind != t.Kind || StandardsComparer.Key(r.Value.Name) != StandardsComparer.Key(old)) continue;
                        if (mine == null)
                        {
                            mine = user.Copy();
                            saved.Add((mine, null));
                        }
                        mine.Set(f.Name, FieldRules.IsFillPattern(f.Kind)
                            ? FieldRules.FillPatternField(t.Name, t.Kind == StandardKind.ModelPatternKey) : t.Name);
                    }
                }
            }

            // Every pattern a type draws with must be in the library, or in this save.
            foreach (var (t, _) in saved)
            {
                foreach (var (kind, name) in StandardKind.Find(t.Kind)!.References(t))
                {
                    bool known = saved.Any(x => x.Type.Kind == kind && StandardsComparer.Key(x.Type.Name) == StandardsComparer.Key(name))
                                 || (Find(kind, name) != null && !renames.Any(x => x.Type.Kind == kind && StandardsComparer.Key(x.Was!) == StandardsComparer.Key(name)));
                    if (!known)
                        return t.Name + " draws with " + StandardKind.Find(kind)!.Noun + " " + name
                               + ", which the office library does not have. Add that first.";
                }
            }

            var now = DateTime.UtcNow.ToString("o");
            foreach (var (t, _) in saved)
            {
                t.By = _user;
                t.SavedUtc = now;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_db)!);
            using (var c = StandardsDatabase.Open(_db, SqliteOpenMode.ReadWriteCreate))
            {
                Exec(c, "PRAGMA busy_timeout=5000;");
                Exec(c, Create);
                using var tx = c.BeginTransaction();
                foreach (var (t, was) in saved)
                {
                    if (was != null) Delete(c, tx, t.Kind, was.Trim());
                    using var cmd = c.CreateCommand();
                    cmd.Transaction = tx;
                    // The name is updated too, so a change of case is kept.
                    cmd.CommandText = "INSERT INTO StandardType (Kind, Name, Json) VALUES ($k, $n, $j) "
                                      + "ON CONFLICT(Kind, Name) DO UPDATE SET Name = excluded.Name, Json = excluded.Json";
                    cmd.Parameters.AddWithValue("$k", t.Kind);
                    cmd.Parameters.AddWithValue("$n", t.Name);
                    cmd.Parameters.AddWithValue("$j", Json.Write(t));
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            foreach (var (t, was) in saved)
            {
                Types.RemoveAll(x => x.Kind == t.Kind && (StandardsComparer.Key(x.Name) == StandardsComparer.Key(t.Name)
                                                          || (was != null && StandardsComparer.Key(x.Name) == StandardsComparer.Key(was))));
                Types.Add(t);
            }
            return null;
        }

        /// <summary>The maintainer's Delete, now. Refused while another of the library's types draws with it.</summary>
        public string? Delete(string kind, string name)
        {
            if (!IsAdmin || _db == null) return "Only the office library's maintainer can change it.";
            var users = Types.Where(t => StandardKind.Find(t.Kind)?.References(t)
                .Any(r => r.Kind == kind && StandardsComparer.Key(r.Name) == StandardsComparer.Key(name)) == true).ToList();
            if (users.Count > 0)
                return name + " is drawn with by " + string.Join(", ", users.Select(u => u.Name)) + ". Change or delete those first.";
            using (var c = StandardsDatabase.Open(_db, SqliteOpenMode.ReadWriteCreate))
            {
                Exec(c, "PRAGMA busy_timeout=5000;");
                Exec(c, Create);
                Delete(c, null, kind, name);
            }
            Types.RemoveAll(t => t.Kind == kind && StandardsComparer.Key(t.Name) == StandardsComparer.Key(name));
            return null;
        }

        // ── Suggestions ─────────────────────────────────────────────────────

        /// <summary>Everybody else's Suggest: a new file the maintainer finds under Requests. The type first, then what it draws with that the office lacks.</summary>
        public string? Suggest(IReadOnlyList<StandardType> types)
        {
            if (_requests == null || !Directory.Exists(_requests))
                return "The library has no DB\\Requests\\Standards folder yet. Its maintainer makes it by opening Office Standards once.";
            var copies = types.Select(t => { var c = t.Copy(); c.By = _user; c.SavedUtc = DateTime.UtcNow.ToString("o"); return c; }).ToList();
            var bytes = Encoding.UTF8.GetBytes(Json.Write(copies));
            try
            {
                var id = RequestStore.NewId(_user, DateTime.UtcNow);
                using (var stream = new FileStream(Path.Combine(_requests, id + ".json"), FileMode.CreateNew, FileAccess.Write))
                    stream.Write(bytes, 0, bytes.Length);
                Suggestions.Add(new StandardSuggestion(id, copies));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return "The suggestion could not be written: " + e.Message;
            }
            return null;
        }

        /// <summary>
        /// The maintainer's Add or Update to match: into the library, then the file to Done. What it
        /// draws with comes along only if the library still lacks it: one added since is the office's.
        /// </summary>
        public string? Accept(StandardSuggestion s)
        {
            var changes = s.Types.Where((t, i) => i == 0 || Find(t.Kind, t.Name) == null).Select(t => (t, (string?)null)).ToList();
            var error = Save(changes);
            if (error == null) MoveToDone(s, null);
            return error;
        }

        /// <summary>The maintainer's Decline: the reason is written into the file, which goes to Done.</summary>
        public string? Decline(StandardSuggestion s, string reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) return "Say why it is declined: whoever suggested it will look for the reason.";
            MoveToDone(s, reason.Trim());
            return null;
        }

        private void MoveToDone(StandardSuggestion s, string? declined)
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
                        s.Type.Note = (s.Type.Note.Length > 0 ? s.Type.Note + "\n\n" : "")
                                      + "Declined by " + _user + ", " + DateTime.UtcNow.ToString("yyyy-MM-dd") + ": " + declined;
                        File.WriteAllText(to, Json.Write(s.Types), Encoding.UTF8);
                        File.Delete(from);
                    }
                    else File.Move(from, to);
                }
            }
            Suggestions.Remove(s);
        }

        // ── Reading ─────────────────────────────────────────────────────────

        private List<StandardType> ReadAll()
        {
            var result = new List<StandardType>();
            if (_db == null || !File.Exists(_db)) return result;
            try
            {
                using var c = StandardsDatabase.Open(_db, SqliteOpenMode.ReadOnly);
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT Json FROM StandardType";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var t = Json.Read<StandardType>(r.GetString(0));
                    // A kind a newer add-in wrote is left alone: this version cannot show it.
                    if (t != null && t.Name.Length > 0 && StandardKind.Find(t.Kind) != null) result.Add(t);
                }
            }
            catch (SqliteException)
            {
                // No table yet, or a half-synced file: an empty library.
            }
            return result;
        }

        private List<StandardSuggestion> ReadSuggestions()
        {
            var result = new List<StandardSuggestion>();
            if (_requests == null || !Directory.Exists(_requests)) return result;
            string[] files;
            try { files = Directory.GetFiles(_requests, "*.json"); }
            catch { return result; }
            foreach (var f in files.OrderBy(x => x, StringComparer.Ordinal))
            {
                List<StandardType>? types;
                try { types = Json.Read<List<StandardType>>(File.ReadAllText(f, Encoding.UTF8)); }
                catch { continue; }
                if (types == null || types.Count == 0 || types.Any(t => StandardKind.Find(t.Kind) == null)) continue;
                result.Add(new StandardSuggestion(Path.GetFileNameWithoutExtension(f), types));
            }
            return result;
        }

        private static void Delete(SqliteConnection c, SqliteTransaction? tx, string kind, string name)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM StandardType WHERE Kind = $k AND Name = $n";
            cmd.Parameters.AddWithValue("$k", kind);
            cmd.Parameters.AddWithValue("$n", name);
            cmd.ExecuteNonQuery();
        }

        private static void Exec(SqliteConnection c, string sql)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
