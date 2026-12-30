using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.DB.ExternalService;
using Autodesk.Revit.UI;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Revit2024.Preview
{
    /// <summary>
    /// Non-destructive viewport preview service using Revit DirectContext3D.
    /// Draws color-coded temporary line geometry with zero permanent elements in the Document.
    /// </summary>
    public sealed class RevitPreviewService : IPreviewService, IDisposable
    {
        private readonly UIDocument _uiDoc;
        private readonly SlabRebarPreviewServer _server;
        private static readonly Guid ServerGuid = new Guid("7C5E8D12-4F2A-4B9E-8E61-9A3C1D5F2001");

        public RevitPreviewService(Document doc)
            : this(doc != null ? new UIDocument(doc) : null)
        {
        }

        public RevitPreviewService(UIDocument uiDoc)
        {
            _uiDoc = uiDoc;
            _server = new SlabRebarPreviewServer(ServerGuid, uiDoc?.Document);
            RegisterServer(_server);
        }

        public void ShowPreview(RebarPlan plan)
        {
            _server.SetPlan(plan);
            _uiDoc?.UpdateAllOpenViews();
        }

        public void ClearPreview()
        {
            _server.SetPlan(null);
            _uiDoc?.UpdateAllOpenViews();
        }

        public void Dispose()
        {
            try
            {
                ClearPreview();
                _server.ReleaseBuffers();
                UnregisterServer(_server.GetServerId());
            }
            catch
            {
                // Best-effort cleanup on shutdown/close.
            }
        }

        private static void RegisterServer(SlabRebarPreviewServer server)
        {
            var service = ExternalServiceRegistry.GetService(ExternalServices.BuiltInExternalServices.DirectContext3DService) as MultiServerService;
            if (service == null) return;

            if (service.IsRegisteredServerId(server.GetServerId()))
                service.RemoveServer(server.GetServerId());

            service.AddServer(server);
            var active = service.GetActiveServerIds().ToList();
            if (!active.Contains(server.GetServerId()))
            {
                active.Add(server.GetServerId());
                service.SetActiveServers(active);
            }
        }

        private static void UnregisterServer(Guid serverId)
        {
            var service = ExternalServiceRegistry.GetService(ExternalServices.BuiltInExternalServices.DirectContext3DService) as MultiServerService;
            if (service == null) return;
            if (service.IsRegisteredServerId(serverId))
                service.RemoveServer(serverId);
        }

        private sealed class SlabRebarPreviewServer : IDirectContext3DServer
        {
            private readonly Guid _serverId;
            private readonly Document _doc;
            private readonly object _sync = new object();
            private List<(XYZ Start, XYZ End, ColorWithTransparency Color)> _segments = new List<(XYZ, XYZ, ColorWithTransparency)>();
            private Outline _boundingBox;

            private VertexBuffer _vertexBuffer;
            private IndexBuffer _indexBuffer;
            private EffectInstance _effectInstance;
            private VertexFormat _vertexFormat;
            private bool _dirty = true;

            public SlabRebarPreviewServer(Guid serverId, Document doc)
            {
                _serverId = serverId;
                _doc = doc;
            }

            public void SetPlan(RebarPlan plan)
            {
                lock (_sync)
                {
                    _segments.Clear();
                    _boundingBox = null;
                    _dirty = true;

                    if (plan?.Candidates == null || plan.Candidates.Count == 0)
                        return;

                    double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
                    double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;

                    foreach (var cand in plan.Candidates)
                    {
                        var color = GetColorForCandidate(cand, plan.Spec?.Position ?? BarPosition.Bottom);
                        foreach (var seg in cand.CenterlineCurves)
                        {
                            var p0 = new XYZ(UnitConverter.MmToFeet(seg.Start.X), UnitConverter.MmToFeet(seg.Start.Y), UnitConverter.MmToFeet(seg.Start.Z));
                            var p1 = new XYZ(UnitConverter.MmToFeet(seg.End.X), UnitConverter.MmToFeet(seg.End.Y), UnitConverter.MmToFeet(seg.End.Z));
                            if (p0.DistanceTo(p1) < 1e-4) continue;

                            _segments.Add((p0, p1, color));
                            minX = Math.Min(minX, Math.Min(p0.X, p1.X));
                            minY = Math.Min(minY, Math.Min(p0.Y, p1.Y));
                            minZ = Math.Min(minZ, Math.Min(p0.Z, p1.Z));
                            maxX = Math.Max(maxX, Math.Max(p0.X, p1.X));
                            maxY = Math.Max(maxY, Math.Max(p0.Y, p1.Y));
                            maxZ = Math.Max(maxZ, Math.Max(p0.Z, p1.Z));
                        }
                    }

                    if (_segments.Count > 0)
                        _boundingBox = new Outline(new XYZ(minX, minY, minZ), new XYZ(maxX, maxY, maxZ));
                }
            }

            private static ColorWithTransparency GetColorForCandidate(BarCandidate c, BarPosition pos)
            {
                if (c.Status != BarCandidateStatus.Valid)
                    return new ColorWithTransparency(245, 158, 11, 0); // Amber warning/invalid
                return pos == BarPosition.Top
                    ? new ColorWithTransparency(220, 38, 38, 0)       // Red top bars
                    : new ColorWithTransparency(37, 99, 235, 0);      // Blue bottom bars
            }

            public bool CanExecute(View dBView)
            {
                if (dBView == null) return false;
                if (_doc != null && !dBView.Document.Equals(_doc)) return false;
                return dBView.ViewType == ViewType.FloorPlan ||
                       dBView.ViewType == ViewType.EngineeringPlan ||
                       dBView.ViewType == ViewType.Section ||
                       dBView.ViewType == ViewType.Detail ||
                       dBView.ViewType == ViewType.ThreeD;
            }

            public string GetApplicationId() => "KL.SlabRebar";
            public string GetDescription() => "KL Slab Rebar 3.0 temporary viewport preview";
            public string GetName() => "KL Slab Rebar Preview Server";
            public Guid GetServerId() => _serverId;
            public ExternalServiceId GetServiceId() => ExternalServices.BuiltInExternalServices.DirectContext3DService;
            public string GetSourceId() => "KL.SlabRebar.Preview";
            public string GetVendorId() => "KLST";
            public bool UsesHandles() => false;
            public bool UseInTransparentPass(View dBView) => true;

            public Outline GetBoundingBox(View dBView)
            {
                lock (_sync) { return _boundingBox; }
            }

            public void RenderScene(View dBView, DisplayStyle displayStyle)
            {
                lock (_sync)
                {
                    if (_segments.Count == 0) return;

                    if (_dirty || _vertexBuffer == null || _indexBuffer == null)
                        RebuildBuffers();

                    if (_vertexBuffer == null || _indexBuffer == null) return;

                    DrawContext.FlushBuffer(
                        _vertexBuffer,
                        _segments.Count * 2,
                        _indexBuffer,
                        _segments.Count * 2,
                        _vertexFormat,
                        _effectInstance,
                        PrimitiveType.LineList,
                        0,
                        _segments.Count);
                }
            }

            private void RebuildBuffers()
            {
                DisposeBuffers();
                int vertexCount = _segments.Count * 2;
                int vertexSizeInFloats = VertexPositionColored.GetSizeInFloats();
                _vertexFormat = new VertexFormat(VertexFormatBits.PositionColored);
                _effectInstance = new EffectInstance(VertexFormatBits.PositionColored);

                _vertexBuffer = new VertexBuffer(vertexCount * vertexSizeInFloats);
                _vertexBuffer.Map(vertexCount * vertexSizeInFloats);
                using (var vStream = _vertexBuffer.GetVertexStreamPositionColored())
                {
                    foreach (var (s, e, color) in _segments)
                    {
                        vStream.AddVertex(new VertexPositionColored(s, color));
                        vStream.AddVertex(new VertexPositionColored(e, color));
                    }
                }
                _vertexBuffer.Unmap();

                _indexBuffer = new IndexBuffer(vertexCount);
                _indexBuffer.Map(vertexCount);
                using (var iStream = _indexBuffer.GetIndexStreamLine())
                {
                    for (int i = 0; i < _segments.Count; i++)
                        iStream.AddLine(new IndexLine(i * 2, i * 2 + 1));
                }
                _indexBuffer.Unmap();

                _dirty = false;
            }

            public void ReleaseBuffers()
            {
                lock (_sync)
                {
                    DisposeBuffers();
                    _dirty = true;
                }
            }

            private void DisposeBuffers()
            {
                _vertexBuffer?.Dispose();
                _indexBuffer?.Dispose();
                _effectInstance?.Dispose();
                _vertexFormat?.Dispose();
                _vertexBuffer = null;
                _indexBuffer = null;
                _effectInstance = null;
                _vertexFormat = null;
            }
        }
    }
}
