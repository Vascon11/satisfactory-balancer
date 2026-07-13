using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Algorithms;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Services;

public static class BalancerGenerator
{
    /// <summary>
    /// Gera uma rede de balanceamento para N entradas → M saídas,
    /// assumindo fluxo igual (1 unidade) em todas as entradas.
    /// </summary>
    public static BalancerNetwork Generate(int inputs, int outputs) =>
        Generate(inputs, outputs, null);

    /// <summary>
    /// Gera uma rede de balanceamento para N entradas → M saídas.
    ///
    /// Com fluxos iguais (ou inputFlows null), usa Expand-and-Merge:
    ///   1. K = LCM(N, M)
    ///   2. Cada entrada é dividida em K/N partes (árvore de splitters,
    ///      com loopback quando K/N não é da forma 2^a×3^b)
    ///   3. K partes totais são redistribuídas round-robin: K/M partes por saída
    ///
    /// Com fluxos desiguais, o round-robin não garante uniformidade (as partes de
    /// entradas diferentes têm valores diferentes). Nesse caso cada entrada é
    /// dividida em M partes e cada saída recebe exatamente 1 parte de cada
    /// entrada — assim toda saída carrega (Σ fluxos)/M independente dos valores.
    /// </summary>
    public static BalancerNetwork Generate(int inputs, int outputs, IReadOnlyList<FlowFraction>? inputFlows)
    {
        if (inputFlows is not null && inputFlows.Count != inputs)
            throw new ArgumentException(
                $"inputFlows tem {inputFlows.Count} valores, mas a rede tem {inputs} entradas.");

        var flows = inputFlows ?? Enumerable.Repeat(FlowFraction.One, inputs).ToList();

        return flows.Distinct().Count() == 1
            ? GenerateUniform(inputs, outputs, flows[0])
            : GenerateWeighted(inputs, outputs, flows);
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

    private static BalancerNetwork GenerateWeighted(int inputs, int outputs, IReadOnlyList<FlowFraction> flows)
    {
        var network = new BalancerNetwork(inputs, outputs);

        var outputBuckets = new List<List<(NodeId, int, FlowFraction)>>(outputs);
        for (int o = 0; o < outputs; o++)
            outputBuckets.Add([]);

        for (int i = 0; i < inputs; i++)
        {
            var inputNode = new InputTerminal(NodeId.New($"IN{i + 1}"));
            network.AddNode(inputNode);

            var leaves = SplitTreeBuilder.Build(network, inputNode.Id, 0, flows[i], outputs);
            var partFlow = flows[i].SplitBy(outputs);

            for (int o = 0; o < outputs; o++)
                outputBuckets[o].Add((leaves[o].nodeId, leaves[o].port, partFlow));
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
