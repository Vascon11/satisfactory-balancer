using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Avalonia.Manual;

/// <summary>
/// Um nó do modo Manual: 1 máquina física. Recipe null = nó extrator (sem entrada,
/// saída fixa = taxa do tier × pureza). Estado de UI mutável, não entra no Domain
/// (mesmo espírito de PlacedMachine/Belt em Plant/MachineSpec.cs).
/// </summary>
internal sealed class ManualNode
{
    public required string Id { get; init; }
    public Recipe? Recipe { get; init; }
    public ItemId? ExtractorItem { get; init; }
    public double ExtractorRatePerMinute { get; init; }
    public double X { get; set; }
    public double Y { get; set; }

    public bool IsExtractor => Recipe is null;
}

/// <summary>Liga a saída FromNodeId(Item) na entrada ToNodeId(Item).</summary>
internal sealed record ManualConnection(string FromNodeId, string ToNodeId, ItemId Item);

/// <summary>
/// Resultado calculado de um nó: utilização por entrada (1.0 = 100%, pode passar disso
/// se a oferta for maior do que a máquina consome) e taxa real por saída (travada no
/// gargalo — nunca mais do que 1 máquina produz, mesmo com entrada sobrando).
/// </summary>
internal sealed record ManualNodeResult(
    IReadOnlyDictionary<ItemId, double> InputUtilization,
    IReadOnlyDictionary<ItemId, double> OutputRatePerMinute,
    bool HasCycle);

internal sealed class ManualProductionGraph
{
    public List<ManualNode> Nodes { get; } = [];
    public List<ManualConnection> Connections { get; } = [];

    public void AddNode(ManualNode node) => Nodes.Add(node);

    public void RemoveNode(string nodeId)
    {
        Nodes.RemoveAll(n => n.Id == nodeId);
        Connections.RemoveAll(c => c.FromNodeId == nodeId || c.ToNodeId == nodeId);
    }

    /// <summary>No máximo 1 ligação por porta de entrada — uma nova substitui a antiga.</summary>
    public void Connect(string fromNodeId, string toNodeId, ItemId item)
    {
        Connections.RemoveAll(c => c.ToNodeId == toNodeId && c.Item == item);
        Connections.Add(new ManualConnection(fromNodeId, toNodeId, item));
    }

    public void Disconnect(ManualConnection connection) => Connections.Remove(connection);

    public Dictionary<string, ManualNodeResult> Compute(GameDataset dataset)
    {
        var cache = new Dictionary<string, ManualNodeResult>();
        var visiting = new HashSet<string>();
        foreach (var node in Nodes)
            ComputeNode(node.Id, cache, visiting);
        return cache;
    }

    private static readonly ManualNodeResult EmptyResult = new(
        new Dictionary<ItemId, double>(), new Dictionary<ItemId, double>(), false);

    private ManualNodeResult ComputeNode(
        string nodeId, Dictionary<string, ManualNodeResult> cache, HashSet<string> visiting)
    {
        if (cache.TryGetValue(nodeId, out var cached))
            return cached;

        var node = Nodes.FirstOrDefault(n => n.Id == nodeId);
        if (node is null)
            return EmptyResult;

        if (!visiting.Add(nodeId))
            return EmptyResult with { HasCycle = true }; // ciclo: não recursa infinito, devolve zerado

        ManualNodeResult result;
        if (node.IsExtractor)
        {
            var outputs = new Dictionary<ItemId, double> { [node.ExtractorItem!] = node.ExtractorRatePerMinute };
            result = new ManualNodeResult(new Dictionary<ItemId, double>(), outputs, false);
        }
        else
        {
            var recipe = node.Recipe!;
            var utilization = new Dictionary<ItemId, double>();
            bool anyCycle = false;

            foreach (var (ingredientItem, qty) in recipe.Ingredients)
            {
                var idealRate = recipe.RatePerMinute(qty);
                var incoming = Connections.FirstOrDefault(c => c.ToNodeId == nodeId && c.Item == ingredientItem);
                double suppliedRate = 0;

                if (incoming is not null)
                {
                    var upstream = ComputeNode(incoming.FromNodeId, cache, visiting);
                    anyCycle |= upstream.HasCycle;
                    suppliedRate = upstream.OutputRatePerMinute.GetValueOrDefault(ingredientItem);
                }

                utilization[ingredientItem] = idealRate > 0 ? suppliedRate / idealRate : 0;
            }

            var machineFactor = utilization.Count == 0 ? 1.0 : Math.Min(1.0, utilization.Values.Min());
            var outputs = recipe.Products.ToDictionary(
                p => p.Item,
                p => recipe.RatePerMinute(p.QtyPerCycle) * machineFactor);

            result = new ManualNodeResult(utilization, outputs, anyCycle);
        }

        visiting.Remove(nodeId);
        cache[nodeId] = result;
        return result;
    }
}
