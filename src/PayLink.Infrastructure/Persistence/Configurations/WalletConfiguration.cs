using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.Infrastructure.Persistence.Configurations;

public sealed class WalletConfiguration : IEntityTypeConfiguration<Wallet>
{
    public const long SystemWalletId = 1;

    public void Configure(EntityTypeBuilder<Wallet> builder)
    {
        builder.ToTable("wallet");
        builder.HasKey(w => w.WalletId);
        builder.Property(w => w.WalletId).HasColumnName("wallet_id");
        builder.Property(w => w.OwnerAccountId).HasColumnName("owner_user_id");
        builder.Property(w => w.OwnerType).HasColumnName("owner_type").HasConversion<string>().HasMaxLength(16);

        builder.Property(w => w.AvailableBalance)
            .HasConversion(m => m.Amount, v => Money.Egp(v))
            .HasColumnName("available_balance")
            .HasColumnType("decimal(18,2)");
        builder.Property(w => w.HeldBalance)
            .HasConversion(m => m.Amount, v => Money.Egp(v))
            .HasColumnName("held_balance")
            .HasColumnType("decimal(18,2)");

        builder.Property<byte[]>("RowVersion").HasColumnName("row_version").IsRowVersion();

        builder.HasMany(w => w.Entries).WithOne().HasForeignKey(e => e.WalletId).IsRequired();
        builder.Navigation(w => w.Entries).HasField("_entries").UsePropertyAccessMode(PropertyAccessMode.Field);

        // The SYSTEM wallet receives fee income (ADR-003 rule 5), seeded by the migration.
        builder.HasData(new
        {
            WalletId = SystemWalletId,
            OwnerAccountId = 0L,
            OwnerType = WalletOwnerType.System,
            AvailableBalance = Money.Zero,
            HeldBalance = Money.Zero
        });
    }
}