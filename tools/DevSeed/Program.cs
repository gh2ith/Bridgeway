using System.Net.Http.Json;
using System.Security.Cryptography;
using Bridgeway.Web.Data;
using Bridgeway.Web.Identity;
using Bridgeway.Web.Services.Accounts;
using Bridgeway.Web.Services.Applications;
using Bridgeway.Web.Services.Listings;
using Bridgeway.Web.Services.Training;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Realistic development records for the local database, written through the real services so every rule applies.
// Fictional people and organizations only; every address ends in .invalid. New accounts get a random password that is
// never printed or stored here, and no Clerk sign-in is created for them: they exist as data, not as sign-ins.
//
// Undo: restore the backup taken before the first run (ask before doing this, it replaces the whole database):
//   RESTORE DATABASE [Bridgeway_Validation_Clerk]
//   FROM DISK = 'C:\Program Files\Microsoft SQL Server\MSSQL17.MSSQLSERVER\MSSQL\Backup\Bridgeway_Validation_Clerk-before-seed-20261205.bak'
//   WITH REPLACE

const string DatabaseName = "Bridgeway_Validation_Clerk";
if (!DatabaseName.StartsWith("Bridgeway_Validation_", StringComparison.Ordinal)) throw new InvalidOperationException("Refusing to use this database.");
if (!args.Contains("--apply"))
{
    Console.WriteLine($"Dry run. This writes development records to {DatabaseName}. Run again with --apply to write them.");
    return 0;
}

var services = new ServiceCollection();
services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
services.AddDbContext<BridgewayDbContext>(o => o.UseSqlServer($"Server=localhost;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True"));
services.AddBridgewayIdentity();
services.AddScoped<AccountService>();
services.AddScoped<AccountManagementService>();
services.AddScoped<ListingService>();
services.AddScoped<ApplicationService>();
services.AddScoped<InterviewService>();
services.AddScoped<TrainingService>();
services.AddScoped<CompletionService>();
services.AddScoped<AttendanceService>();
services.AddScoped<MeetingService>();
services.AddScoped<TicketService>();
await using var provider = services.BuildServiceProvider();

async Task<T> Use<TService, T>(Func<TService, Task<T>> action) where TService : notnull
{
    await using var scope = provider.CreateAsyncScope();
    return await action(scope.ServiceProvider.GetRequiredService<TService>());
}

var step = 0;
T Must<T>(string name, Outcome<T> o)
{
    step++;
    if (!o.Succeeded) throw new SeedStopped($"Step {step} \"{name}\" failed: {o.Failure}: {o.Message}");
    Console.WriteLine($"  ok  {name}");
    return o.Value!;
}
CreatedAccount MustAccount(string name, AccountResult r)
{
    step++;
    if (!r.Succeeded) throw new SeedStopped($"Step {step} \"{name}\" failed: {r.Failure}: {r.Message}");
    Console.WriteLine($"  ok  {name}");
    return r.Account!;
}
string Password() => "Tmp-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)) + "a";

// ---- The six existing accounts act, so their sign-ins see this data ----
var platformAdmin = Guid.Parse("63091814-4DEE-F111-A040-F89E94F1A530");
var collegeAdmin = Guid.Parse("AD6977C8-4CF0-46A3-9FA8-C66BE466A2AB");
var supervisorUser = Guid.Parse("AC32BCEF-2197-4DC6-A6B2-26AE72AC9752");
var supervisorProfile = Guid.Parse("754B8694-0E73-4370-AA49-AA8E9A82047D");
var companyAdmin = Guid.Parse("8C002ADB-8955-4B46-9F2C-F31EF6F98F40");
var studentOneUser = Guid.Parse("2475C66F-02D1-49F3-ADF5-FBCAAB5B687B");
var studentTwoUser = Guid.Parse("529DB089-1640-46DE-A197-E6ECB5A54EAF");
var studentTwoProfile = Guid.Parse("CFD96331-0427-4BEB-BCFE-274220A0A41C");
var collegeId = Guid.Parse("3A15AF19-0F51-4089-A824-AB942A47A590");

const string Marker = "HRB-LOG";

