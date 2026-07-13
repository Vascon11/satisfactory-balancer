using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.Services;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Tests;

public class WeightedOutputTests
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
    public void Generate_EntradasIguaisSaidasPonderadas()
    {
        // 2×75 = 150 → saídas 100, 30, 20 (pesos 10:3:2, W=15)
        var inFlows = new List<FlowFraction> { new(75, 1), new(75, 1) };
        var outFlows = new List<FlowFraction> { new(100, 1), new(30, 1), new(20, 1) };

        var network = BalancerGenerator.Generate(2, 3, inFlows, outFlows);

        var result = FlowValidator.Validate(network, inFlows, outFlows);
        Assert.True(result.IsValid, result.Message);
        AssertOutputs(network, outFlows);
    }

    [Fact]
    public void Generate_EntradasDesiguaisSaidasPonderadas()
    {
        // 60 + 90 = 150 → saídas 100, 30, 20
        var inFlows = new List<FlowFraction> { new(60, 1), new(90, 1) };
        var outFlows = new List<FlowFraction> { new(100, 1), new(30, 1), new(20, 1) };

        var network = BalancerGenerator.Generate(2, 3, inFlows, outFlows);

        var result = FlowValidator.Validate(network, inFlows, outFlows);
        Assert.True(result.IsValid, result.Message);
        AssertOutputs(network, outFlows);
    }

    [Fact]
    public void Generate_PesosExigemLoopback()
    {
        // 1×70 → saídas 50, 20 (pesos 5:2, W=7 → split com loopback)
        var inFlows = new List<FlowFraction> { new(70, 1) };
        var outFlows = new List<FlowFraction> { new(50, 1), new(20, 1) };

        var network = BalancerGenerator.Generate(1, 2, inFlows, outFlows);

        var result = FlowValidator.Validate(network, inFlows, outFlows);
        Assert.True(result.IsValid, result.Message);
        AssertOutputs(network, outFlows);

        // W=7 não é 2^a×3^b, então o split precisa do merger frontal de loopback
        Assert.Contains(network.Edges, e => e.IsLoopback);
    }

    [Fact]
    public void Generate_TaxasFracionarias()
    {
        // 1 entrada de 1 → saídas 1/2, 1/4, 1/4 (pesos 2:1:1, W=4)
        var inFlows = new List<FlowFraction> { FlowFraction.One };
        var outFlows = new List<FlowFraction> { new(1, 2), new(1, 4), new(1, 4) };

        var network = BalancerGenerator.Generate(1, 3, inFlows, outFlows);

        var result = FlowValidator.Validate(network, inFlows, outFlows);
        Assert.True(result.IsValid, result.Message);
        AssertOutputs(network, outFlows);
    }

    [Fact]
    public void Generate_SaidasIguaisExplicitas_UsaCaminhoCompacto()
    {
        // Saídas iguais explícitas devem cair no mesmo caminho compacto do null
        var baseline = BalancerGenerator.Generate(2, 4);
        var explicitOut = BalancerGenerator.Generate(2, 4, null,
            [new FlowFraction(1, 2), new(1, 2), new(1, 2), new(1, 2)]);

        Assert.Equal(baseline.SplitterCount, explicitOut.SplitterCount);
        Assert.Equal(baseline.MergerCount, explicitOut.MergerCount);
    }

    [Fact]
    public void Generate_SomaDiferente_Lanca()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            BalancerGenerator.Generate(2, 2,
                [new FlowFraction(60, 1), new(90, 1)],
                [new FlowFraction(100, 1), new(20, 1)])); // 120 ≠ 150

        Assert.Contains("conservação", ex.Message);
    }

    [Fact]
    public void Generate_SaidaZero_Lanca()
    {
        Assert.Throws<ArgumentException>(() =>
            BalancerGenerator.Generate(1, 2,
                [new FlowFraction(50, 1)],
                [new FlowFraction(50, 1), FlowFraction.Zero]));
    }

    [Fact]
    public void Generate_QuantidadeDeSaidasErrada_Lanca()
    {
        Assert.Throws<ArgumentException>(() =>
            BalancerGenerator.Generate(1, 3,
                [new FlowFraction(60, 1)],
                [new FlowFraction(30, 1), new(30, 1)]));
    }

    [Fact]
    public void Generate_ProporcoesAbsurdas_Lanca()
    {
        // 4999/5000: pesos 4999:1 → W=5000... na real 4999+1=5000 == limite;
        // usa 5000/5001 para estourar
        Assert.Throws<InvalidOperationException>(() =>
            BalancerGenerator.Generate(1, 2,
                [new FlowFraction(5001, 1)],
                [new FlowFraction(5000, 1), FlowFraction.One]));
    }
}
