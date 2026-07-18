using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SatisfactoryBalancer.Avalonia.Localization;
using SatisfactoryBalancer.Domain.Aggregates;
using SatisfactoryBalancer.Domain.Entities;

namespace SatisfactoryBalancer.Avalonia.Services;

/// <summary>
/// Ícone geométrico gerado por categoria — nunca arte do jogo (direitos autorais da
/// Coffee Stain Studios, não redistribuída aqui). Forma indica matéria-prima
/// mineral/fluida/fabricado, cor varia por tier, com a inicial do nome PT-BR no meio.
/// </summary>
internal static class ItemIcon
{
    private const double Size = 22;

    private static readonly IBrush MineralBrush = new SolidColorBrush(Color.FromRgb(120, 113, 108));
    private static readonly IBrush FluidBrush = new SolidColorBrush(Color.FromRgb(14, 165, 233));

    private static readonly IBrush[] TierPalette =
    [
        new SolidColorBrush(Color.FromRgb(59, 130, 246)),  // azul
        new SolidColorBrush(Color.FromRgb(168, 85, 247)),  // roxo
        new SolidColorBrush(Color.FromRgb(236, 72, 153)),  // rosa
        new SolidColorBrush(Color.FromRgb(249, 115, 22)),  // laranja
        new SolidColorBrush(Color.FromRgb(234, 179, 8)),   // amarelo
        new SolidColorBrush(Color.FromRgb(34, 197, 94)),   // verde
        new SolidColorBrush(Color.FromRgb(20, 184, 166)),  // teal
        new SolidColorBrush(Color.FromRgb(99, 102, 241)),  // índigo
    ];

    public static Control Build(Item item, GameDataset dataset)
    {
        var isRaw = dataset.IsRawResource(item.Id);
        var (brush, cornerRadius) = (isRaw, item.IsFluid) switch
        {
            (true, true) => (FluidBrush, Size / 2),
            (true, false) => (MineralBrush, 3.0),
            _ => (TierPalette[((item.Tier % TierPalette.Length) + TierPalette.Length) % TierPalette.Length], 8.0),
        };

        var name = PtBrNames.Item(item);
        var letter = name.Length > 0 ? name[..1].ToUpperInvariant() : "?";

        return new Border
        {
            Width = Size,
            Height = Size,
            Background = brush,
            CornerRadius = new global::Avalonia.CornerRadius(cornerRadius),
            Child = new TextBlock
            {
                Text = letter,
                Foreground = Brushes.White,
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }
}
