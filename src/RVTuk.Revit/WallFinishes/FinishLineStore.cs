using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace RVTuk.Revit.WallFinishes
{
    /// <summary>
    /// Marks the detail lines Wall Finishes drew, and the material codes written on them, so a
    /// re-run replaces exactly those: a line or text someone drew by hand is kept, and one hidden
    /// in the view is still found. The Lines category cannot take a parameter, hence Extensible
    /// Storage.
    /// </summary>
    public static class FinishLineStore
    {
        private static readonly Guid SchemaGuid = new Guid("653e7d69-b6c7-424e-abe7-5163ca2c9eb4");
        private const string SchemaName = "RVTukWallFinishesLine";
        private const string MarkField = "Drawn";

        /// <summary>One mark for a whole run. Caller must already be inside a transaction.</summary>
        public static Entity NewMark()
        {
            var entity = new Entity(GetOrCreateSchema());
            entity.Set(MarkField, true);
            return entity;
        }

        /// <summary>Every marked line and text owned by the view, hidden or not.</summary>
        public static List<ElementId> Find(Document doc, ElementId viewId)
        {
            if (Schema.Lookup(SchemaGuid) == null) return new List<ElementId>();

            return new FilteredElementCollector(doc)
                .WherePasses(new LogicalOrFilter(
                    new ElementClassFilter(typeof(CurveElement)), new ElementClassFilter(typeof(TextNote))))
                .WherePasses(new ExtensibleStorageFilter(SchemaGuid))
                .Where(e => e.OwnerViewId == viewId)
                .Select(e => e.Id)
                .ToList();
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
            builder.AddSimpleField(MarkField, typeof(bool));
            return builder.Finish();
        }
    }
}
