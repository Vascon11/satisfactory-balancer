using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.Services;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Tests;

public class BalancerGeneratorTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    [InlineData(4, 4)]
    [InlineData(3, 9)]
    public void Generate_CasosClassicos_RedeValida(int inputs, int outputs)
    {
        var network = BalancerGenerator.Generate(inputs, outputs);
        var result = FlowValidator.Validate(network, FlowFraction.One);
        Assert.True(result.IsValid, result.Message);
    }

    [Theory]
    [InlineData(3, 5)]  // o caso que motivou o loopback
    [InlineData(1, 5)]
    [InlineData(1, 7)]
    [InlineData(2, 5)]
    [InlineData(5, 3)]
    [InlineData(5, 7)]
    public void Generate_CasosComFatorPrimoMaiorQue3_RedeValida(int inputs, int outputs)
    {
        var network = BalancerGenerator.Generate(inputs, outputs);
        var result = FlowValidator.Validate(network, FlowFraction.One);
        Assert.True(result.IsValid, result.Message);
    }

    [Fact]
    public void Generate_3Para5_CadaSaidaRecebe3Quintos()
    {
        var network = BalancerGenerator.Generate(3, 5);

        var outputs = network.Nodes.OfType<OutputTerminal>().ToList();
        Assert.Equal(5, outputs.Count);

        var expected = new FlowFraction(3, 5);
        foreach (var output in outputs)
        {
            var received = network.Edges.Single(e => e.To == output.Id).Flow;
            Assert.Equal(expected, received);
        }
    }

    [Fact]
    public void Generate_FluxosDesiguais_CadaSaidaRecebeTotalSobreM()
    {
        // 2 entradas: 60 e 90 → 3 saídas de 50 cada
        var flows = new List<FlowFraction> { new(60, 1), new(90, 1) };
        var network = BalancerGenerator.Generate(2, 3, flows);

        var result = FlowValidator.Validate(network, flows);
        Assert.True(result.IsValid, result.Message);

        var expected = new FlowFraction(50, 1);
        foreach (var output in network.Nodes.OfType<OutputTerminal>())
        {
            var received = network.Edges.Single(e => e.To == output.Id).Flow;
            Assert.Equal(expected, received);
        }
    }

    [Fact]
    public void Generate_FluxosDesiguais_2Para4_NaoDependeDoRoundRobin()
    {
        // Caso onde o round-robin falharia: LCM(2,4)=4 daria só 2 partes por
        // entrada, e cada saída receberia partes de uma única entrada.
        var flows = new List<FlowFraction> { new(100, 1), new(20, 1) };
        var network = BalancerGenerator.Generate(2, 4, flows);

        var result = FlowValidator.Validate(network, flows);
        Assert.True(result.IsValid, result.Message);

        var expected = new FlowFraction(30, 1); // (100+20)/4
        foreach (var output in network.Nodes.OfType<OutputTerminal>())
        {
            var received = network.Edges.Single(e => e.To == output.Id).Flow;
            Assert.Equal(expected, received);
        }
    }

    [Fact]
    public void Generate_FluxosDesiguaisComPrimoMaiorQue3_RedeValida()
    {
        // 3 entradas desiguais → 5 saídas: combina loopback + distribuição justa
        var flows = new List<FlowFraction> { new(30, 1), new(45, 1), new(75, 1) };
        var network = BalancerGenerator.Generate(3, 5, flows);

        var result = FlowValidator.Validate(network, flows);
        Assert.True(result.IsValid, result.Message);

        var expected = new FlowFraction(30, 1); // 150/5
        foreach (var output in network.Nodes.OfType<OutputTerminal>())
        {
            var received = network.Edges.Single(e => e.To == output.Id).Flow;
            Assert.Equal(expected, received);
        }
    }

    [Fact]
    public void Generate_FluxosIguaisExplicitos_UsaCaminhoUniforme()
    {
        // Fluxos iguais passados explicitamente devem gerar a mesma rede
        // compacta do caminho sem fluxos (round-robin com K=LCM).
        var uniform = BalancerGenerator.Generate(2, 4);
        var explicitFlows = BalancerGenerator.Generate(2, 4,
            [new FlowFraction(2, 1), new FlowFraction(2, 1)]);

        Assert.Equal(uniform.SplitterCount, explicitFlows.SplitterCount);
        Assert.Equal(uniform.MergerCount, explicitFlows.MergerCount);
    }

    [Fact]
    public void Generate_QuantidadeDeFluxosErrada_Lanca()
    {
        Assert.Throws<ArgumentException>(() =>
            BalancerGenerator.Generate(3, 5, [FlowFraction.One]));
    }
}
