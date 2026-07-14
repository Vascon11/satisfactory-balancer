using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SatisfactoryBalancer.Avalonia.Plant;

namespace SatisfactoryBalancer.Avalonia.Controls;

// DTOs de serialização da planta (Version reservado p/ evoluir o formato;
// máquinas referenciam a spec pelo nome do catálogo)
internal sealed record PlantFileDto(int Version, List<PlantMachineDto> Machines, List<PlantBeltDto> Belts);
internal sealed record PlantMachineDto(string Spec, int X, int Y, int Rotation);
internal sealed record PlantBeltDto(List<double[]> Points);

/// <summary>
/// Planta da fábrica: grade quadriculada onde 1 célula = 1m.
/// Interações: clique posiciona (modo de colocação), arrastar move a seleção,
/// arrastar o fundo vazio (ou Ctrl+arrastar) seleciona em retângulo,
/// botão direito ou do meio+arrastar faz pan, clique direito curto gira a
/// máquina, Ctrl+clique alterna item na seleção, roda do mouse dá zoom,
/// R gira, Del apaga, Ctrl+Z/Y desfaz/refaz, Ctrl+C/V/X copia/cola/recorta,
/// Ctrl+A seleciona tudo, Esc/botão direito cancela colocação/esteira.
/// </summary>
public class PlantCanvas : Control
{
    private const double CellPx = 20; // pixels por metro em zoom 1
    private const int MaxUndo = 100;

    private readonly List<PlacedMachine> _machines = [];
    private readonly List<Belt> _belts = [];
    private readonly HashSet<PlacedMachine> _selectedMachines = [];
    private readonly HashSet<Belt> _selectedBelts = [];

    // Modo de colocação: fantasma segue o mouse até o clique
    private MachineSpec? _placing;
    private int _placingRotation;
    private Point? _mouseWorld; // posição do mouse em px do mundo

    // Esteiras: modo de desenho ponto-a-ponto com snap em grade e portas
    private bool _beltMode;
    private List<Point>? _beltDraft; // vértices em metros da esteira em desenho

    // Transform (zoom/pan) e estados de arrasto
    private double _zoom = 1.0;
    private Point _pan = new(60, 60);
    private bool _isPanning;
    private Point _dragStart, _panAtDragStart;

    // Arrasto de máquinas (grupo selecionado se move rígido, com snap)
    private Dictionary<PlacedMachine, (int X, int Y)>? _dragStartPositions;
    private Point _dragGrabCell;
    private PlantState? _dragSnapshot;

    // Seleção retangular (arrastar no fundo vazio ou Ctrl+arrastar)
    private Point? _bandStartCell, _bandEndCell;
    private bool _bandCtrl; // banda iniciada com Ctrl (clique curto alterna item)
    private bool _panFromRight; // pan iniciado pelo botão direito (curto = girar)

    // Undo/redo: snapshots do estado inteiro (máquinas + esteiras)
    private record PlantState(List<PlacedMachine> Machines, List<Belt> Belts);
    private readonly List<PlantState> _undoStack = [];
    private readonly List<PlantState> _redoStack = [];

    // Clipboard interno: itens relativos à origem do grupo copiado
    private List<(MachineSpec Spec, int Dx, int Dy, int Rotation)> _clipMachines = [];
    private List<List<Point>> _clipBelts = [];
    private int _clipW, _clipH;
    private (int X, int Y) _clipOrigin;

    private const double ZoomStep = 1.15;
    private const double ZoomMin = 0.15;
    private const double ZoomMax = 8.0;

