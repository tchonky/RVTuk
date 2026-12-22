using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace RVTuk.Revit.DetailSheets
{
    /// <summary>
    /// The tag that makes a sheet an item's detail sheet: the UniqueId of the item's key row, stored on the sheet.
    /// Renumbering or renaming the sheet, or renaming the row, keeps the link; a deleted row leaves the sheet
    /// unlinked. A copy of the sheet carries the tag too, which <c>DetailRules.LinkSheets</c> sorts out on reading.
    /// </summary>
    public static class DetailSheetStore
    {
        private static readonly Guid SchemaGuid = new Guid("26caa82b-34a3-44f7-bc57-d4d6e6c0ac3a");
        private const string SchemaName = "RVTukDetailSheet";
        private const string FieldName = "KeyRowUniqueId";

        /// <summary>The key row's UniqueId the sheet is tagged with, or null for a sheet of no item.</summary>
        public static string? Read(ViewSheet sheet)
        {
            var schema = Schema.Lookup(SchemaGuid);
            if (schema == null) return null;
            var entity = sheet.GetEntity(schema);
            return entity.IsValid() ? entity.Get<string>(FieldName) : null;
        }

        /// <summary>Caller must be inside a transaction.</summary>
        public static void Write(ViewSheet sheet, Element keyRow)
        {
            var entity = new Entity(GetOrCreateSchema());
            entity.Set(FieldName, keyRow.UniqueId);
            sheet.SetEntity(entity);
        }

        private static Schema GetOrCreateSchema()
        {
            var existing = Schema.Lookup(SchemaGuid);
            if (existing != null) return existing;
            var builder = new SchemaBuilder(SchemaGuid);
            builder.SetSchemaName(SchemaName);
            builder.SetVendorId("KnafoKlimor");
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField(FieldName, typeof(string));
            return builder.Finish();
        }
    }
}
