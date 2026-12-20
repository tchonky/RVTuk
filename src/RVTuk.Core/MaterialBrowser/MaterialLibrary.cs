using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Data.Sqlite;
using RVTuk.Core.FamilyBrowser.Requests;

#if NETFRAMEWORK
using System.Runtime.Serialization.Json;
#else
using System.Text.Json;
#endif

namespace RVTuk.Core.MaterialBrowser
{
    /// <summary>
    /// A pattern as the library keeps it: by name and kind, with its grids so a project that lacks
    /// it can make it. A null name is no pattern. Colour as 0xRRGGBB, null for Revit's unset colour.
    /// Only read/write properties, so both JSON serializers write the same keys.
    /// </summary>
    public sealed class LibrarySlot
    {
        public string? Pattern { get; set; }
        public bool Drafting { get; set; }
        public bool Solid { get; set; }
        public List<PatternGrid> Grids { get; set; } = new List<PatternGrid>();
        public long? Colour { get; set; }
    }

    /// <summary>
    /// One master material of the office library (Daniel, 2026-12-10: the .DB alone): its class,
    /// cut and surface patterns and colours, and its text parameters. No render appearance,
    /// physical or thermal data, which a database row cannot hold. Also the body of a suggestion.
    /// </summary>
    public sealed class LibraryMaterial
    {
        public string Name { get; set; } = "";
        public string Class { get; set; } = "";
        public LibrarySlot CutForeground { get; set; } = new LibrarySlot();
        public LibrarySlot CutBackground { get; set; } = new LibrarySlot();
        public LibrarySlot SurfaceForeground { get; set; } = new LibrarySlot();
        public LibrarySlot SurfaceBackground { get; set; } = new LibrarySlot();
        public List<MaterialField> Fields { get; set; } = new List<MaterialField>();
        /// <summary>Who saved or suggested it.</summary>
        public string By { get; set; } = "";
        /// <summary>UTC, ISO-8601: a string, since the two serializers write dates differently.</summary>
        public string SavedUtc { get; set; } = "";
    }

    /// <summary>A material somebody suggested for the library: a file in <c>DB\Requests\Materials</c>.</summary>
    public sealed class MaterialSuggestion
    {
        public string Id { get; set; } = "";
        public LibraryMaterial Material { get; set; } = new LibraryMaterial();
        /// <summary>The suggestion as the browser shows it, its patterns resolved against the project's.</summary>
        public MaterialRecord Record { get; set; } = new MaterialRecord();
    }

    /// <summary>
    /// The office library of master materials: the table MaterialLibrary in the office standards file
    /// (<see cref="Shared.Standards.StandardsDatabase"/>), which only its maintainer can write, and the suggestions everybody else leaves
    /// in the library's <c>.Requests\Materials</c> folder, one new file each, as the Family
    /// Browser's requests (everyone may add files there, never change them).
    /// <para>
    /// Patterns are kept by name. Resolving a library material against a project gives each
    /// pattern the project's id, or, when the project lacks it, a made-up id below -1, added to
    /// the project's list (<see cref="FillPatterns"/>) so it can be drawn; the Revit side makes
    /// those patterns from their grids when a material using one is saved.
    /// </para>
    /// </summary>
    public sealed class MaterialLibrary
    {
        public const string RequestsFolder = "Materials";
        internal const string Create = @"CREATE TABLE IF NOT EXISTS MaterialLibrary (
            Name TEXT NOT NULL PRIMARY KEY COLLATE NOCASE,
            Json TEXT NOT NULL)";

        private readonly string? _db;
        private readonly string? _requests;
        private readonly string _user;
        private long _nextId = -2;

