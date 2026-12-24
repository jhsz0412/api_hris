using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class UserPasswordCredentialConfiguration : IEntityTypeConfiguration<UserPasswordCredential>
{
    public void Configure(EntityTypeBuilder<UserPasswordCredential> b)
    {
        b.ToTable("UserPasswordCredentials");
        b.HasKey(x => x.UserId);
        b.Property(x => x.UserId).ValueGeneratedNever();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