try
{
    await using (var scope = provider.CreateAsyncScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<BridgewayDbContext>();
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count > 0) throw new SeedStopped("The database has migrations that are not applied: " + string.Join(", ", pending) + ". Nothing was written.");
        var accounts = await db.UserAccounts.AsNoTracking().CountAsync(u => new[] { platformAdmin, collegeAdmin, supervisorUser, companyAdmin, studentOneUser, studentTwoUser }.Contains(u.UserId) && u.Status == "Active");
        if (accounts != 6) throw new SeedStopped($"Expected the six existing active accounts, found {accounts}. Nothing was written.");
        // --create-student <email> "<full name>" [weeks]: a Clerk test-mode student with no password, signed in by email code, then put into training.
        var createAt = Array.IndexOf(args, "--create-student");
        if (createAt >= 0)
        {
            var created = await CreateTestStudentAsync(db, args.ElementAtOrDefault(createAt + 1), args.ElementAtOrDefault(createAt + 2));
            return created != 0 ? created : await StartTrainingAsync(db, args.ElementAtOrDefault(createAt + 1), int.TryParse(args.ElementAtOrDefault(createAt + 3), out var cw) ? cw : 2);
        }
        // --finish-training <email>: verify every remaining week of the student's active placement, so the final evaluation can start.
        var finishAt = Array.IndexOf(args, "--finish-training");
        if (finishAt >= 0) return await FinishTrainingAsync(db, args.ElementAtOrDefault(finishAt + 1));
        // --start-training <email> [weeks]: put a student the college already created into active training at Validation Company.
        var startAt = Array.IndexOf(args, "--start-training");
        if (startAt >= 0) return await StartTrainingAsync(db, args.ElementAtOrDefault(startAt + 1), int.TryParse(args.ElementAtOrDefault(startAt + 2), out var w) ? w : 2);
        if (await db.Organizations.AnyAsync(o => o.ReferenceCode == Marker))
        {
            Console.WriteLine("The development records are already in place. Nothing was written.");
            return 0;
        }
    }

    Console.WriteLine($"Writing development records to {DatabaseName}.\n");
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var deadline = today.AddDays(30);

    // ---- Organizations and people ----
    Console.WriteLine("Organizations and people");
    var harbor = MustAccount("Platform Admin creates Harborline Logistics", await Use<AccountService, AccountResult>(s => s.CreateCompanyAsync(platformAdmin,
        new CreateOrganizationRequest("Harborline Logistics", Marker, "Aqaba", "14 Port Road", "+962 3 201 4400", "https://harborline.invalid",
            "Rana Haddad", "rana.haddad@harborline.invalid", "+962 79 410 2201", "Talent Lead", Password()))));
    var eastgate = MustAccount("Platform Admin creates Eastgate Technical College", await Use<AccountService, AccountResult>(s => s.CreateCollegeAsync(platformAdmin,
        new CreateOrganizationRequest("Eastgate Technical College", "EGT-COL", "Irbid", "3 University Street", "+962 2 710 3300", "https://eastgate.invalid",
            "Omar Khalil", "omar.khalil@eastgate.invalid", "+962 79 410 3302", "Internship Coordinator", Password()))));
    var eastgateId = eastgate.OrganizationId!.Value;
    var eastgateSup = MustAccount("Eastgate creates a supervisor", await Use<AccountService, AccountResult>(s => s.CreateSupervisorAsync(eastgate.UserId,
        new CreateSupervisorRequest(eastgateId, "Dr. Lina Saleh", "lina.saleh@eastgate.invalid", "+962 79 410 3310", "Faculty of Engineering", "Computer Engineering", "Dr.", Password()))));
    var eastgateStudent = MustAccount("Eastgate creates Yazan Odeh", await Use<AccountService, AccountResult>(s => s.CreateStudentAsync(eastgate.UserId,
        new CreateStudentRequest(eastgateId, "Yazan Odeh", "EGT-21-0412", "yazan.odeh@eastgate.invalid", "+962 79 410 3321", "Faculty of Engineering", "Computer Engineering", "4", 3.41m, eastgateSup.ProfileId, Password()))));
    MustAccount("Eastgate creates Dana Mansour", await Use<AccountService, AccountResult>(s => s.CreateStudentAsync(eastgate.UserId,
        new CreateStudentRequest(eastgateId, "Dana Mansour", "EGT-22-0187", "dana.mansour@eastgate.invalid", "+962 79 410 3322", "Faculty of Engineering", "Computer Engineering", "3", 3.12m, eastgateSup.ProfileId, Password()))));

    CreateStudentRequest Student(string name, string number, string email, string year, decimal gpa, Guid? sup) =>
        new(collegeId, name, number, email, "+962 79 410 22" + number[^2..], "Faculty of IT", "Software Engineering", year, gpa, sup, Password());
    var leen = MustAccount("College admin creates Leen Abbas", await Use<AccountService, AccountResult>(s => s.CreateStudentAsync(collegeAdmin, Student("Leen Abbas", "VAL-2203", "leen.abbas@students.invalid", "4", 3.67m, supervisorProfile))));
    var kareem = MustAccount("College admin creates Kareem Nasser", await Use<AccountService, AccountResult>(s => s.CreateStudentAsync(collegeAdmin, Student("Kareem Nasser", "VAL-2204", "kareem.nasser@students.invalid", "4", 3.05m, supervisorProfile))));
    var maya = MustAccount("College admin creates Maya Hourani", await Use<AccountService, AccountResult>(s => s.CreateStudentAsync(collegeAdmin, Student("Maya Hourani", "VAL-2205", "maya.hourani@students.invalid", "3", 3.48m, supervisorProfile))));
    var sami = MustAccount("College admin creates Sami Qasem", await Use<AccountService, AccountResult>(s => s.CreateStudentAsync(collegeAdmin, Student("Sami Qasem", "VAL-2206", "sami.qasem@students.invalid", "3", 2.91m, supervisorProfile))));
    MustAccount("College admin creates Noor Zaid (no supervisor yet)", await Use<AccountService, AccountResult>(s => s.CreateStudentAsync(collegeAdmin, Student("Noor Zaid", "VAL-2207", "noor.zaid@students.invalid", "2", 3.22m, null))));
    Must("College admin assigns the supervisor to Validation Student Two", await Use<AccountManagementService, Outcome<bool>>(m => m.AssignSupervisorAsync(collegeAdmin, studentTwoProfile, supervisorProfile)));

    // ---- Listings ----
    Console.WriteLine("\nListings");
    IReadOnlyList<ScheduleWeek> Schedule(params string[] titles) => titles.Select((t, i) => new ScheduleWeek(i + 1, t, 15)).ToList();
    var backendWeeks = Schedule("Onboarding and tooling", "Codebase tour", "First API endpoint", "Data access", "Testing", "Code review practice", "Feature delivery", "Handover and demo");
    var dataWeeks = Schedule("Data sources", "Cleaning pipeline", "Exploratory analysis", "Dashboards", "Forecasting basics", "Quality checks", "Stakeholder report", "Final presentation");
    var uxWeeks = Schedule("Research plan", "User interviews", "Synthesis", "Journey maps", "Wireframes", "Usability testing", "Iteration", "Findings readout");
    var opsWeeks = Schedule("Warehouse systems", "Shipment data", "Route reporting", "Inventory alerts", "Automation scripts", "Monitoring", "Process review", "Final handover");

    async Task<ListingView> Listing(string label, Guid company, ListingContent content, string? decision, string? reason = null)
    {
        var made = Must(label + ": created", await Use<ListingService, Outcome<ListingView>>(l => l.CreateAsync(company, content)));
        if (decision is null) return made;
        return Must(label + ": " + decision.ToLowerInvariant(), await Use<ListingService, Outcome<ListingView>>(l => l.ModerateAsync(platformAdmin, made.ListingId, new ModerationBody(decision, reason))));
    }
    var backend = await Listing("Backend Engineering Internship", companyAdmin, new ListingContent("Backend Engineering Internship", "software", "Software development", "Amman", "Hybrid",
        "Join the platform team to build and test ASP.NET Core services, with weekly code reviews and a mentor.", 4, deadline,
        ["C#", "SQL", "REST APIs", "Git"], ["Object-oriented programming", "Databases course"], ["Tell us about a project you are proud of."], backendWeeks, [collegeId]), "Published");
    var data = await Listing("Data Analytics Internship", companyAdmin, new ListingContent("Data Analytics Internship", "data", "Data and analytics", "Amman", "On-site",
        "Turn operational data into dashboards and short reports for the operations team.", 2, deadline,
        ["Python", "SQL", "Power BI"], ["Statistics course"], ["Which tools have you used for data analysis?"], dataWeeks, [collegeId]), "Published");
    var ux = await Listing("UX Research Internship", companyAdmin, new ListingContent("UX Research Internship", "other", "Design and research", "Amman", "Remote",
        "Plan and run user interviews, then turn findings into journey maps and wireframes.", 2, deadline,
        ["User interviews", "Figma", "Writing"], [], ["Describe a time you changed your mind after hearing from a user."], uxWeeks, [collegeId]), "Published");
    await Listing("Mobile Developer Internship", companyAdmin, new ListingContent("Mobile Developer Internship", "mobile", "Mobile development", "Amman", "Hybrid",
        "Help build the field app used by our delivery partners.", 2, deadline, ["Kotlin", "Flutter"], [], [], backendWeeks, [collegeId]), null);
    await Listing("Cloud Support Internship", companyAdmin, new ListingContent("Cloud Support Internship", "cloud", "Cloud", "Amman", "On-site",
        "Support the infrastructure team.", 1, deadline, ["Linux"], [], [], backendWeeks, [collegeId]), "Rejected", "Please describe the weekly tasks and who mentors the intern.");
    var ops = await Listing("Operations Systems Internship", harbor.UserId, new ListingContent("Operations Systems Internship", "software", "Software development", "Aqaba", "On-site",
        "Work with the logistics systems team on shipment tracking reports and small automation scripts.", 3, deadline,
        ["Python", "SQL", "Excel"], [], ["Why are you interested in logistics?"], opsWeeks, [collegeId]), "Published");

    // ---- Applications ----
    Console.WriteLine("\nApplications");
    Task<Outcome<ApplicationView>> Apply(Guid student, ListingView l, string answer) => Use<ApplicationService, Outcome<ApplicationView>>(a => a.ApplyAsync(student, new ApplyRequest(l.ListingId, [answer])));
    Task<Outcome<ApplicationView>> Decide(Guid company, Guid app, string decision, string? reason = null) => Use<ApplicationService, Outcome<ApplicationView>>(a => a.DecideAsync(company, app, new DecideRequest(decision, reason)));

    var oneApp = Must("Validation Student applies to Backend Engineering", await Apply(studentOneUser, backend, "I built a booking API for a student club with ASP.NET Core and SQL Server."));
    var leenApp = Must("Leen Abbas applies to Backend Engineering", await Apply(leen.UserId, backend, "I maintained the faculty's lab reservation system for a year."));
    var kareemApp = Must("Kareem Nasser applies to Backend Engineering", await Apply(kareem.UserId, backend, "My graduation project is an inventory service with a REST API."));
    var mayaApp = Must("Maya Hourani applies to UX Research", await Apply(maya.UserId, ux, "A usability test showed our onboarding confused new users, so we rewrote it."));
    var twoData = Must("Validation Student Two applies to Data Analytics", await Apply(studentTwoUser, data, "Python with pandas, SQL Server and Power BI."));
    var twoUx = Must("Validation Student Two applies to UX Research", await Apply(studentTwoUser, ux, "Interviews with classmates changed the layout of our study app."));
    Must("Validation Student Two applies to Operations Systems", await Apply(studentTwoUser, ops, "My family runs a small shipping office and I like solving its problems."));
    Must("Sami Qasem applies to Data Analytics", await Apply(sami.UserId, data, "Excel and some SQL from my databases course."));
    Must("Yazan Odeh applies to Operations Systems", await Apply(eastgateStudent.UserId, ops, "I automated our lab's equipment log with Python."));

    Must("Company accepts Validation Student", await Decide(companyAdmin, oneApp.ApplicationId, "Accepted"));
    Must("Company accepts Leen Abbas", await Decide(companyAdmin, leenApp.ApplicationId, "Accepted"));
    Must("Company accepts Kareem Nasser", await Decide(companyAdmin, kareemApp.ApplicationId, "Accepted"));
    Must("Company declines Maya Hourani", await Decide(companyAdmin, mayaApp.ApplicationId, "Rejected", "We chose a candidate with more interview experience this cycle."));

    Console.WriteLine("\nInterviews");
    Must("Company requests an on-site interview with Validation Student Two", await Use<InterviewService, Outcome<InterviewView>>(i => i.RequestAsync(companyAdmin, twoUx.ApplicationId,
        new InterviewDetails(DateTime.UtcNow.AddDays(4).Date.AddHours(9), 45, "On site", "Head office, meeting room 2", null, "Bring one research example you worked on."))));
    Must("Company requests a phone interview with Validation Student Two", await Use<InterviewService, Outcome<InterviewView>>(i => i.RequestAsync(companyAdmin, twoData.ApplicationId,
        new InterviewDetails(DateTime.UtcNow.AddDays(6).Date.AddHours(11), 30, "Phone", "The company will call you from +962 6 555 0100", null, "A short call about your analysis experience."))));

    // ---- Placements ----
    Console.WriteLine("\nPlacements");
    Task<Outcome<PlacementView>> Tr(Func<TrainingService, Task<Outcome<PlacementView>>> f) => Use(f);
    var onePlacement = Must("College activates Validation Student's placement", await Tr(t => t.ActivateAsync(collegeAdmin, oneApp.ApplicationId))).PlacementId;
    var leenPlacement = Must("College activates Leen Abbas's placement", await Tr(t => t.ActivateAsync(collegeAdmin, leenApp.ApplicationId))).PlacementId;
    var kareemPlacement = Must("College activates Kareem Nasser's placement", await Tr(t => t.ActivateAsync(collegeAdmin, kareemApp.ApplicationId))).PlacementId;

    string[][] objectives =
    [
        ["Set up the development environment", "Meet the team and the mentor"],
        ["Read the service architecture notes", "Trace one request end to end"],
        ["Build a read endpoint with validation", "Write its documentation"],
        ["Add a repository with parameterised queries", "Handle not-found cases"],
        ["Write unit tests for the endpoint", "Reach the team's coverage target"],
        ["Review two pull requests", "Address review comments on your own work"],
        ["Deliver the assigned feature", "Demo it to the team"],
        ["Write the handover notes", "Present the internship summary"],
    ];
    string[] tasks = ["Environment setup checklist", "Architecture summary", "Orders endpoint", "Orders repository", "Endpoint test suite", "Pull request reviews", "Feature delivery notes", "Handover document"];

    async Task<PlacementView> Week(string who, Guid placement, Guid student, int index, string? supervisorDecision, bool studentSubmits = true, bool companyReports = true)
    {
        var p = Must($"{who} week {index + 1}: plan", await Tr(t => t.GetAsync(companyAdmin, placement)));
        var week = p.Weeks[index];
        p = Must($"{who} week {index + 1}: objectives", await Tr(t => t.UpdateWeekPlanAsync(companyAdmin, week.WeekId, new UpdateWeekPlanRequest(week.AgreedTitle, objectives[index].Select(o => new WeekObjectiveInput(null, o)).ToList()))));
        p = Must($"{who} week {index + 1}: task", await Tr(t => t.SaveTaskAsync(companyAdmin, week.WeekId, null, new SaveTaskRequest(tasks[index], "Follow the team guide and attach anything that helps the reviewer.", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7), [new FileInput("task-brief.txt", "text/plain", 10, "Task brief"u8.ToArray())]))));
        var task = p.Weeks[index].Tasks.Last();
        if (!studentSubmits) return p;
        p = Must($"{who} week {index + 1}: student submits", await Tr(t => t.SubmitTaskAsync(student, task.TaskId, new SubmitTaskRequest($"{tasks[index]} is ready for review. Notes are in the description.", null, null))));
        if (!companyReports) return p;
        var submission = p.Weeks[index].Tasks.Single(t => t.TaskId == task.TaskId).Submissions.MaxBy(s => s.VersionNumber)!;
        Must($"{who} week {index + 1}: company marks the task completed", await Tr(t => t.ReviewTaskAsync(companyAdmin, submission.SubmissionId, new ReviewTaskRequest("Completed", "Clear and complete. Thank you."))));
        foreach (var objective in p.Weeks[index].Objectives)
            Must($"{who} week {index + 1}: objective result", await Tr(t => t.SetObjectiveResultAsync(companyAdmin, week.WeekId, objective.ObjectiveId, new SetObjectiveResultRequest(true, "Checked with the mentor."))));
        p = Must($"{who} week {index + 1}: company submits the report", await Tr(t => t.SubmitReportAsync(companyAdmin, week.WeekId, new SubmitReportRequest("Steady progress this week. Communicates well and asks good questions."))));
        if (supervisorDecision is null) return p;
        var report = p.Weeks[index].Reports.MaxBy(r => r.SubmissionNumber)!;
        var notes = supervisorDecision == "Verified" ? null : "Please add which objectives the task evidence covers.";
        return Must($"{who} week {index + 1}: supervisor {supervisorDecision.ToLowerInvariant()}", await Tr(t => t.ReviewReportAsync(supervisorUser, report.ReportId, new ReviewReportRequest(supervisorDecision, notes))));
    }

    // Leen: all eight weeks verified, then evaluation, assessment and college confirmation.
    for (var i = 0; i < 8; i++) await Week("Leen", leenPlacement, leen.UserId, i, "Verified");
    await Use<CompletionService, int>(async c =>
    {
        Must("Company submits Leen's final evaluation", await c.SubmitCompanyEvaluationAsync(companyAdmin, leenPlacement, new CompanyEvaluationRequest(new EvaluationScores(5, 5, 4, 5, 4, 4, 5, 4), "Dependable, curious and quick to learn. Delivered her feature on time.", SeedSignature)));
        return 0;
    });
    await Use<CompletionService, int>(async c =>
    {
        Must("Supervisor submits Leen's academic assessment", await c.SubmitAcademicAssessmentAsync(supervisorUser, leenPlacement, new AcademicAssessmentRequest("Meets requirements", "Meets requirements", "Meets requirements", "Weekly evidence is complete and matches the course outcomes.", SeedSignature)));
        return 0;
    });
    await Use<CompletionService, int>(async c =>
    {
        Must("College confirms Leen's completion", await c.ConfirmCompletionAsync(collegeAdmin, leenPlacement, new ConfirmCompletionRequest(true, SeedSignature)));
        return 0;
    });

    // Validation Student: weeks 1-3 verified, week 4 waiting for the supervisor, week 5 waiting for the company's task review.
    for (var i = 0; i < 3; i++) await Week("Validation Student", onePlacement, studentOneUser, i, "Verified");
    await Week("Validation Student", onePlacement, studentOneUser, 3, null);
    await Week("Validation Student", onePlacement, studentOneUser, 4, null, studentSubmits: true, companyReports: false);

    // Kareem: week 1 verified, week 2 returned for revision.
    await Week("Kareem", kareemPlacement, kareem.UserId, 0, "Verified");
    await Week("Kareem", kareemPlacement, kareem.UserId, 1, "Revision requested");

    // ---- Attendance (today only: codes record the day they are scanned) ----
    Console.WriteLine("\nAttendance");
    foreach (var (who, placement) in new[] { ("Validation Student", onePlacement), ("Kareem", kareemPlacement) })
    {
        var code = Must($"Company issues {who}'s check-in code", await Use<AttendanceService, Outcome<IssuedCodeView>>(a => a.IssueAsync(companyAdmin, new IssueCodeRequest("Individual", "CheckIn", placement))));
        await Use<AttendanceService, int>(async a => { Must($"Company scans {who}'s check-in code", await a.RedeemAsync(companyAdmin, new RedeemCodeRequest(code.Token))); return 0; });
    }

    // ---- Academic meeting ----
    Console.WriteLine("\nMeetings");
    await Use<MeetingService, int>(async m =>
    {
        // A placeholder link that passes the Zoom format check without pointing at anyone's real meeting.
        Must("Supervisor requests a progress meeting with Validation Student", await m.RequestAsync(supervisorUser, new RequestAcademicMeetingRequest(Guid.Parse("876769C1-C17A-4E37-A642-B2FE129B51B9"),
            new AcademicMeetingDetails("Mid-placement progress check", DateTime.UtcNow.AddDays(3).Date.AddHours(10), 30, "https://zoom.us/j/0000000000", "Bring your week 4 task notes."))));
        return 0;
    });

    // ---- Support tickets along each routing path ----
    Console.WriteLine("\nSupport tickets");
    async Task<TicketDetail> Open(string label, Guid actor, string subject, string category, string body, Guid? placement = null) =>
        Must(label, await Use<TicketService, Outcome<TicketDetail>>(t => t.OpenAsync(actor, new OpenTicketRequest(subject, category, body, placement, null, null))));
    var studentTicket = await Open("Validation Student asks the supervisor", studentOneUser, "Week 4 report timing", "Training", "My company submitted week 4. When will it be reviewed?", onePlacement);
    Must("Supervisor replies", await Use<TicketService, Outcome<TicketDetail>>(t => t.ReplyAsync(supervisorUser, studentTicket.Ticket.TicketId, new TicketReplyRequest("I will review it this week. Make sure your task notes are complete."))));
    await Open("Validation Student Two asks the supervisor", studentTwoUser, "Interview preparation", "Applications", "I have two interviews next week. Can we talk about preparing?");
    var supTicket = await Open("Supervisor asks the college", supervisorUser, "Revision policy for weekly reports", "Training", "How many revision rounds are allowed before a week is escalated?");
    Must("College admin replies", await Use<TicketService, Outcome<TicketDetail>>(t => t.ReplyAsync(collegeAdmin, supTicket.Ticket.TicketId, new TicketReplyRequest("There is no fixed limit. Contact me if a week is returned more than twice."))));
    await Open("Company asks Platform Admin", companyAdmin, "Cloud Support listing was rejected", "Listings", "We have added the weekly tasks. Should we submit a new listing?");
    await Open("College admin asks Platform Admin", collegeAdmin, "Adding a second program", "Account", "Can our college run a summer program alongside the regular one?");

    Console.WriteLine($"\nDone: {step} steps, all written through the real services.");
    return 0;
}
catch (SeedStopped stop)
{
    Console.Error.WriteLine("\nSTOPPED. " + stop.Message);
    Console.Error.WriteLine("Records written before this step remain. To undo everything, restore the backup named at the top of Program.cs (ask first).");
    return 1;
}

