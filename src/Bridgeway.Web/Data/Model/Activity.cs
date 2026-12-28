using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Bridgeway.Web.Data.Model;

[Table("AiDailyUsage", Schema = "core")]
public sealed class AiDailyUsage
{
    [Key] public DateOnly Day { get; set; }
    public long Requests { get; set; }
    public long Failures { get; set; }
    public long DurationMs { get; set; }
    public long Tokens { get; set; }
    public long MeteredRequests { get; set; }
}

[Table("FailedChange", Schema = "core")]
public sealed class FailedChange
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid ActorId { get; set; }
    [MaxLength(240)] public required string Operation { get; set; }
    public Guid? RecordId { get; set; }
    public int Status { get; set; }
}
