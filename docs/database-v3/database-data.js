/* Compact schema source (version 3, 28 tables) for the documentation and generated SQL Server DDL. */
(function (root) {
  'use strict';
  const groups = [
    ['core','Identity and organizations','#2457a7',0,false], ['recruitment','Opportunities and applications','#126b77',1,false],
    ['training','Training and completion','#815720',2,false], ['attendance','Attendance and QR','#216a48',4,false],
    ['meetings','Meetings and interviews','#685191',4,false], ['support','Support conversations','#9a4858',5,false],
    ['learning','Courses and enrollment','#376a8c',5,true], ['commerce','Orders and payments','#92602b',6,true],
    ['ai','CV role matching','#526a34',6,true], ['notifications','Notifications','#7b5369',6,true]
  ].map(([id,name,color,column,planned])=>({id,name,color,column,planned}));
  const tables=[];
  const human=s=>s.replace(/([a-z0-9])([A-Z])/g,'$1 $2');
  const c=(name,type,nullable=false,options={})=>({name,type,nullable,description:human(name)+'.',...options});
  const uid=name=>c(name,'uniqueidentifier');
  const id=name=>c(name,'uniqueidentifier',false,{default:'NEWSEQUENTIALID()'});
  const txt=(name,n=160,nullable=false)=>c(name,`nvarchar(${n>4000?'max':n})`,nullable,n>4000?{maxLength:n}:{});
  const num=(name,type='int',nullable=false)=>c(name,type,nullable);
  const time=(name='CreatedAt',nullable=false)=>c(name,'datetime2(3)',nullable,nullable?{}:{default:'SYSUTCDATETIME()'});
  const bit=(name,value=0)=>c(name,'bit',false,{default:String(value)});
  const actor=(name='CreatedBy')=>uid(name);
  const version=()=>c('RowVersion','rowversion',false,{description:'SQL Server concurrency token; not a timestamp.'});
  const en=(name,values,def)=>({name,values,default:def});
  function T(name,description,columns,pk,options={}){
    const [schema,table]=name.split('.');
    const enums=options.enums||[];
    for(const e of enums){const col=columns.find(v=>v.name===e.name);if(e.default!==undefined)col.default=`N'${e.default}'`;}
    const tableMeta={id:name,schema,name:table,group:schema,description,columns,primaryKey:{name:`PK_${table}`,columns:pk},uniqueKeys:[],checks:[],indexes:[],foreignKeys:[],...options};
    for(const col of columns)if(col.maxLength)tableMeta.checks.push({name:`CK_${table}_${col.name}_Length`,expression:`DATALENGTH([${col.name}])<=${col.maxLength*2}`});
    for(const e of enums)tableMeta.checks.push({name:`CK_${table}_${e.name}`,expression:`[${e.name}] IN (${e.values.map(v=>`N'${v}'`).join(', ')})`});
    tables.push(tableMeta);return tableMeta;
  }
  const find=name=>tables.find(t=>t.id===name);
  const U=(table,name,columns)=>find(table).uniqueKeys.push({name:`UQ_${find(table).name}_${name}`,columns});
  const C=(table,name,expression)=>find(table).checks.push({name:`CK_${find(table).name}_${name}`,expression});
  const I=(table,name,columns,filter=null,unique=false)=>find(table).indexes.push({name:`${unique?'UX':'IX'}_${find(table).name}_${name}`,columns,filter,unique});
  function F(table,columns,target,targetColumns,verb='belongs to',options={}){
    const t=find(table),n=`FK_${t.name}_${columns.join('_')}`;
    t.foreignKeys.push({name:n,columns,target,targetColumns,onDelete:'NO ACTION',onUpdate:'NO ACTION',verb,cardinality:{from:'many',to:'one',optional:columns.some(col=>t.columns.find(c=>c.name===col).nullable),parentMinimum:0},...options});
  }
  const ja=(name,description,def="N'[]'")=>c(name,'nvarchar(max)',false,{default:def,description});
  const jo=(name,description)=>ja(name,description,"N'{}'");
  const jsonChecks=(table,arrays=[],objects=[])=>{for(const n of arrays)C(table,n,`ISJSON([${n}], ARRAY)=1`);for(const n of objects)C(table,n,`ISJSON([${n}], OBJECT)=1`);};
  const pinned=(name,value)=>txt(name,16);
  const blank=n=>`NULLIF(LTRIM(RTRIM([${n}])),N'') IS NOT NULL`;
  const programBounds='[RequiredHours] BETWEEN 1 AND 8736 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168)';
  const accountRoles=['PlatformAdmin','CollegeAdmin','CompanyAdmin','Student','Supervisor'];
  const histTypes=['Account','Assignment','Partnership','Listing','Application','Placement','Week','Task','Report','Evaluation','Attendance','Meeting','Order','Notification'];

  /* ---------- core ---------- */
  T('core.Organization','College or host company. A college row also holds its one shared training program; a company row holds none.',[id('OrganizationId'),txt('Kind',16),txt('Name',200),txt('ReferenceCode',40),txt('City',100,true),txt('Address',300,true),txt('Phone',30,true),txt('Website',300,true),txt('Industry',160,true),txt('About',4000,true),txt('Status',16),
    num('RequiredHours','int',true),num('MinimumWeeks','int',true),num('MaximumWeeklyHours','int',true),time('ProgramUpdatedAt',true),time(),version()],['OrganizationId'],{enums:[en('Kind',['College','Company']),en('Status',['Active','Inactive'],'Active')]});
  U('core.Organization','Reference',['ReferenceCode']);U('core.Organization','Kind',['OrganizationId','Kind']);
  C('core.Organization','Program',`([Kind]=N'College' AND [ProgramUpdatedAt] IS NOT NULL AND ${programBounds}) OR ([Kind]=N'Company' AND [RequiredHours] IS NULL AND [MinimumWeeks] IS NULL AND [MaximumWeeklyHours] IS NULL AND [ProgramUpdatedAt] IS NULL)`);
  T('core.UserAccount','Administrator-managed access identity for every role. ExternalAuthSubject is assigned by the future identity provider. No passwords.',[id('UserId'),c('OrganizationId','uniqueidentifier',true),txt('Role',20),txt('FullName',160),txt('Email',254),txt('Phone',30,true),txt('JobTitle',160,true),txt('ExternalAuthSubject',256,true),txt('Status',16),c('CreatedBy','uniqueidentifier',true),time(),version(),
    jo('PreferencesJson','An object keyed by account preference. Store the value and last update time for each preference.'),
    jo('SeenJson','An object keyed by sidebar section holding the last seen version, so unseen-activity dots can be shown per viewer. It never holds counts.')],['UserId'],{enums:[en('Role',accountRoles),en('Status',['Active','Suspended'],'Active')]});
  jsonChecks('core.UserAccount',[],['PreferencesJson','SeenJson']);
  U('core.UserAccount','Email',['Email']);U('core.UserAccount','Scope',['UserId','OrganizationId','Role']);C('core.UserAccount','OrganizationRole',"([Role]=N'PlatformAdmin' AND [OrganizationId] IS NULL) OR ([Role]<>N'PlatformAdmin' AND [OrganizationId] IS NOT NULL)");I('core.UserAccount','AuthSubject',['ExternalAuthSubject'],'[ExternalAuthSubject] IS NOT NULL',true);F('core.UserAccount',['OrganizationId'],'core.Organization',['OrganizationId']);F('core.UserAccount',['CreatedBy'],'core.UserAccount',['UserId'],'created by');
  T('core.Student','College-owned academic identity with the editable profile. Skills are a list on the profile; the current CV is a file reference.',[id('StudentId'),uid('UserId'),uid('CollegeId'),txt('CollegeKind',16),txt('Role',20),txt('StudentNumber',40),txt('Faculty',160),txt('Department',160),txt('StudyYear',12),c('Gpa','decimal(3,2)'),time(),
    txt('DisplayName',160,true),txt('ProfilePhone',30,true),txt('Bio',3000,true),
    ja('SkillsJson','An ordered array of up to twenty skill names chosen by the student.'),
    c('CvFileId','uniqueidentifier',true,{description:'The file row for the CV the student currently selects. Earlier selections stay as file rows.'}),time('ProfileUpdatedAt',true),version()],['StudentId'],{enums:[en('CollegeKind',['College'],'College'),en('Role',['Student'],'Student'),en('StudyYear',['1','2','3','4','5','6','Graduate'])]});
  jsonChecks('core.Student',['SkillsJson']);
  U('core.Student','User',['UserId']);U('core.Student','Scope',['StudentId','CollegeId']);U('core.Student','Number',['CollegeId','StudentNumber']);C('core.Student','Gpa','[Gpa] BETWEEN 0 AND 4');F('core.Student',['UserId','CollegeId','Role'],'core.UserAccount',['UserId','OrganizationId','Role']);F('core.Student',['CollegeId','CollegeKind'],'core.Organization',['OrganizationId','Kind']);F('core.Student',['CvFileId'],'core.FileAsset',['FileId'],'selects CV');
  T('core.Supervisor','College-owned academic supervisor. Staff number is generated by the account service.',[id('SupervisorId'),uid('UserId'),uid('CollegeId'),txt('CollegeKind',16),txt('Role',20),txt('StaffNumber',80),txt('AcademicTitle',20),txt('Faculty',160),txt('Department',160),txt('Office',160,true),txt('OfficeHours',300,true),time(),
    bit('IsRestricted'),time('VisibilityUpdatedAt',true)],['SupervisorId'],{enums:[en('CollegeKind',['College'],'College'),en('Role',['Supervisor'],'Supervisor')]});
  U('core.Supervisor','User',['UserId']);U('core.Supervisor','Scope',['SupervisorId','CollegeId']);U('core.Supervisor','Staff',['CollegeId','StaffNumber']);F('core.Supervisor',['UserId','CollegeId','Role'],'core.UserAccount',['UserId','OrganizationId','Role']);F('core.Supervisor',['CollegeId','CollegeKind'],'core.Organization',['OrganizationId','Kind']);
  T('core.AcademicAssignment','Independent academic assignment history, including before placement. Exactly one current assignment per student.',[id('AssignmentId'),uid('StudentId'),uid('SupervisorId'),uid('CollegeId'),actor(),time('AssignedAt'),time('EndedAt',true),c('EndedBy','uniqueidentifier',true)],['AssignmentId']);F('core.AcademicAssignment',['StudentId','CollegeId'],'core.Student',['StudentId','CollegeId']);F('core.AcademicAssignment',['SupervisorId','CollegeId'],'core.Supervisor',['SupervisorId','CollegeId']);F('core.AcademicAssignment',['CreatedBy'],'core.UserAccount',['UserId']);F('core.AcademicAssignment',['EndedBy'],'core.UserAccount',['UserId']);
  I('core.AcademicAssignment','Current',['StudentId'],'[EndedAt] IS NULL',true);C('core.AcademicAssignment','End','([EndedAt] IS NULL AND [EndedBy] IS NULL) OR ([EndedAt] IS NOT NULL AND [EndedBy] IS NOT NULL AND [EndedAt]>=[AssignedAt])');
  T('core.Partnership','College-company connection. Inactive displays as Paused. Absence of a row does not restrict approved listings. Pause and resume history is kept in History.',[id('PartnershipId'),uid('CollegeId'),txt('CollegeKind',16),uid('CompanyId'),txt('CompanyKind',16),txt('Status',16),actor(),time(),time('UpdatedAt'),version()],['PartnershipId'],{enums:[en('Status',['Active','Inactive'],'Active'),en('CollegeKind',['College'],'College'),en('CompanyKind',['Company'],'Company')]});
  U('core.Partnership','Pair',['CollegeId','CompanyId']);F('core.Partnership',['CollegeId','CollegeKind'],'core.Organization',['OrganizationId','Kind']);F('core.Partnership',['CompanyId','CompanyKind'],'core.Organization',['OrganizationId','Kind']);F('core.Partnership',['CreatedBy'],'core.UserAccount',['UserId']);
  T('core.FileAsset','File metadata for CVs, task attachments and student submission files, plus a future object-storage reference. MetadataOnly rows have no server content.',[id('FileId'),uid('OwnerId'),txt('Purpose',20),c('TaskId','uniqueidentifier',true),c('SubmissionId','uniqueidentifier',true),txt('FileName',255),txt('MediaType',120),c('ByteSize','bigint'),txt('StorageState',20),txt('StorageProvider',40,true),txt('StorageKey',512,true),c('Sha256','binary(32)',true),time(),time('RemovedAt',true)],['FileId'],{enums:[en('Purpose',['Cv','TaskAttachment','Submission']),en('StorageState',['MetadataOnly','Available','Quarantined','Deleted'],'MetadataOnly')]});
  C('core.FileAsset','Size','[ByteSize]>0');C('core.FileAsset','Reference',"[StorageState]<>N'Available' OR ([StorageProvider] IS NOT NULL AND [StorageKey] IS NOT NULL AND [Sha256] IS NOT NULL)");
  C('core.FileAsset','Owner',"([Purpose]=N'Cv' AND [TaskId] IS NULL AND [SubmissionId] IS NULL) OR ([Purpose]=N'TaskAttachment' AND [TaskId] IS NOT NULL AND [SubmissionId] IS NULL) OR ([Purpose]=N'Submission' AND [SubmissionId] IS NOT NULL AND [TaskId] IS NULL)");
  F('core.FileAsset',['OwnerId'],'core.UserAccount',['UserId']);F('core.FileAsset',['TaskId'],'training.Task',['TaskId'],'attached to');F('core.FileAsset',['SubmissionId'],'training.TaskSubmission',['SubmissionId'],'submitted with');
  T('core.History','One append-only log of who did what and when, replacing the separate event and revision tables. Details hold the before and after values. EntityId is descriptive context, not a foreign key.',[id('HistoryId'),c('HistoryNumber','bigint',false,{identity:true,description:'Global ordering number, so entries with the same timestamp keep their order.'}),c('ActorId','uniqueidentifier',true),txt('EntityType',24),uid('EntityId'),txt('Action',48),txt('Reason',1000,true),jo('DetailsJson','An object with the previous and new values, such as an earlier meeting schedule or a plan revision.'),time()],['HistoryId'],{enums:[en('EntityType',histTypes)]});
  jsonChecks('core.History',[],['DetailsJson']);U('core.History','Number',['HistoryNumber']);C('core.History','Action','LEN(TRIM([Action]))>0');F('core.History',['ActorId'],'core.UserAccount',['UserId']);I('core.History','Entity',['EntityType','EntityId','HistoryNumber']);

  /* ---------- recruitment ---------- */
  T('recruitment.Listing','Company-owned opportunity with its current content and platform moderation. Content changes return it to review; applications keep their own copy of what was agreed.',[id('ListingId'),uid('CompanyId'),txt('CompanyKind',16),txt('Title',160),txt('Category',100),txt('CategoryLabel',100,true),txt('City',100),txt('WorkplaceMode',16),txt('Description',6000),num('Capacity'),c('ApplicationDeadline','date'),
    ja('SkillsJson','An ordered array of skill names.'),ja('PrerequisitesJson','An ordered array of prerequisite descriptions.'),ja('QuestionsJson','An ordered array of application question texts.'),
    c('ScheduleJson','nvarchar(max)',false,{description:'An ordered array of objects with weekNumber, title and allocatedHours, from one to fifty-two weeks.'}),
    c('ContentRevision','int',false,{default:'1'}),txt('Status',20),c('DecidedBy','uniqueidentifier',true),time('DecidedAt',true),txt('DecisionReason',2000,true),c('DeletedFromStatus','nvarchar(20)',true),time('DeletedAt',true),actor(),time(),time('UpdatedAt'),version()],['ListingId'],{enums:[en('CompanyKind',['Company'],'Company'),en('WorkplaceMode',['On-site','Hybrid','Remote']),en('Status',['Pending review','Published','Rejected','Paused','Deleted'],'Pending review')]});
  jsonChecks('recruitment.Listing',['SkillsJson','PrerequisitesJson','QuestionsJson','ScheduleJson']);C('recruitment.Listing','SchedulePresent',"JSON_PATH_EXISTS([ScheduleJson], '$[0]')=1");C('recruitment.Listing','Bounds','[Capacity] BETWEEN 1 AND 500 AND [ContentRevision]>0');
  C('recruitment.Listing','Reason',`[Status] NOT IN (N'Rejected',N'Paused') OR (${blank('DecisionReason')} AND [DecidedBy] IS NOT NULL AND [DecidedAt] IS NOT NULL)`);
  U('recruitment.Listing','Scope',['ListingId','CompanyId']);F('recruitment.Listing',['CompanyId','CompanyKind'],'core.Organization',['OrganizationId','Kind']);F('recruitment.Listing',['CreatedBy'],'core.UserAccount',['UserId']);F('recruitment.Listing',['DecidedBy'],'core.UserAccount',['UserId']);I('recruitment.Listing','Discovery',['Status','ApplicationDeadline']);
  T('recruitment.CollegeAvailability','College-local listing discovery restriction. Existing applications and placements do not change.',[uid('CollegeId'),txt('CollegeKind',16),uid('ListingId'),bit('IsPaused'),actor('UpdatedBy'),time('UpdatedAt'),version()],['CollegeId','ListingId'],{enums:[en('CollegeKind',['College'],'College')]});F('recruitment.CollegeAvailability',['CollegeId','CollegeKind'],'core.Organization',['OrganizationId','Kind']);F('recruitment.CollegeAvailability',['ListingId'],'recruitment.Listing',['ListingId']);F('recruitment.CollegeAvailability',['UpdatedBy'],'core.UserAccount',['UserId']);
  T('recruitment.Application','Submitted application with its own copy of the profile, college requirements, schedule, questions and answers. Later edits never rewrite it.',[id('ApplicationId'),uid('StudentId'),uid('CollegeId'),uid('CompanyId'),uid('ListingId'),num('ListingRevision'),txt('ListingTitle',160),num('RequiredHours'),num('MinimumWeeks'),num('MaximumWeeklyHours','int',true),c('CvFileId','uniqueidentifier',true),txt('ProfileName',160),txt('ProfilePhone',30,true),txt('ProfileBio',3000,true),txt('Status',20),time('SubmittedAt'),c('DecidedBy','uniqueidentifier',true),time('CompanyAcceptedAt',true),time('ClosedAt',true),txt('ClosedReason',1000,true),version(),
    ja('AnswersJson','An ordered array of objects with question and answer text, copied at submission.'),ja('SkillsJson','An array of skill names copied from the student profile at submission.'),
    c('ScheduleJson','nvarchar(max)',false,{description:'An ordered array of objects with weekNumber, title and allocatedHours, copied from the agreed listing.'})],['ApplicationId'],{enums:[en('Status',['Pending','Accepted','Placed','Rejected','Withdrawn','Closed'],'Pending')]});
  jsonChecks('recruitment.Application',['AnswersJson','SkillsJson','ScheduleJson']);C('recruitment.Application','SchedulePresent',"JSON_PATH_EXISTS([ScheduleJson], '$[0]')=1");
  U('recruitment.Application','PlacementScope',['ApplicationId','StudentId','CollegeId','CompanyId']);F('recruitment.Application',['StudentId','CollegeId'],'core.Student',['StudentId','CollegeId']);F('recruitment.Application',['ListingId','CompanyId'],'recruitment.Listing',['ListingId','CompanyId']);F('recruitment.Application',['CvFileId'],'core.FileAsset',['FileId'],'sent CV');F('recruitment.Application',['DecidedBy'],'core.UserAccount',['UserId']);
  C('recruitment.Application','Requirements',`[RequiredHours]>0 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168) AND [ListingRevision]>0`);
  I('recruitment.Application','NonWithdrawn',['StudentId','ListingId'],"[Status]<>N'Withdrawn'",true);I('recruitment.Application','AcceptedOffer',['StudentId'],"[Status]=N'Accepted'",true);I('recruitment.Application','CompanyQueue',['CompanyId','Status','SubmittedAt']);

  /* ---------- training ---------- */
  T('training.Placement','Placement agreement and retained outcome, including the completion approval and certificate snapshot. One active placement per student; every placement has a distinct application.',[id('PlacementId'),uid('ApplicationId'),uid('StudentId'),uid('CollegeId'),uid('CompanyId'),txt('RoleTitle',160),num('RequiredHours'),num('MinimumWeeks'),num('MaximumWeeklyHours','int',true),c('StartDate','date'),c('EndDate','date',true),txt('Status',16),txt('EndReason',1500,true),actor('ActivatedBy'),time(),version(),
    c('ApprovedAssessmentId','uniqueidentifier',true),txt('ApprovedAssessmentKind',16,true),c('CompletionApprovedBy','uniqueidentifier',true),time('CompletionApprovedAt',true),txt('CertificateSerial',40,true),time('CertificateIssuedAt',true),
    c('CertificateJson','nvarchar(max)',true,{description:'An object copied at approval: student, college, company, role, dates and verified hours as shown on the certificate.'})],['PlacementId'],{enums:[en('Status',['Active','Completed','Left'],'Active')]});
  U('training.Placement','Application',['ApplicationId']);U('training.Placement','Scope',['PlacementId','StudentId','CollegeId','CompanyId']);F('training.Placement',['ApplicationId','StudentId','CollegeId','CompanyId'],'recruitment.Application',['ApplicationId','StudentId','CollegeId','CompanyId']);F('training.Placement',['ActivatedBy'],'core.UserAccount',['UserId']);F('training.Placement',['CompletionApprovedBy'],'core.UserAccount',['UserId']);
  F('training.Placement',['ApprovedAssessmentId','PlacementId','ApprovedAssessmentKind'],'training.Evaluation',['EvaluationId','PlacementId','Kind'],'completes with');
  I('training.Placement','ActiveStudent',['StudentId'],"[Status]=N'Active'",true);I('training.Placement','CertificateSerial',['CertificateSerial'],'[CertificateSerial] IS NOT NULL',true);
  C('training.Placement','Dates',"([EndDate] IS NULL OR [EndDate]>=[StartDate]) AND ([Status]=N'Active' OR [EndDate] IS NOT NULL)");C('training.Placement','Requirement','[RequiredHours]>0 AND [MinimumWeeks] BETWEEN 1 AND 52 AND ([MaximumWeeklyHours] IS NULL OR [MaximumWeeklyHours] BETWEEN 1 AND 168)');
  C('training.Placement','Certificate',"([ApprovedAssessmentId] IS NULL AND [ApprovedAssessmentKind] IS NULL AND [CompletionApprovedBy] IS NULL AND [CompletionApprovedAt] IS NULL AND [CertificateSerial] IS NULL AND [CertificateIssuedAt] IS NULL AND [CertificateJson] IS NULL) OR ([Status]=N'Completed' AND [ApprovedAssessmentId] IS NOT NULL AND [ApprovedAssessmentKind]=N'Academic' AND [CompletionApprovedBy] IS NOT NULL AND [CompletionApprovedAt] IS NOT NULL AND [CertificateSerial] IS NOT NULL AND [CertificateIssuedAt] IS NOT NULL AND ISJSON([CertificateJson], OBJECT)=1)");
  T('training.PlacementWeek','Fixed weekly agreement, the editable weekly plan and one supervisor-verified credit. A previous week with any report submission unlocks the next week permanently.',[id('WeekId'),uid('PlacementId'),num('WeekNumber'),txt('AgreedTitle',160),num('AllocatedHours'),txt('WorkTitle',160),
    ja('ObjectivesJson','An ordered array of company-authored objectives with objectiveId, ordinal, text, isComplete and evidence. The supervisor never scores them.'),
    txt('Status',20),num('PlanRevision'),version(),c('VerifiedReportId','uniqueidentifier',true),num('VerifiedHours','int',true),time('VerifiedAt',true)],['WeekId'],{enums:[en('Status',['Draft','Submitted','Revision','Verified'],'Draft')]});
  jsonChecks('training.PlacementWeek',['ObjectivesJson']);
  U('training.PlacementWeek','Ordinal',['PlacementId','WeekNumber']);U('training.PlacementWeek','AgreedAllocation',['WeekId','AllocatedHours']);F('training.PlacementWeek',['PlacementId'],'training.Placement',['PlacementId']);C('training.PlacementWeek','Allocation','[WeekNumber] BETWEEN 1 AND 52 AND [AllocatedHours] BETWEEN 1 AND 168 AND [PlanRevision]>0');
  C('training.PlacementWeek','Verification',"([Status]<>N'Verified' AND [VerifiedReportId] IS NULL AND [VerifiedAt] IS NULL AND [VerifiedHours] IS NULL) OR ([Status]=N'Verified' AND [VerifiedReportId] IS NOT NULL AND [VerifiedAt] IS NOT NULL AND [VerifiedHours] IS NOT NULL AND [VerifiedHours]=[AllocatedHours])");
  F('training.PlacementWeek',['VerifiedReportId','WeekId','AllocatedHours','Status'],'training.WeeklyReport',['ReportId','WeekId','ReportedHours','Decision']);I('training.PlacementWeek','VerifiedReport',['VerifiedReportId'],'[VerifiedReportId] IS NOT NULL',true);
  T('training.WeeklyReport','Immutable company report submission; each revision is another report version.',[id('ReportId'),uid('WeekId'),num('SubmissionNumber'),num('PlanRevision'),num('ReportedHours'),txt('CompanyFeedback',3000),actor('SubmittedBy'),time('SubmittedAt'),
    ja('ObjectivesJson','An array of objective results with objectiveId, text, isComplete and evidence, captured at submission.'),
    c('SupervisorId','uniqueidentifier',true),txt('Decision',20,true),txt('Notes',3000,true),time('ReviewedAt',true)],['ReportId']);
  jsonChecks('training.WeeklyReport',['ObjectivesJson']);U('training.WeeklyReport','Version',['WeekId','SubmissionNumber']);U('training.WeeklyReport','Scope',['ReportId','WeekId']);U('training.WeeklyReport','VerifiedScope',['ReportId','WeekId','ReportedHours','Decision']);F('training.WeeklyReport',['SubmittedBy'],'core.UserAccount',['UserId']);F('training.WeeklyReport',['SupervisorId'],'core.Supervisor',['SupervisorId']);
  F('training.WeeklyReport',['WeekId','ReportedHours'],'training.PlacementWeek',['WeekId','AllocatedHours'],'reports agreed allocation');
  C('training.WeeklyReport','Content','[SubmissionNumber]>0 AND [PlanRevision]>0 AND [ReportedHours] BETWEEN 1 AND 168 AND LEN(LTRIM(RTRIM([CompanyFeedback])))>0');
  C('training.WeeklyReport','Review',"([Decision] IS NULL AND [SupervisorId] IS NULL AND [Notes] IS NULL AND [ReviewedAt] IS NULL) OR ([Decision] IS NOT NULL AND [Decision] IN (N'Verified',N'Revision requested') AND [SupervisorId] IS NOT NULL AND [ReviewedAt] IS NOT NULL AND [ReviewedAt]>=[SubmittedAt] AND ([Decision]=N'Verified' OR NULLIF(TRIM([Notes]),N'') IS NOT NULL))");
  I('training.WeeklyReport','VerifiedWeek',['WeekId'],"[Decision]=N'Verified'",true);
  T('training.Task','Company assignment with its current instructions. Edits are logged in History; a removed task stays on record.',[id('TaskId'),uid('WeekId'),txt('Title',120),txt('Instructions',2000,true),c('DueDate','date',true),c('Revision','int',false,{default:'1'}),actor(),time(),time('UpdatedAt'),time('RemovedAt',true)],['TaskId']);
  C('training.Task','Revision','[Revision]>0');F('training.Task',['WeekId'],'training.PlacementWeek',['WeekId']);F('training.Task',['CreatedBy'],'core.UserAccount',['UserId']);
  T('training.TaskSubmission','Immutable student deliverable version with the company review of that version. Attached PDFs are file rows that point here.',[id('SubmissionId'),uid('TaskId'),num('VersionNumber'),num('TaskRevision'),txt('Description',3000,true),txt('WorkUrl',2048,true),actor('SubmittedBy'),time('SubmittedAt'),
    txt('Outcome',24,true),txt('Feedback',3000,true),c('ReviewedBy','uniqueidentifier',true),time('ReviewedAt',true)],['SubmissionId']);
  U('training.TaskSubmission','Version',['TaskId','VersionNumber']);F('training.TaskSubmission',['TaskId'],'training.Task',['TaskId']);F('training.TaskSubmission',['SubmittedBy'],'core.UserAccount',['UserId']);F('training.TaskSubmission',['ReviewedBy'],'core.UserAccount',['UserId']);
  C('training.TaskSubmission','Version','[VersionNumber]>0 AND [TaskRevision]>0');C('training.TaskSubmission','Link',"[WorkUrl] IS NULL OR [WorkUrl] LIKE N'https://%' OR [WorkUrl] LIKE N'http://%'");
  C('training.TaskSubmission','Review',"([Outcome] IS NULL AND [Feedback] IS NULL AND [ReviewedBy] IS NULL AND [ReviewedAt] IS NULL) OR ([Outcome] IS NOT NULL AND [Outcome] IN (N'Completed',N'Changes requested') AND [ReviewedBy] IS NOT NULL AND [ReviewedAt] IS NOT NULL AND [ReviewedAt]>=[SubmittedAt] AND ([Outcome]=N'Completed' OR NULLIF(TRIM([Feedback]),N'') IS NOT NULL))");
  const scores=['PerformanceScore','ResponsibilityScore','AccuracyScore','AttendanceScore','TeamworkScore','AdaptabilityScore','LearningScore','CurriculumScore'];
  const outcomes=['LearningOutcome','EngagementOutcome','EvidenceOutcome'];
  T('training.Evaluation','A final company evaluation, or the separate academic assessment bound to one. Versions are kept for the original placement.',[id('EvaluationId'),uid('PlacementId'),txt('Kind',16),num('VersionNumber'),txt('Comments',3000,true),actor('SubmittedBy'),time('SubmittedAt'),
    ...scores.map(n=>num(n,'tinyint',true)),c('SupervisorId','uniqueidentifier',true),...outcomes.map(n=>txt(n,24,true)),c('CompanyEvaluationId','uniqueidentifier',true),txt('LinkedKind',16,true)],['EvaluationId'],{enums:[en('Kind',['Company','Academic'])]});
  U('training.Evaluation','Version',['PlacementId','Kind','VersionNumber']);U('training.Evaluation','Scope',['EvaluationId','PlacementId','Kind']);F('training.Evaluation',['PlacementId'],'training.Placement',['PlacementId']);F('training.Evaluation',['SubmittedBy'],'core.UserAccount',['UserId']);F('training.Evaluation',['SupervisorId'],'core.Supervisor',['SupervisorId']);F('training.Evaluation',['CompanyEvaluationId','PlacementId','LinkedKind'],'training.Evaluation',['EvaluationId','PlacementId','Kind'],'assesses');
  C('training.Evaluation','CompanyForm',`[Kind]<>N'Company' OR (${scores.map(n=>`[${n}] BETWEEN 1 AND 5`).join(' AND ')} AND [SupervisorId] IS NULL AND ${outcomes.map(n=>`[${n}] IS NULL`).join(' AND ')} AND [CompanyEvaluationId] IS NULL AND [LinkedKind] IS NULL)`);
  C('training.Evaluation','AcademicForm',`[Kind]<>N'Academic' OR (${scores.map(n=>`[${n}] IS NULL`).join(' AND ')} AND [SupervisorId] IS NOT NULL AND ${blank('Comments')} AND ${outcomes.map(n=>`[${n}] IN (N'Meets requirements',N'Needs follow-up')`).join(' AND ')} AND [CompanyEvaluationId] IS NOT NULL AND [LinkedKind]=N'Company')`);
  C('training.Evaluation','Version','[VersionNumber]>0');

  /* ---------- attendance ---------- */
  T('attendance.QrSession','Opaque attendance session. Individual codes bind to a placement; shared codes bind to a company and training date.',[id('SessionId'),uid('CompanyId'),txt('CompanyKind',16),c('PlacementId','uniqueidentifier',true),txt('Kind',16),txt('Action',16),c('TrainingDate','date'),c('TokenHash','binary(32)'),c('IssuedAt','datetime2(3)'),c('ExpiresAt','datetime2(3)'),txt('Status',16),actor('IssuedBy')],['SessionId'],{enums:[en('CompanyKind',['Company'],'Company'),en('Kind',['Individual','Shared']),en('Action',['CheckIn','CheckOut']),en('Status',['Open','Consumed','Closed','Replaced'],'Open')]});
  U('attendance.QrSession','TokenHash',['TokenHash']);U('attendance.QrSession','Action',['SessionId','Action']);F('attendance.QrSession',['CompanyId','CompanyKind'],'core.Organization',['OrganizationId','Kind']);F('attendance.QrSession',['PlacementId'],'training.Placement',['PlacementId']);F('attendance.QrSession',['IssuedBy'],'core.UserAccount',['UserId']);
  C('attendance.QrSession','Expiry','DATEDIFF_BIG(millisecond,[IssuedAt],[ExpiresAt])=120000');C('attendance.QrSession','Binding',"([Kind]=N'Individual' AND [PlacementId] IS NOT NULL) OR ([Kind]=N'Shared' AND [PlacementId] IS NULL)");
  T('attendance.AttendanceRecord','One record per placement and Amman calendar date, with the codes used to check in and out and the latest correction. Missing rows mean Not recorded, never automatically absent. Earlier values are kept in History.',[id('RecordId'),uid('PlacementId'),c('TrainingDate','date'),txt('Status',16),c('CheckInAt','datetime2(3)',true),c('CheckOutAt','datetime2(3)',true),
    c('CheckInSessionId','uniqueidentifier',true),txt('CheckInAction',16,true),c('CheckOutSessionId','uniqueidentifier',true),txt('CheckOutAction',16,true),c('CorrectedBy','uniqueidentifier',true),time('CorrectedAt',true),txt('CorrectionReason',1000,true),time(),version()],['RecordId'],{enums:[en('Status',['Present','Absent','Excused'])]});
  U('attendance.AttendanceRecord','Day',['PlacementId','TrainingDate']);F('attendance.AttendanceRecord',['PlacementId'],'training.Placement',['PlacementId']);F('attendance.AttendanceRecord',['CheckInSessionId','CheckInAction'],'attendance.QrSession',['SessionId','Action'],'checked in with');F('attendance.AttendanceRecord',['CheckOutSessionId','CheckOutAction'],'attendance.QrSession',['SessionId','Action'],'checked out with');F('attendance.AttendanceRecord',['CorrectedBy'],'core.UserAccount',['UserId']);
  C('attendance.AttendanceRecord','Times','[CheckOutAt] IS NULL OR ([CheckInAt] IS NOT NULL AND [CheckOutAt]>=[CheckInAt])');
  C('attendance.AttendanceRecord','CheckInCode',"([CheckInSessionId] IS NULL AND [CheckInAction] IS NULL) OR ([CheckInSessionId] IS NOT NULL AND [CheckInAction]=N'CheckIn')");
  C('attendance.AttendanceRecord','CheckOutCode',"([CheckOutSessionId] IS NULL AND [CheckOutAction] IS NULL) OR ([CheckOutSessionId] IS NOT NULL AND [CheckOutAction]=N'CheckOut')");
  C('attendance.AttendanceRecord','Correction',`([CorrectedAt] IS NULL AND [CorrectedBy] IS NULL AND [CorrectionReason] IS NULL) OR ([CorrectedAt] IS NOT NULL AND [CorrectedBy] IS NOT NULL AND ${blank('CorrectionReason')})`);
  I('attendance.AttendanceRecord','ScanIn',['CheckInSessionId','PlacementId'],'[CheckInSessionId] IS NOT NULL',true);I('attendance.AttendanceRecord','ScanOut',['CheckOutSessionId','PlacementId'],'[CheckOutSessionId] IS NOT NULL',true);
  T('attendance.CorrectionRequest','Student correction concern, resolved explicitly by a host-company correction.',[id('RequestId'),uid('RecordId'),uid('StudentId'),txt('Reason',1000),time('RequestedAt'),time('ResolvedAt',true),c('ResolvedBy','uniqueidentifier',true)],['RequestId']);F('attendance.CorrectionRequest',['RecordId'],'attendance.AttendanceRecord',['RecordId']);F('attendance.CorrectionRequest',['StudentId'],'core.Student',['StudentId']);F('attendance.CorrectionRequest',['ResolvedBy'],'core.UserAccount',['UserId']);I('attendance.CorrectionRequest','OpenRecord',['RecordId'],'[ResolvedAt] IS NULL',true);C('attendance.CorrectionRequest','Reason',blank('Reason'));

  /* ---------- meetings ---------- */
  T('meetings.Meeting','An academic meeting belongs to its original academic assignment; a company interview belongs to its original application. The row holds the current schedule; earlier schedules and responses are in History.',[
    id('MeetingId'),txt('Kind',16),c('ApplicationId','uniqueidentifier',true),c('AssignmentId','uniqueidentifier',true),txt('Status',24),c('RevisionNumber','int',false,{default:'1'}),
    txt('Title',120,true),c('StartsAt','datetime2(3)'),num('DurationMinutes'),txt('Mode',16),txt('Location',300,true),txt('MeetingUrl',2048,true),txt('Preparation',2000,true),c('AlternativeStartsAt','datetime2(3)',true),actor('RequestedBy'),time(),time('UpdatedAt'),version()
  ],['MeetingId'],{enums:[en('Kind',['Academic','Interview']),en('Status',['Requested','Confirmed','Reschedule requested','Cancelled','Completed'],'Requested'),en('Mode',['Online','Phone','On site'])]});
  C('meetings.Meeting','Owner',"([Kind]=N'Academic' AND [AssignmentId] IS NOT NULL AND [ApplicationId] IS NULL) OR ([Kind]=N'Interview' AND [ApplicationId] IS NOT NULL AND [AssignmentId] IS NULL)");
  F('meetings.Meeting',['AssignmentId'],'core.AcademicAssignment',['AssignmentId'],'belongs to original assignment');F('meetings.Meeting',['ApplicationId'],'recruitment.Application',['ApplicationId'],'belongs to original application');F('meetings.Meeting',['RequestedBy'],'core.UserAccount',['UserId']);
  I('meetings.Meeting','InterviewPerApplication',['ApplicationId'],'[ApplicationId] IS NOT NULL',true);
  C('meetings.Meeting','Duration',"[RevisionNumber]>0 AND ([DurationMinutes] IN (15,30,45,60) OR ([Kind]=N'Academic' AND [DurationMinutes]=90))");
  C('meetings.Meeting','Format',"([Mode]=N'Online' AND [MeetingUrl] IS NOT NULL AND [MeetingUrl] LIKE N'https://_%') OR ([Kind]=N'Interview' AND [Mode] IN (N'Phone',N'On site') AND [Location] IS NOT NULL AND LEN(TRIM([Location]))>0)");
  // Extract the host separately so an unrelated URL containing zoom.us in its path cannot pass.
  const firstPathSlash="CHARINDEX(N'/', [MeetingUrl], 9)";
  const meetingHost=`LOWER(SUBSTRING([MeetingUrl],9,CASE WHEN ${firstPathSlash}>9 THEN ${firstPathSlash}-9 ELSE 0 END))`;
  const meetingPath=`SUBSTRING([MeetingUrl],${firstPathSlash},2048)`;
  C('meetings.Meeting','AcademicSchedule',`[Kind]<>N'Academic' OR ([Title] IS NOT NULL AND LEN(TRIM([Title]))>0 AND [Mode]=N'Online' AND [MeetingUrl] IS NOT NULL AND ${meetingHost} COLLATE Latin1_General_100_BIN2 NOT LIKE N'%[^a-z0-9.-]%' AND (${meetingHost}=N'zoom.us' OR ${meetingHost} LIKE N'_%.zoom.us') AND (${meetingPath} LIKE N'/j/[A-Za-z0-9]%' OR ${meetingPath} LIKE N'/my/[A-Za-z0-9]%' OR ${meetingPath} LIKE N'/wc/[A-Za-z0-9]%'))`);
  C('meetings.Meeting','SuggestedTime',"[AlternativeStartsAt] IS NULL OR [Status]=N'Reschedule requested'");

  /* ---------- support ---------- */
  T('support.Ticket','Routed support conversation. Unassigned student tickets wait for assignment while remaining In progress.',[id('TicketId'),uid('RequesterId'),txt('Subject',120),txt('Category',40),txt('Priority',16),txt('Context',180,true),c('PlacementId','uniqueidentifier',true),c('ListingId','uniqueidentifier',true),c('WeekId','uniqueidentifier',true),txt('RecipientRole',20),c('RecipientOrganizationId','uniqueidentifier',true),c('RecipientSupervisorId','uniqueidentifier',true),txt('Status',24),time(),time('UpdatedAt'),time('ResolvedAt',true),version()],['TicketId'],{enums:[en('Status',['In progress','Awaiting requester','Resolved'],'In progress'),en('Priority',['Normal'],'Normal'),en('RecipientRole',['PlatformAdmin','CollegeAdmin','Supervisor'])]});
  F('support.Ticket',['RequesterId'],'core.UserAccount',['UserId']);F('support.Ticket',['RecipientOrganizationId'],'core.Organization',['OrganizationId']);F('support.Ticket',['RecipientSupervisorId'],'core.Supervisor',['SupervisorId']);F('support.Ticket',['PlacementId'],'training.Placement',['PlacementId']);F('support.Ticket',['ListingId'],'recruitment.Listing',['ListingId']);F('support.Ticket',['WeekId'],'training.PlacementWeek',['WeekId']);C('support.Ticket','Resolution',"([Status]=N'Resolved' AND [ResolvedAt] IS NOT NULL) OR ([Status]<>N'Resolved' AND [ResolvedAt] IS NULL)");
  const ticketStatuses=['In progress','Awaiting requester','Resolved'];
  T('support.TicketEntry','An ordered requester or handler message, routing change, or resolution in a ticket conversation.',[id('EntryId'),c('EntryNumber','bigint',false,{identity:true}),uid('TicketId'),actor('ActorId'),txt('Kind',16),txt('Body',3000,true),txt('Action',32),txt('FromStatus',24,true),txt('ToStatus',24),c('RecipientSupervisorId','uniqueidentifier',true),time()],['EntryId'],{enums:[en('Kind',['Message','Routing','Status']),en('FromStatus',ticketStatuses),en('ToStatus',ticketStatuses)]});
  U('support.TicketEntry','Sequence',['EntryNumber']);F('support.TicketEntry',['TicketId'],'support.Ticket',['TicketId']);F('support.TicketEntry',['ActorId'],'core.UserAccount',['UserId']);F('support.TicketEntry',['RecipientSupervisorId'],'core.Supervisor',['SupervisorId']);
  C('support.TicketEntry','Content',"([Kind]=N'Message' AND [Body] IS NOT NULL AND LEN(TRIM([Body]))>0) OR ([Kind] IN (N'Routing',N'Status') AND [Body] IS NULL)");C('support.TicketEntry','Action','LEN(TRIM([Action]))>0');I('support.TicketEntry','Conversation',['TicketId','EntryNumber']);

  /* ---------- planned: learning, commerce, AI, notifications ---------- */
  T('learning.Course','Planned course or bundle offer with its lessons and price. A bundle lists the courses it includes. No subscriptions are assumed.',[id('CourseId'),txt('Slug',100),txt('Kind',16),txt('Title',160),txt('Category',100),txt('Description',4000),c('Price','decimal(19,4)'),c('Currency','char(3)'),txt('Status',16),
    ja('LessonsJson','An ordered array of lessons with lessonId, title, summary and an optional contentFileId.'),ja('IncludedCoursesJson','For a bundle, an array of the course ids it includes. A single course holds an empty array.'),
    c('ContentRevision','int',false,{default:'1'}),time(),time('UpdatedAt'),version()],['CourseId'],{enums:[en('Kind',['Course','Bundle'],'Course'),en('Status',['Draft','Published','Retired'],'Draft')]});
  jsonChecks('learning.Course',['LessonsJson','IncludedCoursesJson']);U('learning.Course','Slug',['Slug']);C('learning.Course','Price','[Price]>=0 AND [ContentRevision]>0');
  C('learning.Course','Bundle',"([Kind]=N'Course' AND [IncludedCoursesJson]=N'[]') OR ([Kind]=N'Bundle' AND JSON_PATH_EXISTS([IncludedCoursesJson], '$[0]')=1)");
  T('commerce.PurchaseOrder','Planned one-time checkout. The items, prices and included course versions are copied into the order; the provider payment reference is held on the same row. No card data.',[id('OrderId'),uid('BuyerId'),txt('Status',20),c('Currency','char(3)'),c('TotalAmount','decimal(19,4)'),c('RefundedAmount','decimal(19,4)',false,{default:'0'}),txt('CheckoutKey',100),
    c('ItemsJson','nvarchar(max)',false,{description:'An array of purchased items with courseId, kind, title, unitPrice and the included courseId and revision pairs, copied at checkout.'}),
    txt('Provider',40,true),txt('ProviderPaymentId',160,true),time(),time('PaidAt',true),version()],['OrderId'],{enums:[en('Status',['Pending','Paid','Partially refunded','Refunded','Failed','Cancelled'],'Pending')]});
  jsonChecks('commerce.PurchaseOrder',['ItemsJson']);C('commerce.PurchaseOrder','ItemsPresent',"JSON_PATH_EXISTS([ItemsJson], '$[0]')=1");C('commerce.PurchaseOrder','Amounts','[TotalAmount]>=0 AND [RefundedAmount] BETWEEN 0 AND [TotalAmount]');
  C('commerce.PurchaseOrder','Payment',"([Status] IN (N'Paid',N'Partially refunded',N'Refunded') AND [Provider] IS NOT NULL AND [ProviderPaymentId] IS NOT NULL AND [PaidAt] IS NOT NULL) OR [Status] NOT IN (N'Paid',N'Partially refunded',N'Refunded')");
  C('commerce.PurchaseOrder','Refund',"([Status]=N'Partially refunded' AND [RefundedAmount]>0 AND [RefundedAmount]<[TotalAmount]) OR ([Status]=N'Refunded' AND [RefundedAmount]=[TotalAmount]) OR ([Status] NOT IN (N'Partially refunded',N'Refunded') AND [RefundedAmount]=0)");
  U('commerce.PurchaseOrder','Checkout',['BuyerId','CheckoutKey']);I('commerce.PurchaseOrder','ProviderPayment',['Provider','ProviderPaymentId'],'[ProviderPaymentId] IS NOT NULL',true);F('commerce.PurchaseOrder',['BuyerId'],'core.UserAccount',['UserId']);
  T('learning.Enrollment','Planned access to one course, granted by a verified paid order. Lesson progress is a list on the row and never contributes internship hours. Revocation is explicit.',[id('EnrollmentId'),uid('StudentId'),uid('CourseId'),uid('OrderId'),num('CourseRevision'),txt('Status',16),time('GrantedAt'),time('RevokedAt',true),txt('RevocationReason',1000,true),ja('ProgressJson','An array of completed lessons with lessonId and completedAt.')],['EnrollmentId'],{enums:[en('Status',['Active','Revoked'],'Active')]});
  jsonChecks('learning.Enrollment',['ProgressJson']);F('learning.Enrollment',['StudentId'],'core.Student',['StudentId']);F('learning.Enrollment',['CourseId'],'learning.Course',['CourseId']);F('learning.Enrollment',['OrderId'],'commerce.PurchaseOrder',['OrderId']);C('learning.Enrollment','Revocation',`([Status]=N'Active' AND [RevokedAt] IS NULL AND [RevocationReason] IS NULL) OR ([Status]=N'Revoked' AND [RevokedAt] IS NOT NULL AND ${blank('RevocationReason')})`);U('learning.Enrollment','OrderCourse',['OrderId','CourseId']);I('learning.Enrollment','ActiveCourse',['StudentId','CourseId'],"[Status]=N'Active'",true);
  T('ai.CvMatchRun','A planned CV comparison records its exact inputs and model configuration. A successful run holds its role-fit score.',[
    id('RunId'),uid('StudentId'),uid('CvFileId'),uid('ListingId'),num('ListingRevision'),txt('Provider',80),txt('ModelName',160),txt('ModelVersion',100),txt('PromptVersion',100),txt('Configuration',4000,true),
    txt('Status',16),txt('RequestKey',100),txt('FailureReason',1000,true),time('RequestedAt'),time('StartedAt',true),time('FinishedAt',true),c('RoleFitScore','decimal(5,2)',true),txt('Summary',3000,true),time('AnalyzedAt',true),version()
  ],['RunId'],{enums:[en('Status',['Pending','Running','Succeeded','Failed','Cancelled'],'Pending')]});
  U('ai.CvMatchRun','Request',['StudentId','RequestKey']);F('ai.CvMatchRun',['StudentId'],'core.Student',['StudentId']);F('ai.CvMatchRun',['CvFileId'],'core.FileAsset',['FileId']);F('ai.CvMatchRun',['ListingId'],'recruitment.Listing',['ListingId']);
  C('ai.CvMatchRun','Config','[Configuration] IS NULL OR ISJSON([Configuration])=1');
  C('ai.CvMatchRun','Result',"([Status]=N'Succeeded' AND [RoleFitScore] IS NOT NULL AND [RoleFitScore] BETWEEN 0 AND 100 AND [AnalyzedAt] IS NOT NULL AND [FinishedAt] IS NOT NULL AND [FailureReason] IS NULL) OR ([Status]<>N'Succeeded' AND [RoleFitScore] IS NULL AND [Summary] IS NULL AND [AnalyzedAt] IS NULL)");
  T('notifications.Notification','Planned per-recipient notification with its delivery outcome. Queuing never proves an invitation or message was delivered; each attempt is also logged in History.',[id('NotificationId'),uid('RecipientId'),txt('Channel',16),txt('TemplateKey',100),txt('Subject',200),txt('Body',4000),txt('Status',16),txt('IdempotencyKey',160),c('AttemptCount','int',false,{default:'0'}),time('LastAttemptAt',true),txt('ProviderMessageId',160,true),txt('FailureReason',1000,true),time(),time('ReadAt',true),version()],['NotificationId'],{enums:[en('Channel',['InApp','Email']),en('Status',['Pending','Attempted','Delivered','Failed','Cancelled'],'Pending')]});
  F('notifications.Notification',['RecipientId'],'core.UserAccount',['UserId']);U('notifications.Notification','Idempotency',['RecipientId','Channel','IdempotencyKey']);
  C('notifications.Notification','Attempts',"[AttemptCount]>=0 AND ([Status] NOT IN (N'Attempted',N'Delivered',N'Failed') OR ([AttemptCount]>0 AND [LastAttemptAt] IS NOT NULL))");

  const triggers=[{name:'TR_History_AppendOnly',table:'core.History',description:'Rejects any change or removal of a history row.',sql:"CREATE TRIGGER [core].[TR_History_AppendOnly] ON [core].[History] INSTEAD OF UPDATE, DELETE AS\nBEGIN\n  SET NOCOUNT ON;\n  THROW 51001, N'History rows are append-only.', 1;\nEND"}];
  // Every foreign key gets a leading-column index unless a key/index already covers it.
  for(const t of tables)for(const fk of t.foreignKeys){const keys=[t.primaryKey,...t.uniqueKeys,...t.indexes];if(!keys.some(k=>!k.filter&&fk.columns.every((v,i)=>k.columns[i]===v)))I(t.id,fk.columns.join('_'),fk.columns);}
  for(const t of tables)for(const fk of t.foreignKeys){fk.cardinality.from=[t.primaryKey,...t.uniqueKeys].some(k=>k.columns.every(col=>fk.columns.includes(col)))?'one':'many';}
  for(const [source,target] of [['training.PlacementWeek','training.Placement'],['support.TicketEntry','support.Ticket']]){for(const fk of find(source).foreignKeys)if(fk.target===target)fk.cardinality.parentMinimum=1;}
  const counters={};
  const layout=tables.map(t=>{const group=groups.find(g=>g.id===t.group);const column=t.group==='training'?(t.name.charCodeAt(0)%2?2:3):group.column;return {table:t.id,column,order:(counters[column]||0),...(counters[column]=(counters[column]||0)+1,{})};});
  const rules = [
    ['Accounts and college scope', 'Administrators create accounts. A college manages its students and supervisors.', 'Composite keys bind each profile to its account, and a fixed kind column binds it to a college, so a student or supervisor can never belong to a company. The backend must authorize the acting administrator.'],
    ['Application agreements', 'Each college sets one training program, held on its organization row. An application keeps the submitted schedule, requirements, questions, answers and skills.', 'The write service must check total hours, minimum weeks, any weekly limit and the answers before inserting the application. The copy is stored on the application, so later college or listing edits never change it.'],
    ['Publication and hiring', 'Platform Admin approves publication. Students may apply to multiple opportunities. Each company decides on applicants to its own listings.', 'Create a pending application on submission. On acceptance, close the student’s other pending applications in the same transaction. A unique index allows one accepted offer per student. Academic supervisors have no hiring role.'],
    ['Partnerships and visibility', 'Platform Admin may pause any partnership. A college or company administrator may pause its own organization’s partnerships. Platform Admin and the linked college administrator may resume them when both organizations are active.', 'Pausing or resuming updates the partnership row and adds a History entry. A paused partnership blocks new applications and placement activation. Existing training stays intact.'],
    ['Weekly sequence', 'Week 1 opens first. Each later week opens when the company first submits the preceding report. A revision request preserves that unlock.', 'Use the preceding week’s report history to gate objective results, student submissions, company task reviews and report submission. Weeks and their allocations are copied from the application at activation and stay fixed.'],
    ['Report locks and history', 'Submitted and verified weeks lock task work. A revision request reopens the affected week.', 'The service must check the week before each write. Every report submission is its own row, and task edits and plan revisions are logged in History, so earlier content is preserved.'],
    ['Verified hours', 'A report must contain the full agreed weekly allocation. Only the assigned supervisor can verify it. Revisions and unfinished tasks earn zero hours.', 'A foreign key ties each report to its week’s agreed hours. The week points to one verified report and a unique index allows one verified report per week. Attendance never calls this path.'],
    ['Report visibility', 'One supervisor setting applies to all assigned students and all weeks, including future ones.', 'Student reads must hide individual report states, feedback, notes and objective outcomes when the supervisor flag is set. Keep the plan and total verified hours visible.'],
    ['Completion', 'Completion requires all agreed weeks verified, enough hours, completed tasks, a company evaluation, a passing academic assessment and college confirmation.', 'The placement records the approving assessment, the approver and the certificate snapshot together. A check allows these only on a completed placement, and the assessment is bound to its company evaluation.'],
    ['Attendance and QR', 'Individual and shared codes expire in two minutes. The company records corrections with a reason and preserves history.', 'Each record keeps the code used to check in and out, and unique indexes prevent a code being reused for the same placement. Corrections write the reason on the record and the earlier values to History. Unrecorded days are not absent.'],
    ['Meetings and interviews', 'The student hub reads meetings linked to the original application or academic assignment. Revisions require fresh confirmation.', 'Check the meeting kind and original participants for every read or response. Each change sets the status back to requested, and the previous schedule goes to History. Hide company interviews from supervisors.'],
    ['Support conversations', 'Student tickets go to the assigned supervisor, supervisor tickets to their college administrator, and company and college administrator tickets to Platform Admin. A student ticket awaits assignment when needed.', 'Only the receiving role changes status. A handler reply sets Awaiting requester and a requester reply sets In progress. Resolution is a separate confirmed entry, and a resolved ticket is read-only.'],
    ['Course and bundle purchases', 'A one-time purchase preserves its price and included course versions. Confirmed payment grants access.', 'The order copies its items at checkout. The future checkout service must verify provider events before marking it paid, then grant each enrollment once. A unique index allows one active enrollment per student and course.', 'Planned'],
    ['CV role matching', 'A run records its CV, listing revision, model configuration and actual result.', 'Only a successful analysis can supply a role-fit score. The future worker must pin the inputs and freeze the completed result.', 'Planned'],
    ['External notifications', 'A notification records its delivery outcome and attempt count.', 'The future delivery worker must update the outcome after each attempt, log it in History and handle repeated provider responses.', 'Planned'],
    ['History log', 'One log records who changed what, when and why, instead of a separate event table for each workflow.', 'A trigger rejects updates and deletes. Entries point at their record by type and id without a foreign key, so the service must write them in the same transaction as the change.']
  ].map(([title,description,enforcement,phase = 'Current']) => ({title,description,enforcement,phase}));

  const AMMAN="CONVERT(date, SYSUTCDATETIME() AT TIME ZONE 'UTC' AT TIME ZONE 'Jordan Standard Time')";
  const queries = [
    {
      id: 'college-opportunities', title: 'Open opportunities for a college', description: 'Set a college ID to see published listings within their application deadline. The college’s local restrictions and paused partnerships apply.',
      sql: `DECLARE @CollegeId uniqueidentifier = NULL;
DECLARE @AmmanDate date = ${AMMAN};

SELECT l.ListingId, l.Title, company.Name AS HostCompany, l.ApplicationDeadline
FROM core.Organization AS college
CROSS JOIN recruitment.Listing AS l
JOIN core.Organization AS company ON company.OrganizationId = l.CompanyId
WHERE college.OrganizationId = @CollegeId AND college.Kind = N'College' AND college.Status = N'Active'
  AND company.Status = N'Active' AND l.Status = N'Published' AND l.ApplicationDeadline >= @AmmanDate
  AND NOT EXISTS (SELECT 1 FROM recruitment.CollegeAvailability AS visibility
                  WHERE visibility.CollegeId = college.OrganizationId AND visibility.ListingId = l.ListingId AND visibility.IsPaused = 1)
  AND NOT EXISTS (SELECT 1 FROM core.Partnership AS partnership
                  WHERE partnership.CollegeId = college.OrganizationId AND partnership.CompanyId = l.CompanyId AND partnership.Status = N'Inactive')
ORDER BY l.ApplicationDeadline, l.Title, l.ListingId;`
    },
    {
      id: 'application-agreement', title: 'Application agreement', description: 'Set the application ID to read the profile, listing and agreement captured when the student applied.',
      sql: `DECLARE @ApplicationId uniqueidentifier = NULL;

SELECT ApplicationId, ListingTitle, ProfileName, RequiredHours, MinimumWeeks,
       MaximumWeeklyHours, ScheduleJson, AnswersJson, SkillsJson
FROM recruitment.Application
WHERE ApplicationId = @ApplicationId;`
    },
    {
      id: 'college-program', title: 'College training requirements', description: 'Read each college’s one shared training program.',
      sql: `SELECT Name AS College, RequiredHours, MinimumWeeks, MaximumWeeklyHours, ProgramUpdatedAt
FROM core.Organization
WHERE Kind = N'College'
ORDER BY Name;`
    },
    {
      id: 'training-totals', title: 'Verified training hours', description: 'Add the hours verified on each placement week. Each week contributes at most once.',
      sql: `SELECT p.PlacementId, p.RequiredHours,
       SUM(COALESCE(w.VerifiedHours, 0)) AS VerifiedHours,
       COUNT(w.WeekId) AS AgreedWeeks, COUNT(w.VerifiedReportId) AS VerifiedWeeks
FROM training.Placement AS p
LEFT JOIN training.PlacementWeek AS w ON w.PlacementId = p.PlacementId
GROUP BY p.PlacementId, p.RequiredHours;`
    },
    {
      id: 'weekly-sequence', title: 'Open weeks for a placement', description: 'Set the placement ID to inspect when work can start. A submitted or verified week still has its own edit lock.',
      sql: `DECLARE @PlacementId uniqueidentifier = NULL;

SELECT w.WeekNumber, w.WorkTitle, w.Status,
       CASE WHEN w.WeekNumber = 1 OR EXISTS (
           SELECT 1
           FROM training.PlacementWeek AS prior
           JOIN training.WeeklyReport AS r ON r.WeekId = prior.WeekId
           WHERE prior.PlacementId = w.PlacementId AND prior.WeekNumber = w.WeekNumber - 1
       ) THEN 1 ELSE 0 END AS SequenceUnlocked
FROM training.PlacementWeek AS w
WHERE w.PlacementId = @PlacementId
ORDER BY w.WeekNumber;`
    },
    {
      id: 'task-feedback', title: 'Task submission history', description: 'Set the task ID to read every student submission with its company review.',
      sql: `DECLARE @TaskId uniqueidentifier = NULL;

SELECT VersionNumber, TaskRevision, Description, SubmittedAt,
       Outcome, Feedback, ReviewedBy, ReviewedAt
FROM training.TaskSubmission
WHERE TaskId = @TaskId
ORDER BY VersionNumber;`
    },
    {
      id: 'student-meetings', title: 'Student meeting schedule', description: 'Set a student ID to see each academic meeting and company interview, including closed records. Earlier schedules are in core.History.',
      sql: `DECLARE @StudentId uniqueidentifier = NULL;

SELECT m.MeetingId, m.Kind, m.Status, m.StartsAt, m.Mode, m.Location
FROM meetings.Meeting AS m
LEFT JOIN core.AcademicAssignment AS a ON a.AssignmentId = m.AssignmentId
LEFT JOIN recruitment.Application AS app ON app.ApplicationId = m.ApplicationId
WHERE a.StudentId = @StudentId OR app.StudentId = @StudentId
ORDER BY m.StartsAt DESC;`
    },
    {
      id: 'attendance', title: 'Attendance history for a placement', description: 'Set the placement ID to see recorded days and any corrections. Dates without an entry are unrecorded.',
      sql: `DECLARE @PlacementId uniqueidentifier = NULL;

SELECT r.TrainingDate, r.Status, r.CheckInAt, r.CheckOutAt,
       h.Action, h.Reason, h.DetailsJson, h.CreatedAt, h.ActorId
FROM attendance.AttendanceRecord AS r
LEFT JOIN core.History AS h ON h.EntityType = N'Attendance' AND h.EntityId = r.RecordId
WHERE r.PlacementId = @PlacementId
ORDER BY r.TrainingDate, h.HistoryNumber;`
    },
    {
      id: 'support-thread', title: 'Support ticket conversation', description: 'Set the ticket ID to see messages and status changes in their recorded order.',
      sql: `DECLARE @TicketId uniqueidentifier = NULL;

SELECT EntryNumber, Kind, Body, Action, FromStatus, ToStatus, ActorId, CreatedAt
FROM support.TicketEntry
WHERE TicketId = @TicketId
ORDER BY EntryNumber;`
    },
    {
      id: 'entitlements', title: 'Purchased courses and bundles', description: 'Read the items on paid orders, including refunded purchases, with the current access each one granted.',
      sql: `SELECT o.OrderId, o.Status, item.Title, item.UnitPrice, e.CourseId, e.Status AS EnrollmentStatus
FROM commerce.PurchaseOrder AS o
CROSS APPLY OPENJSON(o.ItemsJson) WITH (
    Title nvarchar(160) '$.title',
    UnitPrice decimal(19,4) '$.unitPrice'
) AS item
LEFT JOIN learning.Enrollment AS e ON e.OrderId = o.OrderId
WHERE o.Status IN (N'Paid', N'Partially refunded', N'Refunded')
ORDER BY o.OrderId, item.Title;`
    },
    {
      id: 'role-fit', title: 'Completed CV matching runs', description: 'Inspect successful runs with their original input and model versions.',
      sql: `SELECT RunId, CvFileId, ListingId, ListingRevision, Provider,
       ModelName, ModelVersion, PromptVersion, RoleFitScore, AnalyzedAt
FROM ai.CvMatchRun
WHERE Status = N'Succeeded'
ORDER BY AnalyzedAt DESC;`
    },
    {
      id: 'delivery', title: 'Notification delivery', description: 'Compare each notification’s status with its attempt count and failure reason.',
      sql: `SELECT NotificationId, Channel, Status, AttemptCount, LastAttemptAt, FailureReason
FROM notifications.Notification
ORDER BY CreatedAt, NotificationId;`
    }
  ];
  const q=s=>'['+s.replace(/]/g,']]')+']';
  const full=t=>q(t.schema)+'.'+q(t.name);
  const list=a=>a.map(q).join(', ');
  function tableDDL(t){
    const parts=t.columns.map(col=>'  '+q(col.name)+' '+col.type+(col.identity?' IDENTITY(1,1)':'')+(col.type==='rowversion'?' NOT NULL':col.nullable?' NULL':' NOT NULL')+(col.default!==undefined?' CONSTRAINT '+q(`DF_${t.name}_${col.name}`)+' DEFAULT ('+col.default+')':''));
    parts.push('  CONSTRAINT '+q(t.primaryKey.name)+' PRIMARY KEY ('+list(t.primaryKey.columns)+')');
    for(const key of t.uniqueKeys)parts.push('  CONSTRAINT '+q(key.name)+' UNIQUE ('+list(key.columns)+')');
    for(const check of t.checks)parts.push('  CONSTRAINT '+q(check.name)+' CHECK ('+check.expression+')');
    return `-- ${t.description}\nCREATE TABLE ${full(t)} (\n${parts.join(',\n')}\n);`;
  }
  function ddl(){
    const lines = [
      '-- Compact Bridgeway schema, version 3. SQL Server 2025, compatibility level 170.',
      '-- Run the entire script in a new, empty user database.',
      'SET ANSI_NULLS ON;\nSET QUOTED_IDENTIFIER ON;\nSET ANSI_PADDING ON;\nSET ANSI_WARNINGS ON;\nSET ARITHABORT ON;\nSET CONCAT_NULL_YIELDS_NULL ON;\nSET NUMERIC_ROUNDABORT OFF;\nSET XACT_ABORT ON;',
      "IF DB_ID() <= 4 OR DB_NAME() = N'Bridgeway' OR EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)\n    THROW 51000, 'Select a new empty user database other than Bridgeway.', 1;",
      'BEGIN TRY\nBEGIN TRANSACTION;'
    ];
    for(const group of groups) lines.push(`IF SCHEMA_ID(N'${group.id}') IS NULL EXEC(N'CREATE SCHEMA ${q(group.id)} AUTHORIZATION [dbo]');`);
    for(const t of tables)lines.push(tableDDL(t));
    for(const t of tables)for(const fk of t.foreignKeys)lines.push(`ALTER TABLE ${full(t)} WITH CHECK ADD CONSTRAINT ${q(fk.name)} FOREIGN KEY (${list(fk.columns)}) REFERENCES ${full(find(fk.target))} (${list(fk.targetColumns)}) ON DELETE ${fk.onDelete} ON UPDATE ${fk.onUpdate};`);
    for(const t of tables)for(const ix of t.indexes)lines.push(`CREATE ${ix.unique?'UNIQUE ':''}INDEX ${q(ix.name)} ON ${full(t)} (${list(ix.columns)})${ix.filter?' WHERE '+ix.filter:''};`);
    for(const tr of triggers)lines.push(`-- ${tr.description}\nEXEC(N'${tr.sql.replace(/'/g,"''")}');`);
    lines.push('COMMIT TRANSACTION;\nEND TRY\nBEGIN CATCH\n    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;\n    THROW;\nEND CATCH;');
    return lines.join('\n\n')+'\n';
  }
  const model={title:'Bridgeway database',version:'3.0.0',engine:'Microsoft SQL Server 2025',groups,tables,layout,rules,queries,triggers,tableDDL,ddl,find};
  if(typeof module!=='undefined'&&module.exports)module.exports=model;
  root.BridgewayDatabase=model;
})(typeof window!=='undefined'?window:globalThis);
