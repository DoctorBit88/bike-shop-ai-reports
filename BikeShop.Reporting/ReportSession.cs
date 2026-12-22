using System.Collections;
using System.ComponentModel;
using System.Text.Json;
using DevExpress.XtraReports.UI;
using Microsoft.Extensions.AI;

namespace BikeShop.Reporting;

public sealed record ReadyReport(XtraReport Report, ReportDefinition Definition, int Rows);

/// <summary>
/// A conversation about reports: the instructions, the tools the model can call, and the
/// path from a definition to a report. It knows nothing about the user interface.
/// </summary>
public sealed class ReportSession
{
    private const int MaxValues = 50;

    private readonly ReportCatalog catalog;
    private readonly Func<ReadyReport, Task> show;
    private Turn turn = new();

    public ReportSession(ReportCatalog catalog, IChatClient model, QuestionLog log, Func<ReadyReport, Task> show)
    {
        this.catalog = catalog;
        this.show = show;
        AITool[] tools =
        [
            AIFunctionFactory.Create(ShowReportAsync, "show_report",
                "Builds the report and shows it in the preview. Returns the number of rows, or the errors to correct."),
            AIFunctionFactory.Create(GetFieldValuesAsync, "get_field_values",
                "Returns the distinct values of a Text field, to write filters with the exact value."),
            AIFunctionFactory.Create(ReportMissingData, "report_missing_data",
                "Records that the requested data is not in the catalog. Call it before telling the user."),
        ];
        Client = new ChatClientBuilder(model)
            .Use(inner => new LoggingClient(inner, log, () => turn = new Turn()))
            .ConfigureOptions(options =>
            {
                options.Instructions = Instructions();
                options.Tools = tools;
            })
            .UseFunctionInvocation(configure: client => client.FunctionInvoker = InvokeAsync)
            .Build();
    }

    /// <summary>The client to hand to the chat control.</summary>
    public IChatClient Client { get; }

    private string Instructions() => $"""
        You prepare reports for the staff of a bicycle shop. The user describes a report; you create it by calling show_report.
        - Use only the sources and fields of the catalog below, spelled exactly as they are. A report uses one source.
        - For every change the user asks for, call show_report again with the complete updated definition.
        - If show_report returns errors, correct the definition and call it again without asking the user.
        - If you are not sure how a text value is spelled, call get_field_values before filtering on it.
        - For questions such as "how many" or "total per", use GroupBy, a Total on the columns and SummaryOnly.
        - If the rows answer the question but a detail is missing (a name, a code), show the report with the fields that exist and say what is missing.
        - If the requested data itself is not in the catalog, never replace it silently: call report_missing_data, say so, and offer the closest alternative.
        - After showing a report answer in one or two sentences. Do not repeat figures: the user sees them in the preview.
        - Answer in the language of the user's last question. Today is {DateTime.Today:yyyy-MM-dd}.

        Catalog:
        {catalog.Describe()}
        """;

    /// <summary>
    /// Arguments that do not fit the schema (an unknown total, a missing field) fail before the tool runs.
    /// By default the model only reads "Function failed" and has nothing to correct.
    /// </summary>
    private async ValueTask<object?> InvokeAsync(FunctionInvocationContext context, CancellationToken ct)
    {
        try
        {
            return await context.Function.InvokeAsync(context.Arguments, ct);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            turn.Error = $"{context.Function.Name}: {ex.Message}";
            return $"Not done: the arguments do not match the schema. {ex.Message}";
        }
    }

    private async Task<string> ShowReportAsync([Description("The complete definition of the report.")] ReportDefinition definition, CancellationToken ct)
    {
        try
        {
            var source = catalog.Find(definition.Source);
            if (source is null)
            {
                return $"Not shown. Source '{definition.Source}' does not exist. Sources: {string.Join(", ", catalog.Sources.Select(s => s.Name))}.";
            }
            var errors = DefinitionValidator.Validate(definition, source);
            if (errors.Count > 0)
            {
                return $"Not shown. Correct these errors:\n- {string.Join("\n- ", errors)}\nFields of {source.Name}: {string.Join(", ", source.Fields.Select(f => f.Name))}.";
            }
            var rows = await BuildAndShowAsync(definition, source, ct);
            (turn.Source, turn.Rows, turn.Error) = (source.Name, rows, null);
            return rows == 0
                ? "Shown, but no row matches the filters. If a text value may be spelled differently, check it with get_field_values."
                : $"Shown: {rows} rows.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The details stay in the log: an exception message can contain data.
            turn.Error = ex.Message;
            return "Not shown: the application could not build the report.";
        }
    }

    private async Task<string> GetFieldValuesAsync([Description("Source name.")] string source, [Description("Field name.")] string field, CancellationToken ct)
    {
        if (catalog.Find(source) is not { } found || found.Find(field) is not { Kind: FieldKind.Text } text)
        {
            return $"There is no Text field '{field}' in '{source}'.";
        }
        if (!text.Info.ShareValues)
        {
            return $"The values of {text.Name} are private. Filter with Contains and the words of the user.";
        }
        var rows = await found.GetRowsAsync(ct);
        return string.Join("; ", rows.Cast<object>().Select(r => text.Property.GetValue(r) as string)
            .Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().Order().Take(MaxValues));
    }

    private string ReportMissingData(
        [Description("The missing data, in a few words.")] string data,
        [Description("The words the user used for it, unchanged.")] string userWording)
    {
        (turn.MissingData, turn.UserWording) = (data, userWording);
        return "Recorded. Now tell the user that this data is not available, and offer the closest alternative if there is one.";
    }

    /// <summary>Shows a saved report with fresh data. The model is not involved.</summary>
    /// <exception cref="InvalidDataException">The definition no longer matches the catalog.</exception>
    public async Task OpenAsync(ReportDefinition definition, CancellationToken ct = default)
    {
        var source = catalog.Find(definition.Source) ?? throw new InvalidDataException($"Source '{definition.Source}' no longer exists.");
        var errors = DefinitionValidator.Validate(definition, source);
        if (errors.Count > 0)
        {
            throw new InvalidDataException(string.Join(" ", errors));
        }
        source.Invalidate();
        await BuildAndShowAsync(definition, source, ct);
    }

    private async Task<int> BuildAndShowAsync(ReportDefinition definition, ReportSource source, CancellationToken ct)
    {
        IList rows = RowFilter.Apply(definition, source, await source.GetRowsAsync(ct));
        await show(new ReadyReport(ReportBuilder.Build(definition, source, rows), definition, rows.Count));
        return rows.Count;
    }
}
