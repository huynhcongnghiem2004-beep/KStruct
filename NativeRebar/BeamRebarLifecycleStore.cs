using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeRebar
{
    /// <summary>
    /// Tracks KStruct-generated beam rebar lifecycle via Revit ExtensibleStorage
    /// instead of hijacking NUMBER_PARTITION_PARAM, while preserving backward
    /// compatibility with legacy bars tagged via Partition ("KSTR_BEAM_*" / "KSTR_CURVED_BEAM_*").
    /// </summary>
    internal static class BeamRebarLifecycleStore
    {
        private static readonly Guid SchemaGuid = new Guid("8C4E91A2-6B5D-4F03-9E18-3A2C7F4D1B90");
        private const string SchemaName = "KStructBeamRebarLifecycle";
        private const string FieldManagedKey = "ManagedKey";
        private const string FieldBeamHostId = "BeamHostId";

        private static Schema GetOrCreateSchema()
        {
            Schema schema = Schema.Lookup(SchemaGuid);
            if (schema != null) return schema;
            var builder = new SchemaBuilder(SchemaGuid);
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.SetSchemaName(SchemaName);
            builder.SetDocumentation("Tracks KStruct beam rebar ownership without modifying NUMBER_PARTITION_PARAM.");
            builder.AddSimpleField(FieldManagedKey, typeof(string));
            builder.AddSimpleField(FieldBeamHostId, typeof(string));
            return builder.Finish();
        }

        internal static void TagManagedBar(Rebar rebar, string managedKey, ElementId beamId)
        {
            if (rebar == null || string.IsNullOrWhiteSpace(managedKey)) return;
            Schema schema = GetOrCreateSchema();
            var entity = new Entity(schema);
            entity.Set(FieldManagedKey, managedKey);
            entity.Set(FieldBeamHostId, beamId != null ? beamId.Value.ToString(CultureInfo.InvariantCulture) : "");
            rebar.SetEntity(entity);
        }

        internal static bool IsManagedBar(Rebar rebar, string managedKey)
        {
            if (rebar == null || string.IsNullOrWhiteSpace(managedKey)) return false;
            Schema schema = Schema.Lookup(SchemaGuid);
            if (schema != null)
            {
                Entity entity = rebar.GetEntity(schema);
                if (entity.IsValid())
                {
                    string storedKey = entity.Get<string>(FieldManagedKey);
                    if (string.Equals(storedKey, managedKey, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            // Backward compatibility: recognize legacy KStruct bars tagged in Partition.
            Parameter partition = rebar.get_Parameter(BuiltInParameter.NUMBER_PARTITION_PARAM);
            return partition != null && partition.HasValue &&
                string.Equals(partition.AsString(), managedKey, StringComparison.OrdinalIgnoreCase);
        }

        internal static List<ElementId> FindManagedBars(Document doc, ElementId beamId, string keyPrefix)
        {
            string managedKey = keyPrefix + beamId.Value.ToString(CultureInfo.InvariantCulture);
            return new FilteredElementCollector(doc).OfClass(typeof(Rebar)).WhereElementIsNotElementType()
                .Cast<Rebar>()
                .Where(bar => bar.GetHostId() == beamId && IsManagedBar(bar, managedKey))
                .Select(bar => bar.Id)
                .ToList();
        }
    }
}