// Creates a Validation College student and a linked Clerk development login with no password. Only Clerk test addresses
// (+clerk_test@) are accepted, so sign-in uses Clerk's fixed test code and no real email is sent. Never sets or prints a password.
async Task<int> CreateTestStudentAsync(BridgewayDbContext db, string? email, string? fullName)
{
    if (string.IsNullOrWhiteSpace(email) || !email.Contains("+clerk_test@", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(fullName))
        throw new SeedStopped("Usage: --apply --create-student <name+clerk_test@example.com> \"Full Name\" [verified weeks]. Nothing was written.");
    var secrets = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddUserSecrets("Bridgeway.Web.Clerk-Development").Build();
    var secret = secrets["Clerk:SecretKey"];
    if (secret is null || !secret.StartsWith("sk_test_", StringComparison.Ordinal)) throw new SeedStopped("A Clerk development (sk_test_) key is required. Nothing was written.");
    if (await db.UserAccounts.AnyAsync(u => u.Email == email.Trim().ToLower())) throw new SeedStopped($"{email} already belongs to an account. Nothing was written.");

    var account = MustAccount($"College admin creates {fullName}", await Use<AccountService, AccountResult>(s => s.CreateStudentAsync(collegeAdmin,
        new CreateStudentRequest(collegeId, fullName.Trim(), "VAL-" + Random.Shared.Next(3000, 9999), email.Trim(), "+962 79 410 2290", "Faculty of IT", "Software Engineering", "4", 3.30m, supervisorProfile, Password()))));

    using var http = new HttpClient { BaseAddress = new Uri("https://api.clerk.com/v1/"), Timeout = TimeSpan.FromSeconds(20) };
    http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", secret);
    var response = await http.PostAsJsonAsync("users", new { email_address = new[] { email.Trim().ToLower() }, external_id = account.UserId.ToString("D"), skip_password_requirement = true, delete_self_enabled = false });
    var body = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode)
        throw new SeedStopped($"Clerk refused the login ({(int)response.StatusCode}): {body[..Math.Min(body.Length, 300)]}. The Bridgeway account exists without a sign-in.");
    var subject = System.Text.Json.JsonDocument.Parse(body).RootElement.GetProperty("id").GetString()!;
    // Link the login, and drop the first-use password change: this account has no password and signs in by email code.
    await db.UserAccounts.Where(u => u.UserId == account.UserId).ExecuteUpdateAsync(u => u.SetProperty(x => x.ExternalAuthSubject, subject));
    await db.Users.Where(u => u.Id == account.UserId).ExecuteUpdateAsync(u => u.SetProperty(x => x.MustChangePassword, false));
    Console.WriteLine("  ok  Clerk development login linked (no password; sign in with an email code)");
    return 0;
}

