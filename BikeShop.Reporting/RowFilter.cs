using System.Collections;
using System.ComponentModel;
using System.Globalization;
using DevExpress.Data.Filtering;
using DevExpress.Data.Filtering.Helpers;

namespace BikeShop.Reporting;

/// <summary>Turns the filters of a definition into DevExpress criteria and applies them in memory.</summary>
public static class RowFilter
{
    public static IList Apply(ReportDefinition definition, ReportSource source, IList rows)
    {
        if (definition.Filters.Count == 0)
        {
            return rows;
        }
        var criteria = CriteriaOperator.And(definition.Filters.Select(f => ToCriteria(f, source.Find(f.Field)!)));
        var evaluator = new ExpressionEvaluator(TypeDescriptor.GetProperties(source.RowType), criteria);
        // A typed list, so that the report sees the properties even when no row is left.
        var result = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(source.RowType))!;
        foreach (var row in rows)
        {
            if (evaluator.Fit(row))
            {
                result.Add(row);
            }
        }
        return result;
    }

    /// <exception cref="FormatException">A value is missing, or is not valid for the field.</exception>
    public static CriteriaOperator ToCriteria(ReportFilter filter, ReportField field)
    {
        var property = new OperandProperty(field.Name);
        var expected = filter.Operator switch
        {
            FilterOperator.IsEmpty or FilterOperator.IsNotEmpty => 0,
            FilterOperator.Between => 2,
            FilterOperator.OneOf => Math.Max(1, filter.Values.Count),
            _ => 1,
        };
        if (filter.Values.Count != expected)
        {
            throw new FormatException($"{filter.Operator} needs {expected} value(s), {filter.Values.Count} given.");
        }
        if (filter.Operator is FilterOperator.Contains or FilterOperator.StartsWith && field.Kind != FieldKind.Text)
        {
            throw new FormatException($"{filter.Operator} works on Text fields only.");
        }
        var values = filter.Values.Select(v => Parse(v, field)).ToList();

        return filter.Operator switch
        {
            FilterOperator.Equal => Same(property, values[0]),
            FilterOperator.NotEqual => !Same(property, values[0]),
            FilterOperator.Greater when values[0] is DateTime day => property >= day.AddDays(1),
            FilterOperator.Greater => new BinaryOperator(property, new OperandValue(values[0]), BinaryOperatorType.Greater),
            FilterOperator.GreaterOrEqual => new BinaryOperator(property, new OperandValue(values[0]), BinaryOperatorType.GreaterOrEqual),
            FilterOperator.Less => new BinaryOperator(property, new OperandValue(values[0]), BinaryOperatorType.Less),
            FilterOperator.LessOrEqual when values[0] is DateTime day => property < day.AddDays(1),
            FilterOperator.LessOrEqual => new BinaryOperator(property, new OperandValue(values[0]), BinaryOperatorType.LessOrEqual),
            FilterOperator.Between when values is [DateTime from, DateTime to] => property >= from & property < to.AddDays(1),
            FilterOperator.Between => new BetweenOperator(property, new OperandValue(values[0]), new OperandValue(values[1])),
            FilterOperator.OneOf => CriteriaOperator.Or(values.Select(v => Same(property, v))),
            FilterOperator.Contains => new FunctionOperator(FunctionOperatorType.Contains, property, new OperandValue(values[0])),
            FilterOperator.StartsWith => new FunctionOperator(FunctionOperatorType.StartsWith, property, new OperandValue(values[0])),
            FilterOperator.IsEmpty => Empty(property, field),
            FilterOperator.IsNotEmpty => !Empty(property, field),
            _ => throw new FormatException($"unknown operator {filter.Operator}."),
        };
    }

    /// <summary>The conditions in words, for the subtitle: the reader sees what was filtered.</summary>
    public static string Describe(ReportDefinition definition) =>
        string.Join("; ", definition.Filters.Select(f => $"{f.Field} {f.Operator} {string.Join(", ", f.Values)}".TrimEnd()));

    /// <summary>For a date, "equal" means the whole day.</summary>
    private static CriteriaOperator Same(OperandProperty property, object value) => value is DateTime day
        ? property >= day & property < day.AddDays(1)
        : new BinaryOperator(property, new OperandValue(value), BinaryOperatorType.Equal);

    private static CriteriaOperator Empty(OperandProperty property, ReportField field) => field.Kind == FieldKind.Text
        ? new FunctionOperator(FunctionOperatorType.IsNullOrEmpty, property)
        : new NullOperator(property);

    private static object Parse(string text, ReportField field)
    {
        switch (field.Kind)
        {
            case FieldKind.Text:
                return text;
            case FieldKind.Date when DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date):
                return date;
            case FieldKind.YesNo when bool.TryParse(text, out var flag):
                return flag;
            case FieldKind.Integer or FieldKind.Number when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number):
                return number;
            default:
                throw new FormatException($"'{text}' is not a valid {field.Kind} value.");
        }
    }
}
