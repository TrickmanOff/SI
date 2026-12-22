using NUnit.Framework;
using SImulator.ViewModel.Model;
using SImulator.ViewModel.PlatformSpecific;
using System.IO.Compression;

namespace SImulator.ViewModel.Tests;

[TestFixture]
public sealed class UniqueAnswerGameTests
{
    [TestCase(4)]
    [TestCase(5)]
    public async Task UniqueRound_ShouldCloseAfterAllParticipantsAnswerAndAwardOnlyCorrectSingles(int seats)
    {
        var platform = new TestPlatformManager();
        PlatformManager.Instance = platform;
        using var package = new UniquePackage();
        var main = new MainViewModel(new AppSettings { UseSIGameEngine = false, PlayerCount = seats }, platform)
        {
            PackageSource = package
        };

        await main.Start.ExecuteAsync(null);
        await using var game = main.Game!;
        Assert.That(game, Is.Not.Null);
        Assert.That(game.Players, Has.Count.EqualTo(seats));
        for (var i = 0; i < 4; i++)
        {
            Assert.That(game.TryConnectPlayer($"Player {i}", $"id-{i}"), Is.True);
        }

        await AdvanceUntilAsync(game, () => game.PresentationController.SelectionCallback != null);
        Assert.That(game.ActiveRoundCommand, Is.SameAs(game.RunRoundTimer));
        Assert.That(game.RoundTime, Is.Zero);
        game.LocalInfo.SelectQuestion.Execute(game.LocalInfo.RoundInfo.Single().Questions.Single());
        await AdvanceUntilAsync(game, () => game.IsCollectingUniqueAnswers);
        Assert.That(game.ActiveRoundCommand, Is.SameAs(game.RunRoundTimer));
        Assert.That(game.Price, Is.EqualTo(100));
        Assert.That(game.QuestionForAll, Is.True);
        Assert.That(game.IsCommonPrice, Is.True);

        game.OnPlayerAnswered("Player 0", "Черновик", true);
        game.OnPlayerAnswered("Player 0", "Россия", false);
        game.OnPlayerAnswered("Player 0", "Повторная отправка", false);
        game.OnPlayerAnswered("Player 1", "Беларусь", false);
        game.OnPlayerAnswered("Player 2", "Беларусь", false);
        game.OnPlayerAnswered("Player 3", "Черновик", true);
        game.OnPlayerAnswered("Player 3", "  ", false);
        Assert.That(game.IsCollectingUniqueAnswers, Is.True);
        Assert.That(game.UniqueReview, Is.Null);

        var board = (TestWebPresentationController)game.PresentationController;
        var stops = board.Commands.Count(c => c == "StopThinkingTimer");
        game.OnPlayerAnswered("Player 3", "Украина", false);
        Assert.That(game.IsCollectingUniqueAnswers, Is.False);
        Assert.That(board.Commands.Count(c => c == "StopThinkingTimer"), Is.EqualTo(stops + 1));

        var review = game.UniqueReview!;
        Assert.That(review, Is.Not.Null);
        Assert.That(review.Groups, Has.Count.EqualTo(3));
        Assert.That(review.Groups.Single(g => g.Count == 2).Variants.Single().Text, Is.EqualTo("Беларусь"));
        review.Groups.Single(g => g.Variants.Single().Text == "Россия").IsCorrect = true;
        game.Next.Execute(null);
        Assert.That(game.Players.Select(p => p.Sum), Is.All.Zero);
        review.Groups.Single(g => g.Variants.Single().Text == "Украина").IsCorrect = false;
        game.Next.Execute(null);

        Assert.That(game.UniqueReview, Is.Null);
        Assert.That(game.Players.Select(p => p.Sum), Is.EqualTo(Enumerable.Range(0, seats).Select(i => i == 0 ? 100 : 0)));
        Assert.That(game.Players.Select(p => p.Right), Is.EqualTo(Enumerable.Range(0, seats).Select(i => i == 0 ? 1 : 0)));
        Assert.That(game.Players.Select(p => p.Wrong), Is.All.Zero);
    }

    private static async Task AdvanceUntilAsync(GameViewModel game, Func<bool> reached)
    {
        // The simulator schedules engine steps asynchronously.
        for (var i = 0; i < 20 && !reached(); i++)
        {
            game.Next.Execute(null);
            await Task.Delay(200);
        }

        Assert.That(reached(), Is.True, $"Unexpected stage: {game.LocalInfo.TStage}");
    }

    private sealed class UniquePackage : IPackageSource, IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.siq");

        public string Name => "Unique";
        public string Token => "";

        public Task<(string filePath, bool isTemporary)> GetPackageFileAsync(CancellationToken cancellationToken = default)
        {
            using var archive = ZipFile.Open(_path, ZipArchiveMode.Create);
            using var writer = new StreamWriter(archive.CreateEntry("content.xml").Open());
            writer.Write("""
                <package name="Unique" version="5" xmlns="https://github.com/VladimirKhil/SI/blob/master/assets/siq_5.xsd">
                  <rounds><round name="Countries" type="unique">
                    <themes><theme name="Geography"><questions>
                      <question price="100">
                        <params><param name="question" type="content"><item>Страны СНГ</item></param></params>
                        <right><answer>Проверяет ведущий</answer></right>
                      </question>
                    </questions></theme></themes>
                  </round></rounds>
                </package>
                """);
            return Task.FromResult((_path, false));
        }

        public void Dispose() => File.Delete(_path);
    }
}
