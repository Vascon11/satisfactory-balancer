using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SatisfactoryBalancer.Avalonia.Localization;
using SatisfactoryBalancer.Avalonia.Manual;
using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Avalonia.Controls;

/// <summary>
/// Canvas interativo do modo Manual: clique direito rápido no vazio abre um menu
/// (adicionar receita/extrator, mesmo mecanismo do PlantCanvas — botão direito inicia
/// pan, soltar com deslocamento &lt;5px e sem nó sob o cursor abre o ContextMenu),
/// arrastar o corpo de um nó move, arrastar de uma porta até outra compatível conecta.
/// Sem desfazer/copiar/salvar na v1 — ver README.
/// </summary>
public class ManualProductionCanvas : Control
{
    private readonly ManualProductionGraph _graph = new();
    private GameDataset? _dataset;
    private Dictionary<string, ManualNodeResult> _results = [];
    private Dictionary<string, NodeLayout> _layout = [];

    private const double NodeWidth = 240;
    private const double RowHeight = 20;
    private const double HeaderHeight = 26;
    private const double PortRadius = 5;
    private const double PortHitRadius = 9;
    private const double ConnectionHitThreshold = 6;

    private double _zoom = 1.0;
    private Point _pan = new(60, 60);
    private bool _isPanning;
    private bool _panFromRight;
    private Point _dragStart, _panAtDragStart;

    private ManualNode? _draggingNode;
    private Point _dragNodeGrabOffset;

    private (ManualNode Node, ItemId Item, bool IsOutput)? _draggingFromPort;
    private Point? _dragPortCurrentWorld;
    private Point _portPressScreen;

    private ManualNode? _selectedNode;
    private ManualConnection? _selectedConnection;

    private sealed class NodeLayout
    {
        public required ManualNode Node;
        public double Height;
        public List<(ItemId Item, Point WorldPos)> InputPorts = [];
        public List<(ItemId Item, Point WorldPos)> OutputPorts = [];
    }

    private static readonly IBrush BgBrush = new SolidColorBrush(Color.FromRgb(15, 23, 42));
    private static readonly IBrush NodeBrush = new SolidColorBrush(Color.FromRgb(30, 41, 59));
    private static readonly IBrush ExtractorBrush = new SolidColorBrush(Color.FromRgb(51, 42, 20));
    private static readonly IPen NodePen = new Pen(new SolidColorBrush(Color.FromRgb(51, 65, 85)), 1.5);
    private static readonly IPen SelectedPen = new Pen(new SolidColorBrush(Color.FromRgb(245, 158, 11)), 2.5);
    private static readonly IPen EdgePen = new Pen(new SolidColorBrush(Color.FromRgb(100, 116, 139)), 1.5);
    private static readonly IPen SelectedEdgePen = new Pen(new SolidColorBrush(Color.FromRgb(245, 158, 11)), 2.5);
    private static readonly IPen DraftPen = new Pen(new SolidColorBrush(Color.FromRgb(59, 130, 246)), 1.5)
        { DashStyle = new DashStyle([4, 3], 0) };
    private static readonly IPen CyclePen = new Pen(new SolidColorBrush(Color.FromRgb(239, 68, 68)), 2);

    public event Action? Changed;
    public event Action<Point>? RequestAddRecipe;
    public event Action<Point>? RequestAddExtractor;

    /// <summary>
    /// Clique rápido (sem arrastar) numa porta de entrada ainda sem ligação — o
    /// MainWindow escuta pra abrir o buscador de receita já filtrado nesse item.
    /// </summary>
    internal event Action<ManualNode, ItemId, Point>? RequestSearchForInput;

    /// <summary>
    /// Clique rápido numa porta de saída — busca receitas que usam esse item como
    /// ingrediente (o que dá pra fabricar a partir dele).
    /// </summary>
    internal event Action<ManualNode, ItemId, Point>? RequestSearchForOutput;

    public ManualProductionCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    public void SetDataset(GameDataset dataset)
    {
        _dataset = dataset;
        Recompute();
    }

