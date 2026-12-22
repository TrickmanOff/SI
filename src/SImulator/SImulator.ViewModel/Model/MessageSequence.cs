using SIPackages;
using System.Text.Json;

namespace SImulator.ViewModel.Model;

/// <summary>Text changes indexed by elapsed seconds on the question clock.</summary>
internal sealed class MessageSequence
{
    private const string Prefix = "[[sequence:";
    private readonly Dictionary<int, string> _messages = new();

    internal string Prompt { get; }
    internal int Duration { get; private set; }

    private MessageSequence(string prompt) => Prompt = prompt;

    internal static MessageSequence? Parse(string text)
    {
        var index = text.LastIndexOf('\n') + 1;
        var line = text.AsMemory(index);
        if (!line.Span.StartsWith(Prefix) || !line.Span.EndsWith("]]"))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(line[Prefix.Length..^2]);
            var rows = document.RootElement;
            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > 100)
            {
                return null;
            }

            var sequence = new MessageSequence(text[..index].TrimEnd());
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != 2
                    || row[0].ValueKind != JsonValueKind.Number || !row[0].TryGetInt32(out var seconds)
                    || seconds is < 1 or > 600 || row[1].ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(row[1].GetString()))
                {
                    return null;
                }

                sequence._messages.Add(sequence.Duration, row[1].GetString()!);
                sequence.Duration += seconds;
            }

            return sequence;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal ContentItem[]? GetChange(int elapsed)
    {
        if (elapsed == Duration)
        {
            return [new ContentItem { Value = Prompt.Length == 0 ? Properties.Resources.NoAnswer : Prompt }];
        }

        if (!_messages.TryGetValue(elapsed, out var message)) return null;
        return [new ContentItem { Value = Prompt.Length == 0 ? message : $"{Prompt}\n{message}" }];
    }
}
