using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopFloor.Domain.MachineEvents;
using ShopFloor.Domain.Machines;

namespace ShopFloor.Api.Data.Configurations;

internal sealed class MachineEventConfiguration : IEntityTypeConfiguration<MachineEvent>
{
    private const int TypeMaxLength = 20;

    public void Configure(EntityTypeBuilder<MachineEvent> builder)
    {
        builder.ToTable("machine_events");

        // The sender assigns the id, so the primary key also rejects an event delivered twice
        builder.HasKey(e => e.Id).HasName(DatabaseConstraints.MachineEventPrimaryKey);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.HasOne<Machine>()
            .WithMany()
            .HasForeignKey(e => e.MachineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.Type)
            .HasConversion<string>()
            .HasMaxLength(TypeMaxLength)
            .IsRequired();

        builder.Property(e => e.OccurredAt).IsRequired();
        builder.Property(e => e.ReceivedAt).IsRequired();

        // Events are read per machine and time range
        builder.HasIndex(e => new { e.MachineId, e.OccurredAt });
    }
}
