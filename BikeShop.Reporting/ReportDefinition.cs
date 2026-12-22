using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BikeShop.Reporting;

/// <summary>
/// What the model returns instead of a layout or a query. The descriptions end up in the
/// JSON schema of the tool: they are the model's instructions, field by field.
/// </summary>
public sealed class ReportDefinition
{
    [Description("Report title.")]
    public string Title { get; set; } = "";

    [Description("Source name, exactly as in the catalog.")]
    public string Source { get; set; } = "";

    [Description("Conditions on the rows, combined with AND. Empty for all rows.")]
    public List<ReportFilter> Filters { get; set; } = [];

    [Description("Fields to group by, outermost first.")]
    public List<string> GroupBy { get; set; } = [];

    [Description("Table columns, in display order.")]
    public List<ReportColumn> Columns { get; set; } = [];

    [Description("Sort order of the rows inside the groups. A field used in GroupBy sorts that group. With SummaryOnly, a column with a Total sorts the innermost groups by that total.")]
    public List<ReportSort> SortBy { get; set; } = [];

    [Description("True to print only the totals of the groups, without the detail rows. Needs GroupBy.")]
    public bool SummaryOnly { get; set; }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public string ToJson() => JsonSerializer.Serialize(this, Indented);

    public static ReportDefinition FromJson(string json) =>
        JsonSerializer.Deserialize<ReportDefinition>(json) ?? throw new InvalidDataException("The file is empty.");
}

public sealed class ReportColumn
{
    [Description("Field name.")]
    public string Field { get; set; } = "";

    [Description("Column header. Empty to use the field name.")]
    public string? Header { get; set; }

    [Description("Total printed for every group and at the end of the report.")]
    public Total Total { get; set; }
}

public sealed class ReportSort
{
    [Description("Field name.")]
    public string Field { get; set; } = "";

    public bool Descending { get; set; }
}

public sealed class ReportFilter
{
    [Description("Field name.")]
    public string Field { get; set; } = "";

    public FilterOperator Operator { get; set; }

    [Description("Values to compare with: one, two for Between (both included), any number for OneOf, none for IsEmpty and IsNotEmpty. "
        + "Dates as yyyy-MM-dd, numbers with a decimal point, YesNo as true or false.")]
    public List<string> Values { get; set; } = [];
}

[JsonConverter(typeof(JsonStringEnumConverter<Total>))]
public enum Total { None, Sum, Average, Count, Min, Max }

[JsonConverter(typeof(JsonStringEnumConverter<FilterOperator>))]
public enum FilterOperator
{
    Equal, NotEqual, Greater, GreaterOrEqual, Less, LessOrEqual, Between, OneOf, Contains, StartsWith, IsEmpty, IsNotEmpty,
}
