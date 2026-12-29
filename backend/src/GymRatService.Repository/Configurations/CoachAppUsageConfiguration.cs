using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GymRatService.Repository.Configurations;

public class CoachAppUsageConfiguration : IEntityTypeConfiguration<CoachAppUsage>
{
    public void Configure(EntityTypeBuilder<CoachAppUsage> builder)
    {
        builder.ToTable("CoachAppUsages");

        builder.HasKey(usage => usage.Id);

        builder.Property(usage => usage.Id).ValueGeneratedOnAdd().HasDefaultValueSql("uuid_generate_v7()");

        builder.Property(usage => usage.Day).IsRequired();

        builder.Property(usage => usage.CallCount).IsRequired();

        builder.Property(usage => usage.MinuteStartedAt).IsRequired();

        builder.Property(usage => usage.MinuteCalls).IsRequired();

        builder.Property(usage => usage.Version).IsRequired();

        builder.HasIndex(usage => usage.Day).IsUnique();
    }
}
