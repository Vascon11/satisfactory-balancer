using System.Globalization;
using System.IO;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SatisfactoryBalancer.Avalonia.Controls;
using SatisfactoryBalancer.Avalonia.Localization;
using SatisfactoryBalancer.Avalonia.Plant;
using SatisfactoryBalancer.Avalonia.Services;
using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.Services;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Avalonia;

public partial class MainWindow : Window
{
    private static readonly string AutosavePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SatisfactoryBalancer", "planta-autosave.json");

    private readonly GameDataset _gameDataset = GameDatasetLoader.Load();
    private readonly Dictionary<ItemId, RecipeId> _recipeOverrides = [];
    private readonly Dictionary<string, ComboBox> _alternateCombos = [];
    private readonly List<(AutoCompleteBox Item, NumericUpDown Rate)> _targetRows = [];
    private List<string> _itemNamesPt = [];
    private ProductionPlan? _currentPlan;
    private NetworkLayoutResult? _currentDiagramLayout;

    public MainWindow()
    {
        InitializeComponent();
        Generate();
        BuildPartsPanel();
        PlantGrid.Changed += UpdatePlantStats;
        PlantGrid.Changed += AutosavePlant;
        LoadAutosave();
        UpdatePlantStats();

        _itemNamesPt = _gameDataset.Items
            .Select(PtBrNames.Item)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
        AddTargetRow();

        ManualCanvas.SetDataset(_gameDataset);
        ManualCanvas.Changed += RenderManualSummary;
        ManualCanvas.RequestAddRecipe += async worldPos =>
        {
            var recipe = await RecipePickerWindow.PickAsync(this, _gameDataset);
            if (recipe is not null)
                ManualCanvas.AddRecipeNode(recipe, worldPos);
        };
        ManualCanvas.RequestAddExtractor += async worldPos =>
        {
            var picked = await ExtractorPickerWindow.PickAsync(this, _gameDataset);
            if (picked is not null)
                ManualCanvas.AddExtractorNode(picked.Value.Item, picked.Value.RatePerMinute, worldPos);
        };
        ManualCanvas.RequestSearchForInput += async (node, item, worldPos) =>
        {
            var itemName = PtBrNames.Item(_gameDataset.ItemById(item));
            var recipe = await RecipePickerWindow.PickAsync(this, _gameDataset, presetQuery: itemName, restrictToOutputs: true);
            if (recipe is not null)
                ManualCanvas.AddRecipeNodeAndConnectToInput(
                    recipe, item, node, new global::Avalonia.Point(worldPos.X - 260, worldPos.Y - 40));
        };
        ManualCanvas.RequestSearchForOutput += async (node, item, worldPos) =>
        {
            var itemName = PtBrNames.Item(_gameDataset.ItemById(item));
            var recipe = await RecipePickerWindow.PickAsync(this, _gameDataset, presetQuery: itemName, restrictToInputs: true);
            if (recipe is not null)
                ManualCanvas.AddRecipeNodeAndConnectFromOutput(
                    recipe, item, node, new global::Avalonia.Point(worldPos.X + 60, worldPos.Y - 40));
        };
        RenderManualSummary();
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

    private const string RepositorioUrl = "https://github.com/Vascon11/satisfactory-balancer";

    private void OnGitHubLink(object? sender, RoutedEventArgs e)
        => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(RepositorioUrl));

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
    /// Interpreta "60, 90" ou "7.5, 15" como lista de fluxos.
    /// Com ';' como separador, a vírgula vira decimal: "489,06; 416,6".
    /// Vazio/nulo retorna null (fluxos iguais).
    /// </summary>
    private static List<FlowFraction>? ParseFlows(string? text, int expected, string kind)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var usesSemicolon = text.Contains(';');
        var parts = text.Split(usesSemicolon ? ';' : ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != expected)
        {
            var hint = !usesSemicolon && parts.Length > expected
                ? " Pra usar vírgula como decimal, separe os valores com ponto e vírgula (ex: 489,06; 60)."
                : "";
            throw new FormatException(
                $"Foram informados {parts.Length} fluxos, mas a rede tem {expected} {kind}.{hint}");
        }

