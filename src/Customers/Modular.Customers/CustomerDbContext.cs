using Microsoft.EntityFrameworkCore;
using Modular.Common;
using Modular.Common.User.Configuration;
using Modular.Customers.Models;

namespace Modular.Customers;

public sealed class CustomerDbContext : DbContext
{
    internal static readonly string Schema = "Users";

    public CustomerDbContext(DbContextOptions<CustomerDbContext> options) : base(options)
    {
    }

    public DbSet<Customer> Customers { get; set; }
    public DbSet<OutboxMessage> OutboxMessages { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.ApplyConfiguration(new OutputMessageConfiguration());

        modelBuilder.Entity<OutboxMessage>()
            .Property(m => m.Content)
            .HasMaxLength(-1);

        modelBuilder.Entity<Customer>(builder =>
        {
            builder.HasKey(c => c.Id);

            builder.Property(c => c.Version)
                .IsConcurrencyToken();

            builder.ComplexProperty(c => c.FullName, buildAction =>
            {
                buildAction.Property(o => o.FirstName)
                    .HasColumnName("FirstName")
                    .HasMaxLength(FullNameConfiguration.FirstNameLength)
                    .IsRequired();

                buildAction.Property(o => o.LastName)
                    .HasColumnName("LastName")
                    .HasMaxLength(FullNameConfiguration.LastNameLength)
                    .IsRequired();

                buildAction.Property(o => o.MiddleName)
                    .HasColumnName("MiddleName")
                    .HasMaxLength(FullNameConfiguration.MiddleNameLength)
                    .IsRequired(false);

                buildAction.IsRequired();
            });

            builder.ComplexProperty(c => c.ShippingAddress, buildAction =>
            {
                buildAction.Property(o => o.City)
                    .HasColumnName("ShippingCity")
                    .HasMaxLength(AddressConfiguration.CityMaxLength)
                    .IsRequired();

                buildAction.Property(o => o.Street)
                    .HasColumnName("ShippingStreet")
                    .HasMaxLength(AddressConfiguration.StreetMaxLength)
                    .IsRequired();

                buildAction.Property(o => o.State)
                    .HasColumnName("ShippingState")
                    .HasMaxLength(AddressConfiguration.StateMaxLength)
                    .IsRequired();

                buildAction.Property(o => o.Zip)
                    .HasColumnName("ShippingZip")
                    .HasMaxLength(AddressConfiguration.ZipMaxLength)
                    .IsRequired();

                buildAction.IsRequired();
            });

            builder.Property(c => c.Email)
                .HasMaxLength(ContactConfiguration.EmailMaxLength)
                .IsRequired();

            builder.Property(c => c.Phone)
                .HasMaxLength(ContactConfiguration.PhoneMaxLength);

            builder.ToTable("Customers"); // Define the table name and schema
        });

    }
}

