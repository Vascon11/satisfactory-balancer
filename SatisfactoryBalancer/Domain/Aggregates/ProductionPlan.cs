using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Aggregates;

/// <summary>
/// Um passo resolvido da cadeia: quantas máquinas de qual receita, produzindo a que
/// taxa. Byproducts são os outros produtos da receita além do item-alvo desse passo
/// (ex: Resíduo de Óleo Pesado ao lado do Plástico) — não são deduzidos da demanda de
/// mais nenhum outro passo, só informativos (ver ProductionChainSolver).
/// </summary>
public record ProductionStep(
    Recipe Recipe, Building? Building, double MachineCount, double RatePerMinute,
    IReadOnlyList<(ItemId Item, double RatePerMinute)> Byproducts);

/// <summary>
/// Resultado do ProductionChainSolver: passos de fabricação, matéria-prima crua,
/// subprodutos (sobra informativa) e potência total.
/// </summary>
public class ProductionPlan
{
    public IReadOnlyList<ProductionStep> Steps { get; }
    public IReadOnlyDictionary<ItemId, double> RawMaterials { get; }
    public IReadOnlyDictionary<ItemId, double> Byproducts { get; }
    public double TotalPowerMw { get; }

    public ProductionPlan(
        IReadOnlyList<ProductionStep> steps,
        IReadOnlyDictionary<ItemId, double> rawMaterials)
    {
        Steps = steps;
        RawMaterials = rawMaterials;
        TotalPowerMw = steps.Sum(s => s.MachineCount * (s.Building?.EstimatedPowerMw ?? 0));

        var byproducts = new Dictionary<ItemId, double>();
        foreach (var step in steps)
            foreach (var (item, rate) in step.Byproducts)
                byproducts[item] = byproducts.GetValueOrDefault(item) + rate;
        Byproducts = byproducts;
    }
}
