using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;

namespace Modular.Catalog.Seeding;

public static class CatalogSeeder
{
    private static readonly (string Sku, string Name, decimal Price)[] Products =
    [
        ("KEYB-01", "Mechanical keyboard", 89.90m),
        ("MOUSE-01", "Wireless mouse", 34.50m),
        ("MON-27", "27-inch monitor", 249.00m),
        ("MON-32", "32-inch monitor", 389.00m),
        ("DOCK-01", "USB-C dock", 129.00m),
        ("HUB-01", "Seven-port USB hub", 39.99m),
        ("CAM-01", "Full HD webcam", 59.00m),
        ("HEAD-01", "Closed-back headphones", 119.00m),
        ("MIC-01", "Desktop microphone", 99.00m),
        ("SPK-01", "Bookshelf speakers", 149.00m),
        ("LAMP-01", "LED desk lamp", 45.00m),
        ("STAND-01", "Laptop stand", 32.00m),
        ("ARM-01", "Monitor arm", 79.00m),
        ("CHAIR-01", "Office chair", 299.00m),
        ("DESK-01", "Standing desk", 449.00m),
        ("MAT-01", "Desk mat", 19.90m),
        ("SSD-1TB", "Portable SSD 1 TB", 109.00m),
        ("SSD-2TB", "Portable SSD 2 TB", 189.00m),
        ("CARD-128", "Memory card 128 GB", 17.50m),
        ("CHRG-65", "65 W charger", 42.00m),
        ("BANK-20", "Power bank 20000 mAh", 49.00m),
        ("CABLE-C2", "USB-C cable, 2 m", 12.99m),
        ("BAG-15", "15-inch laptop backpack", 69.00m),
        ("NOTE-A5", "Dotted notebook A5", 8.50m)
    ];

    public static async Task SeedCatalogAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using AsyncServiceScope scope = services.CreateAsyncScope();
        CatalogDbContext dbContext = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();

        if (await dbContext.Products.AnyAsync(cancellationToken))
        {
            return;
        }

        for (int number = 0; number < Products.Length; number++)
        {
            (string sku, string name, decimal price) = Products[number];

            dbContext.Products.Add(Product.Create(sku, name, $"{name} from the sample catalogue.", new Price(price)).Value);
            dbContext.ProductImages.Add(ProductImage.Create(sku, SeedImage.Png(number)).Value);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
