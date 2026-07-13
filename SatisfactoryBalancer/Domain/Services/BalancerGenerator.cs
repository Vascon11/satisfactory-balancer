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
    ///      reduzidas a pesos inteiros w₁..w_M (ex: 100:30:20 → 10:3:2, ΣW=15).
    ///      Cada entrada é dividida em ΣW partes (loopback cobre qualquer
    ///      contagem) e a saída o recebe exatamente w_o partes de CADA entrada:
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
                $"(limite: {MaxTotalWeight}). Use taxas com proporções mais simples.");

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
        var network = new BalancerNetwork(inputs, outputs);
        var totalWeight = weights.Sum();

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
