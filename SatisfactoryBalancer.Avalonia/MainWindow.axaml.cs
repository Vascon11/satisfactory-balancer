using System.Globalization;
using System.IO;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SatisfactoryBalancer.Avalonia.Plant;
using SatisfactoryBalancer.Domain.Services;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Avalonia;

public partial class MainWindow : Window
{
    private static readonly string AutosavePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SatisfactoryBalancer", "planta-autosave.json");

    public MainWindow()
    {
        InitializeComponent();
        Generate();
        BuildPartsPanel();
        PlantGrid.Changed += UpdatePlantStats;
        PlantGrid.Changed += AutosavePlant;
        LoadAutosave();
        UpdatePlantStats();
    }

    // ── Salvamento da planta ─────────────────────────────────────────────────

    private void LoadAutosave()
    {
        try
        {
            if (File.Exists(AutosavePath))
                PlantGrid.LoadJson(File.ReadAllText(AutosavePath), pushUndo: false);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or IOException)
        {
            // Autosave corrompido/ilegível: começa com a planta vazia
        }
    }

    /// <summary>Grava a planta a cada mudança (colocar, mover, apagar...).</summary>
    private void AutosavePlant()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AutosavePath)!);
            File.WriteAllText(AutosavePath, PlantGrid.SaveJson());
        }
        catch (IOException)
        {
            // Falha de disco não pode derrubar o app no meio do desenho
        }
    }

    private static FilePickerFileType PlantFileType => new("Planta (JSON)")
    {
        Patterns = ["*.json"],
    };

    private async void OnExportarPlanta(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar planta",
            SuggestedFileName = "planta.json",
            DefaultExtension = "json",
            FileTypeChoices = [PlantFileType],
        });
        if (file is null) return;

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(PlantGrid.SaveJson());
    }

    private async void OnImportarPlanta(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importar planta",
            AllowMultiple = false,
            FileTypeFilter = [PlantFileType],
        });
        if (files.Count == 0) return;

        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            PlantGrid.LoadJson(await reader.ReadToEndAsync()); // Ctrl+Z desfaz
        }
        catch (Exception ex) when (ex is FormatException or JsonException or IOException)
        {
            PlantStats.Text = $"❌ Importação falhou: {ex.Message}";
        }
    }

    private void OnGerar(object? sender, RoutedEventArgs e) => Generate();

    /// <summary>
    /// Monta a barra lateral de peças a partir do catálogo: um cabeçalho
    /// por grupo e um botão por máquina (nome + medidas + portas).
    /// </summary>
    private void BuildPartsPanel()
    {
        var headerBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        var subBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        var btnBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85));

        bool first = true;
        foreach (var (grupo, maquinas) in MachineSpec.Catalogo)
        {
            PartsPanel.Children.Add(new TextBlock
            {
                Text = grupo.ToUpperInvariant(),
                FontSize = 10,
                FontWeight = FontWeight.Bold,
                Foreground = headerBrush,
                Margin = new global::Avalonia.Thickness(4, first ? 2 : 12, 0, 4),
            });
            first = false;

            foreach (var spec in maquinas)
            {
                int ins = spec.Ports.Count(p => p.Kind == PortKind.Input);
                int outs = spec.Ports.Count(p => p.Kind == PortKind.Output);

                var content = new StackPanel();
                content.Children.Add(new TextBlock
                {
                    Text = spec.Name,
                    FontSize = 13,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.White,
                });
                content.Children.Add(new TextBlock
                {
                    Text = $"{spec.Width} × {spec.Height} m  •  {ins} → {outs}",
                    FontSize = 11,
                    Foreground = subBrush,
                });

                var btn = new Button
                {
                    Content = content,
                    Background = btnBrush,
                    CornerRadius = new global::Avalonia.CornerRadius(8),
                    Padding = new global::Avalonia.Thickness(10, 6),
                    Margin = new global::Avalonia.Thickness(0, 0, 0, 4),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                };
                btn.Click += (_, _) => PlantGrid.StartPlacement(spec);
                PartsPanel.Children.Add(btn);
            }
        }
    }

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
            var network = ModeCombo.SelectedIndex == 1
                ? BalancerGenerator.GenerateManifold(n, m, flows, outFlows)
                : BalancerGenerator.Generate(n, m, flows, outFlows);

            // Capacidades por tier (itens/min, wiki): Mk.1..Mk.6
            double[] beltCaps = [60, 120, 270, 480, 780, 1200];
            var beltCap = beltCaps[Math.Clamp(BeltCombo.SelectedIndex, 0, beltCaps.Length - 1)];
            GraphCanvas.SetNetwork(network, beltCap);

            var totalIn = (flows ?? [FlowFraction.One * n])
                .Aggregate(FlowFraction.Zero, (acc, f) => acc + f);
            var perOutput = new FlowFraction(totalIn.Numerator, totalIn.Denominator * m);

            var outText = outFlows is null
                ? $"Fluxo/saída {perOutput} ({perOutput.ToDouble():F3})"
                : $"Saídas: {string.Join(", ", outFlows)}";

            var smartText = network.ManifoldTapCount > 0
                ? $"Taps {network.ManifoldTapCount}  " : "";

            // Confere cada trecho contra a capacidade da esteira escolhida
            var maxEdge = network.Edges.Max(e => e.Flow.ToDouble());
            var overloads = network.Edges.Count(e => e.Flow.ToDouble() > beltCap + 1e-9);
            var beltWarning = overloads > 0
                ? $"  ⚠ {overloads} trecho(s) acima da esteira escolhida ({beltCap:0}/min) — pior: {maxEdge:0.##}/min (em vermelho)"
                : $"  pico por trecho: {maxEdge:0.##}/min ✓ cabe na esteira ({beltCap:0}/min)";

            StatsText.Text =
                $"IN {network.Inputs}  OUT {network.Outputs}  " +
                $"Split {network.SplitterCount}  Merge {network.MergerCount}  " +
                smartText + outText + beltWarning;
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
