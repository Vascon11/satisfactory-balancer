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

    /// <summary>
    /// Montadora (Assembler): 10×16m, 2 entradas embaixo (2m de vão entre
    /// as bocas, centralizadas) e 1 saída centralizada em cima.
    /// </summary>
    public static readonly MachineSpec Montadora = new(
        "Montadora", 10, 16,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 2, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 6, 2),
            new PortSpec(PortKind.Output, Side.Top, 4, 2),
        ]);

    /// <summary>
    /// Fabricante (Manufacturer): 18×20m, 4 entradas embaixo com 2m entre
    /// cada boca e 1 saída centralizada em cima.
    /// </summary>
    public static readonly MachineSpec Fabricante = new(
        "Fabricante", 18, 20,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 2, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 6, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 10, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 14, 2),
            new PortSpec(PortKind.Output, Side.Top, 8, 2),
        ]);

    /// <summary>
    /// Fornalha (Smelter): 5×10m, 1 entrada embaixo e 1 saída em cima,
    /// centralizadas (caem na metade do metro por a largura ser ímpar).
    /// </summary>
    public static readonly MachineSpec Fornalha = new(
        "Fornalha", 5, 10,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 1.5, 2),
            new PortSpec(PortKind.Output, Side.Top, 1.5, 2),
        ]);

    /// <summary>
    /// Fundição (Foundry): 10×9m, 2 entradas embaixo e 1 saída em cima.
    /// </summary>
    public static readonly MachineSpec Fundicao = new(
        "Fundição", 10, 9,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 2, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 6, 2),
            new PortSpec(PortKind.Output, Side.Top, 4, 2),
        ]);

    /// <summary>
    /// Refinaria (Refinery): 10×22m, 2 entradas embaixo e 2 saídas em cima
    /// (sólido + líquido de cada lado), 2m entre as bocas.
    /// </summary>
    public static readonly MachineSpec Refinaria = new(
        "Refinaria", 10, 22,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 2, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 6, 2),
            new PortSpec(PortKind.Output, Side.Top, 2, 2),
            new PortSpec(PortKind.Output, Side.Top, 6, 2),
        ]);

    /// <summary>
    /// Envasadora (Packager): 8×8m, entrada de sólido + líquido embaixo e
    /// saída de sólido + líquido em cima (no jogo os canos ficam empilhados
    /// na vertical; na planta 2D ficam lado a lado).
    /// </summary>
    public static readonly MachineSpec Envasadora = new(
        "Envasadora", 8, 8,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 1, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 5, 2),
            new PortSpec(PortKind.Output, Side.Top, 1, 2),
            new PortSpec(PortKind.Output, Side.Top, 5, 2),
        ]);

    /// <summary>
    /// Misturador (Blender): 18×16m, 4 entradas simétricas embaixo
    /// (2 sólidos + 2 líquidos) e 2 saídas encostadas no lado direito de
    /// cima, como no jogo.
    /// </summary>
    public static readonly MachineSpec Misturador = new(
        "Misturador", 18, 16,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 2, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 6, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 10, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 14, 2),
            new PortSpec(PortKind.Output, Side.Top, 11, 2),
            new PortSpec(PortKind.Output, Side.Top, 15, 2),
        ]);

    /// <summary>
    /// Mineradora (Miner Mk.1): 6×14m, só 1 saída — extrai do nó de
    /// minério, não tem entrada de esteira.
    /// </summary>
    public static readonly MachineSpec Mineradora = new(
        "Mineradora", 6, 14,
        [
            new PortSpec(PortKind.Output, Side.Top, 2, 2),
        ]);

    /// <summary>
    /// Bomba d'Água (Water Extractor): 20×19,5m no jogo, arredondado para
    /// 20×20 na grade de 1m. Só 1 saída de líquido.
    /// </summary>
    public static readonly MachineSpec BombaDagua = new(
        "Bomba d'Água", 20, 20,
        [
            new PortSpec(PortKind.Output, Side.Top, 9, 2),
        ]);

    /// <summary>
    /// Extrator de Petróleo (Oil Extractor): 8×14m, só 1 saída de líquido —
    /// fica em cima do poço de petróleo.
    /// </summary>
    public static readonly MachineSpec ExtratorPetroleo = new(
        "Extrator de Petróleo", 8, 14,
        [
            new PortSpec(PortKind.Output, Side.Top, 3, 2),
        ]);

    /// <summary>
    /// Conversor (Converter): 16×16m, 2 entradas embaixo e 2 saídas em cima
    /// (esteira + cano).
    /// </summary>
    public static readonly MachineSpec Conversor = new(
        "Conversor", 16, 16,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 5, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 9, 2),
            new PortSpec(PortKind.Output, Side.Top, 5, 2),
            new PortSpec(PortKind.Output, Side.Top, 9, 2),
        ]);

    /// <summary>
    /// Acelerador de Partículas (Particle Accelerator): 24×38m,
    /// 3 entradas (2 esteiras + 1 cano) e 1 saída.
    /// </summary>
    public static readonly MachineSpec AceleradorParticulas = new(
        "Acelerador de Partículas", 24, 38,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 7, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 11, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 15, 2),
            new PortSpec(PortKind.Output, Side.Top, 11, 2),
        ]);

    /// <summary>
    /// Codificador Quântico (Quantum Encoder): 22×50m, a maior máquina de
    /// produção — 4 entradas (3 esteiras + 1 cano) e 2 saídas.
    /// </summary>
    public static readonly MachineSpec CodificadorQuantico = new(
        "Codificador Quântico", 22, 50,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 4, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 8, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 12, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 16, 2),
            new PortSpec(PortKind.Output, Side.Top, 8, 2),
            new PortSpec(PortKind.Output, Side.Top, 12, 2),
        ]);

    /// <summary>
    /// Queimador de Biomassa (Biomass Burner): 8×8m, 1 entrada de
    /// combustível, sem saída.
    /// </summary>
    public static readonly MachineSpec QueimadorBiomassa = new(
        "Queimador de Biomassa", 8, 8,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 3, 2),
        ]);

    /// <summary>
    /// Gerador a Carvão (Coal-Powered Generator): 10×26m, 2 entradas
    /// (esteira de carvão + cano de água), sem saída.
    /// </summary>
    public static readonly MachineSpec GeradorCarvao = new(
        "Gerador a Carvão", 10, 26,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 2, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 6, 2),
        ]);

    /// <summary>
    /// Gerador a Combustível (Fuel-Powered Generator): 20×20m, 1 entrada
    /// de cano, sem saída.
    /// </summary>
    public static readonly MachineSpec GeradorCombustivel = new(
        "Gerador a Combustível", 20, 20,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 9, 2),
        ]);

    /// <summary>
    /// Usina Nuclear (Nuclear Power Plant): 36×43m, 2 entradas (bastões +
    /// água) e 1 saída (lixo nuclear).
    /// </summary>
    public static readonly MachineSpec UsinaNuclear = new(
        "Usina Nuclear", 36, 43,
        [
            new PortSpec(PortKind.Input, Side.Bottom, 15, 2),
            new PortSpec(PortKind.Input, Side.Bottom, 19, 2),
            new PortSpec(PortKind.Output, Side.Top, 17, 2),
        ]);

    /// <summary>Catálogo agrupado, usado pela barra lateral de peças.</summary>
    public static readonly IReadOnlyList<(string Grupo, IReadOnlyList<MachineSpec> Maquinas)> Catalogo =
    [
        ("Extração", [Mineradora, ExtratorPetroleo, BombaDagua]),
        ("Fornos", [Fornalha, Fundicao]),
        ("Produção", [Construtor, Montadora, Fabricante]),
        ("Fluidos", [Refinaria, Envasadora, Misturador]),
        ("Avançado", [Conversor, AceleradorParticulas, CodificadorQuantico]),
        ("Energia", [QueimadorBiomassa, GeradorCarvao, GeradorCombustivel, UsinaNuclear]),
        ("Logística", [Divisor, Juncao]),
    ];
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
