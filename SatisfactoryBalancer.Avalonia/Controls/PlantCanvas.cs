using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SatisfactoryBalancer.Avalonia.Plant;

namespace SatisfactoryBalancer.Avalonia.Controls;

/// <summary>
/// Planta da fábrica: grade quadriculada onde 1 célula = 1m.
/// Interações: clique posiciona (modo de colocação), arrastar move máquina,
/// arrastar o fundo faz pan, roda do mouse dá zoom, R gira, Del apaga,
/// Esc/botão direito cancela.
/// </summary>
public class PlantCanvas : Control
{
    private const double CellPx = 20; // pixels por metro em zoom 1

    private readonly List<PlacedMachine> _machines = [];
    private PlacedMachine? _selected;

    // Modo de colocação: fantasma segue o mouse até o clique
    private MachineSpec? _placing;
    private int _placingRotation;
    private Point? _mouseWorld; // posição do mouse em px do mundo

    // Transform (zoom/pan) e estados de arrasto
    private double _zoom = 1.0;
    private Point _pan = new(60, 60);
    private bool _isPanning;
    private Point _dragStart, _panAtDragStart;
    private PlacedMachine? _draggingMachine;
    private Point _dragCellOffset;

    private const double ZoomStep = 1.15;
    private const double ZoomMin = 0.15;
    private const double ZoomMax = 8.0;

    // ── Paleta (quadriculado claro "papel milimetrado") ─────────────────────
    private static readonly IBrush BgBrush = new SolidColorBrush(Color.FromRgb(248, 250, 252));
    private static readonly IBrush CellAltBrush = new SolidColorBrush(Color.FromRgb(233, 236, 241));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromRgb(209, 213, 219)), 1);
    private static readonly IPen Grid10Pen = new Pen(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 1.6);

    private static readonly IBrush MachineBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105));
    private static readonly IPen MachinePen = new Pen(new SolidColorBrush(Color.FromRgb(30, 41, 59)), 2);
    private static readonly IPen SelectedPen = new Pen(new SolidColorBrush(Color.FromRgb(245, 158, 11)), 3);
    private static readonly IBrush InputBrush = new SolidColorBrush(Color.FromRgb(34, 197, 94));
    private static readonly IBrush OutputBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));
    private static readonly IBrush GhostOkBrush = new SolidColorBrush(Color.FromArgb(110, 71, 85, 105));
    private static readonly IBrush GhostBadBrush = new SolidColorBrush(Color.FromArgb(110, 239, 68, 68));

    public event Action? Changed;
    public int MachineCount => _machines.Count;
    public bool IsPlacing => _placing is not null;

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
        _selected = null;
        Focus();
        InvalidateVisual();
    }

    public void CancelPlacement()
    {
        _placing = null;
        InvalidateVisual();
    }

    public void Clear()
    {
        _machines.Clear();
        _selected = null;
        _placing = null;
        Changed?.Invoke();
        InvalidateVisual();
    }

    /// <summary>Posiciona diretamente (usado por testes/render headless).</summary>
    public bool Place(MachineSpec spec, int x, int y, int rotation = 0)
    {
        var m = new PlacedMachine { Spec = spec, X = x, Y = y, Rotation = rotation };
        if (_machines.Any(o => o.Intersects(m.X, m.Y, m.W, m.H)))
            return false;
        _machines.Add(m);
        Changed?.Invoke();
        InvalidateVisual();
        return true;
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

    // ── Interação ────────────────────────────────────────────────────────────

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var props = e.GetCurrentPoint(this).Properties;
        var screen = e.GetPosition(this);
        var world = ScreenToWorld(screen);

        if (props.IsRightButtonPressed)
        {
            if (_placing is not null) CancelPlacement();
            else if (HitTest(world) is { } hit) { hit.Rotation = (hit.Rotation + 90) % 360; Changed?.Invoke(); InvalidateVisual(); }
            return;
        }

        if (!props.IsLeftButtonPressed && !props.IsMiddleButtonPressed) return;

        if (_placing is not null && props.IsLeftButtonPressed)
        {
            var (cx, cy) = GhostCell(_placing, world);
            var m = new PlacedMachine { Spec = _placing, X = cx, Y = cy, Rotation = _placingRotation };
            if (!_machines.Any(o => o.Intersects(m.X, m.Y, m.W, m.H)))
            {
                _machines.Add(m);
                Changed?.Invoke();
                InvalidateVisual();
            }
            return; // continua no modo de colocação (Esc/direito para sair)
        }

        if (props.IsLeftButtonPressed && HitTest(world) is { } machine)
        {
            _selected = machine;
            _draggingMachine = machine;
            _dragCellOffset = new Point(world.X / CellPx - machine.X, world.Y / CellPx - machine.Y);
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }

        // Fundo vazio: pan (e deseleciona)
        _selected = null;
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

        if (_draggingMachine is not null)
        {
            _draggingMachine.X = (int)Math.Round(_mouseWorld.Value.X / CellPx - _dragCellOffset.X);
            _draggingMachine.Y = (int)Math.Round(_mouseWorld.Value.Y / CellPx - _dragCellOffset.Y);
            InvalidateVisual();
            return;
        }

        if (_isPanning)
        {
            _pan = new Point(
                _panAtDragStart.X + screen.X - _dragStart.X,
                _panAtDragStart.Y + screen.Y - _dragStart.Y);
        }

        if (_isPanning || _placing is not null)
            InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_draggingMachine is not null)
            Changed?.Invoke();
        _draggingMachine = null;
        _isPanning = false;
        Cursor = Cursor.Default;
        e.Pointer.Capture(null);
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
        switch (e.Key)
        {
            case Key.R when _placing is not null:
                _placingRotation = (_placingRotation + 90) % 360;
                InvalidateVisual();
                break;
            case Key.R when _selected is not null:
                _selected.Rotation = (_selected.Rotation + 90) % 360;
                Changed?.Invoke();
                InvalidateVisual();
                break;
            case Key.Delete or Key.Back when _selected is not null:
                _machines.Remove(_selected);
                _selected = null;
                Changed?.Invoke();
                InvalidateVisual();
                break;
            case Key.Escape:
                _placing = null;
                _selected = null;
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

        foreach (var m in _machines)
            DrawMachine(ctx, m, m == _selected);

        DrawGhost(ctx);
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

        // Nome + dimensões centralizados
        var name = new FormattedText(m.Spec.Name,
            System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("sans-serif", FontStyle.Normal, FontWeight.Bold), 15, Brushes.White);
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
