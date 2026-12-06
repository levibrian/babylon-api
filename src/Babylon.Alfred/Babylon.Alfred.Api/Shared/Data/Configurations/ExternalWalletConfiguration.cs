using Babylon.Alfred.Api.Shared.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Babylon.Alfred.Api.Shared.Data.Configurations;

public class ExternalWalletConfiguration : IEntityTypeConfiguration<ExternalWallet>
{
    public void Configure(EntityTypeBuilder<ExternalWallet> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).ValueGeneratedOnAdd();
        entity.Property(e => e.UserId).IsRequired();
        entity.Property(e => e.Address).IsRequired();
        entity.Property(e => e.Chain).IsRequired();
        entity.Property(e => e.Label).IsRequired();
        entity.Property(e => e.IsActive).IsRequired();
        entity.Property(e => e.CreatedAt).IsRequired();

        entity.HasIndex(e => new { e.UserId, e.Address, e.Chain })
            .IsUnique();

        entity.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.ToTable("external_wallets");
    }
}
