using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
        if (Application.Current is App app) app.PlatformManager.ShowUniqueAnswers(DataContext as UniqueAnswerReview);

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
        var scroll = new ScrollViewer { Content = rows };
        var cards = new Dictionary<Border, UniqueAnswerReview.Group>();
        foreach (var group in review.Groups)
        {
            var row = new DockPanel();
            var marker = new Border
            {
                BorderBrush = UniqueColors.For(group),
                BorderThickness = new Thickness(5, 0, 0, 0),
                Padding = new Thickness(6, 4),
                Child = row
            };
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
                        marker.BorderBrush = UniqueColors.For(group);
                        UpdateSummary();
                        if (Application.Current is App current) current.PlatformManager.ShowUniqueAnswers(review);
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
            var handle = new DockPanel { Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
            handle.Children.Add(new TextBlock { Text = "⠿", Margin = new Thickness(4, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            handle.Children.Add(answers);
            row.Children.Add(handle);
            var card = new Border
            {
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(5),
                Child = marker
            };
            cards.Add(card, group);
            rows.Children.Add(card);
            EnableDrag(handle, card);
        }

        UpdateSummary();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(summary, Dock.Bottom);
        Content = new DockPanel { Children = { header, summary, scroll } };

        // Capture only on the answer area so the row's other controls keep their normal behavior.
        void EnableDrag(Control handle, Border source)
        {
            Border? target = null;
            Point start = default;
            bool dragging = false;

            Border? FindTarget(PointerEventArgs e)
            {
                if (!new Rect(scroll.Bounds.Size).Contains(e.GetPosition(scroll))) return null;
                var point = e.GetPosition(rows);
                return cards.Keys.FirstOrDefault(card => card != source && card.Bounds.Contains(point));
            }

            void Highlight(Border? next)
            {
                if (target == next) return;
                if (target != null) target.BorderBrush = Brushes.Transparent;
                target = next;
                if (target != null) target.BorderBrush = Brushes.DeepSkyBlue;
            }

            handle.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
                start = e.GetPosition(scroll);
                e.Pointer.Capture(handle);
                e.Handled = true;
            };
            handle.PointerMoved += (_, e) =>
            {
                if (e.Pointer.Captured != handle) return;
                var point = e.GetPosition(scroll);
                if (!dragging && Math.Abs(point.X - start.X) < 5 && Math.Abs(point.Y - start.Y) < 5) return;
                dragging = true;
                source.Opacity = 0.5;
                if (point.Y < 20) scroll.LineUp();
                else if (point.Y > scroll.Bounds.Height - 20) scroll.LineDown();
                Highlight(FindTarget(e));
            };
            handle.PointerCaptureLost += (_, _) =>
            {
                source.Opacity = 1;
                dragging = false;
                Highlight(null);
            };
            handle.PointerReleased += (_, e) =>
            {
                if (e.Pointer.Captured != handle) return;
                var destination = dragging ? FindTarget(e) : null;
                e.Pointer.Capture(null);
                e.Handled = true;
                if (destination == null || DataContext != review) return;
                review.Merge([cards[source], cards[destination]]);
                Rebuild();
            };
        }
    }
}
