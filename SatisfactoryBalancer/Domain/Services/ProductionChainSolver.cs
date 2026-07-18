using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Services;

/// <summary>
/// Resolve a cadeia de produção de um item alvo: quantas máquinas de cada receita
/// são necessárias, até chegar em matéria-prima crua (minério, água...).
///
/// Resolve em duas fases porque o mesmo item pode ser ingrediente em profundidades
/// diferentes da árvore (ex: Iron Rod é usado direto por Modular Frame e também via
/// Screw, mais fundo) — a demanda de cada item só pode ser fechada num único passo
/// depois que TODOS os consumidores dele já contribuíram:
///   1. Descobre a estrutura (qual receita cada item usa, com detecção de ciclo).
///   2. Acumula demanda em ordem topológica (algoritmo de Kahn) e emite um passo
///      por item, já com a taxa total somada de todos os consumidores.
/// </summary>
public static class ProductionChainSolver
{
    /// <summary>Atalho pra um único alvo — ver o overload de lista pra vários alvos ao mesmo tempo.</summary>
    public static ProductionPlan Solve(
        GameDataset dataset,
        ItemId target,
        double ratePerMinute,
        IReadOnlyDictionary<ItemId, RecipeId>? recipeOverrides = null) =>
        Solve(dataset, [(target, ratePerMinute)], recipeOverrides);

    /// <summary>
    /// Resolve vários alvos numa fábrica só, compartilhando máquinas/matéria-prima
    /// quando os alvos usam o mesmo ingrediente (ex: Chapa de Ferro Reforçada e Vareta
    /// de Ferro juntas convergem num único passo de Lingote de Ferro).
    /// </summary>
    public static ProductionPlan Solve(
        GameDataset dataset,
        IReadOnlyList<(ItemId Item, double RatePerMinute)> targets,
        IReadOnlyDictionary<ItemId, RecipeId>? recipeOverrides = null)
    {
        if (targets.Count == 0)
            throw new ArgumentException("Informe pelo menos um item alvo.");

        recipeOverrides ??= new Dictionary<ItemId, RecipeId>();

        var chosenRecipe = new Dictionary<ItemId, Recipe>();
        var inDegree = new Dictionary<ItemId, int>();
        var visited = new HashSet<ItemId>();
        var path = new HashSet<ItemId>();

        foreach (var (target, _) in targets)
            DiscoverStructure(dataset, target, recipeOverrides, chosenRecipe, inDegree, visited, path);

        return AccumulateDemand(dataset, targets, chosenRecipe, inDegree);
    }

    private static void DiscoverStructure(
        GameDataset dataset,
        ItemId item,
        IReadOnlyDictionary<ItemId, RecipeId> overrides,
        Dictionary<ItemId, Recipe> chosenRecipe,
        Dictionary<ItemId, int> inDegree,
        HashSet<ItemId> visited,
        HashSet<ItemId> path)
    {
        inDegree.TryAdd(item, 0);

        if (dataset.IsRawResource(item))
            return;

        if (path.Contains(item))
            throw new InvalidOperationException(
                $"Ciclo de receita detectado envolvendo \"{dataset.ItemById(item).Name}\" " +
                "— escolha uma receita alternativa pra quebrar o loop.");

        if (!visited.Add(item))
            return; // ingredientes desse item já foram descobertos numa visita anterior

        var recipe = ChooseRecipe(dataset, item, overrides);
        chosenRecipe[item] = recipe;

        path.Add(item);
        foreach (var ingredient in recipe.Ingredients.Select(i => i.Item).Distinct())
        {
            inDegree[ingredient] = inDegree.GetValueOrDefault(ingredient) + 1;
            DiscoverStructure(dataset, ingredient, overrides, chosenRecipe, inDegree, visited, path);
        }
        path.Remove(item);
    }

    private static Recipe ChooseRecipe(
        GameDataset dataset, ItemId item, IReadOnlyDictionary<ItemId, RecipeId> overrides)
    {
        if (overrides.TryGetValue(item, out var recipeId))
            return dataset.Recipes.FirstOrDefault(r => r.Id == recipeId)
                ?? throw new ArgumentException($"Receita \"{recipeId}\" não existe.");

        var candidates = dataset.RecipesProducing(item);
        return candidates.FirstOrDefault(r => !r.IsAlternate)
            ?? candidates.FirstOrDefault()
            ?? throw new InvalidOperationException($"Nenhuma receita encontrada pra \"{dataset.ItemById(item).Name}\".");
    }

    private static ProductionPlan AccumulateDemand(
        GameDataset dataset,
        IReadOnlyList<(ItemId Item, double RatePerMinute)> targets,
        Dictionary<ItemId, Recipe> chosenRecipe,
        Dictionary<ItemId, int> inDegree)
    {
        var remaining = new Dictionary<ItemId, int>(inDegree);
        var demand = new Dictionary<ItemId, double>();
        foreach (var (target, rate) in targets)
            demand[target] = demand.GetValueOrDefault(target) + rate;

        // Só entra na fila quem não depende de mais ninguém ainda não processado —
        // um alvo que também é ingrediente de outro alvo espera sua vez, mas sua
        // demanda direta já está semeada acima.
        var queue = new Queue<ItemId>(remaining.Where(kv => kv.Value == 0).Select(kv => kv.Key));

        var steps = new List<ProductionStep>();
        var rawMaterials = new Dictionary<ItemId, double>();

        while (queue.Count > 0)
        {
            var item = queue.Dequeue();
            var rate = demand.GetValueOrDefault(item);

            if (dataset.IsRawResource(item))
            {
                rawMaterials[item] = rawMaterials.GetValueOrDefault(item) + rate;
                continue;
            }

            var recipe = chosenRecipe[item];
            var machineCount = rate / recipe.ProductRatePerMinute(item);

            var byproducts = recipe.Products
                .Where(p => p.Item != item)
                .Select(p => (p.Item, RatePerMinute: machineCount * recipe.RatePerMinute(p.QtyPerCycle)))
                .ToList();
            steps.Add(new ProductionStep(recipe, dataset.BuildingFor(recipe), machineCount, rate, byproducts));

            foreach (var ingredient in recipe.Ingredients.Select(i => i.Item).Distinct())
            {
                demand[ingredient] = demand.GetValueOrDefault(ingredient)
                    + machineCount * recipe.IngredientRatePerMinute(ingredient);

                if (--remaining[ingredient] == 0)
                    queue.Enqueue(ingredient);
            }
        }

        return new ProductionPlan(steps, rawMaterials);
    }
}
