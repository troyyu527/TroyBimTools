using Autodesk.Revit.DB;
using Autodesk.Revit.DB.DirectContext3D;
using Autodesk.Revit.DB.ExternalService;
using Autodesk.Revit.UI;
using RevitBimAiAgent.Models;

namespace RevitBimAiAgent.Services;

/// <summary>
/// Draws the waiting plan's lines (<see cref="PlanPreviewGeometry"/>) in every view of its document as temporary
/// graphics (F13): new elements green, changed elements orange. Nothing is written to the model, so the preview adds
/// no undo step and works in Viewer mode. Registered with Revit's DirectContext3D service on first use.
/// </summary>
public sealed class PlanPreviewServer : IDirectContext3DServer
{
    private static readonly Guid ServerId = new("6f0d6f2e-5b8a-4e7e-9a55-3f6a2b1c9d41");
    private static readonly ColorWithTransparency NewColor = new(0, 150, 70, 0);
    private static readonly ColorWithTransparency ChangedColor = new(235, 120, 0, 0);

    /// <summary>Vertices per buffer, well inside the index range.</summary>
    private const int LinesPerBuffer = 8000;

    private readonly object _gate = new();
    private Document? _document;
    private IReadOnlyList<PreviewLine> _lines = [];
    private List<(VertexBuffer Vertices, IndexBuffer Indices, int Lines)>? _buffers;
    private bool _registered;

    /// <summary>How many lines are drawn now (the in-Revit checks read it).</summary>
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

    /// <summary>Draws <paramref name="lines"/> in <paramref name="uiDocument"/>'s views, replacing what was drawn. Revit's thread.</summary>
    public void Show(UIDocument uiDocument, IReadOnlyList<PreviewLine> lines)
    {
        Register();
        lock (_gate)
        {
            _document = uiDocument.Document;
            _lines = lines;
            _buffers = null;
        }

        uiDocument.RefreshActiveView();
    }

    /// <summary>Removes the preview. Revit's thread.</summary>
    public void Clear(UIDocument? uiDocument)
    {
        lock (_gate)
        {
            _document = null;
            _lines = [];
            _buffers = null;
        }

        uiDocument?.RefreshActiveView();
    }

    public Guid GetServerId() => ServerId;

    public ExternalServiceId GetServiceId() => ExternalServices.BuiltInExternalServices.DirectContext3DService;

    public string GetName() => "BIM AI Agent plan preview";

    public string GetVendorId() => "TroyBimTools";

    public string GetDescription() => "Draws a change plan that waits for Apply.";

    public string GetApplicationId() => "";

    public string GetSourceId() => "";

    public bool UsesHandles() => false;

    public bool UseInTransparentPass(View view) => false;

    public bool CanExecute(View view)
    {
        lock (_gate)
        {
            return _document is not null && _lines.Count > 0 && view.Document.Equals(_document);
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

            IEnumerable<double[]> points = _lines.SelectMany(l => new[] { l.FromMm, l.ToMm }).ToList();
            return new Outline(
                Feet(points.Min(p => p[0]), points.Min(p => p[1]), points.Min(p => p[2])),
                Feet(points.Max(p => p[0]), points.Max(p => p[1]), points.Max(p => p[2])));
        }
    }

    public void RenderScene(View view, DisplayStyle displayStyle)
    {
        if (DrawContext.IsTransparentPass())
        {
            return;
        }

        List<(VertexBuffer Vertices, IndexBuffer Indices, int Lines)> buffers;
        lock (_gate)
        {
            buffers = _buffers ??= Build(_lines);
        }

        var format = new VertexFormat(VertexFormatBits.PositionColored);
        var effect = new EffectInstance(VertexFormatBits.PositionColored);
        foreach ((VertexBuffer vertices, IndexBuffer indices, int lines) in buffers)
        {
            DrawContext.FlushBuffer(vertices, lines * 2, indices, lines * IndexLine.GetSizeInShortInts(), format, effect, PrimitiveType.LineList, 0, lines);
        }
    }

    private void Register()
    {
        if (_registered)
        {
            return;
        }

        var service = (MultiServerService)ExternalServiceRegistry.GetService(ExternalServices.BuiltInExternalServices.DirectContext3DService);
        service.AddServer(this);
        IList<Guid> active = service.GetActiveServerIds();
        active.Add(ServerId);
        service.SetActiveServers(active);
        _registered = true;
    }

    private static List<(VertexBuffer, IndexBuffer, int)> Build(IReadOnlyList<PreviewLine> lines)
    {
        var buffers = new List<(VertexBuffer, IndexBuffer, int)>();
        for (int start = 0; start < lines.Count; start += LinesPerBuffer)
        {
            List<PreviewLine> chunk = lines.Skip(start).Take(LinesPerBuffer).ToList();
            int floats = chunk.Count * 2 * VertexPositionColored.GetSizeInFloats();
            var vertices = new VertexBuffer(floats);
            vertices.Map(floats);
            VertexStreamPositionColored vertexStream = vertices.GetVertexStreamPositionColored();
            foreach (PreviewLine line in chunk)
            {
                ColorWithTransparency color = line.IsNew ? NewColor : ChangedColor;
                vertexStream.AddVertex(new VertexPositionColored(Feet(line.FromMm), color));
                vertexStream.AddVertex(new VertexPositionColored(Feet(line.ToMm), color));
            }

            vertices.Unmap();

            int shorts = chunk.Count * IndexLine.GetSizeInShortInts();
            var indices = new IndexBuffer(shorts);
            indices.Map(shorts);
            IndexStreamLine indexStream = indices.GetIndexStreamLine();
            for (int i = 0; i < chunk.Count; i++)
            {
                indexStream.AddLine(new IndexLine(i * 2, i * 2 + 1));
            }

            indices.Unmap();
            buffers.Add((vertices, indices, chunk.Count));
        }

        return buffers;
    }

    private static XYZ Feet(double[] mm) => Feet(mm[0], mm[1], mm[2]);

    private static XYZ Feet(double x, double y, double z) =>
        new(UnitUtils.ConvertToInternalUnits(x, UnitTypeId.Millimeters), UnitUtils.ConvertToInternalUnits(y, UnitTypeId.Millimeters),
            UnitUtils.ConvertToInternalUnits(z, UnitTypeId.Millimeters));
}
