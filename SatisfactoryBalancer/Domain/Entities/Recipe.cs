using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Entities;

public class Recipe
{
    public RecipeId Id { get; }
    public string Name { get; }
    public string Category { get; }
    public double CraftTimeSeconds { get; }
    public IReadOnlyList<(ItemId Item, double QtyPerCycle)> Ingredients { get; }
    public IReadOnlyList<(ItemId Item, double QtyPerCycle)> Products { get; }

    public bool IsAlternate => Id.Value.StartsWith("alt-", StringComparison.Ordinal);

    public Recipe(
        RecipeId id, string name, string category, double craftTimeSeconds,
        IReadOnlyList<(ItemId, double)> ingredients,
        IReadOnlyList<(ItemId, double)> products)
    {
        Id = id;
        Name = name;
        Category = category;
        CraftTimeSeconds = craftTimeSeconds;
        Ingredients = ingredients;
        Products = products;
    }

    /// <summary>Converte uma quantidade por ciclo em itens/min, usando o tempo de fabricação.</summary>
    public double RatePerMinute(double qtyPerCycle) => qtyPerCycle * 60.0 / CraftTimeSeconds;

    public double ProductRatePerMinute(ItemId item) =>
        RatePerMinute(Products.First(p => p.Item == item).QtyPerCycle);

    public double IngredientRatePerMinute(ItemId item) =>
        RatePerMinute(Ingredients.First(i => i.Item == item).QtyPerCycle);

    public override string ToString() => Name;
}