        /// <param name="databasePath">RVTukStandards.db (<see cref="Shared.Standards.StandardsDatabase.Resolve"/>); null when no library is set on this PC.</param>
        /// <param name="libraryRoot">The library folder; null when none is set.</param>
        /// <param name="isAdmin">Whether this user can write the database: the maintainer.</param>
        /// <param name="fillPatterns">The project's fill patterns; patterns it lacks are added to it.</param>
        public MaterialLibrary(string? databasePath, string? libraryRoot, bool isAdmin, List<FillPatternInfo> fillPatterns, string user)
        {
            _db = databasePath;
            _requests = libraryRoot == null ? null : Path.Combine(new RequestStore(libraryRoot).Folder, RequestsFolder);
            _user = user;
            IsAdmin = isAdmin && databasePath != null;
            FillPatterns = fillPatterns;
            if (IsAdmin && _requests != null)
            {
                // Only the maintainer makes the folder: Desktop Connector would not upload one a view-only user made.
                try { Directory.CreateDirectory(Path.Combine(_requests, "Done")); } catch { }
            }
            Entries = ReadAll().Select(Resolve).ToList();
            Suggestions = IsAdmin ? ReadSuggestions() : new List<MaterialSuggestion>();
        }

        public bool IsAdmin { get; }
        public bool IsAvailable => _db != null;
        public List<FillPatternInfo> FillPatterns { get; }
        /// <summary>The library's materials, resolved against the project.</summary>
        public List<MaterialRecord> Entries { get; }
        /// <summary>Suggestions waiting; read for the maintainer only.</summary>
        public List<MaterialSuggestion> Suggestions { get; }

        public MaterialRecord? Find(string name) =>
            Entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

        // ── Writing ─────────────────────────────────────────────────────────

        /// <summary>The maintainer's Add and Update: the material goes into the library as it is now.</summary>
        public void Save(MaterialRecord record)
        {
            if (!IsAdmin || _db == null) throw new InvalidOperationException("Only the library's maintainer can change it.");
            var entry = ToLibrary(record);
            Directory.CreateDirectory(Path.GetDirectoryName(_db)!);
            using (var c = MaterialLineStyleStore.Open(_db, SqliteOpenMode.ReadWriteCreate))
            {
                Exec(c, "PRAGMA busy_timeout=5000;");
                Exec(c, Create);
                using var cmd = c.CreateCommand();
                cmd.CommandText = "INSERT INTO MaterialLibrary (Name, Json) VALUES ($n, $j) ON CONFLICT(Name) DO UPDATE SET Json = excluded.Json";
                cmd.Parameters.AddWithValue("$n", entry.Name);
                cmd.Parameters.AddWithValue("$j", Json.Write(entry));
                cmd.ExecuteNonQuery();
            }
            var copy = Resolve(entry);
            Entries.RemoveAll(e => string.Equals(e.Name, copy.Name, StringComparison.OrdinalIgnoreCase));
            Entries.Add(copy);
        }

        /// <summary>The maintainer's Delete: the material leaves the library, now.</summary>
        public void Delete(string name)
        {
            if (!IsAdmin || _db == null) throw new InvalidOperationException("Only the library's maintainer can change it.");
            using (var c = MaterialLineStyleStore.Open(_db, SqliteOpenMode.ReadWrite))
            {
                Exec(c, "PRAGMA busy_timeout=5000;");
                using var cmd = c.CreateCommand();
                cmd.CommandText = "DELETE FROM MaterialLibrary WHERE Name = $n";
                cmd.Parameters.AddWithValue("$n", name);
                cmd.ExecuteNonQuery();
            }
            Entries.RemoveAll(e => e.Name == name);
        }

