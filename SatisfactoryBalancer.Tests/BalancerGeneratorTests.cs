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
    [InlineData(1, 5)]
    [InlineData(1, 7)]
    [InlineData(3, 5)]
    public void Generate_FatorPrimoMaiorQue3_LancaSugerindoManifold(int inputs, int outputs)
    {
        // Sem esteira de retorno, dividir por 5/7 é impossível no clássico
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BalancerGenerator.Generate(inputs, outputs));

        Assert.Contains("Manifold", ex.Message);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(3, 5)]
    public void GenerateManifold_CobreOsCasosQueOClassicoNaoFecha(int inputs, int outputs)
    {
        // O manifold resolve N→5 igual: cada tap consome total/5
        var network = BalancerGenerator.GenerateManifold(inputs, outputs, null, null);

        var outFlows = network.Nodes.OfType<OutputTerminal>()
            .Select(t => network.Edges.Single(e => e.To == t.Id).Flow)
            .ToList();

        Assert.Equal(outputs, outFlows.Count);
        Assert.Single(outFlows.Distinct()); // todas as saídas iguais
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
    public void Generate_FluxosDesiguaisComPrimoMaiorQue3_LancaSugerindoManifold()
    {
        // 3 entradas desiguais → 5 saídas: precisa dividir por 5, sem retorno não dá
        var flows = new List<FlowFraction> { new(30, 1), new(45, 1), new(75, 1) };

        var ex = Assert.Throws<InvalidOperationException>(() =>
            BalancerGenerator.Generate(3, 5, flows));

        Assert.Contains("Manifold", ex.Message);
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
