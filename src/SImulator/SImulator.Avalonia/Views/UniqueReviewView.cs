using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SImulator.ViewModel;
using R = SImulator.Properties.AvaloniaResources;

namespace SImulator.Views;

/// <summary>Private moderator panel for resolving aliases and reviewing single answers.</summary>
internal sealed class UniqueReviewView : ContentControl
{
    public UniqueReviewView()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        IsVisible = false;
        DataContextChanged += (_, _) => Rebuild();
    }

    private void Rebuild()
    {
        if (DataContext is not UniqueAnswerReview review)
        {
            IsVisible = false;
            Content = null;
            return;
        }

        IsVisible = true;
        var selected = new HashSet<UniqueAnswerReview.Group>();
        var merge = new Button { Content = R.UniqueMerge, IsEnabled = false };
        merge.Click += (_, _) =>
        {
            review.Merge(selected);
            Rebuild();
        };

        var hint = new TextBlock
        {
            Text = review.Groups.Count == 0 ? R.UniqueEmpty : R.UniqueHint,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(merge, Dock.Right);
        header.Children.Add(merge);
        var instructions = new StackPanel();
        instructions.Children.Add(new TextBlock { Text = R.UniqueTitle, FontWeight = FontWeight.SemiBold, FontSize = 17 });
        instructions.Children.Add(hint);
        header.Children.Add(instructions);

        var summary = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        void UpdateSummary()
        {
            var winners = string.Join(", ", review.Winners.Select(p => p.Name));
            summary.Text = $"{R.UniqueWinners}: {(winners.Length == 0 ? "—" : winners)}";
            if (review.IsComplete) summary.Text += $"    {R.UniqueAward}";
        }

        var rows = new StackPanel { Spacing = 8 };
        foreach (var group in review.Groups)
        {
            var row = new DockPanel();
            var select = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            select.IsCheckedChanged += (_, _) =>
            {
                if (select.IsChecked == true) selected.Add(group);
                else selected.Remove(group);
                merge.IsEnabled = selected.Count >= 2;
            };
            row.Children.Add(select);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);
            if (group.Count > 1)
            {
                actions.Children.Add(new TextBlock { Text = R.UniqueRepeat, VerticalAlignment = VerticalAlignment.Center });
                if (group.Variants.Count > 1)
                {
                    var split = new Button { Content = R.UniqueSplit };
                    split.Click += (_, _) =>
                    {
                        review.Split(group);
                        Rebuild();
                    };
                    actions.Children.Add(split);
                }
            }
            else
            {
                foreach (var correct in new[] { true, false })
                {
                    var choice = new RadioButton { Content = correct ? R.UniqueCorrect : R.UniqueWrong, IsChecked = group.IsCorrect == correct };
                    choice.IsCheckedChanged += (_, _) =>
                    {
                        if (choice.IsChecked != true) return;
                        group.IsCorrect = correct;
                        UpdateSummary();
                    };
                    actions.Children.Add(choice);
                }
            }

            var answers = new StackPanel();
            foreach (var variant in group.Variants)
            {
                answers.Children.Add(new TextBlock { Text = variant.Text, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
                answers.Children.Add(new TextBlock { Text = string.Join(", ", variant.Players.Select(p => p.Name)), Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
            }
            row.Children.Add(answers);
            rows.Children.Add(row);
        }

        UpdateSummary();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(summary, Dock.Bottom);
        Content = new DockPanel { Children = { header, summary, new ScrollViewer { Content = rows } } };
    }
}
