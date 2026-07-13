using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SatisfactoryBalancer.Domain.Services;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Avalonia;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Generate();
        PlantGrid.Changed += UpdatePlantStats;
        UpdatePlantStats();
    }

    private void OnGerar(object? sender, RoutedEventArgs e) => Generate();

    private void OnAddConstrutor(object? sender, RoutedEventArgs e) =>
        PlantGrid.StartPlacement(Plant.MachineSpec.Construtor);

    private void OnAddDivisor(object? sender, RoutedEventArgs e) =>
        PlantGrid.StartPlacement(Plant.MachineSpec.Divisor);

    private void OnAddJuncao(object? sender, RoutedEventArgs e) =>
        PlantGrid.StartPlacement(Plant.MachineSpec.Juncao);

    private void OnEsteira(object? sender, RoutedEventArgs e) =>
        PlantGrid.StartBeltDrawing();

    private void OnLimparPlanta(object? sender, RoutedEventArgs e) =>
        PlantGrid.Clear();

    private void UpdatePlantStats() =>
        PlantStats.Text = $"{PlantGrid.MachineCount} máquina(s) • {PlantGrid.BeltCount} esteira(s)";

    private void Generate()
    {
        ErrorBorder.IsVisible = false;
        StatsText.Text = "";

        int n = (int)(InputSpinner.Value ?? 1);
        int m = (int)(OutputSpinner.Value ?? 1);

        try
        {
            var flows = ParseFlows(FlowsBox.Text, n, "entradas");
            var outFlows = ParseFlows(OutFlowsBox.Text, m, "saídas");
            var network = BalancerGenerator.Generate(n, m, flows, outFlows);
            GraphCanvas.SetNetwork(network);

            var totalIn = (flows ?? [FlowFraction.One * n])
                .Aggregate(FlowFraction.Zero, (acc, f) => acc + f);
            var perOutput = new FlowFraction(totalIn.Numerator, totalIn.Denominator * m);

            var outText = outFlows is null
                ? $"Fluxo/saída {perOutput} ({perOutput.ToDouble():F3})"
                : $"Saídas: {string.Join(", ", outFlows)}";

            StatsText.Text =
                $"IN {network.Inputs}  OUT {network.Outputs}  " +
                $"Split {network.SplitterCount}  Merge {network.MergerCount}  " +
                outText;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            ErrorText.Text = ex.Message;
            ErrorBorder.IsVisible = true;
            GraphCanvas.SetNetwork(null);
        }
    }

    /// <summary>
    /// Interpreta "60, 90" ou "7.5; 15" como lista de fluxos.
    /// Vazio/nulo retorna null (fluxos iguais). Decimais usam ponto.
    /// </summary>
    private static List<FlowFraction>? ParseFlows(string? text, int expected, string kind)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var parts = text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != expected)
            throw new FormatException(
                $"Foram informados {parts.Length} fluxos, mas a rede tem {expected} {kind}.");

        var flows = new List<FlowFraction>(parts.Length);
        foreach (var part in parts)
        {
            if (!decimal.TryParse(part, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || value <= 0)
                throw new FormatException($"Fluxo inválido: \"{part}\". Use números positivos (decimais com ponto).");

            // decimal → fração exata: escala por 10 até virar inteiro
            int denominator = 1;
            while (value != Math.Truncate(value) && denominator < 1_000_000)
            {
                value *= 10;
                denominator *= 10;
            }
            flows.Add(new FlowFraction((int)value, denominator));
        }

        return flows;
    }
}
