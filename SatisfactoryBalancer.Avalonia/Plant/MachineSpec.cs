namespace SatisfactoryBalancer.Avalonia.Plant;

public enum PortKind { Input, Output }

public enum Side { Top, Right, Bottom, Left }

/// <summary>
/// Porta de esteira na borda da máquina.
/// Offset: distância em metros do início da borda (esquerda→direita para
/// Top/Bottom, cima→baixo para Left/Right) até o começo da porta.
/// </summary>
public record PortSpec(PortKind Kind, Side Side, double Offset, double Size);

/// <summary>
/// Especificação de uma máquina do jogo: footprint em metros e portas.
/// </summary>
public record MachineSpec(string Name, int Width, int Height, IReadOnlyList<PortSpec> Ports)
{
    /// <summary>
    /// Construtor: 8m de largura × 10m de altura.
    /// Entrada de 2m centralizada na borda de baixo ((8−2)/2 = 3m de offset),
    /// saída de 2m centralizada na borda de cima. Fluxo atravessa de baixo
    /// para cima.
    /// </summary>
    public static readonly MachineSpec Construtor = new(
        "Construtor", 8, 10,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 3, 2),
            new PortSpec(PortKind.Output, Side.Top, 3, 2),
        ]);

    /// <summary>
    /// Divisor de esteira (splitter): 4×4m, 1 entrada embaixo e 3 saídas
    /// (cima, esquerda e direita), como no jogo.
    /// </summary>
    public static readonly MachineSpec Divisor = new(
        "Divisor", 4, 4,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 1, 2),
            new PortSpec(PortKind.Output, Side.Top, 1, 2),
            new PortSpec(PortKind.Output, Side.Left, 1, 2),
            new PortSpec(PortKind.Output, Side.Right, 1, 2),
        ]);

    /// <summary>
    /// Junção de esteira (merger): 4×4m, 3 entradas (baixo, esquerda e
    /// direita) e 1 saída em cima.
    /// </summary>
    public static readonly MachineSpec Juncao = new(
        "Junção", 4, 4,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 1, 2),
            new PortSpec(PortKind.Input, Side.Left, 1, 2),
            new PortSpec(PortKind.Input, Side.Right, 1, 2),
            new PortSpec(PortKind.Output, Side.Top, 1, 2),
        ]);
}

/// <summary>
/// Esteira desenhada na planta: sequência de vértices em metros formando
/// segmentos ortogonais. O sentido do fluxo segue a ordem dos pontos.
/// </summary>
public class Belt
{
    public required List<global::Avalonia.Point> Points { get; init; }
}

/// <summary>
/// Máquina posicionada na planta. X/Y em células (1 célula = 1m), canto
/// superior esquerdo. Rotation em graus (0/90/180/270, sentido horário).
/// </summary>
public class PlacedMachine
{
    public required MachineSpec Spec { get; init; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Rotation { get; set; }

    /// <summary>Largura do footprint em metros, considerando rotação.</summary>
    public int W => Rotation % 180 == 0 ? Spec.Width : Spec.Height;

    /// <summary>Altura do footprint em metros, considerando rotação.</summary>
    public int H => Rotation % 180 == 0 ? Spec.Height : Spec.Width;

    public bool Contains(double mx, double my) =>
        mx >= X && mx < X + W && my >= Y && my < Y + H;

    public bool Intersects(int x, int y, int w, int h) =>
        X < x + w && x < X + W && Y < y + h && y < Y + H;

    /// <summary>
    /// Retângulos das portas em metros (coordenadas do mundo, já com rotação
    /// e translação aplicadas), junto com o lado rotacionado da porta.
    /// </summary>
    public IEnumerable<(PortKind Kind, double X, double Y, double W, double H, Side Side)> PortRects()
    {
        const double depth = 0.8; // espessura visual da faixa da porta

        foreach (var p in Spec.Ports)
        {
            // Retângulo em coordenadas locais da máquina sem rotação
            (double x, double y, double w, double h) = p.Side switch
            {
                Side.Top => (p.Offset, 0, p.Size, depth),
                Side.Bottom => (p.Offset, Spec.Height - depth, p.Size, depth),
                Side.Left => (0, p.Offset, depth, p.Size),
                _ => (Spec.Width - depth, p.Offset, depth, p.Size),
            };

            // Aplica a rotação em passos de 90° horário; a cada passo o
            // footprint (bw × bh) troca de dimensão.
            double bw = Spec.Width, bh = Spec.Height;
            var side = p.Side;
            for (int step = 0; step < ((Rotation / 90) % 4 + 4) % 4; step++)
            {
                (x, y, w, h) = (bh - (y + h), x, h, w);
                (bw, bh) = (bh, bw);
                side = (Side)(((int)side + 1) % 4);
            }

            yield return (p.Kind, X + x, Y + y, w, h, side);
        }
    }
}
