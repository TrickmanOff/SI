using SImulator.ViewModel.Model;
using System.Text.RegularExpressions;

namespace SImulator.ViewModel;

/// <summary>Snapshot of submitted answers. The moderator can group equivalent spellings before scoring.</summary>
public sealed class UniqueAnswerReview
{
    private readonly List<Group> _groups;

    /// <summary>Collect final non-empty responses, ignoring case and extra whitespace.</summary>
    public UniqueAnswerReview(IEnumerable<PlayerInfo> players)
    {
        Entries = players.Select(p => new Entry(p, p.IsPreliminaryAnswer ? "" : p.Answer ?? "")).ToArray();
        _groups = Entries.Where(e => !string.IsNullOrWhiteSpace(e.Answer))
            .GroupBy(p => Regex.Replace(p.Answer.Trim(), @"\s+", " "), StringComparer.OrdinalIgnoreCase)
            .Select(g => new Group([new Variant(g.Key, g.Select(e => e.Player).ToArray())])).ToList();
    }

    /// <summary>Original text in seating order, including skipped answers.</summary>
    public IReadOnlyList<Entry> Entries { get; }

    /// <summary>A final submission, or an empty answer for a player who passed.</summary>
    public sealed record Entry(PlayerInfo Player, string Answer);

    /// <summary>One row per distinct answer.</summary>
    public IReadOnlyList<Group> Groups => _groups;

    /// <summary>Repeated answers score zero regardless of correctness.</summary>
    public bool IsComplete => _groups.All(g => g.Count > 1 || g.IsCorrect.HasValue);

    /// <summary>Only a correct answer from exactly one player earns points.</summary>
    public IEnumerable<PlayerInfo> Winners => _groups.Where(g => g.Count == 1 && g.IsCorrect == true)
        .Select(g => g.Variants[0].Players[0]);

    /// <summary>Combine selected answers into a single duplicate group.</summary>
    public void Merge(IEnumerable<Group> selection)
    {
        var selected = _groups.Intersect(selection).ToList();
        if (selected.Count < 2) return;

        var index = _groups.IndexOf(selected[0]);
        _groups.RemoveAll(selected.Contains);
        _groups.Insert(index, new Group(selected.SelectMany(g => g.Variants).ToArray()));
    }

    /// <summary>Undo a manual grouping and require fresh decisions for single answers.</summary>
    public void Split(Group group)
    {
        var index = _groups.IndexOf(group);
        if (index < 0 || group.Variants.Count < 2) return;

        _groups.RemoveAt(index);
        _groups.InsertRange(index, group.Variants.Select(v => new Group([v])));
    }

    /// <summary>A normalized spelling and its authors.</summary>
    public sealed record Variant(string Text, IReadOnlyList<PlayerInfo> Players);

    /// <summary>One or more spellings considered equivalent by the moderator.</summary>
    public sealed class Group(IReadOnlyList<Variant> variants)
    {
        /// <summary>Original automatic groups.</summary>
        public IReadOnlyList<Variant> Variants { get; } = variants;

        /// <summary>Number of players who submitted this answer.</summary>
        public int Count => Variants.Sum(v => v.Players.Count);

        /// <summary>Null until reviewed.</summary>
        public bool? IsCorrect { get; set; }
    }
}