    // ── Paleta (quadriculado escuro, combinando com o tema do app) ──────────
    private static readonly IBrush BgBrush = new SolidColorBrush(Color.FromRgb(15, 23, 42));
    private static readonly IBrush CellAltBrush = new SolidColorBrush(Color.FromRgb(21, 31, 53));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromRgb(30, 41, 59)), 1);
    private static readonly IPen Grid10Pen = new Pen(new SolidColorBrush(Color.FromRgb(51, 65, 85)), 1.6);

    private static readonly IBrush MachineBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105));
    private static readonly IPen MachinePen = new Pen(new SolidColorBrush(Color.FromRgb(15, 23, 42)), 2);
    private static readonly IPen SelectedPen = new Pen(new SolidColorBrush(Color.FromRgb(245, 158, 11)), 3);
    private static readonly IBrush InputBrush = new SolidColorBrush(Color.FromRgb(34, 197, 94));
    private static readonly IBrush OutputBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));
    private static readonly IBrush GhostOkBrush = new SolidColorBrush(Color.FromArgb(110, 71, 85, 105));
    private static readonly IBrush GhostBadBrush = new SolidColorBrush(Color.FromArgb(110, 239, 68, 68));

    private static IPen BeltBorderPen(bool selected) => new Pen(
        new SolidColorBrush(selected ? Color.FromRgb(245, 158, 11) : Color.FromRgb(71, 85, 105)),
        CellPx * 0.85) { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    private static readonly IPen BeltInnerPen = new Pen(
        new SolidColorBrush(Color.FromRgb(203, 213, 225)), CellPx * 0.5)
        { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    private static readonly IPen BeltDraftPen = new Pen(
        new SolidColorBrush(Color.FromArgb(180, 59, 130, 246)), CellPx * 0.5)
        { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round, DashStyle = new DashStyle([1.4, 1], 0) };

    private static readonly IBrush BeltArrowBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85));

    private static readonly IPen SnapRingPen = new Pen(
        new SolidColorBrush(Color.FromRgb(245, 158, 11)), 2.5);

    private static readonly IPen BandPen = new Pen(
        new SolidColorBrush(Color.FromRgb(245, 158, 11)), 1.5)
        { DashStyle = new DashStyle([3, 2], 0) };
    private static readonly IBrush BandBrush = new SolidColorBrush(Color.FromArgb(30, 245, 158, 11));

    public event Action? Changed;
    public int MachineCount => _machines.Count;
    public int BeltCount => _belts.Count;
    public bool IsPlacing => _placing is not null;
    public bool IsBeltMode => _beltMode;

    public PlantCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    // ── API pública ──────────────────────────────────────────────────────────

    public void StartPlacement(MachineSpec spec)
    {
        _placing = spec;
        _placingRotation = 0;
        _beltMode = false;
        _beltDraft = null;
        ClearSelection();
        Focus();
        InvalidateVisual();
    }

    public void CancelPlacement()
    {
        _placing = null;
        InvalidateVisual();
    }

    /// <summary>Entra no modo de desenho de esteira (clique nos pontos,
    /// clicar numa porta ou botão direito finaliza, Esc cancela).</summary>
    public void StartBeltDrawing()
    {
        _beltMode = true;
        _beltDraft = null;
        _placing = null;
        ClearSelection();
        Focus();
        InvalidateVisual();
    }

    public void Clear()
    {
        if (_machines.Count > 0 || _belts.Count > 0)
            PushUndo();
        _machines.Clear();
        _belts.Clear();
        ClearSelection();
        _placing = null;
        _beltMode = false;
        _beltDraft = null;
        Changed?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Posiciona diretamente (usado por testes/render headless).</summary>
    public bool Place(MachineSpec spec, int x, int y, int rotation = 0)
    {
        var m = new PlacedMachine { Spec = spec, X = x, Y = y, Rotation = rotation };
        if (_machines.Any(o => o.Intersects(m.X, m.Y, m.W, m.H)))
            return false;
        PushUndo();
        _machines.Add(m);
        Changed?.Invoke();
        InvalidateVisual();
        return true;
    }

    /// <summary>Adiciona uma esteira diretamente (usado por testes/render headless).
    /// Pontos em metros; segmentos diagonais são quebrados em L.</summary>
    public void AddBelt(IEnumerable<Point> pointsMeters)
    {
        var pts = new List<Point>();
        foreach (var p in pointsMeters)
        {
            if (pts.Count > 0)
            {
                var last = pts[^1];
                if (p == last) continue;
                if (p.X != last.X && p.Y != last.Y)
                    pts.Add(new Point(p.X, last.Y));
            }
            pts.Add(p);
        }
        if (pts.Count < 2) return;
        PushUndo();
        _belts.Add(new Belt { Points = pts });
        Changed?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Serializa o desenho atual (máquinas + esteiras) em JSON.</summary>
    public string SaveJson()
    {
        var dto = new PlantFileDto(1,
            _machines.Select(m => new PlantMachineDto(m.Spec.Name, m.X, m.Y, m.Rotation)).ToList(),
            _belts.Select(b => new PlantBeltDto(b.Points.Select(p => new[] { p.X, p.Y }).ToList())).ToList());
        return JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Substitui o desenho pelo conteúdo do JSON. pushUndo=true guarda o
    /// desenho anterior na pilha (Ctrl+Z desfaz a importação).
    /// Lança FormatException/JsonException se o arquivo for inválido.
    /// </summary>
    public void LoadJson(string json, bool pushUndo = true)
    {
        var dto = JsonSerializer.Deserialize<PlantFileDto>(json)
            ?? throw new FormatException("Arquivo de planta vazio ou inválido.");

        var specsByName = MachineSpec.Catalogo
            .SelectMany(g => g.Maquinas)
            .ToDictionary(s => s.Name);

        var machines = new List<PlacedMachine>();
        foreach (var m in dto.Machines ?? [])
        {
            if (!specsByName.TryGetValue(m.Spec, out var spec))
                throw new FormatException($"Máquina desconhecida no arquivo: \"{m.Spec}\".");
            machines.Add(new PlacedMachine { Spec = spec, X = m.X, Y = m.Y, Rotation = m.Rotation });
        }

        var belts = (dto.Belts ?? [])
            .Where(b => b.Points is { Count: >= 2 })
            .Select(b => new Belt { Points = b.Points.Select(p => new Point(p[0], p[1])).ToList() })
            .ToList();

        if (pushUndo)
            PushUndo();
        _machines.Clear();
        _machines.AddRange(machines);
        _belts.Clear();
        _belts.AddRange(belts);
        ClearSelection();
        _placing = null;
        _beltMode = false;
        _beltDraft = null;
        Changed?.Invoke();
        InvalidateVisual();
    }

    public void Undo()
    {
        if (_undoStack.Count == 0) return;
        _redoStack.Add(Snapshot());
        var state = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        Restore(state);
    }

    public void Redo()
    {
        if (_redoStack.Count == 0) return;
        _undoStack.Add(Snapshot());
        var state = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        Restore(state);
    }

    // ── Undo/redo e clipboard ────────────────────────────────────────────────

    private PlantState Snapshot() => new(
        _machines.Select(m => new PlacedMachine { Spec = m.Spec, X = m.X, Y = m.Y, Rotation = m.Rotation }).ToList(),
        _belts.Select(b => new Belt { Points = [.. b.Points] }).ToList());

    private void PushUndo()
    {
        _undoStack.Add(Snapshot());
        if (_undoStack.Count > MaxUndo)
            _undoStack.RemoveAt(0);
        _redoStack.Clear();
    }

    private void Restore(PlantState state)
    {
        _machines.Clear();
        _machines.AddRange(state.Machines);
        _belts.Clear();
        _belts.AddRange(state.Belts);
        ClearSelection();
        Changed?.Invoke();
        InvalidateVisual();
    }

    private void ClearSelection()
    {
        _selectedMachines.Clear();
        _selectedBelts.Clear();
    }

    private void CopySelection()
    {
        if (_selectedMachines.Count == 0 && _selectedBelts.Count == 0) return;

        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;
        foreach (var m in _selectedMachines)
        {
            minX = Math.Min(minX, m.X); minY = Math.Min(minY, m.Y);
            maxX = Math.Max(maxX, m.X + m.W); maxY = Math.Max(maxY, m.Y + m.H);
        }
        foreach (var p in _selectedBelts.SelectMany(b => b.Points))
        {
            minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y);
        }

        var ox = (int)Math.Floor(minX);
        var oy = (int)Math.Floor(minY);
        _clipOrigin = (ox, oy);
        _clipW = (int)Math.Ceiling(maxX) - ox;
        _clipH = (int)Math.Ceiling(maxY) - oy;

        _clipMachines = _selectedMachines
            .Select(m => (m.Spec, m.X - ox, m.Y - oy, m.Rotation)).ToList();
        _clipBelts = _selectedBelts
            .Select(b => b.Points.Select(p => new Point(p.X - ox, p.Y - oy)).ToList()).ToList();
    }

    private void PasteClipboard()
    {
        if (_clipMachines.Count == 0 && _clipBelts.Count == 0) return;

        int ax, ay;
        if (_mouseWorld is not null)
        {
            ax = (int)Math.Round(_mouseWorld.Value.X / CellPx - _clipW / 2.0);
            ay = (int)Math.Round(_mouseWorld.Value.Y / CellPx - _clipH / 2.0);
        }
        else
        {
            (ax, ay) = (_clipOrigin.X + 2, _clipOrigin.Y + 2);
        }

        // Desvia na diagonal se o grupo colidir com máquinas existentes
        for (int k = 0; k < 10; k++)
        {
            bool collides = _clipMachines.Any(c =>
            {
                int w = c.Rotation % 180 == 0 ? c.Spec.Width : c.Spec.Height;
                int h = c.Rotation % 180 == 0 ? c.Spec.Height : c.Spec.Width;
                return _machines.Any(o => o.Intersects(ax + k + c.Dx, ay + k + c.Dy, w, h));
            });
            if (!collides) { ax += k; ay += k; break; }
        }

        PushUndo();
        ClearSelection();

        foreach (var c in _clipMachines)
        {
            var m = new PlacedMachine { Spec = c.Spec, X = ax + c.Dx, Y = ay + c.Dy, Rotation = c.Rotation };
            _machines.Add(m);
            _selectedMachines.Add(m);
        }
        foreach (var pts in _clipBelts)
        {
            var b = new Belt { Points = pts.Select(p => new Point(p.X + ax, p.Y + ay)).ToList() };
            _belts.Add(b);
            _selectedBelts.Add(b);
        }

        Changed?.Invoke();
        InvalidateVisual();
    }

    private void DeleteSelection()
    {
        if (_selectedMachines.Count == 0 && _selectedBelts.Count == 0) return;
        PushUndo();
        _machines.RemoveAll(_selectedMachines.Contains);
        _belts.RemoveAll(_selectedBelts.Contains);
        ClearSelection();
        Changed?.Invoke();
        InvalidateVisual();
    }

    // ── Conversões de coordenadas ────────────────────────────────────────────

    private Point ScreenToWorld(Point s) => new((s.X - _pan.X) / _zoom, (s.Y - _pan.Y) / _zoom);

    private (int x, int y) GhostCell(MachineSpec spec, Point world)
    {
        int w = _placingRotation % 180 == 0 ? spec.Width : spec.Height;
        int h = _placingRotation % 180 == 0 ? spec.Height : spec.Width;
        // Centraliza o fantasma no cursor
        return ((int)Math.Round(world.X / CellPx - w / 2.0),
                (int)Math.Round(world.Y / CellPx - h / 2.0));
    }

    private PlacedMachine? HitTest(Point world)
    {
        double mx = world.X / CellPx, my = world.Y / CellPx;
        for (int i = _machines.Count - 1; i >= 0; i--)
            if (_machines[i].Contains(mx, my))
                return _machines[i];
        return null;
    }

    /// <summary>
    /// Snap do ponto (em metros): gruda no centro de uma porta próxima
    /// (imã de 1,5m), senão arredonda pra célula inteira da grade.
    /// IsPort indica se o imã pegou uma porta — usado para finalizar a
    /// esteira automaticamente ao clicar nela.
    /// </summary>
    private (Point Point, bool IsPort) SnapBeltPoint(Point worldMeters)
    {
        foreach (var m in _machines)
            foreach (var (_, px, py, pw, ph, _) in m.PortRects())
            {
                var center = new Point(px + pw / 2, py + ph / 2);
                if (Math.Abs(center.X - worldMeters.X) <= 1.5 &&
                    Math.Abs(center.Y - worldMeters.Y) <= 1.5)
                    return (center, true);
            }

        return (new Point(Math.Round(worldMeters.X), Math.Round(worldMeters.Y)), false);
    }

    private void AddBeltDraftPoint(Point snapped)
    {
        _beltDraft ??= [];
        if (_beltDraft.Count > 0)
        {
            var last = _beltDraft[^1];
            if (snapped == last) return;
            // Mantém tudo ortogonal: quebra diagonal em L (horizontal primeiro)
            if (snapped.X != last.X && snapped.Y != last.Y)
                _beltDraft.Add(new Point(snapped.X, last.Y));
        }
        _beltDraft.Add(snapped);
    }

    private void FinishBeltDraft()
    {
        if (_beltDraft is { Count: >= 2 })
        {
            PushUndo();
            _belts.Add(new Belt { Points = _beltDraft });
            Changed?.Invoke();
        }
        _beltDraft = null;
        InvalidateVisual();
    }

    private Belt? HitTestBelt(Point worldMeters)
    {
        for (int i = _belts.Count - 1; i >= 0; i--)
        {
            var pts = _belts[i].Points;
            for (int s = 0; s < pts.Count - 1; s++)
                if (DistanceToSegment(worldMeters, pts[s], pts[s + 1]) <= 0.6)
                    return _belts[i];
        }
        return null;
    }

    private static double DistanceToSegment(Point p, Point a, Point b)
    {
        var ab = b - a;
        double len2 = ab.X * ab.X + ab.Y * ab.Y;
        if (len2 < 1e-9) return Math.Sqrt((p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y));
        double t = Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2, 0, 1);
        double dx = p.X - (a.X + t * ab.X), dy = p.Y - (a.Y + t * ab.Y);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    // ── Interação ────────────────────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var props = e.GetCurrentPoint(this).Properties;
        var screen = e.GetPosition(this);
        var world = ScreenToWorld(screen);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);

        if (props.IsRightButtonPressed)
        {
            if (_beltMode)
            {
                // Finaliza a esteira atual; com o traço vazio, sai do modo
                if (_beltDraft is not null) FinishBeltDraft();
                else { _beltMode = false; InvalidateVisual(); }
            }
            else if (_placing is not null) CancelPlacement();
            else
            {
                // Direito+arrastar = pan; soltar sem arrastar gira a
                // máquina sob o cursor (decidido no release)
                _isPanning = true;
                _panFromRight = true;
                _dragStart = screen;
                _panAtDragStart = _pan;
                Cursor = new Cursor(StandardCursorType.SizeAll);
                e.Pointer.Capture(this);
            }
            return;
        }

        if (!props.IsLeftButtonPressed && !props.IsMiddleButtonPressed) return;

        if (_beltMode && props.IsLeftButtonPressed)
        {
            var (snapped, isPort) = SnapBeltPoint(new Point(world.X / CellPx, world.Y / CellPx));
            AddBeltDraftPoint(snapped);
            // Clicar numa porta com traço em andamento finaliza a esteira
            if (isPort && _beltDraft is { Count: >= 2 })
                FinishBeltDraft();
            InvalidateVisual();
            return;
        }

        if (_placing is not null && props.IsLeftButtonPressed)
        {
            var (cx, cy) = GhostCell(_placing, world);
            var m = new PlacedMachine { Spec = _placing, X = cx, Y = cy, Rotation = _placingRotation };
            if (!_machines.Any(o => o.Intersects(m.X, m.Y, m.W, m.H)))
            {
                PushUndo();
                _machines.Add(m);
                Changed?.Invoke();
                InvalidateVisual();
            }
            return; // continua no modo de colocação (Esc/direito para sair)
        }

        // Ctrl+arrastar: seleção retangular (Ctrl+clique curto alterna item)
        if (ctrl && props.IsLeftButtonPressed)
        {
            _bandStartCell = new Point(world.X / CellPx, world.Y / CellPx);
            _bandEndCell = _bandStartCell;
            _bandCtrl = true;
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }

        if (props.IsLeftButtonPressed && HitTest(world) is { } machine)
        {
            if (!_selectedMachines.Contains(machine))
            {
                ClearSelection();
                _selectedMachines.Add(machine);
            }

            // Arrasto rígido do grupo selecionado, com snap na grade
            _dragSnapshot = Snapshot();
            _dragGrabCell = new Point(world.X / CellPx, world.Y / CellPx);
            _dragStartPositions = _selectedMachines.ToDictionary(m => m, m => (m.X, m.Y));
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }

        if (props.IsLeftButtonPressed &&
            HitTestBelt(new Point(world.X / CellPx, world.Y / CellPx)) is { } belt)
        {
            ClearSelection();
            _selectedBelts.Add(belt);
            InvalidateVisual();
            return;
        }

        // Fundo vazio: esquerdo+arrastar seleciona em retângulo (clique
        // curto só deseleciona), botão do meio faz pan
        if (props.IsLeftButtonPressed)
        {
            _bandStartCell = new Point(world.X / CellPx, world.Y / CellPx);
            _bandEndCell = _bandStartCell;
            _bandCtrl = false;
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }

        _isPanning = true;
        _dragStart = screen;
        _panAtDragStart = _pan;
        Cursor = new Cursor(StandardCursorType.SizeAll);
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var screen = e.GetPosition(this);
        _mouseWorld = ScreenToWorld(screen);

        if (_bandStartCell is not null)
        {
            _bandEndCell = new Point(_mouseWorld.Value.X / CellPx, _mouseWorld.Value.Y / CellPx);
            InvalidateVisual();
            return;
        }

        if (_dragStartPositions is not null)
        {
            int ddx = (int)Math.Round(_mouseWorld.Value.X / CellPx - _dragGrabCell.X);
            int ddy = (int)Math.Round(_mouseWorld.Value.Y / CellPx - _dragGrabCell.Y);
            foreach (var (m, start) in _dragStartPositions)
            {
                m.X = start.X + ddx;
                m.Y = start.Y + ddy;
            }
            InvalidateVisual();
            return;
        }

        if (_isPanning)
        {
            _pan = new Point(
                _panAtDragStart.X + screen.X - _dragStart.X,
                _panAtDragStart.Y + screen.Y - _dragStart.Y);
        }

        if (_isPanning || _placing is not null || _beltMode)
            InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (_bandStartCell is not null && _bandEndCell is not null)
        {
            FinishBandSelection(_bandStartCell.Value, _bandEndCell.Value, _bandCtrl);
            _bandStartCell = _bandEndCell = null;
        }

        if (_dragStartPositions is not null)
        {
            bool moved = _dragStartPositions.Any(kv => kv.Key.X != kv.Value.X || kv.Key.Y != kv.Value.Y);
            if (moved && _dragSnapshot is not null)
            {
                _undoStack.Add(_dragSnapshot);
                if (_undoStack.Count > MaxUndo) _undoStack.RemoveAt(0);
                _redoStack.Clear();
                Changed?.Invoke();
            }
            _dragStartPositions = null;
            _dragSnapshot = null;
        }

        // Pan com o direito que não saiu do lugar = clique curto: em cima
        // de máquina gira; no vazio abre o menu rápido de peças
        if (_isPanning && _panFromRight)
        {
            var screen = e.GetPosition(this);
            if (Math.Abs(screen.X - _dragStart.X) < 5 &&
                Math.Abs(screen.Y - _dragStart.Y) < 5)
            {
                var world = ScreenToWorld(screen);
                if (HitTest(world) is { } hit)
                {
                    PushUndo();
                    hit.Rotation = (hit.Rotation + 90) % 360;
                    Changed?.Invoke();
                }
                else
                {
                    ShowQuickMenu(new Point(world.X / CellPx, world.Y / CellPx));
                }
            }
        }

        _isPanning = false;
        _panFromRight = false;
        Cursor = Cursor.Default;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    /// <summary>
    /// Menu rápido do clique direito no vazio: coloca Divisor/Junção na
    /// célula clicada ou começa uma esteira a partir dali.
    /// </summary>
    private void ShowQuickMenu(Point cellCenter)
    {
        MenuItem Item(string header, Action action)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => action();
            return mi;
        }

        var menu = new ContextMenu
        {
            ItemsSource = new[]
            {
                Item("➕ Divisor aqui", () => PlaceCentered(MachineSpec.Divisor, cellCenter)),
                Item("➕ Junção aqui", () => PlaceCentered(MachineSpec.Juncao, cellCenter)),
                Item("🛤 Esteira a partir daqui", () => StartBeltAt(cellCenter)),
            },
        };
        menu.Open(this);
    }

    private void PlaceCentered(MachineSpec spec, Point cellCenter) =>
        Place(spec,
            (int)Math.Round(cellCenter.X - spec.Width / 2.0),
            (int)Math.Round(cellCenter.Y - spec.Height / 2.0));

    private void StartBeltAt(Point cellPoint)
    {
        StartBeltDrawing();
        var (snapped, _) = SnapBeltPoint(cellPoint);
        AddBeltDraftPoint(snapped);
        InvalidateVisual();
    }

    private void FinishBandSelection(Point a, Point b, bool ctrl)
    {
        double rx = Math.Min(a.X, b.X), ry = Math.Min(a.Y, b.Y);
        double rw = Math.Abs(a.X - b.X), rh = Math.Abs(a.Y - b.Y);

        // Arrasto minúsculo = clique: com Ctrl alterna o item sob o cursor;
        // sem Ctrl foi clique no vazio, só deseleciona
        if (rw < 0.5 && rh < 0.5)
        {
            if (!ctrl)
            {
                ClearSelection();
                return;
            }

            if (HitTest(new Point(b.X * CellPx, b.Y * CellPx)) is { } m)
            {
                if (!_selectedMachines.Remove(m)) _selectedMachines.Add(m);
            }
            else if (HitTestBelt(b) is { } belt)
            {
                if (!_selectedBelts.Remove(belt)) _selectedBelts.Add(belt);
            }
            return;
        }

        ClearSelection();
        foreach (var m in _machines)
            if (m.X < rx + rw && rx < m.X + m.W && m.Y < ry + rh && ry < m.Y + m.H)
                _selectedMachines.Add(m);
        foreach (var belt in _belts)
            if (belt.Points.Any(p => p.X >= rx && p.X <= rx + rw && p.Y >= ry && p.Y <= ry + rh))
                _selectedBelts.Add(belt);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var mouse = e.GetPosition(this);
        double factor = e.Delta.Y > 0 ? ZoomStep : 1.0 / ZoomStep;
        double newZoom = Math.Clamp(_zoom * factor, ZoomMin, ZoomMax);

        _pan = new Point(
            mouse.X - (mouse.X - _pan.X) * (newZoom / _zoom),
            mouse.Y - (mouse.Y - _pan.Y) * (newZoom / _zoom));
        _zoom = newZoom;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.Z when shift: Redo(); return;
                case Key.Z: Undo(); return;
                case Key.Y: Redo(); return;
                case Key.C: CopySelection(); return;
                case Key.X: CopySelection(); DeleteSelection(); return;
                case Key.V: PasteClipboard(); return;
                case Key.A:
                    ClearSelection();
                    foreach (var m in _machines) _selectedMachines.Add(m);
                    foreach (var b in _belts) _selectedBelts.Add(b);
                    InvalidateVisual();
                    return;
            }
        }

        switch (e.Key)
        {
            case Key.R when _placing is not null:
                _placingRotation = (_placingRotation + 90) % 360;
                InvalidateVisual();
                break;
            case Key.R when _selectedMachines.Count > 0:
                PushUndo();
                foreach (var m in _selectedMachines)
                    m.Rotation = (m.Rotation + 90) % 360;
                Changed?.Invoke();
                InvalidateVisual();
                break;
            case Key.Enter when _beltMode && _beltDraft is not null:
                FinishBeltDraft();
                break;
            case Key.Delete or Key.Back:
                DeleteSelection();
                break;
            case Key.Escape:
                _placing = null;
                _beltMode = false;
                _beltDraft = null;
                _bandStartCell = _bandEndCell = null;
                ClearSelection();
                InvalidateVisual();
                break;
        }
    }

    // ── Render ────────────────────────────────────────────────────────────────

    public override void Render(DrawingContext ctx)
    {
        ctx.DrawRectangle(BgBrush, null, new Rect(0, 0, Bounds.Width, Bounds.Height));

        using var _ = ctx.PushTransform(
            Matrix.CreateScale(_zoom, _zoom) *
            Matrix.CreateTranslation(_pan.X, _pan.Y));

        DrawGrid(ctx);

        foreach (var b in _belts)
            DrawBelt(ctx, b, _selectedBelts.Contains(b));

        foreach (var m in _machines)
            DrawMachine(ctx, m, _selectedMachines.Contains(m));

        DrawGhost(ctx);
        DrawBeltDraft(ctx);
        DrawBand(ctx);
    }

    private void DrawBand(DrawingContext ctx)
    {
        if (_bandStartCell is null || _bandEndCell is null) return;
        var a = _bandStartCell.Value;
        var b = _bandEndCell.Value;
        var rect = new Rect(
            Math.Min(a.X, b.X) * CellPx, Math.Min(a.Y, b.Y) * CellPx,
            Math.Abs(a.X - b.X) * CellPx, Math.Abs(a.Y - b.Y) * CellPx);
        ctx.DrawRectangle(BandBrush, BandPen, rect);
    }

    private static void DrawBelt(DrawingContext ctx, Belt belt, bool selected)
    {
        var geo = BuildPolyline(belt.Points);
        ctx.DrawGeometry(null, BeltBorderPen(selected), geo);
        ctx.DrawGeometry(null, BeltInnerPen, geo);

        // Setas de direção no meio de cada segmento com pelo menos 2m
        for (int s = 0; s < belt.Points.Count - 1; s++)
        {
            var a = belt.Points[s];
            var b = belt.Points[s + 1];
            double len = Math.Abs(b.X - a.X) + Math.Abs(b.Y - a.Y);
            if (len < 2) continue;

            double dx = Math.Sign(b.X - a.X), dy = Math.Sign(b.Y - a.Y);
            double mx = (a.X + b.X) / 2 * CellPx, my = (a.Y + b.Y) / 2 * CellPx;
            double sz = CellPx * 0.34;

            var arrow = new StreamGeometry();
            using (var gc = arrow.Open())
            {
                gc.BeginFigure(new Point(mx + dx * sz, my + dy * sz), true);
                gc.LineTo(new Point(mx - dx * sz + dy * sz, my - dy * sz + dx * sz));
                gc.LineTo(new Point(mx - dx * sz - dy * sz, my - dy * sz - dx * sz));
                gc.EndFigure(true);
            }
            ctx.DrawGeometry(BeltArrowBrush, null, arrow);
        }
    }

    private void DrawBeltDraft(DrawingContext ctx)
    {
        if (!_beltMode || _mouseWorld is null) return;

        var (snapped, isPort) = SnapBeltPoint(
            new Point(_mouseWorld.Value.X / CellPx, _mouseWorld.Value.Y / CellPx));

        if (_beltDraft is { Count: > 0 })
        {
            // Prévia até o mouse, com o mesmo L ortogonal do clique
            var pts = new List<Point>(_beltDraft);
            var last = pts[^1];
            if (snapped.X != last.X && snapped.Y != last.Y)
                pts.Add(new Point(snapped.X, last.Y));
            if (snapped != last)
                pts.Add(snapped);

            if (pts.Count >= 2)
                ctx.DrawGeometry(null, BeltDraftPen, BuildPolyline(pts));
        }

        // Anel âmbar quando o imã pegou uma porta (clicar conecta/finaliza)
        if (isPort)
            ctx.DrawEllipse(null, SnapRingPen,
                new Point(snapped.X * CellPx, snapped.Y * CellPx), CellPx * 0.9, CellPx * 0.9);
    }

    private static StreamGeometry BuildPolyline(IReadOnlyList<Point> pointsMeters)
    {
        var geo = new StreamGeometry();
        using var gc = geo.Open();
        gc.BeginFigure(new Point(pointsMeters[0].X * CellPx, pointsMeters[0].Y * CellPx), false);
        for (int i = 1; i < pointsMeters.Count; i++)
            gc.LineTo(new Point(pointsMeters[i].X * CellPx, pointsMeters[i].Y * CellPx));
        return geo;
    }

    private void DrawGrid(DrawingContext ctx)
    {
        // Região visível em coordenadas do mundo
        double wx0 = -_pan.X / _zoom, wy0 = -_pan.Y / _zoom;
        double wx1 = wx0 + Bounds.Width / _zoom, wy1 = wy0 + Bounds.Height / _zoom;

        int cx0 = (int)Math.Floor(wx0 / CellPx) - 1, cy0 = (int)Math.Floor(wy0 / CellPx) - 1;
        int cx1 = (int)Math.Ceiling(wx1 / CellPx) + 1, cy1 = (int)Math.Ceiling(wy1 / CellPx) + 1;

        bool detail = CellPx * _zoom >= 5; // muito longe: só as linhas de 10m

        if (detail)
        {
            // Quadriculado alternado (xadrez)
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                    if (((cx + cy) % 2 + 2) % 2 == 1)
                        ctx.DrawRectangle(CellAltBrush, null,
                            new Rect(cx * CellPx, cy * CellPx, CellPx, CellPx));

            for (int cx = cx0; cx <= cx1; cx++)
                ctx.DrawLine(cx % 10 == 0 ? Grid10Pen : GridPen,
                    new Point(cx * CellPx, cy0 * CellPx), new Point(cx * CellPx, cy1 * CellPx));
            for (int cy = cy0; cy <= cy1; cy++)
                ctx.DrawLine(cy % 10 == 0 ? Grid10Pen : GridPen,
                    new Point(cx0 * CellPx, cy * CellPx), new Point(cx1 * CellPx, cy * CellPx));
        }
        else
        {
            for (int cx = cx0; cx <= cx1; cx++)
                if (cx % 10 == 0)
                    ctx.DrawLine(Grid10Pen, new Point(cx * CellPx, cy0 * CellPx), new Point(cx * CellPx, cy1 * CellPx));
            for (int cy = cy0; cy <= cy1; cy++)
                if (cy % 10 == 0)
                    ctx.DrawLine(Grid10Pen, new Point(cx0 * CellPx, cy * CellPx), new Point(cx1 * CellPx, cy * CellPx));
        }
    }

    private static void DrawMachine(DrawingContext ctx, PlacedMachine m, bool selected)
    {
        var rect = new Rect(m.X * CellPx, m.Y * CellPx, m.W * CellPx, m.H * CellPx);
        ctx.DrawRectangle(MachineBrush, selected ? SelectedPen : MachinePen, new RoundedRect(rect, 4));

        DrawPorts(ctx, m);

        // Nome + dimensões centralizados; máquinas pequenas (4×4) só o nome
        bool small = Math.Min(m.W, m.H) < 6;
        var name = new FormattedText(m.Spec.Name,
            System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("sans-serif", FontStyle.Normal, FontWeight.Bold),
            small ? 11 : 15, Brushes.White);

        if (small)
        {
            ctx.DrawText(name, new Point(
                rect.X + (rect.Width - name.Width) / 2,
                rect.Y + (rect.Height - name.Height) / 2));
            return;
        }

        var dims = new FormattedText($"{m.Spec.Width} × {m.Spec.Height} m",
            System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("sans-serif"), 11, new SolidColorBrush(Color.FromRgb(203, 213, 225)));

        ctx.DrawText(name, new Point(
            rect.X + (rect.Width - name.Width) / 2,
            rect.Y + rect.Height / 2 - name.Height + 2));
        ctx.DrawText(dims, new Point(
            rect.X + (rect.Width - dims.Width) / 2,
            rect.Y + rect.Height / 2 + 4));
    }

    private static void DrawPorts(DrawingContext ctx, PlacedMachine m)
    {
        foreach (var (kind, px, py, pw, ph, side) in m.PortRects())
        {
            var brush = kind == PortKind.Input ? InputBrush : OutputBrush;
            ctx.DrawRectangle(brush, null,
                new Rect(px * CellPx, py * CellPx, pw * CellPx, ph * CellPx));

            // Seta indicando o fluxo: entrada aponta para dentro, saída para fora
            var (dx, dy) = side switch
            {
                Side.Top => (0.0, -1.0),
                Side.Bottom => (0.0, 1.0),
                Side.Left => (-1.0, 0.0),
                _ => (1.0, 0.0),
            };
            if (kind == PortKind.Input) (dx, dy) = (-dx, -dy); // para dentro

            double cxp = (px + pw / 2) * CellPx, cyp = (py + ph / 2) * CellPx;
            double s = CellPx * 0.42;

            var arrow = new StreamGeometry();
            using (var gc = arrow.Open())
            {
                gc.BeginFigure(new Point(cxp + dx * s, cyp + dy * s), true);
                gc.LineTo(new Point(cxp - dx * s * 0.5 + dy * s * 0.7, cyp - dy * s * 0.5 + dx * s * 0.7));
                gc.LineTo(new Point(cxp - dx * s * 0.5 - dy * s * 0.7, cyp - dy * s * 0.5 - dx * s * 0.7));
                gc.EndFigure(true);
            }
            ctx.DrawGeometry(Brushes.White, null, arrow);
        }
    }

    private void DrawGhost(DrawingContext ctx)
    {
        if (_placing is null || _mouseWorld is null) return;

        var (cx, cy) = GhostCell(_placing, _mouseWorld.Value);
        int w = _placingRotation % 180 == 0 ? _placing.Width : _placing.Height;
        int h = _placingRotation % 180 == 0 ? _placing.Height : _placing.Width;

        bool collides = _machines.Any(o => o.Intersects(cx, cy, w, h));
        var rect = new Rect(cx * CellPx, cy * CellPx, w * CellPx, h * CellPx);
        ctx.DrawRectangle(collides ? GhostBadBrush : GhostOkBrush, MachinePen, new RoundedRect(rect, 4));

        var ghost = new PlacedMachine { Spec = _placing, X = cx, Y = cy, Rotation = _placingRotation };
        DrawPorts(ctx, ghost);
    }
}
