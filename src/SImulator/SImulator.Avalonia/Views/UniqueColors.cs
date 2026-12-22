using Avalonia.Media;
using SImulator.ViewModel;

namespace SImulator.Views;

/// <summary>Shared verdict colors for the moderator and player strip.</summary>
internal static class UniqueColors
{
    internal static string? Hex(UniqueAnswerReview.Group? group) => group switch
    {
        { Count: > 1 } => "#FFE047",
        { IsCorrect: false } => "#FF6262",
        { IsCorrect: true } => "#48ED88",
        _ => null
    };

    internal static IBrush For(UniqueAnswerReview.Group group) =>
        Hex(group) is { } color ? Brush.Parse(color) : Brushes.Transparent;
}
