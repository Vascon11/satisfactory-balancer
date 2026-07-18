using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.Services;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Tests;

public class ProductionChainSolverTests
{
    private static readonly GameDataset Dataset = GameDatasetLoader.Load();

    [Fact]
    public void Solve_CadeiaSimples_IronIngotResolvePraMinerioDeFerro()
    {
        var plan = ProductionChainSolver.Solve(Dataset, new ItemId("iron-ingot"), 60);

        var step = Assert.Single(plan.Steps);
        Assert.Equal("iron-ingot", step.Recipe.Id.Value);
        Assert.Equal(2, step.MachineCount, precision: 6);
        Assert.Equal("Smelter", step.Building?.Name);

        var raw = Assert.Single(plan.RawMaterials);
        Assert.Equal(new ItemId("iron-ore"), raw.Key);
        Assert.Equal(60, raw.Value, precision: 6);
    }

    [Fact]
    public void Solve_ItemCru_PlanoSemPassosSoMateriaPrima()
    {
        var plan = ProductionChainSolver.Solve(Dataset, new ItemId("iron-ore"), 42);

        Assert.Empty(plan.Steps);
        Assert.Equal(42, plan.RawMaterials[new ItemId("iron-ore")], precision: 6);
    }

    [Fact]
    public void Solve_CadeiaComConvergencia_DemandaDeIronIngotSomaOsDoisRamos()
    {
        // Reinforced Iron Plate ← Iron Plate + Screw, e Screw ← Iron Rod ← Iron Ingot:
        // Iron Ingot é ingrediente em duas profundidades diferentes (via Iron Plate
        // direto, e via Iron Rod→Screw) — a demanda tem que ser somada num único
        // passo, não duplicada em dois.
        var plan = ProductionChainSolver.Solve(Dataset, new ItemId("reinforced-iron-plate"), 5);

        var ingotSteps = plan.Steps.Where(s => s.Recipe.Id == new RecipeId("iron-ingot")).ToList();
        var ingotStep = Assert.Single(ingotSteps);
        Assert.Equal(60, ingotStep.RatePerMinute, precision: 6); // 45 (via Iron Plate) + 15 (via Iron Rod)
        Assert.Equal(2, ingotStep.MachineCount, precision: 6);

        Assert.Equal(5, plan.Steps.Count); // RIP, Iron Plate, Screw, Iron Rod, Iron Ingot
        Assert.Equal(60, plan.RawMaterials[new ItemId("iron-ore")], precision: 6);
    }

    [Fact]
    public void Solve_ComOverrideDeReceitaAlternativa_MudaMateriaPrima()
    {
        var overrides = new Dictionary<ItemId, RecipeId>
        {
            [new ItemId("iron-ingot")] = new RecipeId("alt-pure-iron-ingot"),
        };

        var plan = ProductionChainSolver.Solve(Dataset, new ItemId("iron-ingot"), 60, overrides);

        Assert.True(plan.RawMaterials.ContainsKey(new ItemId("water")));
        Assert.NotEqual(60, plan.RawMaterials[new ItemId("iron-ore")], precision: 6);
    }

    [Fact]
    public void Solve_MultiplosAlvosComIngredienteCompartilhado_DemandaSoma()
    {
        // Iron Plate direto (alvo 1) e Reinforced Iron Plate (alvo 2, que também
        // consome Iron Plate e, mais fundo, Iron Ingot via Screw→Iron Rod) devem
        // convergir num único passo de Iron Plate e de Iron Ingot, não dois.
        var targets = new List<(ItemId, double)>
        {
            (new ItemId("iron-plate"), 20),
            (new ItemId("reinforced-iron-plate"), 5),
        };

        var plan = ProductionChainSolver.Solve(Dataset, targets);

        var plateSteps = plan.Steps.Where(s => s.Recipe.Id == new RecipeId("iron-plate")).ToList();
        var plateStep = Assert.Single(plateSteps);
        Assert.Equal(50, plateStep.RatePerMinute, precision: 6); // 20 direto + 30 via RIP
        Assert.Equal(2.5, plateStep.MachineCount, precision: 6);

        var ingotSteps = plan.Steps.Where(s => s.Recipe.Id == new RecipeId("iron-ingot")).ToList();
        var ingotStep = Assert.Single(ingotSteps);
        Assert.Equal(90, ingotStep.RatePerMinute, precision: 6); // 75 via Iron Plate + 15 via Iron Rod
        Assert.Equal(3, ingotStep.MachineCount, precision: 6);

        Assert.Equal(5, plan.Steps.Count); // RIP, Iron Plate, Screw, Iron Rod, Iron Ingot
        Assert.Equal(90, plan.RawMaterials[new ItemId("iron-ore")], precision: 6);
    }

    [Fact]
    public void Solve_ReceitaComSubproduto_ApareceEmByproductsSemAbaterDemanda()
    {
        // Plastic produz Plastic + Heavy Oil Residue (subproduto) por ciclo.
        var plan = ProductionChainSolver.Solve(Dataset, new ItemId("plastic"), 20);

        var step = Assert.Single(plan.Steps);
        var byproduct = Assert.Single(step.Byproducts);
        Assert.Equal(new ItemId("heavy-oil-residue"), byproduct.Item);
        Assert.Equal(10, byproduct.RatePerMinute, precision: 6);

        Assert.Equal(10, plan.Byproducts[new ItemId("heavy-oil-residue")], precision: 6);

        // Sobra informativa: não é matéria-prima nem abate a necessidade de mais nada.
        Assert.False(plan.RawMaterials.ContainsKey(new ItemId("heavy-oil-residue")));
        Assert.Equal(30, plan.RawMaterials[new ItemId("crude-oil")], precision: 6);
    }

    [Fact]
    public void Solve_CicloDeReceitas_LancaExcecaoClara()
    {
        var itemA = new Item(new ItemId("a"), "A", false, 0, null);
        var itemB = new Item(new ItemId("b"), "B", false, 0, null);
        var recipeA = new Recipe(new RecipeId("recipe-a"), "Recipe A", "cat", 1,
            ingredients: [(new ItemId("b"), 1.0)], products: [(new ItemId("a"), 1.0)]);
        var recipeB = new Recipe(new RecipeId("recipe-b"), "Recipe B", "cat", 1,
            ingredients: [(new ItemId("a"), 1.0)], products: [(new ItemId("b"), 1.0)]);

        var cyclicDataset = new GameDataset(
            items: [itemA, itemB],
            recipes: [recipeA, recipeB],
            buildings: [],
            miners: new Dictionary<string, (string, double, double)>(),
            resourceCategory: new Dictionary<ItemId, string>());

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ProductionChainSolver.Solve(cyclicDataset, new ItemId("a"), 10));
        Assert.Contains("Ciclo", ex.Message);
    }
}
