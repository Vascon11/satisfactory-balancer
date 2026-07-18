using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Services;

public static class FlowValidator
{
    public record ValidationResult(bool IsValid, string Message);

    public static ValidationResult Validate(BalancerNetwork network, FlowFraction inputFlowPerBelt) =>
        Validate(network, Enumerable.Repeat(inputFlowPerBelt, network.Inputs).ToList());

    public static ValidationResult Validate(BalancerNetwork network, IReadOnlyList<FlowFraction> inputFlows) =>
        Validate(network, inputFlows, null);

    /// <summary>
    /// Valida a rede em regime estacionário com um fluxo específico por entrada:
    ///   1. Conservação em cada splitter/merger (soma das entradas == soma das saídas)
    ///   2. Cada terminal de saída recebe o esperado: outputFlows[o] se informado,
    ///      senão (Σ fluxos de entrada) / M
    ///
    /// A checagem é puramente local por nó, então redes com ciclos (loopback)
    /// são validadas normalmente — as arestas já carregam o fluxo estacionário.
    /// </summary>
    public static ValidationResult Validate(
        BalancerNetwork network,
        IReadOnlyList<FlowFraction> inputFlows,
        IReadOnlyList<FlowFraction>? outputFlows)
    {
        if (inputFlows.Count != network.Inputs)
            return new ValidationResult(false,
                $"Esperados {network.Inputs} fluxos de entrada, recebidos {inputFlows.Count}.");

        if (outputFlows is not null && outputFlows.Count != network.Outputs)
            return new ValidationResult(false,
                $"Esperados {network.Outputs} fluxos de saída, recebidos {outputFlows.Count}.");

        var totalInput = inputFlows.Aggregate(FlowFraction.Zero, (acc, f) => acc + f);
        var expectedPerOutput = new FlowFraction(
            totalInput.Numerator,
            totalInput.Denominator * network.Outputs);

        int inputIndex = 0, outputIndex = 0;

        foreach (var node in network.Nodes)
        {
            var inFlow = network.Edges
                .Where(e => e.To == node.Id)
                .Aggregate(FlowFraction.Zero, (acc, e) => acc + e.Flow);

            var outFlow = network.Edges
                .Where(e => e.From == node.Id)
                .Aggregate(FlowFraction.Zero, (acc, e) => acc + e.Flow);

            switch (node)
            {
                case InputTerminal:
                    var declared = inputFlows[inputIndex++];
                    if (outFlow != declared)
                        return new ValidationResult(false,
                            $"Entrada {node} emite {outFlow}, esperado {declared}.");
                    break;

                case OutputTerminal:
                    var expected = outputFlows?[outputIndex] ?? expectedPerOutput;
                    outputIndex++;
                    if (inFlow != expected)
                        return new ValidationResult(false,
                            $"Saída {node} recebe {inFlow}, esperado {expected}.");
                    break;

                default:
                    if (inFlow != outFlow)
                        return new ValidationResult(false,
                            $"Nó {node} viola conservação de fluxo: in={inFlow} out={outFlow}");
                    break;
            }
        }

        if (inputIndex != network.Inputs || outputIndex != network.Outputs)
            return new ValidationResult(false,
                $"Rede tem {inputIndex} entradas e {outputIndex} saídas materializadas, " +
                $"esperado {network.Inputs}×{network.Outputs}.");

        return new ValidationResult(true, outputFlows is null
            ? $"Rede válida. Cada saída recebe {expectedPerOutput}."
            : $"Rede válida. Saídas: {string.Join(", ", outputFlows)}.");
    }
}