// Applies to Backend Engineering, is accepted by Validation Company, has the placement activated by the college, and gets
// `verifiedWeeks` weeks verified plus the next week's task submitted and waiting for the company. Never contacts Clerk.
async Task<int> StartTrainingAsync(BridgewayDbContext db, string? email, int verifiedWeeks)
{
    if (string.IsNullOrWhiteSpace(email) || verifiedWeeks is < 0 or > 7) throw new SeedStopped("Usage: --apply --start-training <student email> [verified weeks 0-7]. Nothing was written.");
    var student = await db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email.Trim().ToLower() && u.Role == "Student" && u.Status == "Active" && u.OrganizationId == collegeId);
    if (student is null) throw new SeedStopped($"No active Validation College student with the email {email}. Create them in the college dashboard first. Nothing was written.");
    var profile = await db.Students.AsNoTracking().FirstAsync(s => s.UserId == student.UserId);
    if (await db.Placements.AnyAsync(p => p.StudentId == profile.StudentId && p.Status == "Active")) throw new SeedStopped($"{student.FullName} already has an active placement. Nothing was written.");
    var companyOrg = await db.UserAccounts.AsNoTracking().Where(u => u.UserId == companyAdmin).Select(u => u.OrganizationId).FirstAsync();
    var listing = await db.Listings.AsNoTracking().FirstOrDefaultAsync(l => l.CompanyId == companyOrg && l.Title == "Backend Engineering Internship" && l.Status == "Published")
        ?? throw new SeedStopped("The published Backend Engineering Internship listing was not found. Nothing was written.");
    var questions = System.Text.Json.JsonSerializer.Deserialize<List<object>>(listing.QuestionsJson)?.Count ?? 0;
    Console.WriteLine($"Starting training for {student.FullName} ({(student.ExternalAuthSubject is null ? "no sign-in" : "can sign in")}).");

    if (!await db.AcademicAssignments.AnyAsync(a => a.StudentId == profile.StudentId && a.EndedAt == null))
        Must("College admin assigns the academic supervisor", await Use<AccountManagementService, Outcome<bool>>(m => m.AssignSupervisorAsync(collegeAdmin, profile.StudentId, supervisorProfile)));
    var answers = Enumerable.Repeat("I built a small REST API for a university club and want to learn how a production team works.", questions).ToList();
    var app = Must("Student applies to Backend Engineering", await Use<ApplicationService, Outcome<ApplicationView>>(a => a.ApplyAsync(student.UserId, new ApplyRequest(listing.ListingId, answers))));
    Must("Company sends the offer", await Use<ApplicationService, Outcome<ApplicationView>>(a => a.DecideAsync(companyAdmin, app.ApplicationId, new DecideRequest("Offered", null))));
    Must("Student accepts the offer", await Use<ApplicationService, Outcome<ApplicationView>>(a => a.RespondToOfferAsync(student.UserId, app.ApplicationId, new("Accepted"))));
    var placementId = Must("College activates the placement", await Use<TrainingService, Outcome<PlacementView>>(t => t.ActivateAsync(collegeAdmin, app.ApplicationId))).PlacementId;

    Task<Outcome<PlacementView>> T(Func<TrainingService, Task<Outcome<PlacementView>>> f) => Use(f);
    for (var i = 0; i <= verifiedWeeks && i < 8; i++)
    {
        var last = i == verifiedWeeks;
        var week = Must($"Week {i + 1}: plan", await T(t => t.GetAsync(companyAdmin, placementId))).Weeks[i];
        Must($"Week {i + 1}: objectives", await T(t => t.UpdateWeekPlanAsync(companyAdmin, week.WeekId, new UpdateWeekPlanRequest(week.AgreedTitle,
            [new WeekObjectiveInput(null, "Complete the week's assigned task"), new WeekObjectiveInput(null, "Review progress with the mentor")]))));
        var task = Must($"Week {i + 1}: task", await T(t => t.SaveTaskAsync(companyAdmin, week.WeekId, null, new SaveTaskRequest(week.AgreedTitle + " task", "Follow the team guide and note what you learned.", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7), [new FileInput("task-brief.txt", "text/plain", 10, "Task brief"u8.ToArray())])))).Weeks[i].Tasks.Last();
        var p = Must($"Week {i + 1}: student submits", await T(t => t.SubmitTaskAsync(student.UserId, task.TaskId, new SubmitTaskRequest("Done. My notes are in the description.", null, null))));
        if (last) break; // the current week: submitted, waiting for the company's review
        var submission = p.Weeks[i].Tasks.Single(x => x.TaskId == task.TaskId).Submissions.MaxBy(x => x.VersionNumber)!;
        Must($"Week {i + 1}: company marks the task completed", await T(t => t.ReviewTaskAsync(companyAdmin, submission.SubmissionId, new ReviewTaskRequest("Completed", "Good work."))));
        foreach (var objective in p.Weeks[i].Objectives)
            Must($"Week {i + 1}: objective result", await T(t => t.SetObjectiveResultAsync(companyAdmin, week.WeekId, objective.ObjectiveId, new SetObjectiveResultRequest(true, "Checked with the mentor."))));
        var report = Must($"Week {i + 1}: company submits the report", await T(t => t.SubmitReportAsync(companyAdmin, week.WeekId, new SubmitReportRequest("Settling in well and asks good questions.")))).Weeks[i].Reports.MaxBy(r => r.SubmissionNumber)!;
        Must($"Week {i + 1}: supervisor verifies", await T(t => t.ReviewReportAsync(supervisorUser, report.ReportId, new ReviewReportRequest("Verified", null))));
    }
    Console.WriteLine($"Done: {student.FullName} is in active training with {verifiedWeeks} week(s) verified.");
    return 0;
}

