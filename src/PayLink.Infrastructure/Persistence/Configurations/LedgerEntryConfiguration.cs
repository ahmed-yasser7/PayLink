using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.Infrastructure.Persistence.Configurations;

public sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public const string ReferenceIndex = "ux_ledger_entry_reference";

    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("ledger_entry");
        builder.HasKey(e => e.EntryId);
        builder.Property(e => e.EntryId).HasColumnName("entry_id");
        builder.Property(e => e.WalletId).HasColumnName("wallet_id");
        builder.Property(e => e.EntryType).HasColumnName("entry_type").HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.Direction).HasColumnName("direction").HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.Bucket).HasColumnName("balance_bucket").HasConversion<string>().HasMaxLength(16);

        builder.Property(e => e.Amount)
            .HasConversion(m => m.Amount, v => Money.Egp(v))
            .HasColumnName("amount")
            .HasColumnType("decimal(18,2)");
        builder.Property(e => e.BalanceAfter)
            .HasConversion(m => m.Amount, v => Money.Egp(v))
            .HasColumnName("balance_after")
            .HasColumnType("decimal(18,2)");

        builder.Property(e => e.ReferenceId).HasColumnName("reference").HasMaxLength(64).IsRequired();
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");

        builder.HasIndex(e => new { e.WalletId, e.EntryType, e.Bucket, e.ReferenceId })
            .IsUnique()
            .HasDatabaseName(ReferenceIndex);
    }
}