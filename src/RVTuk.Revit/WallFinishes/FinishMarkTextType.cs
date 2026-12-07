using System.Linq;
using Autodesk.Revit.DB;

namespace RVTuk.Revit.WallFinishes
{
    /// <summary>
    /// The text type ("_DP-Mat Mark") of the material codes Wall Finishes writes on its lines.
    /// Created from the document's default text type with a transparent background, so a code
    /// beside its line never masks the line. Found by name; an existing type is left as the user set
    /// it (size, font, background).
    /// </summary>
    public static class FinishMarkTextType
    {
        public const string Name = "_DP-Mat Mark";

        /// <summary>Returns the type, creating it first if needed. Caller must be inside a transaction.</summary>
        public static TextNoteType? EnsureExists(Document doc)
        {
            var types = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().ToList();
            var existing = types.FirstOrDefault(type => type.Name == Name);
            if (existing != null) return existing;

            var source = doc.GetElement(doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)) as TextNoteType
                ?? types.FirstOrDefault();
            if (source == null) return null;

            var created = (TextNoteType)source.Duplicate(Name);
            created.get_Parameter(BuiltInParameter.TEXT_BACKGROUND)?.Set((int)TextElementBackground.TBGR_TRANSPARENT);
            return created;
        }
    }
}
