using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.Infrastructure.Persistence.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public const string IdempotencyIndex = "ux_payment_customer_idempotency";

    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payment");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("payment_id").ValueGeneratedNever();
        builder.Property(p => p.CustomerUserId).HasColumnName("customer_id");
        builder.Property(p => p.BillerCode).HasColumnName("biller_code").HasMaxLength(32).IsRequired();
        builder.Property(p => p.Reference).HasColumnName("reference_no").HasMaxLength(64).IsRequired();
        builder.Property(p => p.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(100).IsRequired();

        builder.Property(p => p.BillAmount)
            .HasConversion(m => m.Amount, v => Money.Egp(v))
            .HasColumnName("amount")
            .HasColumnType("decimal(18,2)");
        builder.Property(p => p.Fee)
            .HasConversion(m => m.Amount, v => Money.Egp(v))
            .HasColumnName("fee_amount")
            .HasColumnType("decimal(18,2)");

        builder.Ignore(p => p.Total);
        builder.Ignore(p => p.Status);
        builder.Property<string>("PersistedStatus").HasColumnName("status").HasMaxLength(32).IsRequired();
        builder.Property<byte[]>("RowVersion").HasColumnName("row_version").IsRowVersion();

        builder.HasIndex(p => p.Reference).IsUnique().HasDatabaseName("ux_payment_reference");
        builder.HasIndex(p => new { p.CustomerUserId, p.IdempotencyKey }).IsUnique().HasDatabaseName(IdempotencyIndex);

        builder.HasMany(p => p.History).WithOne().HasForeignKey("PaymentId").IsRequired();
        builder.Navigation(p => p.History).HasField("_history").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}