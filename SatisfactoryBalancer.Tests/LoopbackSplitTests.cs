using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Algorithms;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Tests;

public class LoopbackSplitTests
{
    [Theory]
    [InlineData(5, 6)]   // split em 5: expande pra 6, loopa 1
    [InlineData(7, 8)]   // split em 7: expande pra 8, loopa 1
    [InlineData(10, 12)] // split em 10: expande pra 12, loopa 2
    [InlineData(13, 16)] // split em 13: expande pra 16, loopa 3
    public void NextPowerOf2And3_ExpandeParaOMinimo(int parts, int expected)
    {
        Assert.Equal(expected, LcmExpander.NextPowerOf2And3(parts));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(13)]
    public void Build_ComLoopback_ProduzFolhasComFluxoExato(int parts)
    {
        var network = new BalancerNetwork(1, 1);
        var input = new InputTerminal(NodeId.New("IN"));
        network.AddNode(input);

        var leaves = SplitTreeBuilder.Build(network, input.Id, 0, FlowFraction.One, parts);

        Assert.Equal(parts, leaves.Count);

        // Cada folha é a saída de um splitter cujo fluxo por porta é 1/parts.
        // Verifica pela conservação: soma de tudo que sai das folhas... as folhas
        // ainda não têm arestas de saída, então checamos os nós internos.
        var expectedLeaf = new FlowFraction(1, parts);
        foreach (var node in network.Nodes)
        {
            if (node is InputTerminal) continue;

            var inFlow = network.Edges.Where(e => e.To == node.Id)
                .Aggregate(FlowFraction.Zero, (acc, e) => acc + e.Flow);
            var outFlow = network.Edges.Where(e => e.From == node.Id)
                .Aggregate(FlowFraction.Zero, (acc, e) => acc + e.Flow);

            // Folhas da árvore têm portas sem aresta; o déficit de saída de cada
            // nó deve ser um múltiplo exato de 1/parts (as folhas retornadas).
            var deficit = ToDouble(inFlow) - ToDouble(outFlow);
            Assert.True(deficit >= -1e-9, $"Nó {node} emite mais do que recebe.");
            var ratio = deficit / ToDouble(expectedLeaf);
            Assert.True(Math.Abs(ratio - Math.Round(ratio)) < 1e-9,
                $"Déficit do nó {node} não é múltiplo de 1/{parts}.");
        }

        // A rede contém pelo menos um merger (o frontal do loopback)
        Assert.True(network.MergerCount >= 1);
    }

    [Fact]
    public void Build_Em5_LoopCarregaUmQuinto()
    {
        var network = new BalancerNetwork(1, 1);
        var input = new InputTerminal(NodeId.New("IN"));
        network.AddNode(input);

        SplitTreeBuilder.Build(network, input.Id, 0, FlowFraction.One, 5);

        // O merger frontal recebe a entrada (1) + o loop (1/5) e emite 6/5.
        var frontMerger = network.Nodes.OfType<Merger>().First();
        var loopEdge = network.Edges.Single(e => e.To == frontMerger.Id && e.ToPort == 1);
        Assert.Equal(new FlowFraction(1, 5), loopEdge.Flow);

        var mergerOut = network.Edges.Single(e => e.From == frontMerger.Id);
        Assert.Equal(new FlowFraction(6, 5), mergerOut.Flow);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(9)]
    [InlineData(12)]
    public void Build_PartesForma2e3_NaoCriaLoopback(int parts)
    {
        var network = new BalancerNetwork(1, 1);
        var input = new InputTerminal(NodeId.New("IN"));
        network.AddNode(input);

        var leaves = SplitTreeBuilder.Build(network, input.Id, 0, FlowFraction.One, parts);

        Assert.Equal(parts, leaves.Count);
        Assert.Equal(0, network.MergerCount);
    }

    private static double ToDouble(FlowFraction f) => f.ToDouble();
}
