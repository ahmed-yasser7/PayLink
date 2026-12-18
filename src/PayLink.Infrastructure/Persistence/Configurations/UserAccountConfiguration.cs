using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using PayLink.Domain.Accounts;

namespace PayLink.Infrastructure.Persistence.Configurations;

public sealed class UserAccountConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public const string PhoneIndex = "ux_user_account_phone";

    public void Configure(EntityTypeBuilder<UserAccount> builder)
    {
        builder.ToTable("user_account");
        builder.HasKey(a => a.UserId);

        // HiLo: the id is known as soon as the account is added, so the customer's wallet can point at it
        // and account, profile and wallet are written in one SaveChanges.
        builder.Property(a => a.UserId).HasColumnName("user_id").UseHiLo("user_account_hilo");

        builder.Property(a => a.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.FullName).HasColumnName("full_name").HasMaxLength(UserAccount.MaxFullNameLength);
        builder.Property(a => a.Phone).HasColumnName("phone").HasMaxLength(20);
        builder.Property(a => a.Email).HasColumnName("email").HasMaxLength(UserAccount.MaxEmailLength);
        builder.Property(a => a.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.CreatedAt).HasColumnName("created_at");

        builder.HasIndex(a => a.Phone).IsUnique().HasDatabaseName(PhoneIndex);

        builder.HasOne(a => a.CustomerProfile)
            .WithOne()
            .HasForeignKey<CustomerProfile>(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CustomerProfileConfiguration : IEntityTypeConfiguration<CustomerProfile>
{
    public void Configure(EntityTypeBuilder<CustomerProfile> builder)
    {
        builder.ToTable("customer_profile");
        builder.HasKey(p => p.UserId);
        builder.Property(p => p.UserId).HasColumnName("user_id").ValueGeneratedNever();
        builder.Property(p => p.VerificationLevel).HasColumnName("verification_level")
            .HasConversion<string>().HasMaxLength(16);
        builder.Property(p => p.VerifiedAt).HasColumnName("verified_at");
    }
}