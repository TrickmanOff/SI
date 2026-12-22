using Avalonia.Media;
using SImulator.ViewModel;

namespace SImulator.Views;

/// <summary>Use the first author's seat so unrelated groups keep their colors on merge or split.</summary>
internal static class UniqueColors
{
    private static readonly string[] Palette =
    [
        "#51E1CD", "#FFB959", "#F592CF", "#95B6FF", "#C3E66A", "#FF827D",
        "#BE9DFF", "#57CEFF", "#FFD96B", "#A1EEBD", "#FFA99D", "#CCD3FC"
    ];

    internal static string Hex(UniqueAnswerReview review, UniqueAnswerReview.Group group)
    {
        var seat = review.Entries.TakeWhile(e => e.Player != group.Variants[0].Players[0]).Count();
        return Palette[seat % Palette.Length];
    }

    internal static IBrush For(UniqueAnswerReview review, UniqueAnswerReview.Group group) =>
        group.Count > 1 ? Brush.Parse(Hex(review, group)) : Brushes.Transparent;
}