// Takes the student's active placement through every week that is not verified yet: plan, task, submission, company review,
// objective results, report and supervisor verification. Leaves the final evaluation, assessment and confirmation to people.
async Task<int> FinishTrainingAsync(BridgewayDbContext db, string? email)
{
    if (string.IsNullOrWhiteSpace(email)) throw new SeedStopped("Usage: --apply --finish-training <student email>. Nothing was written.");
    var student = await db.UserAccounts.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email.Trim().ToLower() && u.Role == "Student")
        ?? throw new SeedStopped($"No student with the email {email}. Nothing was written.");
    var profile = await db.Students.AsNoTracking().FirstAsync(s => s.UserId == student.UserId);
    var placementId = await db.Placements.AsNoTracking().Where(p => p.StudentId == profile.StudentId && p.Status == "Active").Select(p => (Guid?)p.PlacementId).FirstOrDefaultAsync()
        ?? throw new SeedStopped($"{student.FullName} has no active placement. Nothing was written.");
    Task<Outcome<PlacementView>> T(Func<TrainingService, Task<Outcome<PlacementView>>> f) => Use(f);
    WeekView Week(PlacementView v, int i) => v.Weeks[i];
    var view = Must("Read the placement", await T(t => t.GetAsync(companyAdmin, placementId)));
    for (var i = 0; i < view.Weeks.Count; i++)
    {
        var w = Week(view, i);
        if (w.Status == "Verified") continue;
        var n = w.WeekNumber;
        if (w.Objectives.Count == 0)
            view = Must($"Week {n}: objectives", await T(t => t.UpdateWeekPlanAsync(companyAdmin, w.WeekId, new UpdateWeekPlanRequest(w.AgreedTitle,
                [new WeekObjectiveInput(null, "Complete the week's assigned task"), new WeekObjectiveInput(null, "Review progress with the mentor")]))));
        if (Week(view, i).Tasks.Count == 0)
            Must($"Week {n}: task", await T(t => t.SaveTaskAsync(companyAdmin, w.WeekId, null, new SaveTaskRequest(w.AgreedTitle + " task", "Follow the team guide and note what you learned.", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7), [new FileInput("task-brief.txt", "text/plain", 10, "Task brief"u8.ToArray())]))));
        view = Must($"Week {n}: read", await T(t => t.GetAsync(companyAdmin, placementId)));
        foreach (var task in Week(view, i).Tasks.Where(x => x.LatestOutcome != "Completed"))
        {
            var latest = task.Submissions.MaxBy(x => x.VersionNumber);
            if (latest is null || latest.Outcome is not null)
                latest = Must($"Week {n}: student submits", await T(t => t.SubmitTaskAsync(student.UserId, task.TaskId, new SubmitTaskRequest("Done. My notes are in the description.", null, null))))
                    .Weeks[i].Tasks.Single(x => x.TaskId == task.TaskId).Submissions.MaxBy(x => x.VersionNumber)!;
            Must($"Week {n}: company marks the task completed", await T(t => t.ReviewTaskAsync(companyAdmin, latest.SubmissionId, new ReviewTaskRequest("Completed", "Good work."))));
        }
        view = Must($"Week {n}: read", await T(t => t.GetAsync(companyAdmin, placementId)));
        foreach (var objective in Week(view, i).Objectives.Where(o => o.IsComplete != true))
            Must($"Week {n}: objective result", await T(t => t.SetObjectiveResultAsync(companyAdmin, w.WeekId, objective.ObjectiveId, new SetObjectiveResultRequest(true, "Checked with the mentor."))));
        view = Must($"Week {n}: read", await T(t => t.GetAsync(companyAdmin, placementId)));
        var pending = Week(view, i).Reports.Where(r => r.Decision is null).MaxBy(r => r.SubmissionNumber);
        var reportId = pending?.ReportId ?? Must($"Week {n}: company submits the report", await T(t => t.SubmitReportAsync(companyAdmin, w.WeekId, new SubmitReportRequest("Steady progress and good questions."))))
            .Weeks[i].Reports.MaxBy(r => r.SubmissionNumber)!.ReportId;
        view = Must($"Week {n}: supervisor verifies", await T(t => t.ReviewReportAsync(supervisorUser, reportId, new ReviewReportRequest("Verified", null))));
    }
    Console.WriteLine($"Done: {student.FullName} has {view.VerifiedWeeks} of {view.TotalWeeks} weeks verified ({view.VerifiedHours} hours). The final evaluation is open.");
    return 0;
}

