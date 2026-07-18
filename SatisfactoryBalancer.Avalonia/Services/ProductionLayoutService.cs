using SatisfactoryBalancer.Avalonia.Localization;
using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Avalonia.Services;

/// <summary>
/// Layout do diagrama da cadeia de produção: BFS de níveis a partir das matérias-primas
/// (grau de entrada 0) + heurística de baricentro pra ordenar verticalmente — mesma
/// ideia de NetworkLayoutService.Compute, adaptada pro grafo de ProductionPlan (que usa
/// tipos diferentes — Recipe/Building em vez de FlowNode/BalancerNetwork — por isso não
/// dá pra reusar o código direto, só os tipos de resultado NodePosition/EdgePath).
/// </summary>
public static class ProductionLayoutService
{
    private const double NodeW = 190;
    private const double NodeH = 40;
    private const double LevelGap = 240;
    private const double NodeGap = 60;
    private const double PaddingX = 20;
    private const double PaddingY = 30;

    private sealed record Edge(string From, string To, double Rate);

    public static NetworkLayoutResult Compute(ProductionPlan plan, GameDataset dataset)
    {
        static string RawId(ItemId item) => $"RAW_{item.Value}";
        static string StepId(RecipeId recipe) => $"STEP_{recipe.Value}";

        var nodeIds = new List<string>();
        var labels = new Dictionary<string, string>();
        var colors = new Dictionary<string, string>();

        foreach (var (item, rate) in plan.RawMaterials)
        {
            var id = RawId(item);
            nodeIds.Add(id);
            labels[id] = $"{PtBrNames.Item(dataset.ItemById(item))} · {rate:0.##}/min";
            colors[id] = "#22c55e"; // verde: matéria-prima
        }

        var stepByProduct = new Dictionary<ItemId, ProductionStep>();
        foreach (var step in plan.Steps)
        {
            var id = StepId(step.Recipe.Id);
            nodeIds.Add(id);

            var buildingName = step.Building is null ? "?" : PtBrNames.Building(step.Building);
            labels[id] = $"{PtBrNames.Recipe(step.Recipe, dataset)} — {buildingName} ×{step.MachineCount:0.##}";
            colors[id] = step.Recipe.IsAlternate ? "#f97316" : "#3b82f6"; // laranja: alternativa, azul: normal

            foreach (var (productItem, _) in step.Recipe.Products)
                stepByProduct.TryAdd(productItem, step);
        }

        var edges = new List<Edge>();
        foreach (var step in plan.Steps)
        {
            var toId = StepId(step.Recipe.Id);
            foreach (var ingredientItem in step.Recipe.Ingredients.Select(i => i.Item).Distinct())
            {
                var rate = step.MachineCount * step.Recipe.IngredientRatePerMinute(ingredientItem);
                var fromId = stepByProduct.TryGetValue(ingredientItem, out var producerStep)
                    ? StepId(producerStep.Recipe.Id)
                    : RawId(ingredientItem);
                edges.Add(new Edge(fromId, toId, rate));
            }
        }

        return Layout(nodeIds, labels, colors, edges);
    }

    private static NetworkLayoutResult Layout(
        List<string> nodeIds,
        Dictionary<string, string> labels,
        Dictionary<string, string> colors,
        List<Edge> edges)
    {
        if (nodeIds.Count == 0)
            return new NetworkLayoutResult { SvgWidth = 400, SvgHeight = 200 };

        var inDegree = nodeIds.ToDictionary(id => id, _ => 0);
        foreach (var e in edges)
            if (inDegree.ContainsKey(e.To))
                inDegree[e.To]++;

        var levels = new Dictionary<string, int>();
        var remaining = new Dictionary<string, int>(inDegree);
        var queue = new Queue<string>(nodeIds.Where(id => inDegree[id] == 0));

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            foreach (var e in edges.Where(e => e.From == id))
            {
                int newLevel = (levels.TryGetValue(id, out var l) ? l : 0) + 1;
                if (!levels.TryGetValue(e.To, out var cur) || newLevel > cur)
                    levels[e.To] = newLevel;

                if (--remaining[e.To] == 0)
                    queue.Enqueue(e.To);
            }
        }
        foreach (var id in nodeIds)
            levels.TryAdd(id, 0);

        var byLevel = nodeIds.GroupBy(id => levels[id]).OrderBy(g => g.Key).ToList();
        int maxLevel = byLevel.Max(g => g.Key);

        var positions = new Dictionary<string, (double x, double y)>();
        int maxNodesInAnyLevel = byLevel.Max(g => g.Count());
        double totalGridHeight = maxNodesInAnyLevel * NodeGap;

        foreach (var group in byLevel)
        {
            double x = PaddingX + group.Key * LevelGap;

            var withBary = group.Select(id =>
            {
                var preds = edges.Where(e => e.To == id && positions.ContainsKey(e.From))
                    .Select(e => positions[e.From].y)
                    .ToList();
                double bary = preds.Count > 0 ? preds.Average() : double.MaxValue;
                return (id, bary);
            })
            .OrderBy(t => t.bary)
            .ToList();

            double columnHeight = withBary.Count * NodeGap;
            double startY = PaddingY + (totalGridHeight - columnHeight) / 2.0;

            for (int i = 0; i < withBary.Count; i++)
                positions[withBary[i].id] = (x, startY + i * NodeGap);
        }

        var nodeList = nodeIds.Select(id =>
        {
            var (x, y) = positions[id];
            return new NodePosition(id, labels[id], colors[id], x, y, NodeW, NodeH);
        }).ToList();

        var edgeList = edges
            .Where(e => positions.ContainsKey(e.From) && positions.ContainsKey(e.To))
            .Select(e =>
            {
                var (fx, fy) = positions[e.From];
                var (tx, ty) = positions[e.To];
                return new EdgePath(
                    e.From, e.To,
                    fx + NodeW, fy + NodeH / 2, tx, ty + NodeH / 2,
                    $"{e.Rate:0.##}/min", ShowLabel: true);
            })
            .ToList();

        double svgW = PaddingX * 2 + (maxLevel + 1) * LevelGap + NodeW;
        double svgH = PaddingY * 2 + maxNodesInAnyLevel * NodeGap;

        return new NetworkLayoutResult
        {
            Nodes = nodeList,
            Edges = edgeList,
            SvgWidth = Math.Max(svgW, 400),
            SvgHeight = Math.Max(svgH, 200),
        };
    }
}
