using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bridgeway.Web.Data.Model;

/// <summary>Company assignment with its current instructions. Edits are logged in History; a removed task stays on record.</summary>
public sealed class WorkTask
{
    public Guid TaskId { get; set; }
    public Guid WeekId { get; set; }
    public string Title { get; set; } = default!;
    public string? Instructions { get; set; }
    public DateOnly? DueDate { get; set; }
    public int Revision { get; set; } = 1;
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? RemovedAt { get; set; }
}

internal sealed class WorkTaskConfiguration : IEntityTypeConfiguration<WorkTask>
{
    public void Configure(EntityTypeBuilder<WorkTask> builder)
    {
        builder.ToTable("Task", "training", t =>
        {
            t.HasCheckConstraint("CK_Task_Revision", "[Revision]>0");
        });
        builder.HasKey("TaskId").HasName("PK_Task");
        builder.Property<Guid>("TaskId").HasColumnType("uniqueidentifier").IsRequired().HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property<Guid>("WeekId").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<string>("Title").HasColumnType("nvarchar(120)").IsRequired();
        builder.Property<string?>("Instructions").HasColumnType("nvarchar(2000)");
        builder.Property<DateOnly?>("DueDate").HasColumnType("date");
        builder.Property<int>("Revision").HasColumnType("int").IsRequired().HasDefaultValueSql("1");
        builder.Property<Guid>("CreatedBy").HasColumnType("uniqueidentifier").IsRequired();
        builder.Property<DateTime>("CreatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime>("UpdatedAt").HasColumnType("datetime2(3)").IsRequired().HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property<DateTime?>("RemovedAt").HasColumnType("datetime2(3)");
        builder.HasIndex(new[] { "WeekId" }, "IX_Task_WeekId").HasDatabaseName("IX_Task_WeekId");
        builder.HasIndex(new[] { "CreatedBy" }, "IX_Task_CreatedBy").HasDatabaseName("IX_Task_CreatedBy");
        builder.HasOne<PlacementWeek>().WithMany().HasForeignKey("WeekId").HasPrincipalKey("WeekId").HasConstraintName("FK_Task_WeekId").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<UserAccount>().WithMany().HasForeignKey("CreatedBy").HasPrincipalKey("UserId").HasConstraintName("FK_Task_CreatedBy").IsRequired(true).OnDelete(DeleteBehavior.NoAction);
    }
}
