using BikeShop.Reporting;
using Microsoft.Extensions.AI;

namespace BikeShop.App;

/// <summary>Prepared answers for the suggestions of the chat: no key, no cost.</summary>
public static class DemoModel
{
    public static IChatClient Create() => new ScriptedChatClient((messages, _) =>
    {
        if (ScriptedChatClient.LastToolResult(messages) is { } result)
        {
            return new TextContent($"(demo) {result}");
        }
        var question = messages.Last(m => m.Role == ChatRole.User).Text;
        if (question == ReportsViewModel.Examples[0])
        {
            return Show(new ReportDefinition
            {
                Title = "Bike sales by shop and category, first half of 2026", Source = "Sales", GroupBy = ["Shop", "Category"],
                Filters = [new() { Field = "Category", Operator = FilterOperator.NotEqual, Values = ["Accessories"] },
                           new() { Field = "Date", Operator = FilterOperator.Between, Values = ["2026-01-01", "2026-06-30"] }],
                Columns = [new() { Field = "Date" }, new() { Field = "Product" }, new() { Field = "Quantity", Total = Total.Sum }, new() { Field = "Amount", Total = Total.Sum }],
                SortBy = [new() { Field = "Date" }],
            });
        }
        if (question == ReportsViewModel.Examples[1])
        {
            return Show(new ReportDefinition
            {
                Title = "Workshop hours per mechanic", Source = "Repairs", GroupBy = ["Mechanic"], SummaryOnly = true,
                Columns = [new() { Field = "Work", Header = "Repairs", Total = Total.Count }, new() { Field = "Hours", Total = Total.Sum }],
            });
        }
        return question == ReportsViewModel.Examples[2]
            ? ScriptedChatClient.Call("report_missing_data", new { data = "frame colour", userWording = "frame colour" })
            : new TextContent("(demo) I only know the suggested questions. Set the AZURE_OPENAI_* variables to talk to a model.");
    });

    private static AIContent Show(ReportDefinition definition) => ScriptedChatClient.Call("show_report", new { definition });
}
