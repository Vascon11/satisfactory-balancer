using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Algorithms;

/// <summary>
/// Constrói uma árvore de splitters que divide 1 entrada em K partes iguais.
/// Se K é da forma 2^a × 3^b, usa árvore pura. Caso contrário, usa loopback:
/// expande para S = próximo 2^a × 3^b >= K, e realimenta as S−K folhas
/// excedentes num merger na frente da árvore. Em regime estacionário cada
/// folha carrega exatamente sourceFlow/K.
/// Retorna os NodeIds das K folhas (saídas da árvore).
/// </summary>
public static class SplitTreeBuilder
{
    public static List<(NodeId nodeId, int port)> Build(
        BalancerNetwork network,
        NodeId sourceId,
        int sourcePort,
        FlowFraction sourceFlow,
        int parts)
    {
        if (parts <= 0)
            throw new ArgumentException($"parts={parts} deve ser positivo.");

        if (parts == 1)
            return [(sourceId, sourcePort)];

        if (!LcmExpander.IsPowerOf2And3(parts))
            return BuildWithLoopback(network, sourceId, sourcePort, sourceFlow, parts);

        var factors = LcmExpander.Factorize(parts)!;
        // Agrupa fatores para minimizar profundidade: usa 3s primeiro
        factors.Sort((a, b) => b.CompareTo(a));

        return BuildRecursive(network, sourceId, sourcePort, sourceFlow, factors, 0);
    }

    /// <summary>
    /// Divide em K partes quando K tem fator primo > 3 (ex: 5, 7, 11).
    /// Regime estacionário: entrada x + loop f divididos em S partes iguais.
    /// f = (S−K)·(x+f)/S  ⟹  f = (S−K)·x/K, e cada folha = (x+f)/S = x/K.
    /// Atenção: o merger frontal carrega S·x/K, ou seja, mais que a entrada —
    /// no jogo isso importa para o limite de capacidade da esteira.
    /// </summary>
    private static List<(NodeId nodeId, int port)> BuildWithLoopback(
        BalancerNetwork network,
        NodeId sourceId,
        int sourcePort,
        FlowFraction sourceFlow,
        int parts)
    {
        var expanded = LcmExpander.NextPowerOf2And3(parts);
        var loopCount = expanded - parts;

        var partFlow = sourceFlow.SplitBy(parts);
        var loopFlow = partFlow * loopCount;
        var boostedFlow = sourceFlow + loopFlow;

        var frontMerger = new Merger(NodeId.New("MRG"), 2);
        network.AddNode(frontMerger);
        network.AddEdge(new FlowEdge(sourceId, sourcePort, frontMerger.Id, 0, sourceFlow));

        var leaves = Build(network, frontMerger.Id, 0, boostedFlow, expanded);

        var loopLeaves = leaves.Skip(parts)
            .Select(l => (l.nodeId, l.port, partFlow))
            .ToList();
        var (loopOut, loopPort) = MergeTreeBuilder.Build(network, loopLeaves);
        network.AddEdge(new FlowEdge(loopOut, loopPort, frontMerger.Id, 1, loopFlow, IsLoopback: true));

        return leaves.Take(parts).ToList();
    }

    private static List<(NodeId, int)> BuildRecursive(
        BalancerNetwork network,
        NodeId inputId,
        int inputPort,
        FlowFraction currentFlow,
        List<int> factors,
        int depth)
    {
        if (depth >= factors.Count)
            return [(inputId, inputPort)];

        var fanout = factors[depth];
        var splitter = new Splitter(NodeId.New("SPL"), fanout);
        network.AddNode(splitter);

        var outputFlow = currentFlow.SplitBy(fanout);
        var leaves = new List<(NodeId, int)>();

        // Conecta entrada ao splitter
        network.AddEdge(new FlowEdge(inputId, inputPort, splitter.Id, 0, currentFlow));

        for (int port = 0; port < fanout; port++)
        {
            var subLeaves = BuildRecursive(network, splitter.Id, port, outputFlow, factors, depth + 1);
            leaves.AddRange(subLeaves);
        }

        return leaves;
    }
}
