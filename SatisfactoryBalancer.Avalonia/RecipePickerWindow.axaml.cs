using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SatisfactoryBalancer.Avalonia.Localization;
using SatisfactoryBalancer.Avalonia.Services;
using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;

namespace SatisfactoryBalancer.Avalonia;

/// <summary>
/// Diálogo modal de busca de receita — nome, ingredientes ou produtos, entre as 272
/// receitas do dataset. Ícones são gerados (ItemIcon), não arte do jogo.
/// </summary>
public partial class RecipePickerWindow : Window
{
    private GameDataset _dataset = null!;

    public RecipePickerWindow()
    {
        InitializeComponent();

        SearchBox.TextChanged += (_, _) => Refresh();
        NomeCheck.IsCheckedChanged += (_, _) => Refresh();
        IngredientesCheck.IsCheckedChanged += (_, _) => Refresh();
        ProdutosCheck.IsCheckedChanged += (_, _) => Refresh();
        ResultsList.SelectionChanged += (_, _) => EscolherBtn.IsEnabled = ResultsList.SelectedItem is not null;
        ResultsList.DoubleTapped += (_, _) => Confirm();
    }

    /// <summary>
    /// presetQuery pré-preenche a busca. restrictToOutputs filtra só receitas que
    /// PRODUZEM o item (clicar numa entrada vazia no modo Manual — "o que fabrica
    /// isso"); restrictToInputs filtra só receitas que CONSOMEM o item (clicar numa
    /// saída — "o que dá pra fazer com isso").
    /// </summary>
    public static async Task<Recipe?> PickAsync(
        Window owner, GameDataset dataset,
        string? presetQuery = null, bool restrictToOutputs = false, bool restrictToInputs = false)
    {
        var window = new RecipePickerWindow { _dataset = dataset };

        if (restrictToOutputs)
        {
            window.NomeCheck.IsChecked = false;
            window.IngredientesCheck.IsChecked = false;
            window.ProdutosCheck.IsChecked = true;
        }
        else if (restrictToInputs)
        {
            window.NomeCheck.IsChecked = false;
            window.IngredientesCheck.IsChecked = true;
            window.ProdutosCheck.IsChecked = false;
        }
        if (presetQuery is not null)
            window.SearchBox.Text = presetQuery;

        window.Refresh();
        var result = await window.ShowDialog<Recipe?>(owner);
        return result;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        SearchBox.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) Close(null);
        else if (e.Key == Key.Enter) Confirm();
    }

    private void OnCancelar(object? sender, RoutedEventArgs e) => Close(null);

    private void OnEscolher(object? sender, RoutedEventArgs e) => Confirm();

    private void Confirm()
    {
        if (ResultsList.SelectedItem is ListBoxItem { Tag: Recipe recipe })
            Close(recipe);
    }

    private void Refresh()
    {
        var query = SearchBox.Text?.Trim() ?? "";
        bool byName = NomeCheck.IsChecked == true;
        bool byInputs = IngredientesCheck.IsChecked == true;
        bool byOutputs = ProdutosCheck.IsChecked == true;

        IEnumerable<Recipe> matches = _dataset.Recipes;
        if (!string.IsNullOrEmpty(query))
        {
            matches = matches.Where(r =>
                (byName && PtBrNames.Recipe(r, _dataset).Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (byInputs && r.Ingredients.Any(i =>
                    PtBrNames.Item(_dataset.ItemById(i.Item)).Contains(query, StringComparison.OrdinalIgnoreCase))) ||
                (byOutputs && r.Products.Any(p =>
                    PtBrNames.Item(_dataset.ItemById(p.Item)).Contains(query, StringComparison.OrdinalIgnoreCase))));
        }

        var ordered = matches.OrderBy(r => PtBrNames.Recipe(r, _dataset), StringComparer.OrdinalIgnoreCase).ToList();

        ResultsList.Items.Clear();
        foreach (var recipe in ordered)
            ResultsList.Items.Add(new ListBoxItem { Content = BuildRowVisual(recipe), Tag = recipe });

        EscolherBtn.IsEnabled = false;
        ResultCountText.Text = $"{ordered.Count} receita(s)";
    }

    private Control BuildRowVisual(Recipe recipe)
    {
        var mainItem = _dataset.ItemById(recipe.Products[0].Item);
        var building = _dataset.BuildingFor(recipe);

        var ingredientsText = string.Join(" + ", recipe.Ingredients.Select(i =>
            $"{i.QtyPerCycle:0.##} {PtBrNames.Item(_dataset.ItemById(i.Item))}"));
        var productsText = string.Join(" + ", recipe.Products.Select(p =>
            $"{p.QtyPerCycle:0.##} {PtBrNames.Item(_dataset.ItemById(p.Item))}"));

        IBrush titleBrush = recipe.IsAlternate
            ? new SolidColorBrush(Color.FromRgb(251, 191, 36)) // amber: receita alternativa
            : Brushes.White;

        var textStack = new StackPanel();
        textStack.Children.Add(new TextBlock
        {
            Text = $"{PtBrNames.Recipe(recipe, _dataset)} — {(building is null ? "?" : PtBrNames.Building(building))}",
            Foreground = titleBrush, FontSize = 13, FontWeight = FontWeight.SemiBold,
        });
        textStack.Children.Add(new TextBlock
        {
            Text = $"{ingredientsText}  →  {productsText}",
            Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), FontSize = 11,
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
        });

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new global::Avalonia.Thickness(2, 4),
        };
        row.Children.Add(ItemIcon.Build(mainItem, _dataset));
        row.Children.Add(textStack);
        return row;
    }
}
