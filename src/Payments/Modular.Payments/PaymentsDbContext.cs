using Microsoft.EntityFrameworkCore;
using Modular.Common;
using Modular.Payments.Models;

namespace Modular.Payments;

public sealed class PaymentsDbContext : DbContext
{
    internal const string Schema = "Payments";

    public PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : base(options)
    {
    }

    public DbSet<Payment> Payments { get; set; }
    public DbSet<OutboxMessage> OutboxMessages { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.ApplyConfiguration(new OutputMessageConfiguration());

        modelBuilder.Entity<Payment>(builder =>
        {
            builder.HasKey(p => p.Id);
            builder.Property(p => p.Id).ValueGeneratedNever();
            builder.Property<uint>("Version").IsRowVersion();
            builder.Property(p => p.Amount).HasPrecision(18, 2);
            builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            builder.Property(p => p.RefundStatus).HasConversion<string>().HasMaxLength(20);
            builder.Property(p => p.NextCall).HasConversion<string>().HasMaxLength(20);
            builder.Property(p => p.GatewayPaymentId).HasMaxLength(255);
            builder.Property(p => p.GatewayRefundId).HasMaxLength(255);

            builder.HasIndex(p => p.OrderId).IsUnique();
            builder.HasIndex(p => p.GatewayPaymentId).IsUnique();
            builder.HasIndex(p => new { p.NextCall, p.NextCallAt });
            builder.HasIndex(p => p.RefundStatus);

            builder.ToTable("Payments");
        });
    }
}
