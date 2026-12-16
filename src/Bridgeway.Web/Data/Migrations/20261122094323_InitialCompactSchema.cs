using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bridgeway.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCompactSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "core");

            migrationBuilder.EnsureSchema(
                name: "recruitment");

            migrationBuilder.EnsureSchema(
                name: "attendance");

            migrationBuilder.EnsureSchema(
                name: "learning");

            migrationBuilder.EnsureSchema(
                name: "ai");

            migrationBuilder.EnsureSchema(
                name: "training");

            migrationBuilder.EnsureSchema(
                name: "meetings");

            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.EnsureSchema(
                name: "commerce");

            migrationBuilder.EnsureSchema(
                name: "support");

            migrationBuilder.CreateTable(
                name: "Course",
                schema: "learning",
                columns: table => new
                {
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    Slug = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Course'"),
                    Title = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(4000)", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(19,4)", nullable: false),
                    Currency = table.Column<string>(type: "char(3)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Draft'"),
                    LessonsJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    IncludedCoursesJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    ContentRevision = table.Column<int>(type: "int", nullable: false, defaultValueSql: "1"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Course", x => x.CourseId);
                    table.UniqueConstraint("UQ_Course_Slug", x => x.Slug);
                    table.CheckConstraint("CK_Course_Bundle", "([Kind]=N'Course' AND [IncludedCoursesJson]=N'[]') OR ([Kind]=N'Bundle' AND JSON_PATH_EXISTS([IncludedCoursesJson], '$[0]')=1)");
                    table.CheckConstraint("CK_Course_IncludedCoursesJson", "ISJSON([IncludedCoursesJson], ARRAY)=1");
                    table.CheckConstraint("CK_Course_Kind", "[Kind] IN (N'Course', N'Bundle')");
                    table.CheckConstraint("CK_Course_LessonsJson", "ISJSON([LessonsJson], ARRAY)=1");
                    table.CheckConstraint("CK_Course_Price", "[Price]>=0 AND [ContentRevision]>0");
                    table.CheckConstraint("CK_Course_Status", "[Status] IN (N'Draft', N'Published', N'Retired')");
                });

            migrationBuilder.CreateTable(
                name: "Organization",
                schema: "core",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    Kind = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", nullable: false),
                    ReferenceCode = table.Column<string>(type: "nvarchar(40)", nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    Address = table.Column<string>(type: "nvarchar(300)", nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(30)", nullable: true),
                    Website = table.Column<string>(type: "nvarchar(300)", nullable: true),
                    Industry = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    About = table.Column<string>(type: "nvarchar(4000)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Active'"),
                    RequiredHours = table.Column<int>(type: "int", nullable: true),
                    MinimumWeeks = table.Column<int>(type: "int", nullable: true),
                    MaximumWeeklyHours = table.Column<int>(type: "int", nullable: true),
                    ProgramUpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Organization", x => x.OrganizationId);
                    table.UniqueConstraint("UQ_Organization_Kind", x => new { x.OrganizationId, x.Kind });
                    table.UniqueConstraint("UQ_Organization_Reference", x => x.ReferenceCode);
                    table.CheckConstraint("CK_Organization_Kind", "[Kind] IN (N'College', N'Company')");
                    table.CheckConstraint("CK_Organization_Program", "([Kind]=N'College' AND [ProgramUpdatedAt] IS NOT NULL AND [RequiredHours] BETWEEN 1 AND 8736 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168)) OR ([Kind]=N'Company' AND [RequiredHours] IS NULL AND [MinimumWeeks] IS NULL AND [MaximumWeeklyHours] IS NULL AND [ProgramUpdatedAt] IS NULL)");
                    table.CheckConstraint("CK_Organization_Status", "[Status] IN (N'Active', N'Inactive')");
                });

            migrationBuilder.CreateTable(
                name: "Supervisor",
                schema: "core",
                columns: table => new
                {
                    SupervisorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeKind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'College'"),
                    Role = table.Column<string>(type: "nvarchar(20)", nullable: false, defaultValueSql: "N'Supervisor'"),
                    StaffNumber = table.Column<string>(type: "nvarchar(80)", nullable: false),
                    AcademicTitle = table.Column<string>(type: "nvarchar(20)", nullable: false),
                    Faculty = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    Department = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    Office = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    OfficeHours = table.Column<string>(type: "nvarchar(300)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    IsRestricted = table.Column<bool>(type: "bit", nullable: false, defaultValueSql: "0"),
                    VisibilityUpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Supervisor", x => x.SupervisorId);
                    table.UniqueConstraint("UQ_Supervisor_Scope", x => new { x.SupervisorId, x.CollegeId });
                    table.UniqueConstraint("UQ_Supervisor_Staff", x => new { x.CollegeId, x.StaffNumber });
                    table.UniqueConstraint("UQ_Supervisor_User", x => x.UserId);
                    table.CheckConstraint("CK_Supervisor_CollegeKind", "[CollegeKind] IN (N'College')");
                    table.CheckConstraint("CK_Supervisor_Role", "[Role] IN (N'Supervisor')");
                    table.ForeignKey(
                        name: "FK_Supervisor_CollegeId_CollegeKind",
                        columns: x => new { x.CollegeId, x.CollegeKind },
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumns: new[] { "OrganizationId", "Kind" });
                });

            migrationBuilder.CreateTable(
                name: "UserAccount",
                schema: "core",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Role = table.Column<string>(type: "nvarchar(20)", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(30)", nullable: true),
                    JobTitle = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    ExternalAuthSubject = table.Column<string>(type: "nvarchar(256)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Active'"),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    PreferencesJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'{}'"),
                    SeenJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'{}'")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserAccount", x => x.UserId);
                    table.UniqueConstraint("UQ_UserAccount_Email", x => x.Email);
                    table.CheckConstraint("CK_UserAccount_OrganizationRole", "([Role]=N'PlatformAdmin' AND [OrganizationId] IS NULL) OR ([Role]<>N'PlatformAdmin' AND [OrganizationId] IS NOT NULL)");
                    table.CheckConstraint("CK_UserAccount_PreferencesJson", "ISJSON([PreferencesJson], OBJECT)=1");
                    table.CheckConstraint("CK_UserAccount_Role", "[Role] IN (N'PlatformAdmin', N'CollegeAdmin', N'CompanyAdmin', N'Student', N'Supervisor')");
                    table.CheckConstraint("CK_UserAccount_SeenJson", "ISJSON([SeenJson], OBJECT)=1");
                    table.CheckConstraint("CK_UserAccount_Status", "[Status] IN (N'Active', N'Suspended')");
                    table.ForeignKey(
                        name: "FK_UserAccount_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_UserAccount_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumn: "OrganizationId");
                });

            migrationBuilder.CreateTable(
                name: "History",
                schema: "core",
                columns: table => new
                {
                    HistoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    HistoryNumber = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EntityType = table.Column<string>(type: "nvarchar(24)", nullable: false),
                    EntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(48)", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", nullable: true),
                    DetailsJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'{}'"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_History", x => x.HistoryId);
                    table.CheckConstraint("CK_History_Action", "LEN(TRIM([Action]))>0");
                    table.CheckConstraint("CK_History_DetailsJson", "ISJSON([DetailsJson], OBJECT)=1");
                    table.CheckConstraint("CK_History_EntityType", "[EntityType] IN (N'Account', N'Assignment', N'Partnership', N'Listing', N'Application', N'Placement', N'Week', N'Task', N'Report', N'Evaluation', N'Attendance', N'Meeting', N'Order', N'Notification')");
                    table.ForeignKey(
                        name: "FK_History_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "Listing",
                schema: "recruitment",
                columns: table => new
                {
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyKind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Company'"),
                    Title = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    CategoryLabel = table.Column<string>(type: "nvarchar(100)", nullable: true),
                    City = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    WorkplaceMode = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Capacity = table.Column<int>(type: "int", nullable: false),
                    ApplicationDeadline = table.Column<DateOnly>(type: "date", nullable: false),
                    SkillsJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    PrerequisitesJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    QuestionsJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    ScheduleJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ContentRevision = table.Column<int>(type: "int", nullable: false, defaultValueSql: "1"),
                    Status = table.Column<string>(type: "nvarchar(20)", nullable: false, defaultValueSql: "N'Pending review'"),
                    DecidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    DecisionReason = table.Column<string>(type: "nvarchar(2000)", nullable: true),
                    DeletedFromStatus = table.Column<string>(type: "nvarchar(20)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Listing", x => x.ListingId);
                    table.UniqueConstraint("UQ_Listing_Scope", x => new { x.ListingId, x.CompanyId });
                    table.CheckConstraint("CK_Listing_Bounds", "[Capacity] BETWEEN 1 AND 500 AND [ContentRevision]>0");
                    table.CheckConstraint("CK_Listing_CompanyKind", "[CompanyKind] IN (N'Company')");
                    table.CheckConstraint("CK_Listing_Description_Length", "DATALENGTH([Description])<=12000");
                    table.CheckConstraint("CK_Listing_PrerequisitesJson", "ISJSON([PrerequisitesJson], ARRAY)=1");
                    table.CheckConstraint("CK_Listing_QuestionsJson", "ISJSON([QuestionsJson], ARRAY)=1");
                    table.CheckConstraint("CK_Listing_Reason", "[Status] NOT IN (N'Rejected',N'Paused') OR (NULLIF(LTRIM(RTRIM([DecisionReason])),N'') IS NOT NULL AND [DecidedBy] IS NOT NULL AND [DecidedAt] IS NOT NULL)");
                    table.CheckConstraint("CK_Listing_ScheduleJson", "ISJSON([ScheduleJson], ARRAY)=1");
                    table.CheckConstraint("CK_Listing_SchedulePresent", "JSON_PATH_EXISTS([ScheduleJson], '$[0]')=1");
                    table.CheckConstraint("CK_Listing_SkillsJson", "ISJSON([SkillsJson], ARRAY)=1");
                    table.CheckConstraint("CK_Listing_Status", "[Status] IN (N'Pending review', N'Published', N'Rejected', N'Paused', N'Deleted')");
                    table.CheckConstraint("CK_Listing_WorkplaceMode", "[WorkplaceMode] IN (N'On-site', N'Hybrid', N'Remote')");
                    table.ForeignKey(
                        name: "FK_Listing_CompanyId_CompanyKind",
                        columns: x => new { x.CompanyId, x.CompanyKind },
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumns: new[] { "OrganizationId", "Kind" });
                    table.ForeignKey(
                        name: "FK_Listing_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_Listing_DecidedBy",
                        column: x => x.DecidedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "Notification",
                schema: "notifications",
                columns: table => new
                {
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    RecipientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    TemplateKey = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(4000)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Pending'"),
                    IdempotencyKey = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false, defaultValueSql: "0"),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    ProviderMessageId = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    FailureReason = table.Column<string>(type: "nvarchar(1000)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    ReadAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notification", x => x.NotificationId);
                    table.UniqueConstraint("UQ_Notification_Idempotency", x => new { x.RecipientId, x.Channel, x.IdempotencyKey });
                    table.CheckConstraint("CK_Notification_Attempts", "[AttemptCount]>=0 AND ([Status] NOT IN (N'Attempted',N'Delivered',N'Failed') OR ([AttemptCount]>0 AND [LastAttemptAt] IS NOT NULL))");
                    table.CheckConstraint("CK_Notification_Channel", "[Channel] IN (N'InApp', N'Email')");
                    table.CheckConstraint("CK_Notification_Status", "[Status] IN (N'Pending', N'Attempted', N'Delivered', N'Failed', N'Cancelled')");
                    table.ForeignKey(
                        name: "FK_Notification_RecipientId",
                        column: x => x.RecipientId,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "Partnership",
                schema: "core",
                columns: table => new
                {
                    PartnershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    CollegeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeKind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'College'"),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyKind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Company'"),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Active'"),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Partnership", x => x.PartnershipId);
                    table.UniqueConstraint("UQ_Partnership_Pair", x => new { x.CollegeId, x.CompanyId });
                    table.CheckConstraint("CK_Partnership_CollegeKind", "[CollegeKind] IN (N'College')");
                    table.CheckConstraint("CK_Partnership_CompanyKind", "[CompanyKind] IN (N'Company')");
                    table.CheckConstraint("CK_Partnership_Status", "[Status] IN (N'Active', N'Inactive')");
                    table.ForeignKey(
                        name: "FK_Partnership_CollegeId_CollegeKind",
                        columns: x => new { x.CollegeId, x.CollegeKind },
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumns: new[] { "OrganizationId", "Kind" });
                    table.ForeignKey(
                        name: "FK_Partnership_CompanyId_CompanyKind",
                        columns: x => new { x.CompanyId, x.CompanyKind },
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumns: new[] { "OrganizationId", "Kind" });
                    table.ForeignKey(
                        name: "FK_Partnership_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "PurchaseOrder",
                schema: "commerce",
                columns: table => new
                {
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    BuyerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", nullable: false, defaultValueSql: "N'Pending'"),
                    Currency = table.Column<string>(type: "char(3)", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(19,4)", nullable: false),
                    RefundedAmount = table.Column<decimal>(type: "decimal(19,4)", nullable: false, defaultValueSql: "0"),
                    CheckoutKey = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    ItemsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    ProviderPaymentId = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    PaidAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrder", x => x.OrderId);
                    table.UniqueConstraint("UQ_PurchaseOrder_Checkout", x => new { x.BuyerId, x.CheckoutKey });
                    table.CheckConstraint("CK_PurchaseOrder_Amounts", "[TotalAmount]>=0 AND [RefundedAmount] BETWEEN 0 AND [TotalAmount]");
                    table.CheckConstraint("CK_PurchaseOrder_ItemsJson", "ISJSON([ItemsJson], ARRAY)=1");
                    table.CheckConstraint("CK_PurchaseOrder_ItemsPresent", "JSON_PATH_EXISTS([ItemsJson], '$[0]')=1");
                    table.CheckConstraint("CK_PurchaseOrder_Payment", "([Status] IN (N'Paid',N'Partially refunded',N'Refunded') AND [Provider] IS NOT NULL AND [ProviderPaymentId] IS NOT NULL AND [PaidAt] IS NOT NULL) OR [Status] NOT IN (N'Paid',N'Partially refunded',N'Refunded')");
                    table.CheckConstraint("CK_PurchaseOrder_Refund", "([Status]=N'Partially refunded' AND [RefundedAmount]>0 AND [RefundedAmount]<[TotalAmount]) OR ([Status]=N'Refunded' AND [RefundedAmount]=[TotalAmount]) OR ([Status] NOT IN (N'Partially refunded',N'Refunded') AND [RefundedAmount]=0)");
                    table.CheckConstraint("CK_PurchaseOrder_Status", "[Status] IN (N'Pending', N'Paid', N'Partially refunded', N'Refunded', N'Failed', N'Cancelled')");
                    table.ForeignKey(
                        name: "FK_PurchaseOrder_BuyerId",
                        column: x => x.BuyerId,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "CollegeAvailability",
                schema: "recruitment",
                columns: table => new
                {
                    CollegeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeKind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'College'"),
                    IsPaused = table.Column<bool>(type: "bit", nullable: false, defaultValueSql: "0"),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CollegeAvailability", x => new { x.CollegeId, x.ListingId });
                    table.CheckConstraint("CK_CollegeAvailability_CollegeKind", "[CollegeKind] IN (N'College')");
                    table.ForeignKey(
                        name: "FK_CollegeAvailability_CollegeId_CollegeKind",
                        columns: x => new { x.CollegeId, x.CollegeKind },
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumns: new[] { "OrganizationId", "Kind" });
                    table.ForeignKey(
                        name: "FK_CollegeAvailability_ListingId",
                        column: x => x.ListingId,
                        principalSchema: "recruitment",
                        principalTable: "Listing",
                        principalColumn: "ListingId");
                    table.ForeignKey(
                        name: "FK_CollegeAvailability_UpdatedBy",
                        column: x => x.UpdatedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "AcademicAssignment",
                schema: "core",
                columns: table => new
                {
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupervisorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    EndedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    EndedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademicAssignment", x => x.AssignmentId);
                    table.CheckConstraint("CK_AcademicAssignment_End", "([EndedAt] IS NULL AND [EndedBy] IS NULL) OR ([EndedAt] IS NOT NULL AND [EndedBy] IS NOT NULL AND [EndedAt]>=[AssignedAt])");
                    table.ForeignKey(
                        name: "FK_AcademicAssignment_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_AcademicAssignment_EndedBy",
                        column: x => x.EndedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_AcademicAssignment_SupervisorId_CollegeId",
                        columns: x => new { x.SupervisorId, x.CollegeId },
                        principalSchema: "core",
                        principalTable: "Supervisor",
                        principalColumns: new[] { "SupervisorId", "CollegeId" });
                });

            migrationBuilder.CreateTable(
                name: "Application",
                schema: "recruitment",
                columns: table => new
                {
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ListingRevision = table.Column<int>(type: "int", nullable: false),
                    ListingTitle = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    RequiredHours = table.Column<int>(type: "int", nullable: false),
                    MinimumWeeks = table.Column<int>(type: "int", nullable: false),
                    MaximumWeeklyHours = table.Column<int>(type: "int", nullable: true),
                    CvFileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProfileName = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    ProfilePhone = table.Column<string>(type: "nvarchar(30)", nullable: true),
                    ProfileBio = table.Column<string>(type: "nvarchar(3000)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", nullable: false, defaultValueSql: "N'Pending'"),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    DecidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CompanyAcceptedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    ClosedReason = table.Column<string>(type: "nvarchar(1000)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    AnswersJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    SkillsJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    ScheduleJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Application", x => x.ApplicationId);
                    table.UniqueConstraint("UQ_Application_PlacementScope", x => new { x.ApplicationId, x.StudentId, x.CollegeId, x.CompanyId });
                    table.CheckConstraint("CK_Application_AnswersJson", "ISJSON([AnswersJson], ARRAY)=1");
                    table.CheckConstraint("CK_Application_Requirements", "[RequiredHours]>0 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168) AND [ListingRevision]>0");
                    table.CheckConstraint("CK_Application_ScheduleJson", "ISJSON([ScheduleJson], ARRAY)=1");
                    table.CheckConstraint("CK_Application_SchedulePresent", "JSON_PATH_EXISTS([ScheduleJson], '$[0]')=1");
                    table.CheckConstraint("CK_Application_SkillsJson", "ISJSON([SkillsJson], ARRAY)=1");
                    table.CheckConstraint("CK_Application_Status", "[Status] IN (N'Pending', N'Accepted', N'Placed', N'Rejected', N'Withdrawn', N'Closed')");
                    table.ForeignKey(
                        name: "FK_Application_DecidedBy",
                        column: x => x.DecidedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_Application_ListingId_CompanyId",
                        columns: x => new { x.ListingId, x.CompanyId },
                        principalSchema: "recruitment",
                        principalTable: "Listing",
                        principalColumns: new[] { "ListingId", "CompanyId" });
                });

            migrationBuilder.CreateTable(
                name: "Meeting",
                schema: "meetings",
                columns: table => new
                {
                    MeetingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    Kind = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: false, defaultValueSql: "N'Requested'"),
                    RevisionNumber = table.Column<int>(type: "int", nullable: false, defaultValueSql: "1"),
                    Title = table.Column<string>(type: "nvarchar(120)", nullable: true),
                    StartsAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    Mode = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    Location = table.Column<string>(type: "nvarchar(300)", nullable: true),
                    MeetingUrl = table.Column<string>(type: "nvarchar(2048)", nullable: true),
                    Preparation = table.Column<string>(type: "nvarchar(2000)", nullable: true),
                    AlternativeStartsAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Meeting", x => x.MeetingId);
                    table.CheckConstraint("CK_Meeting_AcademicSchedule", "[Kind]<>N'Academic' OR ([Title] IS NOT NULL AND LEN(TRIM([Title]))>0 AND [Mode]=N'Online' AND [MeetingUrl] IS NOT NULL AND LOWER(SUBSTRING([MeetingUrl],9,CASE WHEN CHARINDEX(N'/', [MeetingUrl], 9)>9 THEN CHARINDEX(N'/', [MeetingUrl], 9)-9 ELSE 0 END)) COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^a-z0-9.-]%' AND (LOWER(SUBSTRING([MeetingUrl],9,CASE WHEN CHARINDEX(N'/', [MeetingUrl], 9)>9 THEN CHARINDEX(N'/', [MeetingUrl], 9)-9 ELSE 0 END))=N'zoom.us' OR LOWER(SUBSTRING([MeetingUrl],9,CASE WHEN CHARINDEX(N'/', [MeetingUrl], 9)>9 THEN CHARINDEX(N'/', [MeetingUrl], 9)-9 ELSE 0 END)) LIKE N'_%.zoom.us') AND (SUBSTRING([MeetingUrl],CHARINDEX(N'/', [MeetingUrl], 9),2048) LIKE N'/j/[A-Za-z0-9]%' OR SUBSTRING([MeetingUrl],CHARINDEX(N'/', [MeetingUrl], 9),2048) LIKE N'/my/[A-Za-z0-9]%' OR SUBSTRING([MeetingUrl],CHARINDEX(N'/', [MeetingUrl], 9),2048) LIKE N'/wc/[A-Za-z0-9]%'))");
                    table.CheckConstraint("CK_Meeting_Duration", "[RevisionNumber]>0 AND ([DurationMinutes] IN (15,30,45,60) OR ([Kind]=N'Academic' AND [DurationMinutes]=90))");
                    table.CheckConstraint("CK_Meeting_Format", "([Mode]=N'Online' AND [MeetingUrl] IS NOT NULL AND [MeetingUrl] LIKE N'https://_%') OR ([Kind]=N'Interview' AND [Mode] IN (N'Phone',N'On site') AND [Location] IS NOT NULL AND LEN(TRIM([Location]))>0)");
                    table.CheckConstraint("CK_Meeting_Kind", "[Kind] IN (N'Academic', N'Interview')");
                    table.CheckConstraint("CK_Meeting_Mode", "[Mode] IN (N'Online', N'Phone', N'On site')");
                    table.CheckConstraint("CK_Meeting_Owner", "([Kind]=N'Academic' AND [AssignmentId] IS NOT NULL AND [ApplicationId] IS NULL) OR ([Kind]=N'Interview' AND [ApplicationId] IS NOT NULL AND [AssignmentId] IS NULL)");
                    table.CheckConstraint("CK_Meeting_Status", "[Status] IN (N'Requested', N'Confirmed', N'Reschedule requested', N'Cancelled', N'Completed')");
                    table.CheckConstraint("CK_Meeting_SuggestedTime", "[AlternativeStartsAt] IS NULL OR [Status]=N'Reschedule requested'");
                    table.ForeignKey(
                        name: "FK_Meeting_ApplicationId",
                        column: x => x.ApplicationId,
                        principalSchema: "recruitment",
                        principalTable: "Application",
                        principalColumn: "ApplicationId");
                    table.ForeignKey(
                        name: "FK_Meeting_AssignmentId",
                        column: x => x.AssignmentId,
                        principalSchema: "core",
                        principalTable: "AcademicAssignment",
                        principalColumn: "AssignmentId");
                    table.ForeignKey(
                        name: "FK_Meeting_RequestedBy",
                        column: x => x.RequestedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "Placement",
                schema: "training",
                columns: table => new
                {
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleTitle = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    RequiredHours = table.Column<int>(type: "int", nullable: false),
                    MinimumWeeks = table.Column<int>(type: "int", nullable: false),
                    MaximumWeeklyHours = table.Column<int>(type: "int", nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Active'"),
                    EndReason = table.Column<string>(type: "nvarchar(1500)", nullable: true),
                    ActivatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    ApprovedAssessmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovedAssessmentKind = table.Column<string>(type: "nvarchar(16)", nullable: true),
                    CompletionApprovedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CompletionApprovedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CertificateSerial = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    CertificateIssuedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CertificateJson = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Placement", x => x.PlacementId);
                    table.UniqueConstraint("UQ_Placement_Application", x => x.ApplicationId);
                    table.UniqueConstraint("UQ_Placement_Scope", x => new { x.PlacementId, x.StudentId, x.CollegeId, x.CompanyId });
                    table.CheckConstraint("CK_Placement_Certificate", "([ApprovedAssessmentId] IS NULL AND [ApprovedAssessmentKind] IS NULL AND [CompletionApprovedBy] IS NULL AND [CompletionApprovedAt] IS NULL AND [CertificateSerial] IS NULL AND [CertificateIssuedAt] IS NULL AND [CertificateJson] IS NULL) OR ([Status]=N'Completed' AND [ApprovedAssessmentId] IS NOT NULL AND [ApprovedAssessmentKind]=N'Academic' AND [CompletionApprovedBy] IS NOT NULL AND [CompletionApprovedAt] IS NOT NULL AND [CertificateSerial] IS NOT NULL AND [CertificateIssuedAt] IS NOT NULL AND ISJSON([CertificateJson], OBJECT)=1)");
                    table.CheckConstraint("CK_Placement_Dates", "([EndDate] IS NULL OR [EndDate]>=[StartDate]) AND ([Status]=N'Active' OR [EndDate] IS NOT NULL)");
                    table.CheckConstraint("CK_Placement_Requirement", "[RequiredHours]>0 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168)");
                    table.CheckConstraint("CK_Placement_Status", "[Status] IN (N'Active', N'Completed', N'Left')");
                    table.ForeignKey(
                        name: "FK_Placement_ActivatedBy",
                        column: x => x.ActivatedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_Placement_ApplicationId_StudentId_CollegeId_CompanyId",
                        columns: x => new { x.ApplicationId, x.StudentId, x.CollegeId, x.CompanyId },
                        principalSchema: "recruitment",
                        principalTable: "Application",
                        principalColumns: new[] { "ApplicationId", "StudentId", "CollegeId", "CompanyId" });
                    table.ForeignKey(
                        name: "FK_Placement_CompletionApprovedBy",
                        column: x => x.CompletionApprovedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateTable(
                name: "Evaluation",
                schema: "training",
                columns: table => new
                {
                    EvaluationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    Comments = table.Column<string>(type: "nvarchar(3000)", nullable: true),
                    SubmittedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    PerformanceScore = table.Column<byte>(type: "tinyint", nullable: true),
                    ResponsibilityScore = table.Column<byte>(type: "tinyint", nullable: true),
                    AccuracyScore = table.Column<byte>(type: "tinyint", nullable: true),
                    AttendanceScore = table.Column<byte>(type: "tinyint", nullable: true),
                    TeamworkScore = table.Column<byte>(type: "tinyint", nullable: true),
                    AdaptabilityScore = table.Column<byte>(type: "tinyint", nullable: true),
                    LearningScore = table.Column<byte>(type: "tinyint", nullable: true),
                    CurriculumScore = table.Column<byte>(type: "tinyint", nullable: true),
                    SupervisorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LearningOutcome = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    EngagementOutcome = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    EvidenceOutcome = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    CompanyEvaluationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LinkedKind = table.Column<string>(type: "nvarchar(16)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Evaluation", x => x.EvaluationId);
                    table.UniqueConstraint("UQ_Evaluation_Scope", x => new { x.EvaluationId, x.PlacementId, x.Kind });
                    table.UniqueConstraint("UQ_Evaluation_Version", x => new { x.PlacementId, x.Kind, x.VersionNumber });
                    table.CheckConstraint("CK_Evaluation_AcademicForm", "[Kind]<>N'Academic' OR ([PerformanceScore] IS NULL AND [ResponsibilityScore] IS NULL AND [AccuracyScore] IS NULL AND [AttendanceScore] IS NULL AND [TeamworkScore] IS NULL AND [AdaptabilityScore] IS NULL AND [LearningScore] IS NULL AND [CurriculumScore] IS NULL AND [SupervisorId] IS NOT NULL AND NULLIF(LTRIM(RTRIM([Comments])),N'') IS NOT NULL AND [LearningOutcome] IN (N'Meets requirements',N'Needs follow-up') AND [EngagementOutcome] IN (N'Meets requirements',N'Needs follow-up') AND [EvidenceOutcome] IN (N'Meets requirements',N'Needs follow-up') AND [CompanyEvaluationId] IS NOT NULL AND [LinkedKind]=N'Company')");
                    table.CheckConstraint("CK_Evaluation_CompanyForm", "[Kind]<>N'Company' OR ([PerformanceScore] BETWEEN 1 AND 5 AND [ResponsibilityScore] BETWEEN 1 AND 5 AND [AccuracyScore] BETWEEN 1 AND 5 AND [AttendanceScore] BETWEEN 1 AND 5 AND [TeamworkScore] BETWEEN 1 AND 5 AND [AdaptabilityScore] BETWEEN 1 AND 5 AND [LearningScore] BETWEEN 1 AND 5 AND [CurriculumScore] BETWEEN 1 AND 5 AND [SupervisorId] IS NULL AND [LearningOutcome] IS NULL AND [EngagementOutcome] IS NULL AND [EvidenceOutcome] IS NULL AND [CompanyEvaluationId] IS NULL AND [LinkedKind] IS NULL)");
                    table.CheckConstraint("CK_Evaluation_Kind", "[Kind] IN (N'Company', N'Academic')");
                    table.CheckConstraint("CK_Evaluation_Version", "[VersionNumber]>0");
                    table.ForeignKey(
                        name: "FK_Evaluation_PlacementId",
                        column: x => x.PlacementId,
                        principalSchema: "training",
                        principalTable: "Placement",
                        principalColumn: "PlacementId");
                    table.ForeignKey(
                        name: "FK_Evaluation_SubmittedBy",
                        column: x => x.SubmittedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_Evaluation_SupervisorId",
                        column: x => x.SupervisorId,
                        principalSchema: "core",
                        principalTable: "Supervisor",
                        principalColumn: "SupervisorId");
                });

            migrationBuilder.CreateTable(
                name: "PlacementWeek",
                schema: "training",
                columns: table => new
                {
                    WeekId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WeekNumber = table.Column<int>(type: "int", nullable: false),
                    AgreedTitle = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    AllocatedHours = table.Column<int>(type: "int", nullable: false),
                    WorkTitle = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    ObjectivesJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    Status = table.Column<string>(type: "nvarchar(20)", nullable: false, defaultValueSql: "N'Draft'"),
                    PlanRevision = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    VerifiedReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerifiedHours = table.Column<int>(type: "int", nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlacementWeek", x => x.WeekId);
                    table.UniqueConstraint("UQ_PlacementWeek_AgreedAllocation", x => new { x.WeekId, x.AllocatedHours });
                    table.UniqueConstraint("UQ_PlacementWeek_Ordinal", x => new { x.PlacementId, x.WeekNumber });
                    table.CheckConstraint("CK_PlacementWeek_Allocation", "[WeekNumber] BETWEEN 1 AND 52 AND [AllocatedHours] BETWEEN 1 AND 168 AND [PlanRevision]>0");
                    table.CheckConstraint("CK_PlacementWeek_ObjectivesJson", "ISJSON([ObjectivesJson], ARRAY)=1");
                    table.CheckConstraint("CK_PlacementWeek_Status", "[Status] IN (N'Draft', N'Submitted', N'Revision', N'Verified')");
                    table.CheckConstraint("CK_PlacementWeek_Verification", "([Status]<>N'Verified' AND [VerifiedReportId] IS NULL AND [VerifiedAt] IS NULL AND [VerifiedHours] IS NULL) OR ([Status]=N'Verified' AND [VerifiedReportId] IS NOT NULL AND [VerifiedAt] IS NOT NULL AND [VerifiedHours] IS NOT NULL AND [VerifiedHours]=[AllocatedHours])");
                    table.ForeignKey(
                        name: "FK_PlacementWeek_PlacementId",
                        column: x => x.PlacementId,
                        principalSchema: "training",
                        principalTable: "Placement",
                        principalColumn: "PlacementId");
                });

            migrationBuilder.CreateTable(
                name: "QrSession",
                schema: "attendance",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    CompanyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CompanyKind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Company'"),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    TrainingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TokenHash = table.Column<byte[]>(type: "binary(32)", nullable: false),
                    IssuedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Open'"),
                    IssuedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QrSession", x => x.SessionId);
                    table.UniqueConstraint("UQ_QrSession_Action", x => new { x.SessionId, x.Action });
                    table.UniqueConstraint("UQ_QrSession_TokenHash", x => x.TokenHash);
                    table.CheckConstraint("CK_QrSession_Action", "[Action] IN (N'CheckIn', N'CheckOut')");
                    table.CheckConstraint("CK_QrSession_Binding", "([Kind]=N'Individual' AND [PlacementId] IS NOT NULL) OR ([Kind]=N'Shared' AND [PlacementId] IS NULL)");
                    table.CheckConstraint("CK_QrSession_CompanyKind", "[CompanyKind] IN (N'Company')");
                    table.CheckConstraint("CK_QrSession_Expiry", "DATEDIFF_BIG(millisecond,[IssuedAt],[ExpiresAt])=120000");
                    table.CheckConstraint("CK_QrSession_Kind", "[Kind] IN (N'Individual', N'Shared')");
                    table.CheckConstraint("CK_QrSession_Status", "[Status] IN (N'Open', N'Consumed', N'Closed', N'Replaced')");
                    table.ForeignKey(
                        name: "FK_QrSession_CompanyId_CompanyKind",
                        columns: x => new { x.CompanyId, x.CompanyKind },
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumns: new[] { "OrganizationId", "Kind" });
                    table.ForeignKey(
                        name: "FK_QrSession_IssuedBy",
                        column: x => x.IssuedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_QrSession_PlacementId",
                        column: x => x.PlacementId,
                        principalSchema: "training",
                        principalTable: "Placement",
                        principalColumn: "PlacementId");
                });

            migrationBuilder.CreateTable(
                name: "Task",
                schema: "training",
                columns: table => new
                {
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    WeekId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(120)", nullable: false),
                    Instructions = table.Column<string>(type: "nvarchar(2000)", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Revision = table.Column<int>(type: "int", nullable: false, defaultValueSql: "1"),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RemovedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Task", x => x.TaskId);
                    table.CheckConstraint("CK_Task_Revision", "[Revision]>0");
                    table.ForeignKey(
                        name: "FK_Task_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_Task_WeekId",
                        column: x => x.WeekId,
                        principalSchema: "training",
                        principalTable: "PlacementWeek",
                        principalColumn: "WeekId");
                });

            migrationBuilder.CreateTable(
                name: "Ticket",
                schema: "support",
                columns: table => new
                {
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    RequesterId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(120)", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(40)", nullable: false),
                    Priority = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Normal'"),
                    Context = table.Column<string>(type: "nvarchar(180)", nullable: true),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    WeekId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecipientRole = table.Column<string>(type: "nvarchar(20)", nullable: false),
                    RecipientOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecipientSupervisorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", nullable: false, defaultValueSql: "N'In progress'"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ticket", x => x.TicketId);
                    table.CheckConstraint("CK_Ticket_Priority", "[Priority] IN (N'Normal')");
                    table.CheckConstraint("CK_Ticket_RecipientRole", "[RecipientRole] IN (N'PlatformAdmin', N'CollegeAdmin', N'Supervisor')");
                    table.CheckConstraint("CK_Ticket_Resolution", "([Status]=N'Resolved' AND [ResolvedAt] IS NOT NULL) OR ([Status]<>N'Resolved' AND [ResolvedAt] IS NULL)");
                    table.CheckConstraint("CK_Ticket_Status", "[Status] IN (N'In progress', N'Awaiting requester', N'Resolved')");
                    table.ForeignKey(
                        name: "FK_Ticket_ListingId",
                        column: x => x.ListingId,
                        principalSchema: "recruitment",
                        principalTable: "Listing",
                        principalColumn: "ListingId");
                    table.ForeignKey(
                        name: "FK_Ticket_PlacementId",
                        column: x => x.PlacementId,
                        principalSchema: "training",
                        principalTable: "Placement",
                        principalColumn: "PlacementId");
                    table.ForeignKey(
                        name: "FK_Ticket_RecipientOrganizationId",
                        column: x => x.RecipientOrganizationId,
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumn: "OrganizationId");
                    table.ForeignKey(
                        name: "FK_Ticket_RecipientSupervisorId",
                        column: x => x.RecipientSupervisorId,
                        principalSchema: "core",
                        principalTable: "Supervisor",
                        principalColumn: "SupervisorId");
                    table.ForeignKey(
                        name: "FK_Ticket_RequesterId",
                        column: x => x.RequesterId,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_Ticket_WeekId",
                        column: x => x.WeekId,
                        principalSchema: "training",
                        principalTable: "PlacementWeek",
                        principalColumn: "WeekId");
                });

            migrationBuilder.CreateTable(
                name: "WeeklyReport",
                schema: "training",
                columns: table => new
                {
                    ReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    WeekId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmissionNumber = table.Column<int>(type: "int", nullable: false),
                    PlanRevision = table.Column<int>(type: "int", nullable: false),
                    ReportedHours = table.Column<int>(type: "int", nullable: false),
                    CompanyFeedback = table.Column<string>(type: "nvarchar(3000)", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    ObjectivesJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    SupervisorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Decision = table.Column<string>(type: "nvarchar(20)", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(3000)", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeeklyReport", x => x.ReportId);
                    table.UniqueConstraint("UQ_WeeklyReport_Scope", x => new { x.ReportId, x.WeekId });
                    table.UniqueConstraint("UQ_WeeklyReport_Version", x => new { x.WeekId, x.SubmissionNumber });
                    table.CheckConstraint("CK_WeeklyReport_Content", "[SubmissionNumber]>0 AND [PlanRevision]>0 AND [ReportedHours] BETWEEN 1 AND 168 AND LEN(LTRIM(RTRIM([CompanyFeedback])))>0");
                    table.CheckConstraint("CK_WeeklyReport_ObjectivesJson", "ISJSON([ObjectivesJson], ARRAY)=1");
                    table.CheckConstraint("CK_WeeklyReport_Review", "([Decision] IS NULL AND [SupervisorId] IS NULL AND [Notes] IS NULL AND [ReviewedAt] IS NULL) OR ([Decision] IS NOT NULL AND [Decision] IN (N'Verified',N'Revision requested') AND [SupervisorId] IS NOT NULL AND [ReviewedAt] IS NOT NULL AND [ReviewedAt]>=[SubmittedAt] AND ([Decision]=N'Verified' OR NULLIF(TRIM([Notes]),N'') IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_WeeklyReport_SubmittedBy",
                        column: x => x.SubmittedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_WeeklyReport_SupervisorId",
                        column: x => x.SupervisorId,
                        principalSchema: "core",
                        principalTable: "Supervisor",
                        principalColumn: "SupervisorId");
                    table.ForeignKey(
                        name: "FK_WeeklyReport_WeekId_ReportedHours",
                        columns: x => new { x.WeekId, x.ReportedHours },
                        principalSchema: "training",
                        principalTable: "PlacementWeek",
                        principalColumns: new[] { "WeekId", "AllocatedHours" });
                });

            migrationBuilder.CreateTable(
                name: "AttendanceRecord",
                schema: "attendance",
                columns: table => new
                {
                    RecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    PlacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TrainingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    CheckInAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CheckOutAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CheckInSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CheckInAction = table.Column<string>(type: "nvarchar(16)", nullable: true),
                    CheckOutSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CheckOutAction = table.Column<string>(type: "nvarchar(16)", nullable: true),
                    CorrectedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CorrectedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    CorrectionReason = table.Column<string>(type: "nvarchar(1000)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceRecord", x => x.RecordId);
                    table.UniqueConstraint("UQ_AttendanceRecord_Day", x => new { x.PlacementId, x.TrainingDate });
                    table.CheckConstraint("CK_AttendanceRecord_CheckInCode", "([CheckInSessionId] IS NULL AND [CheckInAction] IS NULL) OR ([CheckInSessionId] IS NOT NULL AND [CheckInAction]=N'CheckIn')");
                    table.CheckConstraint("CK_AttendanceRecord_CheckOutCode", "([CheckOutSessionId] IS NULL AND [CheckOutAction] IS NULL) OR ([CheckOutSessionId] IS NOT NULL AND [CheckOutAction]=N'CheckOut')");
                    table.CheckConstraint("CK_AttendanceRecord_Correction", "([CorrectedAt] IS NULL AND [CorrectedBy] IS NULL AND [CorrectionReason] IS NULL) OR ([CorrectedAt] IS NOT NULL AND [CorrectedBy] IS NOT NULL AND NULLIF(LTRIM(RTRIM([CorrectionReason])),N'') IS NOT NULL)");
                    table.CheckConstraint("CK_AttendanceRecord_Status", "[Status] IN (N'Present', N'Absent', N'Excused')");
                    table.CheckConstraint("CK_AttendanceRecord_Times", "[CheckOutAt] IS NULL OR ([CheckInAt] IS NOT NULL AND [CheckOutAt]>=[CheckInAt])");
                    table.ForeignKey(
                        name: "FK_AttendanceRecord_CheckInSessionId_CheckInAction",
                        columns: x => new { x.CheckInSessionId, x.CheckInAction },
                        principalSchema: "attendance",
                        principalTable: "QrSession",
                        principalColumns: new[] { "SessionId", "Action" });
                    table.ForeignKey(
                        name: "FK_AttendanceRecord_CheckOutSessionId_CheckOutAction",
                        columns: x => new { x.CheckOutSessionId, x.CheckOutAction },
                        principalSchema: "attendance",
                        principalTable: "QrSession",
                        principalColumns: new[] { "SessionId", "Action" });
                    table.ForeignKey(
                        name: "FK_AttendanceRecord_CorrectedBy",
                        column: x => x.CorrectedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_AttendanceRecord_PlacementId",
                        column: x => x.PlacementId,
                        principalSchema: "training",
                        principalTable: "Placement",
                        principalColumn: "PlacementId");
                });

            migrationBuilder.CreateTable(
                name: "TaskSubmission",
                schema: "training",
                columns: table => new
                {
                    SubmissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    TaskRevision = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(3000)", nullable: true),
                    WorkUrl = table.Column<string>(type: "nvarchar(2048)", nullable: true),
                    SubmittedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    Outcome = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    Feedback = table.Column<string>(type: "nvarchar(3000)", nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskSubmission", x => x.SubmissionId);
                    table.UniqueConstraint("UQ_TaskSubmission_Version", x => new { x.TaskId, x.VersionNumber });
                    table.CheckConstraint("CK_TaskSubmission_Link", "[WorkUrl] IS NULL OR [WorkUrl] LIKE N'https://%' OR [WorkUrl] LIKE N'http://%'");
                    table.CheckConstraint("CK_TaskSubmission_Review", "([Outcome] IS NULL AND [Feedback] IS NULL AND [ReviewedBy] IS NULL AND [ReviewedAt] IS NULL) OR ([Outcome] IS NOT NULL AND [Outcome] IN (N'Completed',N'Changes requested') AND [ReviewedBy] IS NOT NULL AND [ReviewedAt] IS NOT NULL AND [ReviewedAt]>=[SubmittedAt] AND ([Outcome]=N'Completed' OR NULLIF(TRIM([Feedback]),N'') IS NOT NULL))");
                    table.CheckConstraint("CK_TaskSubmission_Version", "[VersionNumber]>0 AND [TaskRevision]>0");
                    table.ForeignKey(
                        name: "FK_TaskSubmission_ReviewedBy",
                        column: x => x.ReviewedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_TaskSubmission_SubmittedBy",
                        column: x => x.SubmittedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_TaskSubmission_TaskId",
                        column: x => x.TaskId,
                        principalSchema: "training",
                        principalTable: "Task",
                        principalColumn: "TaskId");
                });

            migrationBuilder.CreateTable(
                name: "TicketEntry",
                schema: "support",
                columns: table => new
                {
                    EntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    EntryNumber = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(3000)", nullable: true),
                    Action = table.Column<string>(type: "nvarchar(32)", nullable: false),
                    FromStatus = table.Column<string>(type: "nvarchar(24)", nullable: true),
                    ToStatus = table.Column<string>(type: "nvarchar(24)", nullable: false),
                    RecipientSupervisorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketEntry", x => x.EntryId);
                    table.CheckConstraint("CK_TicketEntry_Action", "LEN(TRIM([Action]))>0");
                    table.CheckConstraint("CK_TicketEntry_Content", "([Kind]=N'Message' AND [Body] IS NOT NULL AND LEN(TRIM([Body]))>0) OR ([Kind] IN (N'Routing',N'Status') AND [Body] IS NULL)");
                    table.CheckConstraint("CK_TicketEntry_FromStatus", "[FromStatus] IN (N'In progress', N'Awaiting requester', N'Resolved')");
                    table.CheckConstraint("CK_TicketEntry_Kind", "[Kind] IN (N'Message', N'Routing', N'Status')");
                    table.CheckConstraint("CK_TicketEntry_ToStatus", "[ToStatus] IN (N'In progress', N'Awaiting requester', N'Resolved')");
                    table.ForeignKey(
                        name: "FK_TicketEntry_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_TicketEntry_RecipientSupervisorId",
                        column: x => x.RecipientSupervisorId,
                        principalSchema: "core",
                        principalTable: "Supervisor",
                        principalColumn: "SupervisorId");
                    table.ForeignKey(
                        name: "FK_TicketEntry_TicketId",
                        column: x => x.TicketId,
                        principalSchema: "support",
                        principalTable: "Ticket",
                        principalColumn: "TicketId");
                });

            migrationBuilder.CreateTable(
                name: "FileAsset",
                schema: "core",
                columns: table => new
                {
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    OwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(20)", nullable: false),
                    TaskId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(255)", nullable: false),
                    MediaType = table.Column<string>(type: "nvarchar(120)", nullable: false),
                    ByteSize = table.Column<long>(type: "bigint", nullable: false),
                    StorageState = table.Column<string>(type: "nvarchar(20)", nullable: false, defaultValueSql: "N'MetadataOnly'"),
                    StorageProvider = table.Column<string>(type: "nvarchar(40)", nullable: true),
                    StorageKey = table.Column<string>(type: "nvarchar(512)", nullable: true),
                    Sha256 = table.Column<byte[]>(type: "binary(32)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RemovedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileAsset", x => x.FileId);
                    table.CheckConstraint("CK_FileAsset_Owner", "([Purpose]=N'Cv' AND [TaskId] IS NULL AND [SubmissionId] IS NULL) OR ([Purpose]=N'TaskAttachment' AND [TaskId] IS NOT NULL AND [SubmissionId] IS NULL) OR ([Purpose]=N'Submission' AND [SubmissionId] IS NOT NULL AND [TaskId] IS NULL)");
                    table.CheckConstraint("CK_FileAsset_Purpose", "[Purpose] IN (N'Cv', N'TaskAttachment', N'Submission')");
                    table.CheckConstraint("CK_FileAsset_Reference", "[StorageState]<>N'Available' OR ([StorageProvider] IS NOT NULL AND [StorageKey] IS NOT NULL AND [Sha256] IS NOT NULL)");
                    table.CheckConstraint("CK_FileAsset_Size", "[ByteSize]>0");
                    table.CheckConstraint("CK_FileAsset_StorageState", "[StorageState] IN (N'MetadataOnly', N'Available', N'Quarantined', N'Deleted')");
                    table.ForeignKey(
                        name: "FK_FileAsset_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_FileAsset_SubmissionId",
                        column: x => x.SubmissionId,
                        principalSchema: "training",
                        principalTable: "TaskSubmission",
                        principalColumn: "SubmissionId");
                    table.ForeignKey(
                        name: "FK_FileAsset_TaskId",
                        column: x => x.TaskId,
                        principalSchema: "training",
                        principalTable: "Task",
                        principalColumn: "TaskId");
                });

            migrationBuilder.CreateTable(
                name: "Student",
                schema: "core",
                columns: table => new
                {
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CollegeKind = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'College'"),
                    Role = table.Column<string>(type: "nvarchar(20)", nullable: false, defaultValueSql: "N'Student'"),
                    StudentNumber = table.Column<string>(type: "nvarchar(40)", nullable: false),
                    Faculty = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    Department = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    StudyYear = table.Column<string>(type: "nvarchar(12)", nullable: false),
                    Gpa = table.Column<decimal>(type: "decimal(3,2)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    DisplayName = table.Column<string>(type: "nvarchar(160)", nullable: true),
                    ProfilePhone = table.Column<string>(type: "nvarchar(30)", nullable: true),
                    Bio = table.Column<string>(type: "nvarchar(3000)", nullable: true),
                    SkillsJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'"),
                    CvFileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProfileUpdatedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Student", x => x.StudentId);
                    table.UniqueConstraint("UQ_Student_Number", x => new { x.CollegeId, x.StudentNumber });
                    table.UniqueConstraint("UQ_Student_Scope", x => new { x.StudentId, x.CollegeId });
                    table.UniqueConstraint("UQ_Student_User", x => x.UserId);
                    table.CheckConstraint("CK_Student_CollegeKind", "[CollegeKind] IN (N'College')");
                    table.CheckConstraint("CK_Student_Gpa", "[Gpa] BETWEEN 0 AND 4");
                    table.CheckConstraint("CK_Student_Role", "[Role] IN (N'Student')");
                    table.CheckConstraint("CK_Student_SkillsJson", "ISJSON([SkillsJson], ARRAY)=1");
                    table.CheckConstraint("CK_Student_StudyYear", "[StudyYear] IN (N'1', N'2', N'3', N'4', N'5', N'6', N'Graduate')");
                    table.ForeignKey(
                        name: "FK_Student_CollegeId_CollegeKind",
                        columns: x => new { x.CollegeId, x.CollegeKind },
                        principalSchema: "core",
                        principalTable: "Organization",
                        principalColumns: new[] { "OrganizationId", "Kind" });
                    table.ForeignKey(
                        name: "FK_Student_CvFileId",
                        column: x => x.CvFileId,
                        principalSchema: "core",
                        principalTable: "FileAsset",
                        principalColumn: "FileId");
                });

            migrationBuilder.CreateTable(
                name: "CorrectionRequest",
                schema: "attendance",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    RecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    ResolvedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CorrectionRequest", x => x.RequestId);
                    table.CheckConstraint("CK_CorrectionRequest_Reason", "NULLIF(LTRIM(RTRIM([Reason])),N'') IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_CorrectionRequest_RecordId",
                        column: x => x.RecordId,
                        principalSchema: "attendance",
                        principalTable: "AttendanceRecord",
                        principalColumn: "RecordId");
                    table.ForeignKey(
                        name: "FK_CorrectionRequest_ResolvedBy",
                        column: x => x.ResolvedBy,
                        principalSchema: "core",
                        principalTable: "UserAccount",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_CorrectionRequest_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "core",
                        principalTable: "Student",
                        principalColumn: "StudentId");
                });

            migrationBuilder.CreateTable(
                name: "CvMatchRun",
                schema: "ai",
                columns: table => new
                {
                    RunId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CvFileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ListingRevision = table.Column<int>(type: "int", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(80)", nullable: false),
                    ModelName = table.Column<string>(type: "nvarchar(160)", nullable: false),
                    ModelVersion = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    PromptVersion = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    Configuration = table.Column<string>(type: "nvarchar(4000)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Pending'"),
                    RequestKey = table.Column<string>(type: "nvarchar(100)", nullable: false),
                    FailureReason = table.Column<string>(type: "nvarchar(1000)", nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    StartedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RoleFitScore = table.Column<decimal>(type: "decimal(5,2)", nullable: true),
                    Summary = table.Column<string>(type: "nvarchar(3000)", nullable: true),
                    AnalyzedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CvMatchRun", x => x.RunId);
                    table.UniqueConstraint("UQ_CvMatchRun_Request", x => new { x.StudentId, x.RequestKey });
                    table.CheckConstraint("CK_CvMatchRun_Config", "[Configuration] IS NULL OR ISJSON([Configuration])=1");
                    table.CheckConstraint("CK_CvMatchRun_Result", "([Status]=N'Succeeded' AND [RoleFitScore] IS NOT NULL AND [RoleFitScore] BETWEEN 0 AND 100 AND [AnalyzedAt] IS NOT NULL AND [FinishedAt] IS NOT NULL AND [FailureReason] IS NULL) OR ([Status]<>N'Succeeded' AND [RoleFitScore] IS NULL AND [Summary] IS NULL AND [AnalyzedAt] IS NULL)");
                    table.CheckConstraint("CK_CvMatchRun_Status", "[Status] IN (N'Pending', N'Running', N'Succeeded', N'Failed', N'Cancelled')");
                    table.ForeignKey(
                        name: "FK_CvMatchRun_CvFileId",
                        column: x => x.CvFileId,
                        principalSchema: "core",
                        principalTable: "FileAsset",
                        principalColumn: "FileId");
                    table.ForeignKey(
                        name: "FK_CvMatchRun_ListingId",
                        column: x => x.ListingId,
                        principalSchema: "recruitment",
                        principalTable: "Listing",
                        principalColumn: "ListingId");
                    table.ForeignKey(
                        name: "FK_CvMatchRun_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "core",
                        principalTable: "Student",
                        principalColumn: "StudentId");
                });

            migrationBuilder.CreateTable(
                name: "Enrollment",
                schema: "learning",
                columns: table => new
                {
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CourseRevision = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", nullable: false, defaultValueSql: "N'Active'"),
                    GrantedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    RevokedAt = table.Column<DateTime>(type: "datetime2(3)", nullable: true),
                    RevocationReason = table.Column<string>(type: "nvarchar(1000)", nullable: true),
                    ProgressJson = table.Column<string>(type: "nvarchar(max)", nullable: false, defaultValueSql: "N'[]'")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Enrollment", x => x.EnrollmentId);
                    table.UniqueConstraint("UQ_Enrollment_OrderCourse", x => new { x.OrderId, x.CourseId });
                    table.CheckConstraint("CK_Enrollment_ProgressJson", "ISJSON([ProgressJson], ARRAY)=1");
                    table.CheckConstraint("CK_Enrollment_Revocation", "([Status]=N'Active' AND [RevokedAt] IS NULL AND [RevocationReason] IS NULL) OR ([Status]=N'Revoked' AND [RevokedAt] IS NOT NULL AND NULLIF(LTRIM(RTRIM([RevocationReason])),N'') IS NOT NULL)");
                    table.CheckConstraint("CK_Enrollment_Status", "[Status] IN (N'Active', N'Revoked')");
                    table.ForeignKey(
                        name: "FK_Enrollment_CourseId",
                        column: x => x.CourseId,
                        principalSchema: "learning",
                        principalTable: "Course",
                        principalColumn: "CourseId");
                    table.ForeignKey(
                        name: "FK_Enrollment_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "commerce",
                        principalTable: "PurchaseOrder",
                        principalColumn: "OrderId");
                    table.ForeignKey(
                        name: "FK_Enrollment_StudentId",
                        column: x => x.StudentId,
                        principalSchema: "core",
                        principalTable: "Student",
                        principalColumn: "StudentId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AcademicAssignment_CreatedBy",
                schema: "core",
                table: "AcademicAssignment",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_AcademicAssignment_EndedBy",
                schema: "core",
                table: "AcademicAssignment",
                column: "EndedBy");

            migrationBuilder.CreateIndex(
                name: "IX_AcademicAssignment_StudentId_CollegeId",
                schema: "core",
                table: "AcademicAssignment",
                columns: new[] { "StudentId", "CollegeId" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademicAssignment_SupervisorId_CollegeId",
                schema: "core",
                table: "AcademicAssignment",
                columns: new[] { "SupervisorId", "CollegeId" });

            migrationBuilder.CreateIndex(
                name: "UX_AcademicAssignment_Current",
                schema: "core",
                table: "AcademicAssignment",
                column: "StudentId",
                unique: true,
                filter: "[EndedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Application_CompanyQueue",
                schema: "recruitment",
                table: "Application",
                columns: new[] { "CompanyId", "Status", "SubmittedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Application_CvFileId",
                schema: "recruitment",
                table: "Application",
                column: "CvFileId");

            migrationBuilder.CreateIndex(
                name: "IX_Application_DecidedBy",
                schema: "recruitment",
                table: "Application",
                column: "DecidedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Application_ListingId_CompanyId",
                schema: "recruitment",
                table: "Application",
                columns: new[] { "ListingId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Application_StudentId_CollegeId",
                schema: "recruitment",
                table: "Application",
                columns: new[] { "StudentId", "CollegeId" });

            migrationBuilder.CreateIndex(
                name: "UX_Application_AcceptedOffer",
                schema: "recruitment",
                table: "Application",
                column: "StudentId",
                unique: true,
                filter: "[Status]=N'Accepted'");

            migrationBuilder.CreateIndex(
                name: "UX_Application_NonWithdrawn",
                schema: "recruitment",
                table: "Application",
                columns: new[] { "StudentId", "ListingId" },
                unique: true,
                filter: "[Status]<>N'Withdrawn'");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecord_CheckInSessionId_CheckInAction",
                schema: "attendance",
                table: "AttendanceRecord",
                columns: new[] { "CheckInSessionId", "CheckInAction" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecord_CheckOutSessionId_CheckOutAction",
                schema: "attendance",
                table: "AttendanceRecord",
                columns: new[] { "CheckOutSessionId", "CheckOutAction" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecord_CorrectedBy",
                schema: "attendance",
                table: "AttendanceRecord",
                column: "CorrectedBy");

            migrationBuilder.CreateIndex(
                name: "UX_AttendanceRecord_ScanIn",
                schema: "attendance",
                table: "AttendanceRecord",
                columns: new[] { "CheckInSessionId", "PlacementId" },
                unique: true,
                filter: "[CheckInSessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_AttendanceRecord_ScanOut",
                schema: "attendance",
                table: "AttendanceRecord",
                columns: new[] { "CheckOutSessionId", "PlacementId" },
                unique: true,
                filter: "[CheckOutSessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CollegeAvailability_CollegeId_CollegeKind",
                schema: "recruitment",
                table: "CollegeAvailability",
                columns: new[] { "CollegeId", "CollegeKind" });

            migrationBuilder.CreateIndex(
                name: "IX_CollegeAvailability_ListingId",
                schema: "recruitment",
                table: "CollegeAvailability",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_CollegeAvailability_UpdatedBy",
                schema: "recruitment",
                table: "CollegeAvailability",
                column: "UpdatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_CorrectionRequest_RecordId",
                schema: "attendance",
                table: "CorrectionRequest",
                column: "RecordId");

            migrationBuilder.CreateIndex(
                name: "IX_CorrectionRequest_ResolvedBy",
                schema: "attendance",
                table: "CorrectionRequest",
                column: "ResolvedBy");

            migrationBuilder.CreateIndex(
                name: "IX_CorrectionRequest_StudentId",
                schema: "attendance",
                table: "CorrectionRequest",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "UX_CorrectionRequest_OpenRecord",
                schema: "attendance",
                table: "CorrectionRequest",
                column: "RecordId",
                unique: true,
                filter: "[ResolvedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CvMatchRun_CvFileId",
                schema: "ai",
                table: "CvMatchRun",
                column: "CvFileId");

            migrationBuilder.CreateIndex(
                name: "IX_CvMatchRun_ListingId",
                schema: "ai",
                table: "CvMatchRun",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_Enrollment_CourseId",
                schema: "learning",
                table: "Enrollment",
                column: "CourseId");

            migrationBuilder.CreateIndex(
                name: "IX_Enrollment_StudentId",
                schema: "learning",
                table: "Enrollment",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "UX_Enrollment_ActiveCourse",
                schema: "learning",
                table: "Enrollment",
                columns: new[] { "StudentId", "CourseId" },
                unique: true,
                filter: "[Status]=N'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Evaluation_CompanyEvaluationId_PlacementId_LinkedKind",
                schema: "training",
                table: "Evaluation",
                columns: new[] { "CompanyEvaluationId", "PlacementId", "LinkedKind" });

            migrationBuilder.CreateIndex(
                name: "IX_Evaluation_SubmittedBy",
                schema: "training",
                table: "Evaluation",
                column: "SubmittedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Evaluation_SupervisorId",
                schema: "training",
                table: "Evaluation",
                column: "SupervisorId");

            migrationBuilder.CreateIndex(
                name: "IX_FileAsset_OwnerId",
                schema: "core",
                table: "FileAsset",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_FileAsset_SubmissionId",
                schema: "core",
                table: "FileAsset",
                column: "SubmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_FileAsset_TaskId",
                schema: "core",
                table: "FileAsset",
                column: "TaskId");

            migrationBuilder.CreateIndex(
                name: "IX_History_ActorId",
                schema: "core",
                table: "History",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_History_Entity",
                schema: "core",
                table: "History",
                columns: new[] { "EntityType", "EntityId", "HistoryNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_Listing_CompanyId_CompanyKind",
                schema: "recruitment",
                table: "Listing",
                columns: new[] { "CompanyId", "CompanyKind" });

            migrationBuilder.CreateIndex(
                name: "IX_Listing_CreatedBy",
                schema: "recruitment",
                table: "Listing",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Listing_DecidedBy",
                schema: "recruitment",
                table: "Listing",
                column: "DecidedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Listing_Discovery",
                schema: "recruitment",
                table: "Listing",
                columns: new[] { "Status", "ApplicationDeadline" });

            migrationBuilder.CreateIndex(
                name: "IX_Meeting_ApplicationId",
                schema: "meetings",
                table: "Meeting",
                column: "ApplicationId");

            migrationBuilder.CreateIndex(
                name: "IX_Meeting_AssignmentId",
                schema: "meetings",
                table: "Meeting",
                column: "AssignmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Meeting_RequestedBy",
                schema: "meetings",
                table: "Meeting",
                column: "RequestedBy");

            migrationBuilder.CreateIndex(
                name: "UX_Meeting_InterviewPerApplication",
                schema: "meetings",
                table: "Meeting",
                column: "ApplicationId",
                unique: true,
                filter: "[ApplicationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Partnership_CollegeId_CollegeKind",
                schema: "core",
                table: "Partnership",
                columns: new[] { "CollegeId", "CollegeKind" });

            migrationBuilder.CreateIndex(
                name: "IX_Partnership_CompanyId_CompanyKind",
                schema: "core",
                table: "Partnership",
                columns: new[] { "CompanyId", "CompanyKind" });

            migrationBuilder.CreateIndex(
                name: "IX_Partnership_CreatedBy",
                schema: "core",
                table: "Partnership",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Placement_ActivatedBy",
                schema: "training",
                table: "Placement",
                column: "ActivatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Placement_ApplicationId_StudentId_CollegeId_CompanyId",
                schema: "training",
                table: "Placement",
                columns: new[] { "ApplicationId", "StudentId", "CollegeId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Placement_ApprovedAssessmentId_PlacementId_ApprovedAssessmentKind",
                schema: "training",
                table: "Placement",
                columns: new[] { "ApprovedAssessmentId", "PlacementId", "ApprovedAssessmentKind" });

            migrationBuilder.CreateIndex(
                name: "IX_Placement_CompletionApprovedBy",
                schema: "training",
                table: "Placement",
                column: "CompletionApprovedBy");

            migrationBuilder.CreateIndex(
                name: "UX_Placement_ActiveStudent",
                schema: "training",
                table: "Placement",
                column: "StudentId",
                unique: true,
                filter: "[Status]=N'Active'");

            migrationBuilder.CreateIndex(
                name: "UX_Placement_CertificateSerial",
                schema: "training",
                table: "Placement",
                column: "CertificateSerial",
                unique: true,
                filter: "[CertificateSerial] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PlacementWeek_VerifiedReportId_WeekId_AllocatedHours_Status",
                schema: "training",
                table: "PlacementWeek",
                columns: new[] { "VerifiedReportId", "WeekId", "AllocatedHours", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_PlacementWeek_VerifiedReport",
                schema: "training",
                table: "PlacementWeek",
                column: "VerifiedReportId",
                unique: true,
                filter: "[VerifiedReportId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_PurchaseOrder_ProviderPayment",
                schema: "commerce",
                table: "PurchaseOrder",
                columns: new[] { "Provider", "ProviderPaymentId" },
                unique: true,
                filter: "[ProviderPaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_QrSession_CompanyId_CompanyKind",
                schema: "attendance",
                table: "QrSession",
                columns: new[] { "CompanyId", "CompanyKind" });

            migrationBuilder.CreateIndex(
                name: "IX_QrSession_IssuedBy",
                schema: "attendance",
                table: "QrSession",
                column: "IssuedBy");

            migrationBuilder.CreateIndex(
                name: "IX_QrSession_PlacementId",
                schema: "attendance",
                table: "QrSession",
                column: "PlacementId");

            migrationBuilder.CreateIndex(
                name: "IX_Student_CollegeId_CollegeKind",
                schema: "core",
                table: "Student",
                columns: new[] { "CollegeId", "CollegeKind" });

            migrationBuilder.CreateIndex(
                name: "IX_Student_CvFileId",
                schema: "core",
                table: "Student",
                column: "CvFileId");

            migrationBuilder.CreateIndex(
                name: "IX_Student_UserId_CollegeId_Role",
                schema: "core",
                table: "Student",
                columns: new[] { "UserId", "CollegeId", "Role" });

            migrationBuilder.CreateIndex(
                name: "IX_Supervisor_CollegeId_CollegeKind",
                schema: "core",
                table: "Supervisor",
                columns: new[] { "CollegeId", "CollegeKind" });

            migrationBuilder.CreateIndex(
                name: "IX_Supervisor_UserId_CollegeId_Role",
                schema: "core",
                table: "Supervisor",
                columns: new[] { "UserId", "CollegeId", "Role" });

            migrationBuilder.CreateIndex(
                name: "IX_Task_CreatedBy",
                schema: "training",
                table: "Task",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Task_WeekId",
                schema: "training",
                table: "Task",
                column: "WeekId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskSubmission_ReviewedBy",
                schema: "training",
                table: "TaskSubmission",
                column: "ReviewedBy");

            migrationBuilder.CreateIndex(
                name: "IX_TaskSubmission_SubmittedBy",
                schema: "training",
                table: "TaskSubmission",
                column: "SubmittedBy");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_ListingId",
                schema: "support",
                table: "Ticket",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_PlacementId",
                schema: "support",
                table: "Ticket",
                column: "PlacementId");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_RecipientOrganizationId",
                schema: "support",
                table: "Ticket",
                column: "RecipientOrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_RecipientSupervisorId",
                schema: "support",
                table: "Ticket",
                column: "RecipientSupervisorId");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_RequesterId",
                schema: "support",
                table: "Ticket",
                column: "RequesterId");

            migrationBuilder.CreateIndex(
                name: "IX_Ticket_WeekId",
                schema: "support",
                table: "Ticket",
                column: "WeekId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketEntry_ActorId",
                schema: "support",
                table: "TicketEntry",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketEntry_Conversation",
                schema: "support",
                table: "TicketEntry",
                columns: new[] { "TicketId", "EntryNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_TicketEntry_RecipientSupervisorId",
                schema: "support",
                table: "TicketEntry",
                column: "RecipientSupervisorId");

            migrationBuilder.CreateIndex(
                name: "IX_UserAccount_CreatedBy",
                schema: "core",
                table: "UserAccount",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_UserAccount_OrganizationId",
                schema: "core",
                table: "UserAccount",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "UX_UserAccount_AuthSubject",
                schema: "core",
                table: "UserAccount",
                column: "ExternalAuthSubject",
                unique: true,
                filter: "[ExternalAuthSubject] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyReport_SubmittedBy",
                schema: "training",
                table: "WeeklyReport",
                column: "SubmittedBy");

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyReport_SupervisorId",
                schema: "training",
                table: "WeeklyReport",
                column: "SupervisorId");

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyReport_WeekId_ReportedHours",
                schema: "training",
                table: "WeeklyReport",
                columns: new[] { "WeekId", "ReportedHours" });

            migrationBuilder.CreateIndex(
                name: "UX_WeeklyReport_VerifiedWeek",
                schema: "training",
                table: "WeeklyReport",
                column: "WeekId",
                unique: true,
                filter: "[Decision]=N'Verified'");

            migrationBuilder.AddForeignKey(
                name: "FK_AcademicAssignment_StudentId_CollegeId",
                schema: "core",
                table: "AcademicAssignment",
                columns: new[] { "StudentId", "CollegeId" },
                principalSchema: "core",
                principalTable: "Student",
                principalColumns: new[] { "StudentId", "CollegeId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Application_CvFileId",
                schema: "recruitment",
                table: "Application",
                column: "CvFileId",
                principalSchema: "core",
                principalTable: "FileAsset",
                principalColumn: "FileId");

            migrationBuilder.AddForeignKey(
                name: "FK_Application_StudentId_CollegeId",
                schema: "recruitment",
                table: "Application",
                columns: new[] { "StudentId", "CollegeId" },
                principalSchema: "core",
                principalTable: "Student",
                principalColumns: new[] { "StudentId", "CollegeId" });

            // Constraints EF Core cannot model as relationships, then the append-only trigger.
            foreach (var statement in CompactSchemaSql.Up) migrationBuilder.Sql(statement);
            foreach (var statement in CompactSchemaSql.Triggers) migrationBuilder.Sql(statement);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Remove the constraints created with SQL before their tables are dropped.
            foreach (var statement in CompactSchemaSql.Down) migrationBuilder.Sql(statement);

            migrationBuilder.DropForeignKey(
                name: "FK_Application_DecidedBy",
                schema: "recruitment",
                table: "Application");

            migrationBuilder.DropForeignKey(
                name: "FK_FileAsset_OwnerId",
                schema: "core",
                table: "FileAsset");

            migrationBuilder.DropForeignKey(
                name: "FK_Listing_CreatedBy",
                schema: "recruitment",
                table: "Listing");

            migrationBuilder.DropForeignKey(
                name: "FK_Listing_DecidedBy",
                schema: "recruitment",
                table: "Listing");

            migrationBuilder.DropForeignKey(
                name: "FK_Placement_ActivatedBy",
                schema: "training",
                table: "Placement");

            migrationBuilder.DropForeignKey(
                name: "FK_Placement_CompletionApprovedBy",
                schema: "training",
                table: "Placement");

            migrationBuilder.DropForeignKey(
                name: "FK_Task_CreatedBy",
                schema: "training",
                table: "Task");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskSubmission_ReviewedBy",
                schema: "training",
                table: "TaskSubmission");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskSubmission_SubmittedBy",
                schema: "training",
                table: "TaskSubmission");

            migrationBuilder.DropForeignKey(
                name: "FK_Application_StudentId_CollegeId",
                schema: "recruitment",
                table: "Application");

            migrationBuilder.DropForeignKey(
                name: "FK_Application_CvFileId",
                schema: "recruitment",
                table: "Application");

            migrationBuilder.DropTable(
                name: "CollegeAvailability",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "CorrectionRequest",
                schema: "attendance");

            migrationBuilder.DropTable(
                name: "CvMatchRun",
                schema: "ai");

            migrationBuilder.DropTable(
                name: "Enrollment",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "Evaluation",
                schema: "training");

            migrationBuilder.DropTable(
                name: "History",
                schema: "core");

            migrationBuilder.DropTable(
                name: "Meeting",
                schema: "meetings");

            migrationBuilder.DropTable(
                name: "Notification",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "Partnership",
                schema: "core");

            migrationBuilder.DropTable(
                name: "TicketEntry",
                schema: "support");

            migrationBuilder.DropTable(
                name: "WeeklyReport",
                schema: "training");

            migrationBuilder.DropTable(
                name: "AttendanceRecord",
                schema: "attendance");

            migrationBuilder.DropTable(
                name: "Course",
                schema: "learning");

            migrationBuilder.DropTable(
                name: "PurchaseOrder",
                schema: "commerce");

            migrationBuilder.DropTable(
                name: "AcademicAssignment",
                schema: "core");

            migrationBuilder.DropTable(
                name: "Ticket",
                schema: "support");

            migrationBuilder.DropTable(
                name: "QrSession",
                schema: "attendance");

            migrationBuilder.DropTable(
                name: "Supervisor",
                schema: "core");

            migrationBuilder.DropTable(
                name: "UserAccount",
                schema: "core");

            migrationBuilder.DropTable(
                name: "Student",
                schema: "core");

            migrationBuilder.DropTable(
                name: "FileAsset",
                schema: "core");

            migrationBuilder.DropTable(
                name: "TaskSubmission",
                schema: "training");

            migrationBuilder.DropTable(
                name: "Task",
                schema: "training");

            migrationBuilder.DropTable(
                name: "PlacementWeek",
                schema: "training");

            migrationBuilder.DropTable(
                name: "Placement",
                schema: "training");

            migrationBuilder.DropTable(
                name: "Application",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "Listing",
                schema: "recruitment");

            migrationBuilder.DropTable(
                name: "Organization",
                schema: "core");
        }
    }
}
