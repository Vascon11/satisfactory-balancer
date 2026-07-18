using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Domain.Aggregates;

/// <summary>
/// Base de dados do jogo (itens, receitas, prédios, extratores) carregada uma vez
/// via GameDatasetLoader.Load() e consultada pelo ProductionChainSolver.
/// </summary>
public class GameDataset
{
    public IReadOnlyList<Item> Items { get; }
    public IReadOnlyList<Recipe> Recipes { get; }
    public IReadOnlyList<Building> Buildings { get; }

    /// <summary>Extratores disponíveis (chave = key_name do minerador/bomba).</summary>
    public IReadOnlyDictionary<string, (string Category, double BaseRate, double PowerMw)> Miners { get; }

    /// <summary>
    /// Itens extraídos direto do mundo (minério, água, óleo cru...), mapeados pra
    /// categoria do extrator. Presença aqui marca o item como matéria-prima crua
    /// mesmo quando existe alguma receita de conversão exótica pra ele (ex: minério
    /// de ferro também pode ser feito a partir de Calcário via Converter, mas na
    /// prática se extrai com minerador).
    /// </summary>
    public IReadOnlyDictionary<ItemId, string> ResourceCategory { get; }

    private readonly Dictionary<ItemId, Item> _itemsById;
    private readonly Dictionary<ItemId, List<Recipe>> _recipesByProduct;
    private readonly Dictionary<string, Building> _buildingsByCategory;

    public GameDataset(
        IReadOnlyList<Item> items,
        IReadOnlyList<Recipe> recipes,
        IReadOnlyList<Building> buildings,
        IReadOnlyDictionary<string, (string, double, double)> miners,
        IReadOnlyDictionary<ItemId, string> resourceCategory)
    {
        Items = items;
        Recipes = recipes;
        Buildings = buildings;
        Miners = miners;
        ResourceCategory = resourceCategory;

        _itemsById = items.ToDictionary(i => i.Id);
        _buildingsByCategory = buildings.ToDictionary(b => b.Category);

        _recipesByProduct = new Dictionary<ItemId, List<Recipe>>();
        foreach (var recipe in recipes)
            foreach (var (item, _) in recipe.Products)
            {
                if (!_recipesByProduct.TryGetValue(item, out var list))
                    _recipesByProduct[item] = list = [];
                list.Add(recipe);
            }
    }

    public Item ItemById(ItemId id) =>
        _itemsById.TryGetValue(id, out var item)
            ? item
            : throw new KeyNotFoundException($"Item desconhecido: {id}");

    public IReadOnlyList<Recipe> RecipesProducing(ItemId item) =>
        _recipesByProduct.TryGetValue(item, out var list) ? list : [];

    public Building? BuildingFor(Recipe recipe) =>
        _buildingsByCategory.TryGetValue(recipe.Category, out var building) ? building : null;

    /// <summary>
    /// Verdadeiro se o item deve ser tratado como folha (matéria-prima extraída) em
    /// vez de algo a fabricar — ou porque é um recurso do mapa (minério, água...),
    /// ou porque nenhuma receita o produz (colecionáveis como madeira, folhas, slugs).
    /// </summary>
    public bool IsRawResource(ItemId item) =>
        ResourceCategory.ContainsKey(item) || RecipesProducing(item).Count == 0;
}