        /// <summary>Everybody else's Suggest: a new file the maintainer finds on the Requests tab. Throws when it cannot be written.</summary>
        public void Suggest(MaterialRecord record)
        {
            if (_requests == null || !Directory.Exists(_requests))
                throw new DirectoryNotFoundException(
                    "The library has no DB\\Requests\\Materials folder yet. The library's maintainer makes it by opening the Material Browser once.");
            var bytes = Encoding.UTF8.GetBytes(Json.Write(ToLibrary(record)));
            var id = RequestStore.NewId(_user, DateTime.UtcNow);
            using var stream = new FileStream(Path.Combine(_requests, id + ".json"), FileMode.CreateNew, FileAccess.Write);
            stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>The maintainer's ✓: into the library, then the file to Done.</summary>
        public void Accept(MaterialSuggestion s)
        {
            Save(s.Record);
            Ignore(s);
        }

        /// <summary>The maintainer's ✕: the file goes to Done, kept as history.</summary>
        public void Ignore(MaterialSuggestion s)
        {
            if (_requests != null)
            {
                var from = Path.Combine(_requests, s.Id + ".json");
                var to = Path.Combine(_requests, "Done", s.Id + ".json");
                if (File.Exists(from))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    if (File.Exists(to)) File.Delete(to);
                    File.Move(from, to);
                }
            }
            Suggestions.Remove(s);
        }

        // ── Comparing ───────────────────────────────────────────────────────