    public void AddRecipeNode(Recipe recipe, Point worldPosition)
    {
        _graph.AddNode(new ManualNode
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Recipe = recipe,
            X = worldPosition.X,
            Y = worldPosition.Y,
        });
        Recompute();
    }

    public void AddExtractorNode(ItemId item, double ratePerMinute, Point worldPosition)
    {
        _graph.AddNode(new ManualNode
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            ExtractorItem = item,
            ExtractorRatePerMinute = ratePerMinute,
            X = worldPosition.X,
            Y = worldPosition.Y,
        });
        Recompute();
    }

    /// <summary>Cria um nó de receita e já liga a saída dele (item) na entrada de targetNode.</summary>
    internal void AddRecipeNodeAndConnectToInput(Recipe recipe, ItemId item, ManualNode targetNode, Point worldPosition)
    {
        var newNode = new ManualNode
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Recipe = recipe,
            X = worldPosition.X,
            Y = worldPosition.Y,
        };
        _graph.AddNode(newNode);
        _graph.Connect(newNode.Id, targetNode.Id, item);
        Recompute();
    }

    /// <summary>Cria um nó de receita e já liga a saída de sourceNode (item) na entrada dele.</summary>
    internal void AddRecipeNodeAndConnectFromOutput(Recipe recipe, ItemId item, ManualNode sourceNode, Point worldPosition)
    {
        var newNode = new ManualNode
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Recipe = recipe,
            X = worldPosition.X,
            Y = worldPosition.Y,
        };
        _graph.AddNode(newNode);
        _graph.Connect(sourceNode.Id, newNode.Id, item);
        Recompute();
    }

    public void Clear()
    {
        _graph.Nodes.Clear();
        _graph.Connections.Clear();
        _selectedNode = null;
        _selectedConnection = null;
        Recompute();
    }

    internal IReadOnlyList<ManualNode> Nodes => _graph.Nodes;
    internal IReadOnlyDictionary<string, ManualNodeResult> Results => _results;
    public int NodeCount => _graph.Nodes.Count;

    private void Recompute()
    {
        if (_dataset is not null)
            _results = _graph.Compute(_dataset);
        Changed?.Invoke();
        InvalidateVisual();
    }

    // ── Layout ────────────────────────────────────────────────────────────────

    private void RebuildLayout()
    {
        _layout.Clear();
        if (_dataset is null) return;

        foreach (var node in _graph.Nodes)
        {
            var inputs = node.Recipe?.Ingredients.Select(i => i.Item).ToList() ?? [];
            var outputs = node.IsExtractor
                ? [node.ExtractorItem!]
                : node.Recipe!.Products.Select(p => p.Item).ToList();

            // Entradas empilhadas primeiro, depois saídas — nunca na mesma linha, senão o
            // texto de uma porta colide com o da outra quando os nomes são compridos.
            var totalRows = inputs.Count + outputs.Count;
            var nl = new NodeLayout { Node = node, Height = HeaderHeight + Math.Max(totalRows, 1) * RowHeight + 10 };

            int row = 0;
            foreach (var item in inputs)
            {
                nl.InputPorts.Add((item, new Point(node.X, node.Y + HeaderHeight + row * RowHeight + RowHeight / 2)));
                row++;
            }
            foreach (var item in outputs)
            {
                nl.OutputPorts.Add((item, new Point(node.X + NodeWidth, node.Y + HeaderHeight + row * RowHeight + RowHeight / 2)));
                row++;
            }

            _layout[node.Id] = nl;
        }
    }

    // ── Hit-testing ──────────────────────────────────────────────────────────

    private (ManualNode Node, ItemId Item, bool IsOutput, Point WorldPos)? HitTestPort(Point world)
    {
        foreach (var nl in _layout.Values)
        {
            foreach (var (item, pos) in nl.InputPorts)
                if (Distance(pos, world) <= PortHitRadius) return (nl.Node, item, false, pos);
            foreach (var (item, pos) in nl.OutputPorts)
                if (Distance(pos, world) <= PortHitRadius) return (nl.Node, item, true, pos);
        }
        return null;
    }

    private ManualNode? HitTestNode(Point world)
    {
        foreach (var nl in _layout.Values)
            if (world.X >= nl.Node.X && world.X <= nl.Node.X + NodeWidth &&
                world.Y >= nl.Node.Y && world.Y <= nl.Node.Y + nl.Height)
                return nl.Node;
        return null;
    }

    private ManualConnection? HitTestConnection(Point world)
    {
        foreach (var conn in _graph.Connections)
        {
            if (!_layout.TryGetValue(conn.FromNodeId, out var fromLayout)) continue;
            if (!_layout.TryGetValue(conn.ToNodeId, out var toLayout)) continue;
            var fromPort = fromLayout.OutputPorts.FirstOrDefault(p => p.Item == conn.Item);
            var toPort = toLayout.InputPorts.FirstOrDefault(p => p.Item == conn.Item);
            if (fromPort.WorldPos == default || toPort.WorldPos == default) continue;
            if (DistanceToSegment(world, fromPort.WorldPos, toPort.WorldPos) <= ConnectionHitThreshold)
                return conn;
        }
        return null;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        var ab = b - a;
        var lengthSq = ab.X * ab.X + ab.Y * ab.Y;
        if (lengthSq < 1e-6) return Distance(p, a);
        var t = Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / lengthSq, 0, 1);
        var projection = new Point(a.X + ab.X * t, a.Y + ab.Y * t);
        return Distance(p, projection);
    }

    private Point ScreenToWorld(Point screen) => new((screen.X - _pan.X) / _zoom, (screen.Y - _pan.Y) / _zoom);

    // ── Eventos de mouse/teclado ─────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var props = e.GetCurrentPoint(this).Properties;
        var screen = e.GetPosition(this);
        var world = ScreenToWorld(screen);

        if (props.IsRightButtonPressed)
        {
            _isPanning = true;
            _panFromRight = true;
            _dragStart = screen;
            _panAtDragStart = _pan;
            e.Pointer.Capture(this);
            return;
        }

        if (!props.IsLeftButtonPressed) return;

        var port = HitTestPort(world);
        if (port is not null)
        {
            _draggingFromPort = (port.Value.Node, port.Value.Item, port.Value.IsOutput);
            _dragPortCurrentWorld = world;
            _portPressScreen = screen;
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }

        var connection = HitTestConnection(world);
        if (connection is not null)
        {
            _selectedConnection = connection;
            _selectedNode = null;
            InvalidateVisual();
            return;
        }

        var node = HitTestNode(world);
        if (node is not null)
        {
            _selectedNode = node;
            _selectedConnection = null;
            _draggingNode = node;
            _dragNodeGrabOffset = new Point(world.X - node.X, world.Y - node.Y);
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }

        _selectedNode = null;
        _selectedConnection = null;
        _isPanning = true;
        _panFromRight = false;
        _dragStart = screen;
        _panAtDragStart = _pan;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var screen = e.GetPosition(this);
        var world = ScreenToWorld(screen);

        if (_draggingFromPort is not null)
        {
            _dragPortCurrentWorld = world;
            InvalidateVisual();
            return;
        }

        if (_draggingNode is not null)
        {
            _draggingNode.X = world.X - _dragNodeGrabOffset.X;
            _draggingNode.Y = world.Y - _dragNodeGrabOffset.Y;
            InvalidateVisual();
            return;
        }

        if (_isPanning)
        {
            _pan = new Point(
                _panAtDragStart.X + (screen.X - _dragStart.X),
                _panAtDragStart.Y + (screen.Y - _dragStart.Y));
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var screen = e.GetPosition(this);
        var world = ScreenToWorld(screen);

        if (_draggingFromPort is { } from)
        {
            var moved = Math.Abs(screen.X - _portPressScreen.X) >= 5 || Math.Abs(screen.Y - _portPressScreen.Y) >= 5;
            var alreadyConnected = _graph.Connections.Any(c => c.ToNodeId == from.Node.Id && c.Item == from.Item);

            if (!moved && !from.IsOutput && !alreadyConnected)
            {
                RequestSearchForInput?.Invoke(from.Node, from.Item, world);
            }
            else if (!moved && from.IsOutput)
            {
                RequestSearchForOutput?.Invoke(from.Node, from.Item, world);
            }
            else
            {
                var target = HitTestPort(world);
                if (target is not null && target.Value.Node != from.Node &&
                    target.Value.IsOutput != from.IsOutput && target.Value.Item == from.Item)
                {
                    var (outputNode, inputNode) = from.IsOutput
                        ? (from.Node, target.Value.Node)
                        : (target.Value.Node, from.Node);
                    _graph.Connect(outputNode.Id, inputNode.Id, from.Item);
                    Recompute();
                }
            }

            _draggingFromPort = null;
            _dragPortCurrentWorld = null;
            e.Pointer.Capture(null);
            InvalidateVisual();
            return;
        }

        if (_draggingNode is not null)
        {
            _draggingNode = null;
            e.Pointer.Capture(null);
            InvalidateVisual();
            return;
        }

        if (_isPanning)
        {
            if (_panFromRight)
            {
                var moved = Math.Abs(screen.X - _dragStart.X) >= 5 || Math.Abs(screen.Y - _dragStart.Y) >= 5;
                if (!moved && HitTestNode(world) is null)
                    ShowQuickMenu(world);
            }
            _isPanning = false;
            _panFromRight = false;
            e.Pointer.Capture(null);
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var mouse = e.GetPosition(this);
        double factor = e.Delta.Y > 0 ? 1.15 : 1 / 1.15;
        double newZoom = Math.Clamp(_zoom * factor, 0.2, 4.0);

        _pan = new Point(
            mouse.X - (mouse.X - _pan.X) * (newZoom / _zoom),
            mouse.Y - (mouse.Y - _pan.Y) * (newZoom / _zoom));
        _zoom = newZoom;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Delete) return;

        if (_selectedNode is not null)
        {
            _graph.RemoveNode(_selectedNode.Id);
            _selectedNode = null;
            Recompute();
        }
        else if (_selectedConnection is not null)
        {
            _graph.Disconnect(_selectedConnection);
            _selectedConnection = null;
            Recompute();
        }
    }

    private void ShowQuickMenu(Point world)
    {
        var addRecipe = new MenuItem { Header = "➕ Adicionar receita aqui" };
        addRecipe.Click += (_, _) => RequestAddRecipe?.Invoke(world);
        var addExtractor = new MenuItem { Header = "⛏ Adicionar extrator aqui" };
        addExtractor.Click += (_, _) => RequestAddExtractor?.Invoke(world);

        var menu = new ContextMenu { ItemsSource = new[] { addRecipe, addExtractor } };
        menu.Open(this);
    }

    // ── Render ────────────────────────────────────────────────────────────────

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        ctx.DrawRectangle(BgBrush, null, bounds);

        if (_dataset is null) return;
        RebuildLayout();

        using var _ = ctx.PushTransform(Matrix.CreateTranslation(_pan.X, _pan.Y) * Matrix.CreateScale(_zoom, _zoom));

        DrawConnections(ctx);

        if (_draggingFromPort is { } from && _dragPortCurrentWorld is { } cur && _layout.TryGetValue(from.Node.Id, out var fromLayout))
        {
            var startPort = from.IsOutput
                ? fromLayout.OutputPorts.FirstOrDefault(p => p.Item == from.Item)
                : fromLayout.InputPorts.FirstOrDefault(p => p.Item == from.Item);
            ctx.DrawLine(DraftPen, startPort.WorldPos, cur);
        }

        DrawNodes(ctx);

        if (_graph.Nodes.Count == 0)
            DrawCenteredText(ctx, "Clique com o botão direito pra adicionar uma receita ou um extrator", bounds);
    }

    private void DrawConnections(DrawingContext ctx)
    {
        foreach (var conn in _graph.Connections)
        {
            if (!_layout.TryGetValue(conn.FromNodeId, out var fromLayout)) continue;
            if (!_layout.TryGetValue(conn.ToNodeId, out var toLayout)) continue;
            var from = fromLayout.OutputPorts.FirstOrDefault(p => p.Item == conn.Item).WorldPos;
            var to = toLayout.InputPorts.FirstOrDefault(p => p.Item == conn.Item).WorldPos;

            var pen = conn == _selectedConnection ? SelectedEdgePen : EdgePen;
            var cx1 = from.X + (to.X - from.X) * 0.5;

            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                gc.BeginFigure(from, false);
                gc.CubicBezierTo(new Point(cx1, from.Y), new Point(cx1, to.Y), to);
            }
            ctx.DrawGeometry(null, pen, geo);
        }
    }

    private void DrawNodes(DrawingContext ctx)
    {
        foreach (var nl in _layout.Values)
        {
            var node = nl.Node;
            var result = _results.GetValueOrDefault(node.Id);
            var bg = node.IsExtractor ? ExtractorBrush : NodeBrush;
            var pen = node == _selectedNode ? SelectedPen : (result?.HasCycle == true ? CyclePen : NodePen);

            var rect = new Rect(node.X, node.Y, NodeWidth, nl.Height);
            ctx.DrawRectangle(bg, pen, new RoundedRect(rect, 8));

            var title = node.IsExtractor
                ? $"⛏ {PtBrNames.Item(_dataset!.ItemById(node.ExtractorItem!))}"
                : $"{PtBrNames.Recipe(node.Recipe!, _dataset!)}";
            DrawText(ctx, title, new Point(node.X + 8, node.Y + 6), Brushes.White, 12, bold: true);

            if (node.IsExtractor)
            {
                var (item, pos) = nl.OutputPorts[0];
                DrawPort(ctx, pos, true);
                DrawText(ctx, $"{PtBrNames.Item(_dataset!.ItemById(item))}  {node.ExtractorRatePerMinute:0.##}/min",
                    new Point(node.X + 10, pos.Y - 7), new SolidColorBrush(Color.FromRgb(134, 239, 172)), 11);
            }
            else
            {
                foreach (var (item, pos) in nl.InputPorts)
                {
                    var utilization = result?.InputUtilization.GetValueOrDefault(item) ?? 0;
                    DrawPort(ctx, pos, false, UtilizationBrush(utilization));
                    DrawText(ctx, $"{PtBrNames.Item(_dataset!.ItemById(item))}  {utilization * 100:0}%",
                        new Point(node.X + 10, pos.Y - 7), UtilizationBrush(utilization), 11);
                }
                foreach (var (item, pos) in nl.OutputPorts)
                {
                    var rate = result?.OutputRatePerMinute.GetValueOrDefault(item) ?? 0;
                    DrawPort(ctx, pos, true);
                    var text = $"{PtBrNames.Item(_dataset!.ItemById(item))}  {rate:0.##}/min";
                    var ft = MakeText(text, 11);
                    DrawText(ctx, text, new Point(pos.X - 10 - ft.Width, pos.Y - 7),
                        new SolidColorBrush(Color.FromRgb(148, 163, 184)), 11);
                }
            }
        }
    }

    private static IBrush UtilizationBrush(double utilization) => utilization switch
    {
        <= 0 => new SolidColorBrush(Color.FromRgb(100, 116, 139)),
        < 0.999 => new SolidColorBrush(Color.FromRgb(245, 158, 11)),
        <= 1.001 => new SolidColorBrush(Color.FromRgb(34, 197, 94)),
        _ => new SolidColorBrush(Color.FromRgb(249, 115, 22)),
    };

    private static void DrawPort(DrawingContext ctx, Point pos, bool isOutput, IBrush? brush = null)
    {
        var fill = brush ?? new SolidColorBrush(isOutput
            ? Color.FromRgb(239, 68, 68)
            : Color.FromRgb(34, 197, 94));
        ctx.DrawEllipse(fill, NodePen, pos, PortRadius, PortRadius);
    }

    private static FormattedText MakeText(string text, double size) => new(
        text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface("sans-serif"), size, Brushes.White);

    private static void DrawText(DrawingContext ctx, string text, Point at, IBrush brush, double size, bool bold = false)
    {
        var ft = new FormattedText(
            text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("sans-serif", FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal),
            size, brush);
        ctx.DrawText(ft, at);
    }

    private static void DrawCenteredText(DrawingContext ctx, string text, Rect bounds)
    {
        var ft = new FormattedText(
            text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("sans-serif"), 14, new SolidColorBrush(Color.FromRgb(100, 116, 139)));
        ctx.DrawText(ft, new Point((bounds.Width - ft.Width) / 2, (bounds.Height - ft.Height) / 2));
    }
}
