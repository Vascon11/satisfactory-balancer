using SatisfactoryBalancer.Domain.Services;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Tests;

public class GameDatasetLoaderTests
{
    [Fact]
    public void Load_DatasetEmbutido_CarregaContagensConhecidas()
    {
        var dataset = GameDatasetLoader.Load();

        Assert.Equal(151, dataset.Items.Count); // 136 itens sólidos + 15 fluidos
        Assert.Equal(272, dataset.Recipes.Count);
        Assert.Equal(12, dataset.Buildings.Count);
    }

    [Fact]
    public void Load_ItensConhecidos_ExistemNoDataset()
    {
        var dataset = GameDatasetLoader.Load();

        Assert.Equal("Iron Ingot", dataset.ItemById(new ItemId("iron-ingot")).Name);
        Assert.Contains(dataset.Recipes, r => r.Id == new RecipeId("alt-pure-iron-ingot"));
    }

    [Fact]
    public void IsRawResource_MinerioDeFerro_VerdadeiroApesarDeReceitaExotica()
    {
        var dataset = GameDatasetLoader.Load();

        // Existe uma receita de conversão (Iron Ore via Limestone), mas na prática
        // minério é extraído — deve contar como matéria-prima crua mesmo assim.
        Assert.True(dataset.IsRawResource(new ItemId("iron-ore")));
        Assert.False(dataset.IsRawResource(new ItemId("iron-ingot")));
    }
}
