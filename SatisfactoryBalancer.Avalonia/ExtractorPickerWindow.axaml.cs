using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SatisfactoryBalancer.Avalonia.Localization;
using SatisfactoryBalancer.Avalonia.Services;
using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;
using SatisfactoryBalancer.Domain.ValueObjects;

namespace SatisfactoryBalancer.Avalonia;

/// <summary>
/// Diálogo modal pra escolher um extrator: item cru + tier (Mk.1/2/3 pra mineral, única
/// opção fixa pra óleo/água) + pureza (Impuro/Normal/Puro). Ícones gerados (ItemIcon).
/// </summary>
public partial class ExtractorPickerWindow : Window
{
    private GameDataset _dataset = null!;
    private Item? _selectedItem;
    private string _category = "";

    public ExtractorPickerWindow()
    {
        InitializeComponent();

        SearchBox.TextChanged += (_, _) => Refresh();
        ResultsList.SelectionChanged += (_, _) => OnItemSelected();
        TierCombo.SelectionChanged += (_, _) => UpdateRatePreview();
        PurityCombo.SelectionChanged += (_, _) => UpdateRatePreview();
    }

    public static async Task<(ItemId Item, double RatePerMinute)?> PickAsync(Window owner, GameDataset dataset)
    {
        var window = new ExtractorPickerWindow { _dataset = dataset };
        window.Refresh();
        return await window.ShowDialog<(ItemId, double)?>(owner);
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
    }

    private void OnCancelar(object? sender, RoutedEventArgs e) => Close(null);

    private void OnEscolher(object? sender, RoutedEventArgs e) => Confirm();

    private void Confirm()
    {
        if (_selectedItem is null) return;
        Close((_selectedItem.Id, ComputeRate()));
    }

    private void Refresh()
    {
        var query = SearchBox.Text?.Trim() ?? "";
        var items = _dataset.ResourceCategory.Keys
            .Select(_dataset.ItemById)
            .Where(i => string.IsNullOrEmpty(query) || PtBrNames.Item(i).Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => PtBrNames.Item(i), StringComparer.OrdinalIgnoreCase)
            .ToList();

        ResultsList.Items.Clear();
        foreach (var item in items)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Margin = new global::Avalonia.Thickness(2, 4),
            };
            row.Children.Add(ItemIcon.Build(item, _dataset));
            row.Children.Add(new TextBlock
            {
                Text = PtBrNames.Item(item), Foreground = Brushes.White, FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
            });
            ResultsList.Items.Add(new ListBoxItem { Content = row, Tag = item });
        }
    }

    private void OnItemSelected()
    {
        if (ResultsList.SelectedItem is not ListBoxItem { Tag: Item item })
        {
            _selectedItem = null;
            EscolherBtn.IsEnabled = false;
            RateText.Text = "";
            return;
        }

        _selectedItem = item;
        _category = _dataset.ResourceCategory[item.Id];

        TierCombo.Items.Clear();
        if (_category == "mineral")
        {
            TierCombo.Items.Add(new ComboBoxItem { Content = "Mk.1" });
            TierCombo.Items.Add(new ComboBoxItem { Content = "Mk.2" });
            TierCombo.Items.Add(new ComboBoxItem { Content = "Mk.3" });
            TierCombo.SelectedIndex = 2;
            TierCombo.IsEnabled = true;
        }
        else
        {
            TierCombo.Items.Add(new ComboBoxItem
            {
                Content = _category == "oil" ? "Extrator de Óleo" : "Bomba d'Água",
            });
            TierCombo.SelectedIndex = 0;
            TierCombo.IsEnabled = false;
        }

        PurityCombo.IsEnabled = _category != "water";
        if (_category == "water") PurityCombo.SelectedIndex = 1; // sem pureza no jogo, fica em Normal

        EscolherBtn.IsEnabled = true;
        UpdateRatePreview();
    }

    private string MinerKey() => _category switch
    {
        "mineral" => TierCombo.SelectedIndex switch { 0 => "miner-mk1", 1 => "miner-mk2", _ => "miner-mk3" },
        "oil" => "oil-pump",
        _ => "water-extractor",
    };

    private double ComputeRate()
    {
        var baseRate = _dataset.Miners[MinerKey()].BaseRate;
        var purityMultiplier = _category == "water"
            ? 1.0
            : PurityCombo.SelectedIndex switch { 0 => 0.5, 2 => 2.0, _ => 1.0 };
        return baseRate * purityMultiplier;
    }

    private void UpdateRatePreview()
    {
        RateText.Text = _selectedItem is null ? "" : $"Taxa: {ComputeRate():0.##}/min";
    }
}
