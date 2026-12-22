using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;

namespace BikeShop.Reporting;

[JsonConverter(typeof(JsonStringEnumConverter<Outcome>))]
public enum Outcome { Answered, ReportShown, MissingData, Failed, Cancelled }

/// <summary>One question, with everything needed to improve the catalog and to follow the costs.</summary>
public sealed record QuestionEntry(DateTime Asked, string Question, Outcome Outcome, string? Source, int? Rows,
    string? MissingData, string? UserWording, string? Error, long InputTokens, long OutputTokens);

/// <summary>Where the entries go. In production: a table. Here: one JSON object per line.</summary>
public sealed class QuestionLog(string path)
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Lock gate = new();

    public void Add(QuestionEntry entry)
    {
        lock (gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.AppendAllText(path, JsonSerializer.Serialize(entry, Json) + Environment.NewLine);
        }
    }

    public IReadOnlyList<QuestionEntry> Read() => File.Exists(path)
        ? [.. File.ReadLines(path).Select(line => JsonSerializer.Deserialize<QuestionEntry>(line)!)]
        : [];
}

/// <summary>What the tools did while answering the current question.</summary>
internal sealed class Turn
{
    public string? Source { get; set; }
    public int? Rows { get; set; }
    public string? MissingData { get; set; }
    public string? UserWording { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// The outermost link of the client chain: it sees one call per question, with the tokens
/// of every round trip that the tools caused.
/// </summary>
internal sealed class LoggingClient(IChatClient inner, QuestionLog log, Func<Turn> newTurn) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var updates = new List<ChatResponseUpdate>();
        await foreach (var update in GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            updates.Add(update);
        }
        return updates.ToChatResponse();
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var conversation = messages.ToList();
        var question = conversation.LastOrDefault(m => m.Role == ChatRole.User)?.Text.Trim() ?? "";
        var asked = DateTime.Now;
        var turn = newTurn();
        long input = 0, output = 0;
        var completed = false;
        Exception? failure = null;
        await using var updates = base.GetStreamingResponseAsync(conversation, options, cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                try
                {
                    if (!await updates.MoveNextAsync())
                    {
                        break;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failure = ex;
                    throw;
                }
                foreach (var usage in updates.Current.Contents.OfType<UsageContent>())
                {
                    input += usage.Details.InputTokenCount ?? 0;
                    output += usage.Details.OutputTokenCount ?? 0;
                }
                yield return updates.Current;
            }
            completed = true;
        }
        finally
        {
            // Missing data wins over a report: the alternative that was shown is not what was asked for.
            var outcome = failure is not null ? Outcome.Failed
                : !completed ? Outcome.Cancelled
                : turn.MissingData is not null ? Outcome.MissingData
                : turn.Source is not null ? Outcome.ReportShown
                : turn.Error is not null ? Outcome.Failed
                : Outcome.Answered;
            log.Add(new QuestionEntry(asked, question, outcome, turn.Source, turn.Rows, turn.MissingData, turn.UserWording,
                failure?.Message ?? turn.Error, input, output));
        }
    }
}
