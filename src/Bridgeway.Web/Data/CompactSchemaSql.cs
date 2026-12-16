namespace Bridgeway.Web.Data;

/// <summary>
/// Constraints EF Core cannot express as relationships: keys that include a nullable or identity
/// column (EF alternate keys must be non-nullable), foreign keys whose columns are partly nullable,
/// and the History trigger. The initial migration runs these after the tables are created.
/// </summary>
internal static class CompactSchemaSql
{
    public static readonly string[] Triggers = new string[]
    {
        "CREATE TRIGGER [core].[TR_History_AppendOnly] ON [core].[History] INSTEAD OF UPDATE, DELETE AS\nBEGIN\n  SET NOCOUNT ON;\n  THROW 51001, N'History rows are append-only.', 1;\nEND",
    };

    public static readonly string[] Up = new string[]
    {
        "ALTER TABLE [core].[UserAccount] ADD CONSTRAINT [UQ_UserAccount_Scope] UNIQUE ([UserId], [OrganizationId], [Role]);",
        "ALTER TABLE [core].[History] ADD CONSTRAINT [UQ_History_Number] UNIQUE ([HistoryNumber]);",
        "ALTER TABLE [training].[WeeklyReport] ADD CONSTRAINT [UQ_WeeklyReport_VerifiedScope] UNIQUE ([ReportId], [WeekId], [ReportedHours], [Decision]);",
        "ALTER TABLE [support].[TicketEntry] ADD CONSTRAINT [UQ_TicketEntry_Sequence] UNIQUE ([EntryNumber]);",
        "ALTER TABLE [core].[Student] WITH CHECK ADD CONSTRAINT [FK_Student_UserId_CollegeId_Role] FOREIGN KEY ([UserId], [CollegeId], [Role]) REFERENCES [core].[UserAccount] ([UserId], [OrganizationId], [Role]) ON DELETE NO ACTION ON UPDATE NO ACTION;",
        "ALTER TABLE [core].[Supervisor] WITH CHECK ADD CONSTRAINT [FK_Supervisor_UserId_CollegeId_Role] FOREIGN KEY ([UserId], [CollegeId], [Role]) REFERENCES [core].[UserAccount] ([UserId], [OrganizationId], [Role]) ON DELETE NO ACTION ON UPDATE NO ACTION;",
        "ALTER TABLE [training].[Placement] WITH CHECK ADD CONSTRAINT [FK_Placement_ApprovedAssessmentId_PlacementId_ApprovedAssessmentKind] FOREIGN KEY ([ApprovedAssessmentId], [PlacementId], [ApprovedAssessmentKind]) REFERENCES [training].[Evaluation] ([EvaluationId], [PlacementId], [Kind]) ON DELETE NO ACTION ON UPDATE NO ACTION;",
        "ALTER TABLE [training].[PlacementWeek] WITH CHECK ADD CONSTRAINT [FK_PlacementWeek_VerifiedReportId_WeekId_AllocatedHours_Status] FOREIGN KEY ([VerifiedReportId], [WeekId], [AllocatedHours], [Status]) REFERENCES [training].[WeeklyReport] ([ReportId], [WeekId], [ReportedHours], [Decision]) ON DELETE NO ACTION ON UPDATE NO ACTION;",
        "ALTER TABLE [training].[Evaluation] WITH CHECK ADD CONSTRAINT [FK_Evaluation_CompanyEvaluationId_PlacementId_LinkedKind] FOREIGN KEY ([CompanyEvaluationId], [PlacementId], [LinkedKind]) REFERENCES [training].[Evaluation] ([EvaluationId], [PlacementId], [Kind]) ON DELETE NO ACTION ON UPDATE NO ACTION;",
    };

    public static readonly string[] Down = new string[]
    {
        "ALTER TABLE [training].[Evaluation] DROP CONSTRAINT [FK_Evaluation_CompanyEvaluationId_PlacementId_LinkedKind];",
        "ALTER TABLE [training].[PlacementWeek] DROP CONSTRAINT [FK_PlacementWeek_VerifiedReportId_WeekId_AllocatedHours_Status];",
        "ALTER TABLE [training].[Placement] DROP CONSTRAINT [FK_Placement_ApprovedAssessmentId_PlacementId_ApprovedAssessmentKind];",
        "ALTER TABLE [core].[Supervisor] DROP CONSTRAINT [FK_Supervisor_UserId_CollegeId_Role];",
        "ALTER TABLE [core].[Student] DROP CONSTRAINT [FK_Student_UserId_CollegeId_Role];",
        "ALTER TABLE [core].[UserAccount] DROP CONSTRAINT [UQ_UserAccount_Scope];",
        "ALTER TABLE [core].[History] DROP CONSTRAINT [UQ_History_Number];",
        "ALTER TABLE [training].[WeeklyReport] DROP CONSTRAINT [UQ_WeeklyReport_VerifiedScope];",
        "ALTER TABLE [support].[TicketEntry] DROP CONSTRAINT [UQ_TicketEntry_Sequence];",
    };
}
