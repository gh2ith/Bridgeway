using Bridgeway.Web.Data.Model;
using Bridgeway.Web.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Bridgeway.Web.Data;

/// <summary>
/// The Bridgeway database: the 29 compact tables plus the 4 sign-in tables in the <c>identity</c> schema.
/// The model is code-first: the entity classes and configurations in <c>Data/Model</c> and the sign-in
/// setup below are the source of truth for the schema.
/// </summary>
public sealed class BridgewayDbContext(DbContextOptions<BridgewayDbContext> options) : IdentityUserContext<BridgewayUser, Guid>(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Supervisor> Supervisors => Set<Supervisor>();
    public DbSet<AcademicAssignment> AcademicAssignments => Set<AcademicAssignment>();
    public DbSet<Partnership> Partnerships => Set<Partnership>();
    public DbSet<FileAsset> FileAssets => Set<FileAsset>();
    public DbSet<AiDailyUsage> AiUsage => Set<AiDailyUsage>();
    public DbSet<FailedChange> FailedChanges => Set<FailedChange>();
    public DbSet<History> Histories => Set<History>();
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<CollegeAvailability> CollegeAvailabilities => Set<CollegeAvailability>();
    public DbSet<ListingCollege> ListingColleges => Set<ListingCollege>();
    public DbSet<Application> Applications => Set<Application>();
    public DbSet<Placement> Placements => Set<Placement>();
    public DbSet<PlacementWeek> PlacementWeeks => Set<PlacementWeek>();
    public DbSet<PlacementEndRequest> PlacementEndRequests => Set<PlacementEndRequest>();
    public DbSet<WeeklyReport> WeeklyReports => Set<WeeklyReport>();
    public DbSet<WorkTask> WorkTasks => Set<WorkTask>();
    public DbSet<TaskSubmission> TaskSubmissions => Set<TaskSubmission>();
    public DbSet<Evaluation> Evaluations => Set<Evaluation>();
    public DbSet<CompletionReturn> CompletionReturns => Set<CompletionReturn>();
    public DbSet<QrSession> QrSessions => Set<QrSession>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<CorrectionRequest> CorrectionRequests => Set<CorrectionRequest>();
    public DbSet<Meeting> Meetings => Set<Meeting>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketEntry> TicketEntries => Set<TicketEntry>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<CvMatchRun> CvMatchRuns => Set<CvMatchRun>();
    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BridgewayDbContext).Assembly);

        // Sign-in tables live in their own schema. No Identity roles: UserAccount.Role is the only role.
        modelBuilder.Entity<BridgewayUser>(user =>
        {
            user.ToTable("User", "identity");
            user.Property(u => u.MustChangePassword).HasDefaultValue(false);
            // One sign-in record per account, sharing the account's id.
            user.HasOne<UserAccount>().WithOne().HasForeignKey<BridgewayUser>(u => u.Id)
                .HasPrincipalKey<UserAccount>(a => a.UserId).HasConstraintName("FK_User_Id_UserAccount").OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaim", "identity");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogin", "identity");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("UserToken", "identity");

        // Deletes and key updates never cascade in the 29 compact tables. Records are closed or archived
        // instead. The sign-in tables keep Identity's own rules, so they are left alone here.
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes()
                     .Where(entity => entity.ClrType.Namespace == typeof(Organization).Namespace)
                     .SelectMany(entity => entity.GetForeignKeys()))
        {
            foreignKey.DeleteBehavior = DeleteBehavior.NoAction;
        }
    }
}
