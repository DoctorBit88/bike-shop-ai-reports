using System.Collections;
using System.Drawing;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;

namespace BikeShop.Reporting;

/// <summary>
/// Builds the XtraReport. The layout is always the same: whatever the model answers,
/// it can only choose what goes into it.
/// </summary>
public static class ReportBuilder
{
    private const float RowHeight = 18;
    private static readonly Color Accent = Color.FromArgb(0x1F, 0x5F, 0x8B);
    private static readonly Color Shade = Color.FromArgb(0xEE, 0xF2, 0xF5);

    private sealed record Column(ReportField Field, string Header, Total Total, float Width);

    public static XtraReport Build(ReportDefinition definition, ReportSource source, IList rows)
    {
        var report = new XtraReport
        {
            Name = "AIReport",
            DisplayName = definition.Title,
            PaperKind = DXPaperKind.A4,
            Landscape = definition.Columns.Count > 7,
            Margins = new DXMargins(40, 40, 40, 40),
            Font = new DXFont("Segoe UI", 8.5f),
            DataSource = rows,
        };
        var width = report.PageWidth - report.Margins.Left - report.Margins.Right;
        var columns = Layout(definition, source, width);

        report.Bands.Add(Title(definition, source, rows.Count, width));
        var header = new PageHeaderBand { HeightF = RowHeight };
        header.Controls.Add(Row(columns, (cell, column) =>
        {
            cell.Text = column.Header;
            cell.BackColor = Accent;
            cell.ForeColor = Color.White;
        }));
        report.Bands.Add(header);

        // The band added first is the innermost one, so walk the groups backwards.
        for (var i = definition.GroupBy.Count - 1; i >= 0; i--)
        {
            AddGroup(report, definition, source.Find(definition.GroupBy[i])!, columns, width,
                innermost: i == definition.GroupBy.Count - 1);
        }

        var detail = new DetailBand { HeightF = RowHeight, Visible = !definition.SummaryOnly };
        foreach (var sort in definition.SortBy.Where(s => !IsGroup(definition, s.Field)))
        {
            detail.SortFields.Add(new GroupField(source.Find(sort.Field)!.Name, Order(sort.Descending)));
        }
        detail.Controls.Add(Row(columns, (cell, column) =>
        {
            cell.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Text", $"[{column.Field.Name}]"));
            cell.TextFormatString = Format(column.Field);
            cell.Borders = BorderSide.Bottom;
            cell.BorderColor = Shade;
        }));
        report.Bands.Add(detail);

        if (columns.Any(c => c.Total != Total.None))
        {
            var footer = new ReportFooterBand { HeightF = RowHeight };
            footer.Controls.Add(Totals(columns, "'Grand total'", SummaryRunning.Report));
            report.Bands.Add(footer);
        }
        var page = new PageFooterBand { HeightF = RowHeight };
        page.Controls.Add(new XRPageInfo { BoundsF = new RectangleF(0, 0, width, RowHeight), TextFormatString = "Page {0} of {1}", TextAlignment = TextAlignment.MiddleRight });
        report.Bands.Add(page);
        return report;
    }

    /// <summary>The column that prints a total of the field, or null.</summary>
    internal static ReportColumn? TotalOf(ReportDefinition definition, string field) =>
        definition.Columns.FirstOrDefault(c => c.Total != Total.None && c.Field.Equals(field, StringComparison.OrdinalIgnoreCase));

    private static ReportHeaderBand Title(ReportDefinition definition, ReportSource source, int count, float width)
    {
        var filters = RowFilter.Describe(definition);
        var band = new ReportHeaderBand { HeightF = 52 };
        band.Controls.Add(new XRLabel { Text = definition.Title, BoundsF = new RectangleF(0, 0, width, 26), Font = new DXFont("Segoe UI", 15f, DXFontStyle.Bold), ForeColor = Accent });
        band.Controls.Add(new XRLabel { Text = $"{source.Name}{(filters.Length > 0 ? $" - {filters}" : "")} - {count} rows", BoundsF = new RectangleF(0, 28, width, 18), ForeColor = Color.DimGray });
        return band;
    }

