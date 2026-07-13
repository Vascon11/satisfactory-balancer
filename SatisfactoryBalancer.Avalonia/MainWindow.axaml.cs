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
    }

    private void OnGerar(object? sender, RoutedEventArgs e) => Generate();

    private void Generate()
    {
        ErrorBorder.IsVisible = false;
        StatsText.Text = "";

        int n = (int)(InputSpinner.Value ?? 1);
        int m = (int)(OutputSpinner.Value ?? 1);

        try
        {
            var flows = ParseFlows(FlowsBox.Text, n);
            var network = BalancerGenerator.Generate(n, m, flows);
            GraphCanvas.SetNetwork(network);

            var totalIn = (flows ?? [FlowFraction.One * n])
                .Aggregate(FlowFraction.Zero, (acc, f) => acc + f);
            var perOutput = new FlowFraction(totalIn.Numerator, totalIn.Denominator * m);

            StatsText.Text =
                $"IN {network.Inputs}  OUT {network.Outputs}  " +
                $"Split {network.SplitterCount}  Merge {network.MergerCount}  " +
                $"Fluxo/saída {perOutput} ({perOutput.ToDouble():F3})";
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            ErrorText.Text = ex.Message;
            ErrorBorder.IsVisible = true;
            GraphCanvas.SetNetwork(null);
        }
    }

    /// <summary>
    /// Interpreta "60, 90" ou "7.5; 15" como fluxos por entrada.
    /// Vazio/nulo retorna null (fluxos iguais). Decimais usam ponto.
    /// </summary>
    private static List<FlowFraction>? ParseFlows(string? text, int inputs)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var parts = text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != inputs)
            throw new FormatException(
                $"Foram informados {parts.Length} fluxos, mas a rede tem {inputs} entradas.");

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