        /// <summary>
        /// Whether a project's material looks as the library's: same class, patterns and colours, and the
        /// same value in every parameter both have (a parameter one side lacks cannot be synced anyway).
        /// </summary>
        public static bool Same(MaterialRecord a, MaterialRecord b)
        {
            if (!a.Cut.SameAs(b.Cut) || !a.Surface.SameAs(b.Surface)) return false;
            if (!string.Equals(a.Class ?? "", b.Class ?? "", StringComparison.Ordinal)) return false;
            var bv = b.Fields.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Value ?? "", StringComparer.OrdinalIgnoreCase);
            foreach (var f in a.Fields)
                if (bv.TryGetValue(f.Name, out var v) && (f.Value ?? "") != v) return false;
            return true;
        }

        /// <summary>Sync: the project's material takes the library's class, patterns and parameter values (those it has).</summary>
        public static void CopyInto(MaterialRecord from, MaterialRecord to)
        {
            to.Class = from.Class;
            to.Cut = from.Cut.Copy();
            to.Surface = from.Surface.Copy();
            var values = from.Fields.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Value ?? "", StringComparer.OrdinalIgnoreCase);
            foreach (var f in to.Fields)
                if (values.TryGetValue(f.Name, out var v)) f.Value = v;
        }

        // ── Converting ──────────────────────────────────────────────────────

        public LibraryMaterial ToLibrary(MaterialRecord r) => new LibraryMaterial
        {
            Name = r.Name,
            Class = r.Class,
            CutForeground = ToSlot(r.Cut.Foreground),
            CutBackground = ToSlot(r.Cut.Background),
            SurfaceForeground = ToSlot(r.Surface.Foreground),
            SurfaceBackground = ToSlot(r.Surface.Background),
            Fields = r.Fields.Where(f => !string.IsNullOrEmpty(f.Value))
                .Select(f => new MaterialField { Name = f.Name, Value = f.Value }).ToList(),
            By = _user,
            SavedUtc = DateTime.UtcNow.ToString("o"),
        };

        private LibrarySlot ToSlot(PatternSlot s)
        {
            var p = FillPatterns.FirstOrDefault(x => x.Id == s.PatternId);
            return new LibrarySlot
            {
                Pattern = p == null || p.Id == -1 ? null : p.Name,
                Drafting = p?.IsDrafting ?? true,
                Solid = p?.IsSolid ?? false,
                Grids = p?.Grids.ToList() ?? new List<PatternGrid>(),
                Colour = s.Colour == null ? (long?)null : (s.Colour.R << 16) | (s.Colour.G << 8) | s.Colour.B,
            };
        }

        /// <summary>The library material as a record of this project: Class first, then its parameters.</summary>
        public MaterialRecord Resolve(LibraryMaterial l)
        {
            var fields = new List<MaterialField> { new MaterialField { Name = "Class", Value = l.Class ?? "" } };
            fields.AddRange(l.Fields.Where(f => !string.Equals(f.Name, "Class", StringComparison.OrdinalIgnoreCase))
                .Select(f => new MaterialField { Name = f.Name, Value = f.Value ?? "" }));
            return new MaterialRecord
            {
                Id = 0,
                Name = l.Name,
                Class = l.Class ?? "",
                Cut = new PatternPair { Foreground = FromSlot(l.CutForeground), Background = FromSlot(l.CutBackground) },
                Surface = new PatternPair { Foreground = FromSlot(l.SurfaceForeground), Background = FromSlot(l.SurfaceBackground) },
                Fields = fields,
            };
        }

        private PatternSlot FromSlot(LibrarySlot? s)
        {
            var colour = s?.Colour is long c ? new Rgb((byte)(c >> 16), (byte)(c >> 8), (byte)c) : null;
            if (s?.Pattern == null) return new PatternSlot { PatternId = -1, Colour = colour };
            // A solid fill matches the project's own, whatever it is called.
            var found = s.Solid
                ? FillPatterns.FirstOrDefault(p => p.IsSolid && p.Id != -1)
                : FillPatterns.FirstOrDefault(p => !p.IsSolid && p.IsDrafting == s.Drafting
                                                   && string.Equals(p.Name, s.Pattern, StringComparison.OrdinalIgnoreCase));
            if (found == null)
            {
                found = new FillPatternInfo { Id = _nextId--, Name = s.Pattern, IsDrafting = s.Drafting, IsSolid = s.Solid, Grids = s.Grids };
                FillPatterns.Add(found);
            }
            return new PatternSlot { PatternId = found.Id, Colour = colour };
        }

        // ── Reading ─────────────────────────────────────────────────────────

        private List<LibraryMaterial> ReadAll()
        {
            var result = new List<LibraryMaterial>();
            if (_db == null || !File.Exists(_db)) return result;
            try
            {
                using var c = MaterialLineStyleStore.Open(_db, SqliteOpenMode.ReadOnly);
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT Json FROM MaterialLibrary";
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var m = Json.Read<LibraryMaterial>(r.GetString(0));
                    if (m != null && m.Name.Length > 0) result.Add(m);
                }
            }
            catch (SqliteException)
            {
                // No table yet, or a half-synced file: an empty library.
            }
            return result;
        }

        private List<MaterialSuggestion> ReadSuggestions()
        {
            var result = new List<MaterialSuggestion>();
            if (_requests == null || !Directory.Exists(_requests)) return result;
            string[] files;
            try { files = Directory.GetFiles(_requests, "*.json"); }
            catch { return result; }
            foreach (var f in files.OrderBy(x => x, StringComparer.Ordinal))
            {
                LibraryMaterial? m;
                try { m = Json.Read<LibraryMaterial>(File.ReadAllText(f, Encoding.UTF8)); }
                catch { continue; }
                if (m == null || m.Name.Length == 0) continue;
                result.Add(new MaterialSuggestion { Id = Path.GetFileNameWithoutExtension(f), Material = m, Record = Resolve(m) });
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

    /// <summary>JSON both frameworks read and write alike (DataContractJsonSerializer on net48).</summary>
    internal static class Json
    {
        public static string Write<T>(T value)
        {
#if NETFRAMEWORK
            using var ms = new MemoryStream();
            new DataContractJsonSerializer(typeof(T)).WriteObject(ms, value);
            return Encoding.UTF8.GetString(ms.ToArray());
#else
            return JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });
#endif
        }

        public static T? Read<T>(string json) where T : class
        {
#if NETFRAMEWORK
            using var ms = new MemoryStream(Encoding.UTF8.GetBytes(json));
            return (T?)new DataContractJsonSerializer(typeof(T)).ReadObject(ms);
#else
            return JsonSerializer.Deserialize<T>(json);
#endif
        }
    }
}
