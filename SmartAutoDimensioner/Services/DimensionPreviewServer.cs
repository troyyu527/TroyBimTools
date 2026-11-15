using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.DB.ExternalService;
using SmartAutoDimensioner.Models;

namespace SmartAutoDimensioner.Services;

/// <summary>
/// The preview in the view (F10): a DirectContext3D server that draws the planned strings' lines
/// (PreviewGeometry) as temporary graphics in one view of one document. Nothing is created in the model;
/// Clear removes the drawing. Registered with Revit's DirectContext3D service on first use.
/// </summary>
public sealed class DimensionPreviewServer : IDirectContext3DServer
{
    private static readonly Guid Id = new("C1A7E5D2-8B34-4F0A-9E61-2D7C4B9F3A85");
    private const double MmPerFoot = 304.8;

    private readonly object _gate = new();
    private IReadOnlyList<(XYZ A, XYZ B)> _lines = Array.Empty<(XYZ, XYZ)>();
    private ElementId? _viewId;
    private string? _documentPath;
    private bool _registered;
    private VertexBuffer? _vertices;
    private IndexBuffer? _indices;
    private VertexFormat? _format;
    private EffectInstance? _effect;
    private bool _buffersStale = true;

    /// <summary>How many lines are drawn now (0 = nothing).</summary>
    public int LineCount
    {
        get
        {
            lock (_gate)
            {
                return _lines.Count;
            }
        }
    }

    /// <summary>The view the preview is drawn in, if any.</summary>
    public ElementId? ViewId => _viewId;

    /// <summary>The drawn lines in model mm (for the checks: they must lie on the dimensions Run creates).</summary>
    public IReadOnlyList<(Pt2 A, Pt2 B)> LinesMm
    {
        get
        {
            lock (_gate)
            {
                return _lines.Select(l => (new Pt2(l.A.X * MmPerFoot, l.A.Y * MmPerFoot), new Pt2(l.B.X * MmPerFoot, l.B.Y * MmPerFoot))).ToList();
            }
        }
    }

    /// <summary>Draws the lines (model mm) in the view at its level's elevation; call in an API context.</summary>
    public void Show(Document doc, View view, IReadOnlyList<(Pt2 A, Pt2 B)> linesMm)
    {
        Register();
        double z = (view as ViewPlan)?.GenLevel?.Elevation ?? 0;
        lock (_gate)
        {
            _lines = linesMm.Select(l => (new XYZ(l.A.X / MmPerFoot, l.A.Y / MmPerFoot, z), new XYZ(l.B.X / MmPerFoot, l.B.Y / MmPerFoot, z))).ToList();
            _viewId = view.Id;
            _documentPath = doc.PathName + "|" + doc.Title;
            _buffersStale = true;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _lines = Array.Empty<(XYZ, XYZ)>();
            _viewId = null;
            _buffersStale = true;
        }
    }

    private void Register()
    {
        if (_registered)
        {
            return;
        }

        var service = (MultiServerService)ExternalServiceRegistry.GetService(ExternalServices.BuiltInExternalServices.DirectContext3DService);
        if (!service.IsRegisteredServerId(Id))
        {
            service.AddServer(this);
        }

        IList<Guid> active = service.GetActiveServerIds();
        if (!active.Contains(Id))
        {
            active.Add(Id);
            service.SetActiveServers(active);
        }

        _registered = true;
    }

    public Guid GetServerId() => Id;

    public string GetVendorId() => "TroyBimTools";

    public ExternalServiceId GetServiceId() => ExternalServices.BuiltInExternalServices.DirectContext3DService;

    public string GetName() => "Smart Auto-Dimensioner preview";

    public string GetDescription() => "Draws planned dimension strings before they are created.";

    public string GetApplicationId() => "";

    public string GetSourceId() => "";

    public bool UsesHandles() => false;

    public bool UseInTransparentPass(View view) => false;

    public bool CanExecute(View view)
    {
        lock (_gate)
        {
            return _lines.Count > 0 && view.Id == _viewId && view.Document.PathName + "|" + view.Document.Title == _documentPath;
        }
    }

    public Outline GetBoundingBox(View view)
    {
        lock (_gate)
        {
            if (_lines.Count == 0)
            {
                return new Outline(XYZ.Zero, XYZ.Zero);
            }

            var points = _lines.SelectMany(l => new[] { l.A, l.B }).ToList();
            return new Outline(
                new XYZ(points.Min(p => p.X), points.Min(p => p.Y), points.Min(p => p.Z) - 1),
                new XYZ(points.Max(p => p.X), points.Max(p => p.Y), points.Max(p => p.Z) + 1));
        }
    }

    public void RenderScene(View view, DisplayStyle displayStyle)
    {
        lock (_gate)
        {
            if (_lines.Count == 0)
            {
                return;
            }

            if (_buffersStale || _vertices is null || !_vertices.IsValid())
            {
                BuildBuffers();
            }

            DrawContext.FlushBuffer(_vertices, _lines.Count * 2, _indices, _lines.Count * 2, _format, _effect, PrimitiveType.LineList, 0, _lines.Count);
        }
    }

    /// <summary>One coloured vertex per line end and one index pair per line (green, like the Run button).</summary>
    private void BuildBuffers()
    {
        var colour = new ColorWithTransparency(46, 125, 50, 0);
        int vertexCount = _lines.Count * 2;
        _vertices = new VertexBuffer(VertexPositionColored.GetSizeInFloats() * vertexCount);
        _vertices.Map(VertexPositionColored.GetSizeInFloats() * vertexCount);
        VertexStreamPositionColored vertexStream = _vertices.GetVertexStreamPositionColored();
        foreach (var (a, b) in _lines)
        {
            vertexStream.AddVertex(new VertexPositionColored(a, colour));
            vertexStream.AddVertex(new VertexPositionColored(b, colour));
        }

        _vertices.Unmap();

        _indices = new IndexBuffer(IndexLine.GetSizeInShortInts() * _lines.Count);
        _indices.Map(IndexLine.GetSizeInShortInts() * _lines.Count);
        IndexStreamLine indexStream = _indices.GetIndexStreamLine();
        for (int i = 0; i < _lines.Count; i++)
        {
            indexStream.AddLine(new IndexLine(i * 2, i * 2 + 1));
        }

        _indices.Unmap();
        _format = new VertexFormat(VertexFormatBits.PositionColored);
        _effect = new EffectInstance(VertexFormatBits.PositionColored);
        _buffersStale = false;
    }
}
