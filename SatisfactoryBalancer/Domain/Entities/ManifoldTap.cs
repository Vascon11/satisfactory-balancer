using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Entities;

/// <summary>
/// Tap de manifold: um divisor comum na esteira principal cujo grupo de
/// máquinas na porta 0 consome exatamente Rate itens/min; o resto segue pela
/// porta 1. O regime se sustenta pelo consumo das máquinas (backpressure) —
/// depois que os buffers enchem, cada tap entrega qualquer taxa, inclusive
/// quebrada (376.5/min), sem smart splitter e sem esteira de retorno.
/// </summary>
public class ManifoldTap : FlowNode
{
    public FlowFraction Rate { get; }

    public ManifoldTap(NodeId id, FlowFraction rate) : base(id)
    {
        if (rate.Numerator == 0)
            throw new ArgumentException("O consumo do tap deve ser maior que zero.");
        Rate = rate;
    }

    public override int InputCount => 1;
    public override int OutputCount => 2;
    public override string Label => $"Tap {Rate}";

    public override IReadOnlyList<FlowFraction> Process(IReadOnlyList<FlowFraction> inputs)
    {
        if (inputs.Count != 1)
            throw new InvalidOperationException("ManifoldTap requer exatamente 1 entrada.");
        return [Rate, inputs[0] - Rate];
    }
}