        var flows = new List<FlowFraction>(parts.Length);
        foreach (var part in parts)
        {
            var normalized = usesSemicolon ? part.Replace(',', '.') : part;
            if (!decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) || value <= 0)
                throw new FormatException(
                    $"Fluxo inválido: \"{part}\". Use números positivos — decimais com ponto (489.06, 60) " +
                    "ou, separando com ';', com vírgula (489,06; 60).");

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

    // ── Aba Produção ─────────────────────────────────────────────────────────

    private static readonly SolidColorBrush MutedBrush = new(Color.FromRgb(148, 163, 184));

    private void OnCalcularProducao(object? sender, RoutedEventArgs e)
    {
        // Não limpa _recipeOverrides: preserva escolhas feitas no buscador de receita
        // (RecipePickerWindow) antes de calcular. Overrides de itens que não aparecem
        // na cadeia atual simplesmente não são consultados — não sobra lixo problemático.
        RunProductionSolve();
    }

    private void OnRecalcularProducao(object? sender, RoutedEventArgs e)
    {
        foreach (var (itemKey, combo) in _alternateCombos)
            if (combo.SelectedItem is RecipeOption option)
                _recipeOverrides[new ItemId(itemKey)] = option.Recipe.Id;

        RunProductionSolve();
    }

    private sealed record RecipeOption(Recipe Recipe, string Display)
    {
        public override string ToString() => Display;
    }

    private void OnAdicionarAlvo(object? sender, RoutedEventArgs e) => AddTargetRow();

    /// <summary>Uma linha de item-alvo + taxa no topo, com botão de remover.</summary>
    private void AddTargetRow()
    {
        var itemBox = new AutoCompleteBox
        {
            ItemsSource = _itemNamesPt,
            FilterMode = AutoCompleteFilterMode.Contains,
            MinimumPrefixLength = 0,
            MaxDropDownHeight = 320,
            PlaceholderText = "ex: Chapa de Ferro Reforçada",
            Width = 220, Height = 40, FontSize = 13,
            Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            Margin = new global::Avalonia.Thickness(0, 0, 8, 0),
        };
        var rateBox = new NumericUpDown
        {
            Value = 60, Minimum = 0.001m, Increment = 1,
            Width = 110, Height = 40, FontSize = 14,
            Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            Margin = new global::Avalonia.Thickness(0, 0, 8, 0),
        };
        var searchBtn = new Button
        {
            Content = "🔍", Width = 40, Height = 40, FontSize = 14,
            Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            CornerRadius = new global::Avalonia.CornerRadius(6),
            Margin = new global::Avalonia.Thickness(0, 0, 8, 0),
        };

        var removeBtn = new Button
        {
            Content = "×", Width = 32, Height = 40, FontSize = 16,
            Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            CornerRadius = new global::Avalonia.CornerRadius(6),
        };

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new global::Avalonia.Thickness(0, 0, 0, 6),
        };
        row.Children.Add(itemBox);
        row.Children.Add(searchBtn);
        row.Children.Add(rateBox);
        row.Children.Add(removeBtn);

        searchBtn.Click += async (_, _) =>
        {
            var recipe = await RecipePickerWindow.PickAsync(this, _gameDataset);
            if (recipe is null) return;

            var item = _gameDataset.ItemById(recipe.Products[0].Item);
            itemBox.Text = PtBrNames.Item(item);
            _recipeOverrides[item.Id] = recipe.Id;
        };

        removeBtn.Click += (_, _) =>
        {
            if (_targetRows.Count <= 1) return; // sempre pelo menos 1 linha
            _targetRows.RemoveAll(t => t.Item == itemBox);
            TargetsPanel.Children.Remove(row);
        };

