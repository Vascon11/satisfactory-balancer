using SatisfactoryBalancer.Avalonia.Controls;
using SatisfactoryBalancer.Avalonia.Localization;
using SatisfactoryBalancer.Avalonia.Plant;
using SatisfactoryBalancer.Domain.Aggregates;

namespace SatisfactoryBalancer.Avalonia.Services;

/// <summary>
/// Gera um bloco de máquinas (sem esteira roteada) pra planta a partir de um
/// ProductionPlan já resolvido — as 12 receitas de prédio do dataset batem 1:1 com o
/// catálogo de MachineSpec, e cada matéria-prima crua vira extrator (Mineradora,
/// Bomba d'Água ou Extrator de Petróleo) pela categoria em GameDataset.ResourceCategory.
/// </summary>
internal static class PlantGenerator
{
    internal sealed record PlantGenerationResult(
        IReadOnlyList<PlantMachineDto> Machines,
        double WidthMeters,
        double HeightMeters,
        IReadOnlyList<string> SemExtrator);

    private const double GapWithinGroup = 2;
    private const double GapBetweenGroups = 10;

    private static readonly Dictionary<string, MachineSpec> BuildingToSpec = new()
    {
        ["constructor"] = MachineSpec.Construtor,
        ["assembler"] = MachineSpec.Montadora,
        ["manufacturer"] = MachineSpec.Fabricante,
        ["smelter"] = MachineSpec.Fornalha,
        ["foundry"] = MachineSpec.Fundicao,
        ["oil-refinery"] = MachineSpec.Refinaria,
        ["packager"] = MachineSpec.Envasadora,
        ["blender"] = MachineSpec.Misturador,
        ["accelerator"] = MachineSpec.AceleradorParticulas,
        ["converter"] = MachineSpec.Conversor,
        ["quantum-encoder"] = MachineSpec.CodificadorQuantico,
        ["nuclear-power-plant"] = MachineSpec.UsinaNuclear,
    };

    /// <summary>
    /// mineralTierKey escolhe o tier da Mineradora (ex: "miner-mk3"); óleo e água só
    /// têm uma opção no dataset ("oil-pump"/"water-extractor").
    /// </summary>
    public static PlantGenerationResult Generate(
        ProductionPlan plan, GameDataset dataset, NetworkLayoutResult diagramLayout, string mineralTierKey)
    {
        var xByNodeId = diagramLayout.Nodes.ToDictionary(n => n.Id, n => n.X);
        var groups = new List<(double SortX, MachineSpec Spec, int Count)>();
        var semExtrator = new List<string>();

        foreach (var step in plan.Steps)
        {
            if (step.Building is null || !BuildingToSpec.TryGetValue(step.Building.Id.Value, out var spec))
                continue; // prédio sem mapeamento — não deve acontecer com o dataset atual (defensivo)

            var x = xByNodeId.GetValueOrDefault($"STEP_{step.Recipe.Id.Value}", 0);
            groups.Add((x, spec, (int)Math.Ceiling(step.MachineCount)));
        }

        foreach (var (itemId, rate) in plan.RawMaterials)
        {
            if (!dataset.ResourceCategory.TryGetValue(itemId, out var category))
            {
                semExtrator.Add(PtBrNames.Item(dataset.ItemById(itemId)));
                continue;
            }

            var minerKey = category switch
            {
                "mineral" => mineralTierKey,
                "oil" => "oil-pump",
                "water" => "water-extractor",
                _ => throw new InvalidOperationException($"Categoria de recurso desconhecida: \"{category}\"."),
            };
            var extractorSpec = category switch
            {
                "mineral" => MachineSpec.Mineradora,
                "oil" => MachineSpec.ExtratorPetroleo,
                "water" => MachineSpec.BombaDagua,
                _ => throw new InvalidOperationException($"Categoria de recurso desconhecida: \"{category}\"."),
            };

            var baseRate = dataset.Miners[minerKey].BaseRate;
            var count = (int)Math.Ceiling(rate / baseRate);
            var x = xByNodeId.GetValueOrDefault($"RAW_{itemId.Value}", 0);
            groups.Add((x, extractorSpec, count));
        }

        groups.Sort((a, b) => a.SortX.CompareTo(b.SortX));

        var machines = new List<PlantMachineDto>();
        double cursorX = 0;
        double maxHeight = 0;

        foreach (var (_, spec, count) in groups)
        {
            if (count <= 0) continue;

            int columns = (int)Math.Ceiling(Math.Sqrt(count));
            int rows = (int)Math.Ceiling((double)count / columns);
            double groupWidth = columns * spec.Width + (columns - 1) * GapWithinGroup;
            double groupHeight = rows * spec.Height + (rows - 1) * GapWithinGroup;
            maxHeight = Math.Max(maxHeight, groupHeight);

            for (int i = 0; i < count; i++)
            {
                int col = i % columns;
                int row = i / columns;
                machines.Add(new PlantMachineDto(
                    spec.Name,
                    (int)Math.Round(cursorX + col * (spec.Width + GapWithinGroup)),
                    (int)Math.Round(row * (spec.Height + GapWithinGroup)),
                    0));
            }

            cursorX += groupWidth + GapBetweenGroups;
        }

        double totalWidth = machines.Count > 0 ? cursorX - GapBetweenGroups : 0;
        return new PlantGenerationResult(machines, totalWidth, maxHeight, semExtrator);
    }
}
