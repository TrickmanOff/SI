using NUnit.Framework;
using SImulator.ViewModel.Model;

namespace SImulator.ViewModel.Tests;

public sealed class UniqueAnswerReviewTests
{
    [Test]
    public void BoardPreservesSeatOrderAndSpellingWithoutRevealingDrafts()
    {
        var players = new[] { "РФ", "Россия", "рф", "", "Черновик" }
            .Select(a => new PlayerInfo { Answer = a }).ToArray();
        players[^1].IsPreliminaryAnswer = true;
        var review = new UniqueAnswerReview(players);
        players[0].Answer = "";
        review.Merge(review.Groups);
        Assert.That(review.Groups.Single().Count, Is.EqualTo(3));
        review.Split(review.Groups.Single());
        Assert.That(review.Groups.Select(g => g.Count), Is.EqualTo(new[] { 2, 1 }));
        Assert.That(review.Entries.Select(e => e.Player), Is.EqualTo(players));
        Assert.That(review.Entries.Select(e => e.Answer), Is.EqualTo(new[] { "РФ", "Россия", "рф", "", "" }));
    }

    [Test]
    public void OnlyCorrectSingleAnswerWins()
    {
        var players = new[] { "Россия", " Беларусь ", "беларусь", "Украина", "  ", "Черновик" }
            .Select(a => new PlayerInfo { Answer = a }).ToArray();
        players[^1].IsPreliminaryAnswer = true;
        var review = new UniqueAnswerReview(players);
        Assert.That(review.Groups, Has.Count.EqualTo(3));
        review.Groups[0].IsCorrect = true;
        Assert.That(review.IsComplete, Is.False);
        review.Groups[2].IsCorrect = false;
        Assert.That(review.IsComplete, Is.True);
        Assert.That(review.Winners, Is.EqualTo(new[] { players[0] }));
    }

    [Test]
    public void MergingAliasesCancelsAwardsAndSplittingRequiresReview()
    {
        var review = new UniqueAnswerReview([new() { Answer = "РФ" }, new() { Answer = "Россия" }]);
        foreach (var group in review.Groups) group.IsCorrect = true;
        Assert.That(review.Winners.Count(), Is.EqualTo(2));
        review.Merge(review.Groups);
        Assert.That(review.Winners, Is.Empty);
        Assert.That(review.IsComplete, Is.True);
        review.Split(review.Groups.Single());
        Assert.That(review.IsComplete, Is.False);
        Assert.That(review.Groups, Has.Count.EqualTo(2));
    }
}