        _targetRows.Add((itemBox, rateBox));
        TargetsPanel.Children.Add(row);
    }

    private void RunProductionSolve()
    {
        ProductionErrorBorder.IsVisible = false;

        var targets = new List<(ItemId Item, double Rate)>();
        foreach (var (itemBox, rateBox) in _targetRows)
        {
            var name = itemBox.Text;
            if (string.IsNullOrWhiteSpace(name)) continue;

            var item = _gameDataset.Items.FirstOrDefault(
                i => string.Equals(PtBrNames.Item(i), name, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                ProductionErrorText.Text = $"Item não encontrado na lista: \"{name}\".";
                ProductionErrorBorder.IsVisible = true;
                return;
            }
            targets.Add((item.Id, (double)(rateBox.Value ?? 60m)));
        }

        if (targets.Count == 0)
        {
            ProductionErrorText.Text = "Escolha pelo menos um item alvo.";
            ProductionErrorBorder.IsVisible = true;
            ProductionStepsPanel.Children.Clear();
            SidePanel.Children.Clear();
            ProductionGraphCanvas.SetLayout(null);
            ProductionStatsText.Text = "";
            return;
        }

        try
        {
            var plan = ProductionChainSolver.Solve(_gameDataset, targets, _recipeOverrides);
            var layout = ProductionLayoutService.Compute(plan, _gameDataset);
            _currentPlan = plan;
            _currentDiagramLayout = layout;

            RenderStepsPanel(plan);
            RenderSidePanel(plan);
            ProductionGraphCanvas.SetLayout(layout);

            ProductionStatsText.Text =
                $"{plan.Steps.Count} passo(s)  •  {plan.RawMaterials.Count} matéria(s)-prima  •  " +
                $"{plan.Byproducts.Count} subproduto(s)  •  ≈{plan.TotalPowerMw:0.#} MW";
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            _currentPlan = null;
            _currentDiagramLayout = null;
            ProductionErrorText.Text = ex.Message;
            ProductionErrorBorder.IsVisible = true;
            ProductionStatsText.Text = "";
        }
    }

    private void OnGerarPlanta(object? sender, RoutedEventArgs e)
    {
        ProductionErrorBorder.IsVisible = false;

        if (_currentPlan is null || _currentDiagramLayout is null)
        {
            ProductionErrorText.Text = "Calcule uma cadeia de produção antes de gerar a planta.";
            ProductionErrorBorder.IsVisible = true;
            return;
        }

        var mineralTierKey = MinerTierCombo.SelectedIndex switch
        {
            0 => "miner-mk1",
            1 => "miner-mk2",
            _ => "miner-mk3",
        };

        var result = PlantGenerator.Generate(_currentPlan, _gameDataset, _currentDiagramLayout, mineralTierKey);

        var dto = new PlantFileDto(1, result.Machines.ToList(), []);
        PlantGrid.LoadJson(JsonSerializer.Serialize(dto));
        MainTabs.SelectedIndex = 1; // aba Planta

        var warning = result.SemExtrator.Count > 0
            ? $"  ⚠ sem extrator automático: {string.Join(", ", result.SemExtrator)}"
            : "";
        PlantStats.Text =
            $"{PlantGrid.MachineCount} máquina(s) • {PlantGrid.BeltCount} esteira(s)  •  " +
            $"planta gerada ≈ {result.WidthMeters:0}×{result.HeightMeters:0} m{warning}";
    }

    /// <summary>
    /// Painel esquerdo: um card editável por passo, com overclock % e slots de
    /// Somersloop. Mudar os valores só recalcula a estimativa daquele card
    /// (contagem de máquinas e potência, ver fórmula no README) — não re-roda o
    /// solver, então não repropaga a economia de matéria-prima pra frente.
    /// </summary>
    private void RenderStepsPanel(ProductionPlan plan)
    {
        ProductionStepsPanel.Children.Clear();

        if (plan.Steps.Count == 0)
        {
            ProductionStepsPanel.Children.Add(new TextBlock
            {
                Text = "Sem passos — todo alvo já é matéria-prima.",
                Foreground = MutedBrush, FontSize = 12,
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            });
            return;
        }

        foreach (var step in plan.Steps.OrderByDescending(s => s.RatePerMinute))
        {
            var recipeName = PtBrNames.Recipe(step.Recipe, _gameDataset);
            var buildingName = step.Building is null ? "?" : PtBrNames.Building(step.Building);

            var summary = new TextBlock
            {
                Text = $"{recipeName}\n{buildingName} ×{step.MachineCount:0.##} · {step.RatePerMinute:0.##}/min",
                Foreground = Brushes.White, FontSize = 12,
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
                Margin = new global::Avalonia.Thickness(0, 0, 0, 6),
            };

            var overclock = new NumericUpDown
            {
                Value = 100, Minimum = 1, Maximum = 250, Increment = 10,
                Width = 88, Height = 30, FontSize = 11,
                Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            };

            var slots = step.Building?.SomersloopSlots ?? 0;
            var somersloop = new NumericUpDown
            {
                Value = 0, Minimum = 0, Maximum = slots, Increment = 1,
                Width = 68, Height = 30, FontSize = 11,
                Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
            };

            var estimateText = new TextBlock
            {
                FontSize = 11, Foreground = MutedBrush,
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
                Margin = new global::Avalonia.Thickness(0, 6, 0, 0),
            };

            void UpdateEstimate()
            {
                var clock = (double)(overclock.Value ?? 100m) / 100.0;
                var slop = (double)(somersloop.Value ?? 0m);
                var multiplier = clock * (1 + slop);

                if (Math.Abs(multiplier - 1) < 1e-9)
                {
                    estimateText.Text = "";
                    return;
                }

                var effectiveMachines = step.MachineCount / multiplier;
                var effectivePower = step.MachineCount * (step.Building?.EstimatedPowerMw ?? 0) * multiplier;
                estimateText.Text = $"≈ {effectiveMachines:0.##} máquinas · ≈{effectivePower:0.##} MW " +
                                     "(estimativa, não repropaga matéria-prima)";
            }

            overclock.ValueChanged += (_, _) => UpdateEstimate();
            somersloop.ValueChanged += (_, _) => UpdateEstimate();

            var controlsRow = new StackPanel { Orientation = Orientation.Horizontal };
            controlsRow.Children.Add(new TextBlock
            {
                Text = "OC%", Foreground = MutedBrush, FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center, Margin = new global::Avalonia.Thickness(0, 0, 4, 0),
            });
            controlsRow.Children.Add(overclock);

            if (slots > 0)
            {
                controlsRow.Children.Add(new TextBlock
                {
                    Text = "Slop", Foreground = MutedBrush, FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new global::Avalonia.Thickness(8, 0, 4, 0),
                });
                controlsRow.Children.Add(somersloop);
            }

            var content = new StackPanel();
            content.Children.Add(summary);
            content.Children.Add(controlsRow);
            content.Children.Add(estimateText);

            var row = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                CornerRadius = new global::Avalonia.CornerRadius(8),
                Padding = new global::Avalonia.Thickness(10, 8),
                Margin = new global::Avalonia.Thickness(0, 0, 0, 6),
                Child = content,
            };
            ProductionStepsPanel.Children.Add(row);
        }
    }

    /// <summary>Painel direito: receitas alternativas + subprodutos + matéria-prima.</summary>
    private void RenderSidePanel(ProductionPlan plan)
    {
        SidePanel.Children.Clear();
        _alternateCombos.Clear();

        SidePanel.Children.Add(new TextBlock
        {
            Text = "RECEITAS ALTERNATIVAS", FontSize = 10, FontWeight = FontWeight.Bold,
            Foreground = MutedBrush, Margin = new global::Avalonia.Thickness(2, 0, 0, 8),
        });

        var itemsInPlan = plan.Steps.Select(s => s.Recipe.Products[0].Item).Distinct();
        bool any = false;

        foreach (var itemId in itemsInPlan)
        {
            var candidates = _gameDataset.RecipesProducing(itemId);
            if (candidates.Count < 2) continue;
            any = true;

            var chosenRecipe = plan.Steps.First(s => s.Recipe.Products.Any(p => p.Item == itemId)).Recipe;
            var options = candidates
                .Select(r => new RecipeOption(r, PtBrNames.Recipe(r, _gameDataset)))
                .ToList();

            SidePanel.Children.Add(new TextBlock
            {
                Text = PtBrNames.Item(_gameDataset.ItemById(itemId)), FontSize = 12,
                FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
                Margin = new global::Avalonia.Thickness(2, 8, 0, 2),
            });

            var combo = new ComboBox
            {
                ItemsSource = options,
                SelectedItem = options.First(o => o.Recipe == chosenRecipe),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new global::Avalonia.Thickness(0, 0, 0, 4),
            };
            _alternateCombos[itemId.Value] = combo;
            SidePanel.Children.Add(combo);
        }

        if (!any)
            SidePanel.Children.Add(new TextBlock
            {
                Text = "Nenhuma receita alternativa nessa cadeia.", FontSize = 11,
                Foreground = MutedBrush, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
                Margin = new global::Avalonia.Thickness(0, 0, 0, 8),
            });

        if (plan.Byproducts.Count > 0)
        {
            SidePanel.Children.Add(new TextBlock
            {
                Text = "SUBPRODUTOS (não abatem demanda)", FontSize = 10, FontWeight = FontWeight.Bold,
                Foreground = MutedBrush, Margin = new global::Avalonia.Thickness(2, 12, 0, 6),
            });

            foreach (var (itemId, rate) in plan.Byproducts.OrderByDescending(kv => kv.Value))
                SidePanel.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(46, 32, 10)),
                    CornerRadius = new global::Avalonia.CornerRadius(8),
                    Padding = new global::Avalonia.Thickness(10, 6),
                    Margin = new global::Avalonia.Thickness(0, 0, 0, 4),
                    Child = new TextBlock
                    {
                        Text = $"{PtBrNames.Item(_gameDataset.ItemById(itemId))}  •  {rate:0.##}/min",
                        Foreground = new SolidColorBrush(Color.FromRgb(253, 186, 116)), FontSize = 12,
                    },
                });
        }

        if (plan.RawMaterials.Count > 0)
        {
            SidePanel.Children.Add(new TextBlock
            {
                Text = "MATÉRIA-PRIMA", FontSize = 10, FontWeight = FontWeight.Bold,
                Foreground = MutedBrush, Margin = new global::Avalonia.Thickness(2, 12, 0, 6),
            });

            foreach (var (itemId, rate) in plan.RawMaterials.OrderByDescending(kv => kv.Value))
                SidePanel.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(20, 30, 45)),
                    CornerRadius = new global::Avalonia.CornerRadius(8),
                    Padding = new global::Avalonia.Thickness(10, 6),
                    Margin = new global::Avalonia.Thickness(0, 0, 0, 4),
                    Child = new TextBlock
                    {
                        Text = $"{PtBrNames.Item(_gameDataset.ItemById(itemId))}  •  {rate:0.##}/min",
                        Foreground = new SolidColorBrush(Color.FromRgb(134, 239, 172)), FontSize = 12,
                    },
                });
        }
    }

    // ── Modo Manual ──────────────────────────────────────────────────────────

    private void OnModoChanged(object? sender, RoutedEventArgs e)
    {
        if (AutomaticoContent is null || ManualContent is null) return; // ainda em InitializeComponent
        bool manual = ModoManualRadio.IsChecked == true;
        AutomaticoContent.IsVisible = !manual;
        ManualContent.IsVisible = manual;
    }

    private void OnLimparManual(object? sender, RoutedEventArgs e) => ManualCanvas.Clear();

    private void RenderManualSummary()
    {
        ManualSummaryPanel.Children.Clear();

        var nodes = ManualCanvas.Nodes;
        var results = ManualCanvas.Results;

        if (nodes.Count == 0)
        {
            ManualSummaryPanel.Children.Add(new TextBlock
            {
                Text = "Nenhuma máquina ainda — clique com o botão direito no canvas.",
                Foreground = MutedBrush, FontSize = 12,
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            });
            return;
        }

        double totalPower = 0;
        var countByBuilding = new Dictionary<string, int>();
        int cycleWarnings = 0;

        foreach (var node in nodes)
        {
            var result = results.GetValueOrDefault(node.Id);
            if (result?.HasCycle == true) cycleWarnings++;

            if (node.IsExtractor)
            {
                countByBuilding["Extratores"] = countByBuilding.GetValueOrDefault("Extratores") + 1;
                continue;
            }

            var building = _gameDataset.BuildingFor(node.Recipe!);
            var buildingName = building is null ? "?" : PtBrNames.Building(building);
            countByBuilding[buildingName] = countByBuilding.GetValueOrDefault(buildingName) + 1;
            totalPower += building?.EstimatedPowerMw ?? 0;
        }

        var warningText = cycleWarnings > 0 ? $"  •  ⚠ {cycleWarnings} ciclo(s)" : "";
        ManualSummaryPanel.Children.Add(new TextBlock
        {
            Text = $"{nodes.Count} máquina(s)  •  ≈{totalPower:0.#} MW{warningText}",
            Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeight.SemiBold,
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            Margin = new global::Avalonia.Thickness(0, 0, 0, 10),
        });

        foreach (var (name, count) in countByBuilding.OrderByDescending(kv => kv.Value))
            ManualSummaryPanel.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                CornerRadius = new global::Avalonia.CornerRadius(8),
                Padding = new global::Avalonia.Thickness(10, 6),
                Margin = new global::Avalonia.Thickness(0, 0, 0, 4),
                Child = new TextBlock { Text = $"{name}  ×{count}", Foreground = Brushes.White, FontSize = 12 },
            });
    }
}
