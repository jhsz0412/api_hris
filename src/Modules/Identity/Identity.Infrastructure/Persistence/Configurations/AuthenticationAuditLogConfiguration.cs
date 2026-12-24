using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class AuthenticationAuditLogConfiguration : IEntityTypeConfiguration<AuthenticationAuditLog>
{
    public void Configure(EntityTypeBuilder<AuthenticationAuditLog> b)
    {
        b.HasIndex(x => new { x.OccurredAtUtc, x.Id });
        b.Property(x => x.EventType).HasMaxLength(128);
        b.Property(x => x.Outcome).HasMaxLength(24);
        b.Property(x => x.ReasonCode).HasMaxLength(128);
        b.Property(x => x.CorrelationId).HasMaxLength(64);
        b.Property(x => x.IpAddress).HasMaxLength(45);
        b.Property(x => x.UserAgent).HasMaxLength(256);
        b.Property(x => x.Metadata).HasMaxLength(1024);
        b.ToTable(t => t.UseSqlOutputClause(false));
    }
}