sealed class SeedStopped(string message) : Exception(message);

/// <summary>A small drawn signature used for the seeded completion steps.</summary>
partial class Program
{
    const string SeedSignature = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAPAAAABQCAYAAAAnSfh8AAADLUlEQVR42u3dwXXcMAwFQHThTtJN+i8Duec9J1qZIEFyDv8WB5aMIbVakYqvX79DRPaMkyACsIgALCIAiwAsIgCLCMAiArAIwCICsIgALAKwiAAsNyT/yqm1tjg2DQkVVBvX0vwaXS2AoQJYLYDNiqPqqAWwWVGjX1+r/bHdBFijQ3VcrW54AYZKrYaAv/slodLoT3tGrUWA//XHBhgqtQDeZpbKCfcPTqgFcHPAlU3+v0YDWK2ugPN2wPkCcB4COADefrAA+OH/XVVvJaqbauVEwNW1ojPgfImqGvCIegnwcYAD4DGAc1PAObHR8zJUodZawAFw6dUFwABPeYAji07ap5+tqwFHg8EiJzzuChXAJYDjIsBxEODbB4vsDnjkv+9QawaqT+/aVw4YcSHgBPhswPFBk3cHnI0Adxks2h4bwO/qvfk5gMc2eW4GOHcDnAAPObZs9vGgS62cMMGsAvy45s2AA+AhCz9y4LHlQlTVi2De1GoDOA6eFU8fLE4C/NNjq+7PawEnwMvOYxXg6sEpbwJ8Q8MCvPZ3zJdNXvlzswGXrQeGYy8cN10ljABceZVQuqQUYJf5FbVKLhcbzqQJsLvJJx7bzJtRAEPlu+qDAHf7/rh0CyeA7wA8o8m7fJ/b7WmxLQHv+pjiTQsuYvMFF7sAjg4v+F45c5wMeOVjiicveTxpwcVywNWPYCZULdYsd12qB/CLP/rIxqteNfJk2x+AAV65Znko4CeNXg24w95WO+7kcft2NdWAE2CAT0XVYZfOXbejHbKY4e0Ok3aX/PnukgDfvc3ucMDZAHBORJUTmyEnAr4N1a61pgJOgAH29giAnyKqesdRNALc+gVbAO8NOL5qHhv7tNbsRj+1VhosAK4A7I30BouutXIHwPHhXdOcdKev8oQZLPatlZMB546Aoxjwp1cCpwBWq3+tAHj85+OdBwyozhngoyvgJRt3NQQcmk+tEwHPyk2ADRZqHQfYbK/RAd4c8MoZ32ABFcDiowHAAJ+M2JVF7+OKlXgBlhMHC4BFZI84CSIAiwjAIgKwCMAiArCIACwiAIsALCIAiwjAIgCLyI75Awex2YAMFLykAAAAAElFTkSuQmCC";
}
