using System.Collections;
using System.Reflection;
using System.Text;

namespace BikeShop.Reporting;

/// <summary>Publishes a property to the report assistant. Properties without it stay invisible.</summary>
/// <param name="description">What the model knows about the field: write it for the person who asks.</param>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ReportFieldAttribute(string description) : Attribute
{
    public string Description { get; } = description;

    /// <summary>
    /// True if the distinct values may be sent to the model, so that it can write exact filters.
    /// Off by default: names of people should stay in the application.
    /// </summary>
    public bool ShareValues { get; set; }

    /// <summary>Display format, for example "{0:n2}".</summary>
    public string? Format { get; set; }
}

public enum FieldKind { Text, Date, Integer, Number, YesNo }

public sealed record ReportField(PropertyInfo Property, ReportFieldAttribute Info)
{
    public string Name => Property.Name;

    public Type ValueType => Nullable.GetUnderlyingType(Property.PropertyType) ?? Property.PropertyType;

    public FieldKind Kind => Type.GetTypeCode(ValueType) switch
    {
        TypeCode.String => FieldKind.Text,
        TypeCode.DateTime => FieldKind.Date,
        TypeCode.Boolean => FieldKind.YesNo,
        TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 => FieldKind.Integer,
        TypeCode.Decimal or TypeCode.Double or TypeCode.Single => FieldKind.Number,
        _ => throw new NotSupportedException($"{Property.Name}: {ValueType.Name} is not a supported field type."),
    };

    public bool IsNumeric => Kind is FieldKind.Integer or FieldKind.Number;
}

/// <summary>A flat list of rows, loaded on first use and then kept in memory.</summary>
public sealed class ReportSource
{
    private readonly Func<CancellationToken, Task<IList>> load;
    private IList? rows;

    private ReportSource(string name, string description, Type rowType, Func<CancellationToken, Task<IList>> load)
    {
        (Name, Description, RowType, this.load) = (name, description, rowType, load);
        Fields = [.. from property in rowType.GetProperties()
                     let info = property.GetCustomAttribute<ReportFieldAttribute>()
                     where info is not null
                     select new ReportField(property, info)];
    }

    public string Name { get; }
    public string Description { get; }
    public Type RowType { get; }
    public IReadOnlyList<ReportField> Fields { get; }

    public static ReportSource Create<T>(string name, string description, Func<CancellationToken, Task<List<T>>> load) =>
        new(name, description, typeof(T), async ct => await load(ct));

    public ReportField? Find(string? field) =>
        Fields.FirstOrDefault(f => f.Name.Equals(field, StringComparison.OrdinalIgnoreCase));

    public async Task<IList> GetRowsAsync(CancellationToken ct) => rows ??= await load(ct);

    public void Invalidate() => rows = null;
}

public sealed class ReportCatalog(params ReportSource[] sources)
{
    public IReadOnlyList<ReportSource> Sources { get; } = sources;

    public ReportSource? Find(string? name) =>
        Sources.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The catalog as the model reads it: names, types and descriptions, no rows.</summary>
    public string Describe()
    {
        var text = new StringBuilder();
        foreach (var source in Sources)
        {
            text.AppendLine($"## {source.Name}: {source.Description}");
            foreach (var field in source.Fields)
            {
                text.AppendLine($"- {field.Name} ({field.Kind}): {field.Info.Description}");
            }
        }
        return text.ToString();
    }
}
