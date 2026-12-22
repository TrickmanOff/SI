using NUnit.Framework;
using SImulator.ViewModel.Model;
using SImulator.ViewModel.PlatformSpecific;
using System.IO.Compression;

namespace SImulator.ViewModel.Tests;

[TestFixture]
public sealed class SequenceGameTests
{
    [Test]
    public async Task SequenceStopsWhenPlayerBuzzes()
    {
        var platform = new TestPlatformManager();
        PlatformManager.Instance = platform;
        using var package = new SequencePackage();
        var main = new MainViewModel(new AppSettings { UseSIGameEngine = false, PlayerCount = 2 }, platform)
        {
            PackageSource = package
        };

        await main.Start.ExecuteAsync(null);
        await using var game = main.Game!;
        Assert.That(game, Is.Not.Null);
        await AdvanceUntilAsync(game, () => game.PresentationController.SelectionCallback != null);
        game.LocalInfo.SelectQuestion.Execute(game.LocalInfo.RoundInfo.Single().Questions.Single());
        await AdvanceUntilAsync(game, () => game.ActiveQuestionCommand == game.StopQuestionTimer);
        string Frame() => game.ContentItems!.Single().Value;
        Assert.That(game.QuestionTimeMax, Is.EqualTo(6));
        Assert.That(Frame(), Is.EqualTo("Вопрос\n1963"));
        await Task.Delay(1500);
        Assert.That(Frame(), Is.EqualTo("Вопрос\n1963"));
        Assert.That(Frame, Is.EqualTo("Вопрос\n1962–1964").After(2500, 50));
        Assert.That(game.OnPlayerPressed(game.Players[0]), Is.True);
        await Task.Delay(1250);
        Assert.That(Frame(), Is.EqualTo("Вопрос\n1962–1964"));

        game.SubtractStake.Execute(game.Players[0]);
        Assert.That(Frame, Is.EqualTo("Вопрос\nПодсказка").After(2500, 50));
        Assert.That(Frame, Is.EqualTo("Вопрос").After(2000, 50));
        Assert.That(game.ActiveQuestionCommand, Is.Not.SameAs(game.StopQuestionTimer));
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

    private sealed class SequencePackage : IPackageSource, IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.siq");

        public string Name => "Sequence";
        public string Token => "";

        public Task<(string filePath, bool isTemporary)> GetPackageFileAsync(CancellationToken cancellationToken = default)
        {
            using var archive = ZipFile.Open(_path, ZipArchiveMode.Create);
            using var writer = new StreamWriter(archive.CreateEntry("content.xml").Open());
            writer.Write("""
                <package name="Sequence" version="5" xmlns="https://github.com/VladimirKhil/SI/blob/master/assets/siq_5.xsd">
                  <rounds><round name="Years">
                    <themes><theme name="History"><questions>
                      <question price="100">
                        <params><param name="question" type="content"><item>Вопрос&#10;[[sequence:[[3,"1963"],[2,"1962–1964"],[1,"Подсказка"]]]]</item></param></params>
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