    private static void AddGroup(XtraReport report, ReportDefinition definition, ReportField field, List<Column> columns, float width, bool innermost)
    {
        // In a summary the innermost group is a single line, its totals.
        var singleLine = innermost && definition.SummaryOnly;
        var sort = definition.SortBy.FirstOrDefault(s => s.Field.Equals(field.Name, StringComparison.OrdinalIgnoreCase));
        var header = new GroupHeaderBand { HeightF = RowHeight + 4, Visible = !singleLine };
        header.GroupFields.Add(new GroupField(field.Name, Order(sort?.Descending ?? false)));
        if (singleLine && definition.SortBy.FirstOrDefault(s => TotalOf(definition, s.Field) is not null) is { } ranking)
        {
            // A ranking: the groups follow their total instead of their name.
            var column = columns.First(c => c.Total != Total.None && c.Field.Name.Equals(ranking.Field, StringComparison.OrdinalIgnoreCase));
            header.SortingSummary = new XRGroupSortingSummary
            {
                Enabled = true,
                FieldName = column.Field.Name,
                Function = column.Total switch
                {
                    Total.Average => SortingSummaryFunction.Avg,
                    Total.Count => SortingSummaryFunction.Count,
                    Total.Min => SortingSummaryFunction.Min,
                    Total.Max => SortingSummaryFunction.Max,
                    _ => SortingSummaryFunction.Sum,
                },
                SortOrder = Order(ranking.Descending),
            };
        }
        var label = new XRLabel { BoundsF = new RectangleF(0, 4, width, RowHeight), Font = new DXFont("Segoe UI", 9f, DXFontStyle.Bold), ForeColor = Accent };
        label.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Text", $"'{field.Name}: ' + {AsText(field)}"));
        header.Controls.Add(label);
        report.Bands.Add(header);

        if (columns.Any(c => c.Total != Total.None))
        {
            var footer = new GroupFooterBand { HeightF = RowHeight };
            footer.Controls.Add(Totals(columns, singleLine ? AsText(field) : $"'Total ' + {AsText(field)}", SummaryRunning.Group));
            report.Bands.Add(footer);
        }
    }

    private static XRTable Totals(List<Column> columns, string label, SummaryRunning running)
    {
        var first = true;
        return Row(columns, (cell, column) =>
        {
            cell.Font = new DXFont("Segoe UI", 8.5f, DXFontStyle.Bold);
            cell.BackColor = Shade;
            if (first)
            {
                // Layout guarantees that the first column has no total: it carries the label.
                cell.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Text", label));
                first = false;
            }
            else if (column.Total != Total.None)
            {
                var function = column.Total switch
                {
                    Total.Sum => "sumSum",
                    Total.Average => "sumAvg",
                    Total.Count => "sumCount",
                    Total.Min => "sumMin",
                    _ => "sumMax",
                };
                cell.ExpressionBindings.Add(new ExpressionBinding("BeforePrint", "Text", $"{function}([{column.Field.Name}])"));
                cell.Summary = new XRSummary { Running = running };
                cell.TextFormatString = column.Total == Total.Count ? "{0:n0}" : Format(column.Field);
                cell.TextAlignment = TextAlignment.MiddleRight;
            }
        });
    }

    private static List<Column> Layout(ReportDefinition definition, ReportSource source, float width)
    {
        var columns = definition.Columns.Select(c => (Field: source.Find(c.Field)!, c.Header, c.Total)).ToList();
        if (columns[0].Total != Total.None || definition.SummaryOnly)
        {
            // Room for the label of the totals: the innermost group, or a leading text column.
            var lead = definition.GroupBy.Count > 0 ? source.Find(definition.GroupBy[^1])! : source.Fields[0];
            if (definition.SummaryOnly)
            {
                columns.RemoveAll(c => c.Total == Total.None);
            }
            columns.Insert(0, (lead, null, Total.None));
        }
        float Weight(ReportField field, bool first) => first || field.Kind == FieldKind.Text ? 2 : 1;
        var sum = columns.Select((c, i) => Weight(c.Field, i == 0)).Sum();
        return [.. columns.Select((c, i) => new Column(c.Field, string.IsNullOrWhiteSpace(c.Header) ? c.Field.Name : c.Header, c.Total,
            width * Weight(c.Field, i == 0) / sum))];
    }

    private static XRTable Row(List<Column> columns, Action<XRTableCell, Column> setUp)
    {
        var table = new XRTable { BoundsF = new RectangleF(0, 0, columns.Sum(c => c.Width), RowHeight) };
        table.BeginInit();
        var row = new XRTableRow { HeightF = RowHeight };
        foreach (var column in columns)
        {
            var cell = new XRTableCell
            {
                WidthF = column.Width,
                Padding = new PaddingInfo(4, 4, 0, 0),
                TextAlignment = column.Field.IsNumeric || column.Total != Total.None ? TextAlignment.MiddleRight : TextAlignment.MiddleLeft,
            };
            setUp(cell, column);
            row.Cells.Add(cell);
        }
        table.Rows.Add(row);
        table.EndInit();
        return table;
    }

    private static bool IsGroup(ReportDefinition definition, string field) =>
        definition.GroupBy.Contains(field, StringComparer.OrdinalIgnoreCase);

    private static XRColumnSortOrder Order(bool descending) =>
        descending ? XRColumnSortOrder.Descending : XRColumnSortOrder.Ascending;

    private static string AsText(ReportField field) => field.Kind == FieldKind.Date
        ? $"FormatString('{{0:d}}', [{field.Name}])"
        : $"Iif(IsNullOrEmpty(ToStr([{field.Name}])), '(none)', ToStr([{field.Name}]))";

    private static string Format(ReportField field) => field.Info.Format ?? field.Kind switch
    {
        FieldKind.Date => "{0:d}",
        FieldKind.Integer => "{0:n0}",
        FieldKind.Number => "{0:n2}",
        _ => "{0}",
    };
}
