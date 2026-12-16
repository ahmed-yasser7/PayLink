using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using PayLink.Domain.Payments;

namespace PayLink.Infrastructure.Persistence.Configurations;

public sealed class PaymentStatusHistoryConfiguration : IEntityTypeConfiguration<PaymentStatusHistory>
{
    public const string SequenceIndex = "ux_payment_status_history_sequence";

    public void Configure(EntityTypeBuilder<PaymentStatusHistory> builder)
    {
        builder.ToTable("payment_status_history");
        builder.Property<Guid>("Id").HasColumnName("history_id").ValueGeneratedOnAdd();
        builder.HasKey("Id");
        builder.Property<Guid>("PaymentId").HasColumnName("payment_id");
        builder.Property<int>("Sequence").HasColumnName("sequence");
        builder.Property(h => h.From).HasColumnName("from_status").HasConversion<string>().HasMaxLength(32);
        builder.Property(h => h.To).HasColumnName("to_status").HasConversion<string>().HasMaxLength(32);
        builder.Property(h => h.Reason).HasColumnName("reason").HasMaxLength(500);
        builder.Property(h => h.OccurredAt).HasColumnName("changed_at");

        builder.HasIndex("PaymentId", "Sequence").IsUnique().HasDatabaseName(SequenceIndex);
    }
}