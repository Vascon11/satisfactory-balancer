using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Algorithms;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Services;

public static class BalancerGenerator
{
    /// <summary>
    /// Limite para a soma dos pesos das saídas: cada entrada é dividida em
    /// ΣW partes, então taxas mal proporcionadas (ex: 997/1000) explodiriam
    /// o tamanho da rede.
    /// </summary>
    private const int MaxTotalWeight = 5000;

    /// <summary>
    /// Gera uma rede de balanceamento para N entradas → M saídas,
    /// assumindo fluxo igual (1 unidade) em todas as entradas e saídas iguais.
    /// </summary>
    public static BalancerNetwork Generate(int inputs, int outputs) =>
        Generate(inputs, outputs, null, null);

    /// <summary>
    /// Gera uma rede com fluxos específicos por entrada e saídas iguais.
    /// </summary>
    public static BalancerNetwork Generate(int inputs, int outputs, IReadOnlyList<FlowFraction>? inputFlows) =>
        Generate(inputs, outputs, inputFlows, null);

    /// <summary>
    /// Gera uma rede de balanceamento para N entradas → M saídas.
    ///
    /// inputFlows: taxa de cada entrada (null = todas iguais).
    /// outputFlows: taxa desejada de cada saída (null = todas iguais).
    ///   A soma das saídas deve ser igual à soma das entradas (conservação).
    ///
    /// Estratégias, da mais compacta para a mais geral:
    ///   1. Tudo igual: Expand-and-Merge com K = LCM(N, M), round-robin.
    ///   2. Entradas desiguais e/ou saídas ponderadas: as taxas das saídas são
    ///      reduzidas a pesos inteiros w₁..w_M (ex: 100:25:25 → 4:1:1, ΣW=6).
    ///      Cada entrada é dividida em ΣW partes (ΣW precisa ser 2^a×3^b, sem
    ///      esteira de retorno) e a saída o recebe exatamente w_o partes de CADA entrada:
    ///      saída o = Σᵢ w_o·xᵢ/ΣW = w_o·total/ΣW — a proporção pedida,
    ///      independente dos valores das entradas.
    /// </summary>
    public static BalancerNetwork Generate(
        int inputs, int outputs,
        IReadOnlyList<FlowFraction>? inputFlows,
        IReadOnlyList<FlowFraction>? outputFlows)
    {
        if (inputFlows is not null && inputFlows.Count != inputs)
            throw new ArgumentException(
                $"inputFlows tem {inputFlows.Count} valores, mas a rede tem {inputs} entradas.");

        var inFlows = inputFlows ?? Enumerable.Repeat(FlowFraction.One, inputs).ToList();

        if (outputFlows is not null)
        {
            if (outputFlows.Count != outputs)
                throw new ArgumentException(
                    $"outputFlows tem {outputFlows.Count} valores, mas a rede tem {outputs} saídas.");

            if (outputFlows.Any(f => f.Numerator == 0))
                throw new ArgumentException("Toda saída deve ter fluxo maior que zero.");

            var totalIn = inFlows.Aggregate(FlowFraction.Zero, (acc, f) => acc + f);
            var totalOut = outputFlows.Aggregate(FlowFraction.Zero, (acc, f) => acc + f);
            if (totalIn != totalOut)
                throw new ArgumentException(
                    $"A soma das saídas ({totalOut}) deve ser igual à soma das entradas ({totalIn}) — conservação de fluxo.");

            // Saídas todas iguais explícitas = caso uniforme
            if (outputFlows.Distinct().Count() == 1)
                outputFlows = null;
        }

        if (outputFlows is null)
        {
            return inFlows.Distinct().Count() == 1
                ? GenerateUniform(inputs, outputs, inFlows[0])
                : GenerateWeighted(inputs, outputs, inFlows,
                    Enumerable.Repeat(1, outputs).ToList());
        }

        return GenerateWeighted(inputs, outputs, inFlows, ComputeWeights(outputFlows));
    }

