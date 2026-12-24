using Marten;
using Microsoft.Extensions.DependencyInjection;
using Modular.Warehouse.SourceModels;
using Modular.Warehouse.UseCases.Products.Models;

namespace Modular.Warehouse.Seeding;

public static class WarehouseSeeder
{
    private static readonly (string Sku, uint Quantity)[] Stock =
    [
        ("KEYB-01", 40), ("MOUSE-01", 60), ("MON-27", 15), ("MON-32", 3), ("DOCK-01", 25), ("HUB-01", 80),
        ("CAM-01", 30), ("HEAD-01", 22), ("MIC-01", 0), ("SPK-01", 12), ("LAMP-01", 45), ("STAND-01", 50),
        ("ARM-01", 18), ("CHAIR-01", 9), ("DESK-01", 7), ("MAT-01", 90), ("SSD-1TB", 35), ("SSD-2TB", 20),
        ("CARD-128", 120), ("CHRG-65", 55), ("BANK-20", 33), ("CABLE-C2", 150), ("BAG-15", 27), ("NOTE-A5", 200)
    ];

    public static async Task SeedWarehouseAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        IWarehouseStore store = services.GetRequiredService<IWarehouseStore>();
        TimeProvider timeProvider = services.GetRequiredService<TimeProvider>();

        await using IDocumentSession session = store.LightweightSession();

        if (await session.Query<Product>().AnyAsync(cancellationToken))
        {
            return;
        }

        DateTimeOffset now = timeProvider.GetUtcNow();

        foreach ((string sku, uint quantity) in Stock)
        {
            session.Events.StartStream<Product>(sku, new ProductCreated(sku, sku, now));

            if (quantity > 0)
            {
                session.Events.Append(sku, new ProductReceived(sku, quantity, now));
            }
        }

        await session.SaveChangesAsync(cancellationToken);
    }
}
