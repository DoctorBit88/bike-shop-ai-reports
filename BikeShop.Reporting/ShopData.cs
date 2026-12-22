namespace BikeShop.Reporting;

public sealed class Sale
{
    [ReportField("day of the sale")]
    public DateTime Date { get; set; }

    [ReportField("shop where the sale was made", ShareValues = true)]
    public string Shop { get; set; } = "";

    [ReportField("product category: city bikes, road bikes, e-bikes, accessories...", ShareValues = true)]
    public string Category { get; set; } = "";

    [ReportField("product name", ShareValues = true)]
    public string Product { get; set; } = "";

    [ReportField("customer's full name")]
    public string Customer { get; set; } = "";

    [ReportField("units sold")]
    public int Quantity { get; set; }

    [ReportField("amount paid, VAT included, in euro")]
    public decimal Amount { get; set; }

    // Not published: the assistant does not know it exists.
    public decimal PurchaseCost { get; set; }
}

public sealed class Repair
{
    [ReportField("day the bicycle came into the workshop")]
    public DateTime Received { get; set; }

    [ReportField("day it was returned to the customer; empty if still in the workshop")]
    public DateTime? Returned { get; set; }

    [ReportField("shop with the workshop", ShareValues = true)]
    public string Shop { get; set; } = "";

    [ReportField("type of work: brakes, gears, wheels, full service", ShareValues = true)]
    public string Work { get; set; } = "";

    [ReportField("mechanic in charge")]
    public string Mechanic { get; set; } = "";

    [ReportField("labour hours", Format = "{0:n1}")]
    public decimal Hours { get; set; }

    [ReportField("true if done under warranty")]
    public bool Warranty { get; set; }
}

/// <summary>Invented data, the same at every start.</summary>
public static class ShopData
{
    private static readonly string[] Shops = ["Riverside", "Old Town", "Station"];
    private static readonly string[] Customers = ["Ada Brook", "Ben Carter", "Cleo Dunn", "Dan Ellis", "Eva Frost", "Finn Grey"];
    private static readonly string[] Mechanics = ["Gus Hale", "Ivy Jones", "Kit Lowe"];
    private static readonly string[] Works = ["Brakes", "Gears", "Wheels", "Full service"];
    private static readonly (string Category, string Product, decimal Price)[] Products =
    [
        ("City bikes", "Canal 3", 549), ("City bikes", "Canal 7", 729), ("Road bikes", "Ridge SL", 1890),
        ("E-bikes", "Volt Urban", 2390), ("E-bikes", "Volt Cargo", 4150), ("Accessories", "Helmet", 65), ("Accessories", "Lock", 39),
    ];

    public static ReportCatalog Catalog() => new(
        ReportSource.Create("Sales", "one row per product sold", _ => Task.FromResult(Sales())),
        ReportSource.Create("Repairs", "one row per repair in the workshops", _ => Task.FromResult(Repairs())));

    public static List<Sale> Sales()
    {
        var random = new Random(2026);
        return [.. Enumerable.Range(0, 600).Select(i =>
        {
            var (category, product, price) = Products[random.Next(Products.Length)];
            var quantity = category == "Accessories" ? random.Next(1, 4) : 1;
            return new Sale
            {
                Date = new DateTime(2026, 1, 2).AddDays(i * 350 / 600).AddHours(random.Next(9, 19)),
                Shop = Shops[random.Next(Shops.Length)], Category = category, Product = product,
                Customer = Customers[random.Next(Customers.Length)],
                Quantity = quantity, Amount = price * quantity, PurchaseCost = price * quantity * 0.6m,
            };
        })];
    }

    public static List<Repair> Repairs()
    {
        var random = new Random(62);
        return [.. Enumerable.Range(0, 240).Select(i =>
        {
            var received = new DateTime(2026, 1, 5).AddDays(i * 345 / 240);
            return new Repair
            {
                Received = received, Returned = i < 225 ? received.AddDays(random.Next(1, 12)) : null,
                Shop = Shops[random.Next(Shops.Length)], Work = Works[random.Next(Works.Length)],
                Mechanic = Mechanics[random.Next(Mechanics.Length)], Hours = random.Next(1, 13) / 2m, Warranty = random.Next(6) == 0,
            };
        })];
    }
}