    /// <summary>
    /// Gera um manifold com pistas paralelas: cada entrada segue como a sua
    /// própria esteira (nada de juntar tudo num tronco, que estouraria a
    /// capacidade). As saídas puxam das pistas em sequência: um tap (divisor
    /// comum 1→2) entrega o consumo e o resto segue; quando uma pista esgota,
    /// a saída completa o que falta da pista seguinte via junção. Nenhum
    /// trecho carrega mais que a esteira de entrada original. Aceita QUALQUER
    /// itens/min (376, 386.5...) porque quem sustenta o regime é o consumo
    /// das máquinas (backpressure), não a proporção do divisor.
    /// </summary>
    public static BalancerNetwork GenerateManifold(
        int inputs, int outputs,
        IReadOnlyList<FlowFraction>? inputFlows,
        IReadOnlyList<FlowFraction>? outputFlows)
    {
        if (inputFlows is not null && inputFlows.Count != inputs)
            throw new ArgumentException(
                $"inputFlows tem {inputFlows.Count} valores, mas a rede tem {inputs} entradas.");
        if (outputFlows is not null && outputFlows.Count != outputs)
            throw new ArgumentException(
                $"outputFlows tem {outputFlows.Count} valores, mas a rede tem {outputs} saídas.");
        if (outputFlows is not null && outputFlows.Any(f => f.Numerator == 0))
            throw new ArgumentException("Toda saída deve ter fluxo maior que zero.");

        var inFlows = inputFlows ?? Enumerable.Repeat(FlowFraction.One, inputs).ToList();
        var totalIn = inFlows.Aggregate(FlowFraction.Zero, (acc, f) => acc + f);

        var outFlows = outputFlows ?? Enumerable.Repeat(totalIn.SplitBy(outputs), outputs).ToList();
        var totalOut = outFlows.Aggregate(FlowFraction.Zero, (acc, f) => acc + f);
        if (totalIn != totalOut)
            throw new ArgumentException(
                $"A soma das saídas ({totalOut}) deve ser igual à soma das entradas ({totalIn}) — conservação de fluxo.");

        var network = new BalancerNetwork(inputs, outputs);

        // Fila de pistas: (ponto atual da pista, quanto ainda resta nela)
        var lanes = new Queue<(NodeId Node, int Port, FlowFraction Avail)>();
        for (int i = 0; i < inputs; i++)
        {
            var inputNode = new InputTerminal(NodeId.New($"IN{i + 1}"));
            network.AddNode(inputNode);
            lanes.Enqueue((inputNode.Id, 0, inFlows[i]));
        }

        // Comparação exata de frações (a <=> b) sem ponto flutuante
        static long Cmp(FlowFraction a, FlowFraction b) =>
            a.Numerator * (long)b.Denominator - b.Numerator * (long)a.Denominator;

        var current = lanes.Dequeue();

        for (int o = 0; o < outputs; o++)
        {
            var need = outFlows[o];
            var feeds = new List<(NodeId, int, FlowFraction)>();

            while (true)
            {
                var cmp = Cmp(current.Avail, need);

                if (cmp > 0)
                {
                    // A pista tem mais do que a saída precisa: tap 1→2
                    var tap = new ManifoldTap(NodeId.New("TAP"), need);
                    network.AddNode(tap);
                    network.AddEdge(new FlowEdge(current.Node, current.Port, tap.Id, 0, current.Avail));
                    feeds.Add((tap.Id, 0, need));
                    current = (tap.Id, 1, current.Avail - need);
                    break;
                }

                // A pista esgota nesta saída: entrega tudo que resta nela
                feeds.Add((current.Node, current.Port, current.Avail));
                var leftover = need - current.Avail;
                if (lanes.Count > 0)
                    current = lanes.Dequeue();

                if (cmp == 0)
                    break;
                need = leftover; // continua puxando da próxima pista
            }

            // Saída alimentada por 1 pista liga direto; por várias, junta antes
            var (src, srcPort) = MergeTreeBuilder.Build(network, feeds);
            var outputNode = new OutputTerminal(NodeId.New($"OUT{o + 1}"));
            network.AddNode(outputNode);
            network.AddEdge(new FlowEdge(src, srcPort, outputNode.Id, 0, outFlows[o]));
        }

        return network;
    }

