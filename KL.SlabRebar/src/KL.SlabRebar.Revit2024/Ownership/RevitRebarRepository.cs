using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Revit2024.Ownership
{
    public sealed class RevitRebarRepository : IRebarRepository
    {
        private readonly Document _doc;
        private static readonly Guid SchemaId = new Guid(OwnershipMetadata.SchemaGuid);

        public RevitRebarRepository(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
        }

        private static Schema GetOrCreateSchema()
        {
            var existing = Schema.Lookup(SchemaId);
            if (existing != null) return existing;

            var builder = new SchemaBuilder(SchemaId);
            builder.SetSchemaName("KLSlabRebarOwnership");
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField("SchemaVersion", typeof(int));
            builder.AddSimpleField("PluginManaged", typeof(bool));
            builder.AddSimpleField("PluginVersion", typeof(string));
            builder.AddSimpleField("HostUniqueId", typeof(string));
            builder.AddSimpleField("PanelId", typeof(string));
            builder.AddSimpleField("Role", typeof(string));
            builder.AddSimpleField("LogicalGroupId", typeof(string));
            builder.AddSimpleField("ConfigHash", typeof(string));
            builder.AddSimpleField("GeometryHash", typeof(string));
            builder.AddSimpleField("GenerationRunId", typeof(string));
            return builder.Finish();
        }

        public List<OwnershipMetadata> ReadByHost(string hostUniqueId)
        {
            var results = new List<OwnershipMetadata>();
            var schema = Schema.Lookup(SchemaId);
            if (schema == null) return results;

            var rebars = new FilteredElementCollector(_doc)
                .OfClass(typeof(Autodesk.Revit.DB.Structure.Rebar))
                .Cast<Autodesk.Revit.DB.Structure.Rebar>();

            var hostElem = _doc.GetElement(hostUniqueId);
            var hostId = hostElem?.Id ?? ElementId.InvalidElementId;

            foreach (var rb in rebars)
            {
                var entity = rb.GetEntity(schema);
                if (entity == null || !entity.IsValid())
                {
                    // Only include manual bars that actually belong to this host.
                    if (hostId != ElementId.InvalidElementId && rb.GetHostId() != hostId)
                        continue;

                    results.Add(new OwnershipMetadata
                    {
                        PluginManaged = false,
                        ElementUniqueId = rb.UniqueId,
                        HostUniqueId = hostUniqueId
                    });
                    continue;
                }

                string storedHost = entity.Get<string>("HostUniqueId");
                if (storedHost != hostUniqueId) continue;

                Enum.TryParse(entity.Get<string>("Role"), out LayerRole role);
                results.Add(new OwnershipMetadata
                {
                    SchemaVersion = entity.Get<int>("SchemaVersion"),
                    PluginManaged = entity.Get<bool>("PluginManaged"),
                    PluginVersion = entity.Get<string>("PluginVersion"),
                    HostUniqueId = storedHost,
                    PanelId = entity.Get<string>("PanelId"),
                    Role = role,
                    LogicalGroupId = entity.Get<string>("LogicalGroupId"),
                    ConfigHash = entity.Get<string>("ConfigHash"),
                    GeometryHash = entity.Get<string>("GeometryHash"),
                    GenerationRunId = entity.Get<string>("GenerationRunId"),
                    ElementUniqueId = rb.UniqueId
                });
            }

            return results;
        }

        public void SaveOwnership(string elementUniqueId, OwnershipMetadata metadata)
        {
            var elem = _doc.GetElement(elementUniqueId);
            if (elem == null) return;
            var schema = GetOrCreateSchema();
            var entity = new Entity(schema);
            entity.Set("SchemaVersion", metadata.SchemaVersion);
            entity.Set("PluginManaged", metadata.PluginManaged);
            entity.Set("PluginVersion", metadata.PluginVersion ?? "3.0.0-preview.1");
            entity.Set("HostUniqueId", metadata.HostUniqueId ?? string.Empty);
            entity.Set("PanelId", metadata.PanelId ?? string.Empty);
            entity.Set("Role", metadata.Role.ToString());
            entity.Set("LogicalGroupId", metadata.LogicalGroupId ?? string.Empty);
            entity.Set("ConfigHash", metadata.ConfigHash ?? string.Empty);
            entity.Set("GeometryHash", metadata.GeometryHash ?? string.Empty);
            entity.Set("GenerationRunId", metadata.GenerationRunId ?? string.Empty);
            elem.SetEntity(entity);
        }

        public void DeleteManagedElements(IReadOnlyList<string> elementUniqueIds)
        {
            var schema = Schema.Lookup(SchemaId);
            if (schema == null) return;

            foreach (var uid in elementUniqueIds ?? new List<string>())
            {
                var elem = _doc.GetElement(uid);
                if (elem == null) continue;
                var entity = elem.GetEntity(schema);
                // Strictly refuse to delete any element lacking verified plugin ownership.
                if (entity == null || !entity.IsValid() || !entity.Get<bool>("PluginManaged"))
                    continue;
                _doc.Delete(elem.Id);
            }
        }
    }
}
