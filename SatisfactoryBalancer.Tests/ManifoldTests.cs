using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.Services;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Tests;

public class ManifoldTests
{
    private static void AssertOutputs(
        Domain.Aggregates.BalancerNetwork network,
        IReadOnlyList<FlowFraction> expected)
    {
        var outputs = network.Nodes.OfType<OutputTerminal>().ToList();
        Assert.Equal(expected.Count, outputs.Count);

        for (int o = 0; o < outputs.Count; o++)
        {
            var received = network.Edges.Single(e => e.To == outputs[o].Id).Flow;
            Assert.Equal(expected[o], received);
        }
    }

    [Fact]
    public void GenerateManifold_QualquerItensPorMinuto()
    {
        // 3 esteiras de 660 = 1980/min → 5 consumos "quebrados" que nenhum
        // balanceador de proporção consegue: o manifold aceita qualquer valor
        var inFlows = new List<FlowFraction> { new(660, 1), new(660, 1), new(660, 1) };
        var outFlows = new List<FlowFraction>
        {
            new(376, 1), new(386, 1), new(396, 1), new(406, 1), new(416, 1),
        };

        var network = BalancerGenerator.GenerateManifold(3, 5, inFlows, outFlows);

        AssertOutputs(network, outFlows);
        Assert.Equal(0, network.SplitterCount);

        // Pistas paralelas: nenhum trecho pode carregar mais que a maior
        // entrada (660) — é isso que mantém tudo dentro da capacidade da esteira
        Assert.All(network.Edges, e =>
            Assert.True(e.Flow.ToDouble() <= 660 + 1e-9,
                $"Trecho carregando {e.Flow} excede a esteira de entrada (660)."));
    }

    [Fact]
    public void GenerateManifold_TaxasComDecimais()
    {
        var inFlows = new List<FlowFraction> { new(1000, 1) };
        var outFlows = new List<FlowFraction> { new(61883, 100), new(38117, 100) };

        var network = BalancerGenerator.GenerateManifold(1, 2, inFlows, outFlows);

        AssertOutputs(network, outFlows);
        Assert.Equal(1, network.ManifoldTapCount);
    }

    [Fact]
    public void GenerateManifold_UltimaSaidaRecebeORestoExato()
    {
        var inFlows = new List<FlowFraction> { new(100, 1) };
        var outFlows = new List<FlowFraction> { new(33, 1), new(67, 1) };

        var network = BalancerGenerator.GenerateManifold(1, 2, inFlows, outFlows);

        AssertOutputs(network, outFlows);
    }

    [Fact]
    public void GenerateManifold_SemOutFlows_DivideIgualmente()
    {
        // 2×90 = 180 → 3 saídas de 60
        var network = BalancerGenerator.GenerateManifold(
            2, 3, [new FlowFraction(90, 1), new(90, 1)], null);

        AssertOutputs(network, [new(60, 1), new(60, 1), new(60, 1)]);
    }

    [Fact]
    public void GenerateManifold_SomaDiferente_Lanca()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            BalancerGenerator.GenerateManifold(1, 2,
                [new FlowFraction(100, 1)],
                [new FlowFraction(60, 1), new(50, 1)]));

        Assert.Contains("conservação", ex.Message);
    }

    [Fact]
    public void ManifoldTap_Process_ConsomeETransbordaOResto()
    {
        var tap = new ManifoldTap(NodeId.New("TAP"), new FlowFraction(30, 1));

        var outs = tap.Process([new FlowFraction(100, 1)]);

        Assert.Equal(new FlowFraction(30, 1), outs[0]);
        Assert.Equal(new FlowFraction(70, 1), outs[1]);
    }
}
