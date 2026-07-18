using System.Reflection;
using System.Text.Json;
using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Services;

/// <summary>
/// Carrega o dataset de itens/receitas/prédios embutido no assembly
/// (Domain/Data/satisfactory-data.json, originado do projeto aberto
/// KirkMcDonald/satisfactory-calculator, licença Apache 2.0).
/// </summary>
public static class GameDatasetLoader
{
    private const string ResourceName = "SatisfactoryBalancer.Domain.Data.satisfactory-data.json";

    public static GameDataset Load()
    {
        using var stream = typeof(GameDatasetLoader).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Recurso embutido não encontrado: {ResourceName}");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;

        var items = new List<Item>();
        foreach (var e in root.GetProperty("items").EnumerateArray())
            items.Add(ParseItem(e, isFluid: false));
        foreach (var e in root.GetProperty("fluids").EnumerateArray())
            items.Add(ParseItem(e, isFluid: true));

        var recipes = root.GetProperty("recipes").EnumerateArray().Select(ParseRecipe).ToList();
        var buildings = root.GetProperty("buildings").EnumerateArray().Select(ParseBuilding).ToList();

        var miners = new Dictionary<string, (string, double, double)>();
        foreach (var e in root.GetProperty("miners").EnumerateArray())
            miners[e.GetProperty("key_name").GetString()!] =
                (e.GetProperty("category").GetString()!, e.GetProperty("base_rate").GetDouble(), e.GetProperty("power").GetDouble());

        var resourceCategory = new Dictionary<ItemId, string>();
        foreach (var e in root.GetProperty("resources").EnumerateArray())
            resourceCategory[new ItemId(e.GetProperty("key_name").GetString()!)] = e.GetProperty("category").GetString()!;

        return new GameDataset(items, recipes, buildings, miners, resourceCategory);
    }

    private static Item ParseItem(JsonElement e, bool isFluid) => new(
        new ItemId(e.GetProperty("key_name").GetString()!),
        e.GetProperty("name").GetString()!,
        isFluid,
        e.GetProperty("tier").GetInt32(),
        e.TryGetProperty("stack_size", out var stack) ? stack.GetInt32() : null);

    private static Recipe ParseRecipe(JsonElement e) => new(
        new RecipeId(e.GetProperty("key_name").GetString()!),
        e.GetProperty("name").GetString()!,
        e.GetProperty("category").GetString()!,
        e.GetProperty("time").GetDouble(),
        ParsePairs(e.GetProperty("ingredients")),
        ParsePairs(e.GetProperty("products")));

    private static List<(ItemId, double)> ParsePairs(JsonElement array) =>
        array.EnumerateArray()
            .Select(pair => (new ItemId(pair[0].GetString()!), pair[1].GetDouble()))
            .ToList();

    private static Building ParseBuilding(JsonElement e)
    {
        (double, double)? powerRange = e.TryGetProperty("power_range", out var range) && range.ValueKind == JsonValueKind.Array
            ? (range[0].GetDouble(), range[1].GetDouble())
            : null;

        return new Building(
            new BuildingId(e.GetProperty("key_name").GetString()!),
            e.GetProperty("name").GetString()!,
            e.GetProperty("category").GetString()!,
            e.GetProperty("power").GetDouble(),
            powerRange,
            e.TryGetProperty("somersloop_slots", out var slots) && slots.ValueKind == JsonValueKind.Number
                ? slots.GetInt32()
                : null);
    }
}
