using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Entities;

public class Building
{
    public BuildingId Id { get; }
    public string Name { get; }
    public string Category { get; }
    public double PowerMw { get; }
    public (double Min, double Max)? PowerRangeMw { get; }
    public int? SomersloopSlots { get; }

    public Building(
        BuildingId id, string name, string category,
        double powerMw, (double Min, double Max)? powerRangeMw, int? somersloopSlots)
    {
        Id = id;
        Name = name;
        Category = category;
        PowerMw = powerMw;
        PowerRangeMw = powerRangeMw;
        SomersloopSlots = somersloopSlots;
    }

    /// <summary>
    /// Estimativa de consumo pra prédios de potência variável (Converter, Quantum
    /// Encoder): ponto médio da faixa, já que o valor real depende de ajuste manual
    /// no jogo que este modelo não captura.
    /// </summary>
    public double EstimatedPowerMw => PowerMw > 0 ? PowerMw : (PowerRangeMw?.Min + PowerRangeMw?.Max ?? 0) / 2;

    public override string ToString() => Name;
}
