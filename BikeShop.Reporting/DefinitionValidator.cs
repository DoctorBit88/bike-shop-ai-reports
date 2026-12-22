namespace BikeShop.Reporting;

/// <summary>Checks a definition against the catalog. The errors are written for the model, which reads them and tries again.</summary>
public static class DefinitionValidator
{
    public static IReadOnlyList<string> Validate(ReportDefinition definition, ReportSource source)
    {
        var errors = new List<string>();

        ReportField? Check(string? name, string where)
        {
            var field = source.Find(name);
            if (field is null)
            {
                errors.Add($"{where}: field '{name}' does not exist in {source.Name}.");
            }
            return field;
        }

        if (definition.Columns.Count == 0)
        {
            errors.Add("Columns: the report has no columns.");
        }
        foreach (var column in definition.Columns)
        {
            if (Check(column.Field, "Columns") is { IsNumeric: false } && column.Total is Total.Sum or Total.Average)
            {
                errors.Add($"Columns: {column.Total} needs a numeric field, {column.Field} is not.");
            }
        }
        foreach (var name in definition.GroupBy)
        {
            Check(name, "GroupBy");
        }
        foreach (var sort in definition.SortBy)
        {
            // An order that the report cannot follow must be an error: ignored in silence, nobody would notice.
            if (Check(sort.Field, "SortBy") is not null && definition.SummaryOnly
                && !definition.GroupBy.Contains(sort.Field, StringComparer.OrdinalIgnoreCase)
                && ReportBuilder.TotalOf(definition, sort.Field) is null)
            {
                errors.Add($"SortBy: with SummaryOnly, {sort.Field} must be in GroupBy or be a column with a Total.");
            }
        }
        if (definition.SummaryOnly && definition.GroupBy.Count == 0)
        {
            errors.Add("SummaryOnly needs at least one field in GroupBy.");
        }
        if (definition.SummaryOnly && definition.Columns.All(c => c.Total == Total.None))
        {
            errors.Add("SummaryOnly needs at least one column with a Total.");
        }
        foreach (var filter in definition.Filters)
        {
            if (Check(filter.Field, "Filters") is not { } field)
            {
                continue;
            }
            try
            {
                RowFilter.ToCriteria(filter, field);
            }
            catch (FormatException ex)
            {
                errors.Add($"Filters, {field.Name}: {ex.Message}");
            }
        }
        return errors;
    }
}