    /// <summary>
    /// Reduz as taxas das saídas a pesos inteiros mínimos.
    /// Ex: [100, 30, 20] → [10, 3, 2]; [1/2, 1/4, 1/4] → [2, 1, 1].
    /// </summary>
    private static List<int> ComputeWeights(IReadOnlyList<FlowFraction> outputFlows)
    {
        var commonDen = outputFlows.Aggregate(1, (acc, f) => LcmExpander.Lcm(acc, f.Denominator));
        var raw = outputFlows.Select(f => f.Numerator * (commonDen / f.Denominator)).ToList();
        var gcd = raw.Aggregate(0, LcmExpander.Gcd);
        var weights = raw.Select(v => v / gcd).ToList();

        var total = weights.Sum();
        if (total > MaxTotalWeight)
            throw new InvalidOperationException(
                $"As proporções das saídas exigiriam dividir cada entrada em {total} partes " +
                $"(limite: {MaxTotalWeight}). Use taxas mais simples ou o modo Manifold (consumo).");

        return weights;
    }

    private static BalancerNetwork GenerateUniform(int inputs, int outputs, FlowFraction inputFlow)
    {
        var network = new BalancerNetwork(inputs, outputs);

        var k = LcmExpander.FindMinimalK(inputs, outputs);
        var splitFactor = k / inputs;   // cada entrada vira splitFactor partes
        var partFlow = inputFlow.SplitBy(splitFactor);

        // Cria K slots intermediários: uma lista de (nodeId, port, flow)
        var allParts = new List<(NodeId nodeId, int port, FlowFraction flow)>();

        for (int i = 0; i < inputs; i++)
        {
            var inputNode = new InputTerminal(NodeId.New($"IN{i + 1}"));
            network.AddNode(inputNode);

            var leaves = SplitTreeBuilder.Build(network, inputNode.Id, 0, inputFlow, splitFactor);

            foreach (var leaf in leaves)
                allParts.Add((leaf.nodeId, leaf.port, partFlow));
        }

        // Cada saída recebe mergeFactor partes consecutivas (round-robin garante uniformidade)
        // Redistribuição: parte i vai para saída (i % outputs)
        var outputBuckets = new List<List<(NodeId, int, FlowFraction)>>(outputs);
        for (int o = 0; o < outputs; o++)
            outputBuckets.Add([]);

        for (int i = 0; i < allParts.Count; i++)
            outputBuckets[i % outputs].Add(allParts[i]);

        ConnectOutputs(network, outputBuckets);
        return network;
    }

    private static BalancerNetwork GenerateWeighted(
        int inputs, int outputs,
        IReadOnlyList<FlowFraction> flows,
        IReadOnlyList<int> weights)
    {
        var totalWeight = weights.Sum();
        if (!LcmExpander.IsPowerOf2And3(totalWeight))
            throw new InvalidOperationException(
                $"Essas proporções pedem dividir cada entrada em {totalWeight} partes, " +
                "o que não fecha usando só divisores 1→2/1→3 (sem esteira de retorno). " +
                "Simplifique as taxas ou use o modo Manifold (consumo).");

        var network = new BalancerNetwork(inputs, outputs);

        var outputBuckets = new List<List<(NodeId, int, FlowFraction)>>(outputs);
        for (int o = 0; o < outputs; o++)
            outputBuckets.Add([]);

        for (int i = 0; i < inputs; i++)
        {
            var inputNode = new InputTerminal(NodeId.New($"IN{i + 1}"));
            network.AddNode(inputNode);

            var leaves = SplitTreeBuilder.Build(network, inputNode.Id, 0, flows[i], totalWeight);
            var partFlow = flows[i].SplitBy(totalWeight);

            int idx = 0;
            for (int o = 0; o < outputs; o++)
                for (int w = 0; w < weights[o]; w++)
                    outputBuckets[o].Add((leaves[idx].nodeId, leaves[idx++].port, partFlow));
        }

        ConnectOutputs(network, outputBuckets);
        return network;
    }

    private static void ConnectOutputs(
        BalancerNetwork network,
        List<List<(NodeId, int, FlowFraction)>> outputBuckets)
    {
        for (int o = 0; o < outputBuckets.Count; o++)
        {
            var (mergeOut, mergePort) = MergeTreeBuilder.Build(network, outputBuckets[o]);
            var outputNode = new OutputTerminal(NodeId.New($"OUT{o + 1}"));
            network.AddNode(outputNode);

            var mergedFlow = outputBuckets[o].Aggregate(FlowFraction.Zero, (acc, s) => acc + s.Item3);
            network.AddEdge(new FlowEdge(mergeOut, mergePort, outputNode.Id, 0, mergedFlow));
        }
    }
}
