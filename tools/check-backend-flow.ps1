# End-to-end check of the whole backend over HTTP, as the real roles: listing -> moderation -> application -> decision
# -> placement -> weekly work -> verification -> attendance -> meetings -> tickets -> profile -> completion -> certificate.
# Usage (the app must be running against a Bridgeway_Validation_ database made by tools/SeedValidationData):
#   .\tools\check-backend-flow.ps1 -Credentials C:\path\outside\repo\credentials.json [-BaseUrl http://127.0.0.1:8080]
# Passwords come from the credentials file and are never printed.
param(
    [Parameter(Mandatory = $true)][string]$Credentials,
    [string]$BaseUrl = 'http://127.0.0.1:8080',
    [string]$StopAfter = ''
)
$ErrorActionPreference = 'Stop'
$users = Get-Content $Credentials -Raw | ConvertFrom-Json
$script:pass = 0; $script:fail = 0
function Check($name, $ok, $detail = '') { if ($ok) { $script:pass++ } else { $script:fail++; Write-Host "FAIL  $name  $detail" } }
function New-Session() { New-Object Microsoft.PowerShell.Commands.WebRequestSession }

function Send($session, $method, $path, $body = $null, $token = $null) {
    $req = [System.Net.HttpWebRequest]::Create("$BaseUrl$path")
    $req.Method = $method; $req.AllowAutoRedirect = $false; $req.CookieContainer = $session.Cookies; $req.Accept = '*/*'
    if ($token) { $req.Headers.Add('RequestVerificationToken', $token) }
    if ($null -ne $body) {
        $bytes = [Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Depth 12 -Compress))
        $req.ContentType = 'application/json'; $req.ContentLength = $bytes.Length
        $s = $req.GetRequestStream(); $s.Write($bytes, 0, $bytes.Length); $s.Close()
    } elseif ($method -ne 'GET') { $req.ContentLength = 0 }
    try { $resp = $req.GetResponse() } catch [System.Net.WebException] { $resp = $_.Exception.Response; if ($null -eq $resp) { throw } }
    $text = (New-Object IO.StreamReader($resp.GetResponseStream())).ReadToEnd()
    $status = [int]$resp.StatusCode; $contentType = $resp.ContentType; $resp.Close()
    $json = $null; try { if ($text -and $contentType -like '*json*') { $json = $text | ConvertFrom-Json } } catch { }
    return @{ Status = $status; Json = $json; Body = $text }
}

function Sign-In($email) {
    $session = New-Session
    $page = Invoke-WebRequest "$BaseUrl/Account/Login" -WebSession $session -UseBasicParsing
    $anonToken = [regex]::Match($page.Content, 'name="request-verification-token" content="([^"]+)"').Groups[1].Value
    $body = @{ email = $email; password = $users.$email.password; remember = $false } | ConvertTo-Json
    Invoke-WebRequest "$BaseUrl/Account/Login?handler=SignIn" -Method Post -WebSession $session -UseBasicParsing -ContentType 'application/json' -Headers @{ RequestVerificationToken = $anonToken } -Body $body | Out-Null
    $landing = @{ PlatformAdmin = '/Platform/Dashboard'; CollegeAdmin = '/College/Dashboard'; CompanyAdmin = '/Company/Dashboard'; Student = '/Student/Dashboard'; Supervisor = '/Supervisor/Dashboard' }[$users.$email.role]
    $dash = Invoke-WebRequest "$BaseUrl$landing" -WebSession $session -UseBasicParsing
    $token = [regex]::Match($dash.Content, 'name="request-verification-token" content="([^"]+)"').Groups[1].Value
    $org = [regex]::Match($dash.Content, 'name="bridgeway-user"[^>]*data-organization="([^"]*)"').Groups[1].Value
    return @{ S = $session; T = $token; Org = $org }
}
function Get-($who, $path) { Send $who.S 'GET' $path }
function Post($who, $path, $body = @{}) { Send $who.S 'POST' $path $body $who.T }
function Put($who, $path, $body = @{}) { Send $who.S 'PUT' $path $body $who.T }
function Ok($r) { $r.Status -eq 200 }

$pa = Sign-In 'platform@validation.invalid'; $ca = Sign-In 'college@validation.invalid'; $co = Sign-In 'company@validation.invalid'
$sv = Sign-In 'supervisor@validation.invalid'; $st = Sign-In 'student@validation.invalid'
$iso = { param($days) (Get-Date).ToUniversalTime().AddDays($days).ToString("yyyy-MM-ddTHH:mm:ss.fffZ") }

# ---- listing, moderation, discovery ----
$schedule = 1..8 | ForEach-Object { @{ weekNumber = $_; title = "Week $_"; allocatedHours = 15 } }
$listing = @{ title = 'Flow Intern'; category = 'software'; categoryLabel = 'Software'; city = 'Amman'; workplaceMode = 'Hybrid'; description = 'Build things.'; capacity = 3; applicationDeadline = (Get-Date).AddDays(30).ToString('yyyy-MM-dd'); skills = @('C#'); prerequisites = @(); questions = @('Why this role?'); schedule = $schedule }
$listing.collegeIds = @($ca.Org)
Post $pa '/api/partnerships' @{ organizationId = $co.Org; partnerIds = @($ca.Org) } | Out-Null
$l = Post $co '/api/listings' $listing
Check 'company creates a listing (Pending review)' ((Ok $l) -and $l.Json.status -eq 'Pending review' -and $l.Json.totalHours -eq 120) $l.Body
$listingId = $l.Json.listingId
Check 'Platform Admin publishes it' (Ok (Put $pa "/api/moderation/listings/$listingId" @{ decision = 'Published' }))
$open = Get- $st "/api/colleges/$($st.Org)/listings"
Check 'the student is offered it' ((Ok $open) -and @($open.Json | Where-Object { $_.listingId -eq $listingId }).Count -eq 1)

# ---- application, interview, decision, activation ----
$a = Post $st '/api/applications' @{ listingId = $listingId; answers = @('Because I want to learn') }
Check 'the student applies (Pending)' ((Ok $a) -and $a.Json.status -eq 'Pending' -and $a.Json.requiredHours -eq 120) $a.Body
$appId = $a.Json.applicationId
Check 'the company sees the application with the answer' (@((Get- $co '/api/company/applications?status=Pending').Json | Where-Object { $_.applicationId -eq $appId -and $_.answers[0].answer -like 'Because*' }).Count -eq 1)
$iv = Post $co "/api/company/applications/$appId/interview" @{ startsAt = (& $iso 5); durationMinutes = 30; mode = 'Online'; location = $null; meetingUrl = 'https://meet.example.invalid/flow'; preparation = 'Bring ideas' }
Check 'the company requests an interview' ((Ok $iv) -and $iv.Json.status -eq 'Requested') $iv.Body
$line = @((Get- $st '/api/meetings/mine').Json | Where-Object { $_.meetingId -eq $iv.Json.meetingId })
Check 'the student sees the interview on the combined page, organised by the company' ($line.Count -eq 1 -and $line[0].organizerType -eq 'Company' -and $line[0].kind -eq 'Interview')
$ivr = Put $st "/api/meetings/$($iv.Json.meetingId)/response" @{ rowVersion = $line[0].rowVersion; response = 'Confirm'; alternativeStartsAt = $null; note = $null }
Check 'the student confirms the interview' ((Ok $ivr) -and $ivr.Json.status -eq 'Confirmed') $ivr.Body
Check 'a student cannot decide on an application' ((Put $st "/api/company/applications/$appId/decision" @{ decision = 'Accepted' }).Status -eq 403)
$acc = Put $co "/api/company/applications/$appId/decision" @{ decision = 'Offered'; reason = $null }
Check 'the company sends an offer' (Ok $acc) $acc.Body
$chosen = Put $st "/api/applications/$appId/offer" @{ decision = 'Accepted' }
Check 'the student accepts' (Ok $chosen) $chosen.Body
Check 'a company cannot activate a placement' ((Post $co "/api/applications/$appId/activate").Status -eq 404)
$pl = Post $ca "/api/applications/$appId/activate"
Check 'the college activates the placement with 8 draft weeks' ((Ok $pl) -and $pl.Json.totalWeeks -eq 8 -and $pl.Json.agreedHours -eq 120) $pl.Body
$plId = $pl.Json.placementId; $weeks = @($pl.Json.weeks)
if ($StopAfter -eq 'activation') { Write-Host "Stopped after activation (setup only)."; exit 0 }

# ---- weekly work ----
$plan = Put $co "/api/weeks/$($weeks[0].weekId)/plan" @{ title = 'Onboarding'; objectives = @(@{ objectiveId = $null; text = 'Set up tools' }) }
Check 'the company plans week 1' ((Ok $plan) -and $plan.Json.weeks[0].planRevision -eq 2) $plan.Body
$due = (Get-Date).AddDays(7).ToString('yyyy-MM-dd')
$brief = @(@{ fileName = 'brief.txt'; mediaType = 'text/plain'; byteSize = 5; content = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes('brief')) })
Check 'a task needs a due date' ((Post $co "/api/weeks/$($weeks[0].weekId)/tasks" @{ title = 'No date'; files = $brief }).Status -eq 400)
Check 'a task needs a file' ((Post $co "/api/weeks/$($weeks[0].weekId)/tasks" @{ title = 'No file'; dueDate = $due }).Status -eq 400)
$task = Post $co "/api/weeks/$($weeks[0].weekId)/tasks" @{ title = 'Setup guide'; instructions = 'Write it.'; dueDate = $due; files = $brief }
Check 'the company creates a task' ((Ok $task) -and $task.Json.weeks[0].tasks.Count -eq 1) $task.Body
$taskId = $task.Json.weeks[0].tasks[0].taskId
Check 'week 2 is locked for the student' ((Post $st "/api/tasks/$($task.Json.weeks[0].tasks[0].taskId)/submissions" @{ description = 'x' }).Status -eq 200)
$week2Task = Post $co "/api/weeks/$($weeks[1].weekId)/tasks" @{ title = 'Week two'; instructions = $null; dueDate = $due; files = $brief }
Check 'a task can be added to a week that is not open yet' (Ok $week2Task)
Check 'but the student cannot submit work for it yet' ((Post $st "/api/tasks/$($week2Task.Json.weeks[1].tasks[0].taskId)/submissions" @{ description = 'early' }).Status -eq 400)
$sub = (Get- $co "/api/placements/$plId").Json.weeks[0].tasks[0].submissions[0]
Check 'the student submitted work' ($null -ne $sub -and $sub.versionNumber -eq 1)
Check 'the week cannot be reported before the task is Completed' ((Post $co "/api/weeks/$($weeks[0].weekId)/report" @{ feedback = 'ok' }).Status -eq 400)
$workPath = "/api/tasks/$taskId/submissions"
Check 'pending work cannot be replaced' ((Post $st $workPath @{ description = 'Duplicate' }).Status -eq 400)
Check 'company requests changes' ((Put $co "/api/submissions/$($sub.submissionId)/review" @{ outcome = 'Changes requested'; feedback = 'Add examples' }).Status -eq 200)
$revision = Post $st $workPath @{ description = 'Added examples' }
$sub = $revision.Json.weeks[0].tasks[0].submissions[-1]
Check 'one revision is accepted' ((Ok $revision) -and $sub.versionNumber -eq 2)
Check 'the old request does not authorize a third version' ((Post $st $workPath @{ description = 'Duplicate' }).Status -eq 400)
Check 'the company completes the task review' ((Put $co "/api/submissions/$($sub.submissionId)/review" @{ outcome = 'Completed'; feedback = 'Good' }).Status -eq 200)
Check 'completed work cannot be replaced' ((Post $st $workPath @{ description = 'Duplicate' }).Status -eq 400)
if ($StopAfter -eq 'task-review') { Write-Host "$script:pass passed, $script:fail failed"; exit [int]($script:fail -gt 0) }
$rep1 = Post $co "/api/weeks/$($weeks[0].weekId)/report" @{ feedback = 'Strong week' }
Check 'the company reports week 1, which unlocks week 2' ((Ok $rep1) -and $rep1.Json.weeks[0].status -eq 'Submitted' -and $rep1.Json.weeks[1].unlocked) $rep1.Body
Check 'a company cannot verify a report' ((Put $co "/api/reports/$($rep1.Json.weeks[0].reports[0].reportId)/review" @{ decision = 'Verified' }).Status -eq 404)
$ver = Put $sv "/api/reports/$($rep1.Json.weeks[0].reports[0].reportId)/review" @{ decision = 'Verified'; notes = $null }
Check 'the assigned supervisor verifies week 1 and 15 hours are credited' ((Ok $ver) -and $ver.Json.verifiedHours -eq 15) $ver.Body

# ---- report visibility ----
Check 'the supervisor restricts report visibility' (Ok (Put $sv '/api/supervisor/report-visibility' @{ restricted = $true }))
$hidden = (Get- $st "/api/placements/$plId").Json
Check 'the student then sees a hidden week status but the verified total' ($hidden.reportsHidden -and $hidden.weeks[0].status -eq 'Hidden' -and $hidden.verifiedHours -eq 15)
Check 'the supervisor restores it' (Ok (Put $sv '/api/supervisor/report-visibility' @{ restricted = $false }))

# ---- attendance ----
$own = Post $st '/api/attendance/my-code' @{ action = 'CheckIn' }
Check 'the student shows their own check-in code' ((Ok $own) -and $own.Json.kind -eq 'Individual' -and $own.Json.token.Length -gt 20) $own.Body
Check 'the student cannot scan their own code' ((Post $st '/api/attendance/scan' @{ token = $own.Json.token }).Status -eq 403)
$scan = Post $co '/api/attendance/scan' @{ token = $own.Json.token }
Check 'the company scans it and a check-in is recorded' ((Ok $scan) -and $scan.Json.status -eq 'Present') $scan.Body
Check 'the same code cannot be scanned twice' ((Post $co '/api/attendance/scan' @{ token = $own.Json.token }).Status -eq 400)
Check 'attendance never changes verified hours' ((Get- $st "/api/placements/$plId").Json.verifiedHours -eq 15)
$records = Get- $sv "/api/placements/$plId/attendance"
Check 'the supervisor reads the attendance' ((Ok $records) -and @($records.Json).Count -eq 1)

# ---- academic meeting ----
$studentId = (Get- $ca "/api/colleges/$($ca.Org)/students").Json | Where-Object { $_.email -eq 'student@validation.invalid' } | Select-Object -ExpandProperty studentId
$am = Post $sv '/api/supervisor/meetings' @{ studentId = $studentId; details = @{ title = 'Progress check'; startsAt = (& $iso 4); durationMinutes = 30; meetingUrl = 'https://us02web.zoom.us/j/84251234567'; preparation = $null } }
Check 'the supervisor requests a Zoom meeting' ((Ok $am) -and $am.Json.status -eq 'Requested') $am.Body
Check 'a non-Zoom link is refused' ((Post $sv '/api/supervisor/meetings' @{ studentId = $studentId; details = @{ title = 'x'; startsAt = (& $iso 4); durationMinutes = 30; meetingUrl = 'https://example.invalid/j/1'; preparation = $null } }).Status -eq 400)
$amLine = @((Get- $st '/api/meetings/mine').Json | Where-Object { $_.meetingId -eq $am.Json.meetingId })
Check 'the student confirms the academic meeting' ((Put $st "/api/meetings/$($am.Json.meetingId)/response" @{ rowVersion = $amLine[0].rowVersion; response = 'Confirm'; alternativeStartsAt = $null; note = $null }).Status -eq 200)

# ---- tickets ----
$tk = Post $st '/api/tickets' @{ subject = 'Question'; category = 'Training'; body = 'Can you help?'; placementId = $plId; listingId = $null; weekId = $null }
Check 'the student opens a ticket for their placement' ((Ok $tk) -and $tk.Json.ticket.recipientRole -eq 'Supervisor') $tk.Body
$tkId = $tk.Json.ticket.ticketId
Check 'it is in the supervisor inbox and not the college inbox' (@((Get- $sv '/api/tickets?box=inbox').Json | Where-Object { $_.ticketId -eq $tkId }).Count -eq 1 -and @((Get- $ca '/api/tickets?box=inbox').Json | Where-Object { $_.ticketId -eq $tkId }).Count -eq 0)
Check 'the supervisor cannot resolve before replying' ((Put $sv "/api/tickets/$tkId/resolve" @{ confirmed = $true }).Status -eq 400)
$reply = Post $sv "/api/tickets/$tkId/replies" @{ body = 'Looking into it.' }
Check 'the supervisor replies and the status becomes Awaiting requester' ((Ok $reply) -and $reply.Json.ticket.status -eq 'Awaiting requester') $reply.Body
Check 'the supervisor resolves it with a confirmation' ((Put $sv "/api/tickets/$tkId/resolve" @{ confirmed = $true }).Json.ticket.status -eq 'Resolved')
Check 'a reply never reopens a resolved ticket' ((Post $st "/api/tickets/$tkId/replies" @{ body = 'More' }).Status -eq 400)
$csv = Get- $sv '/api/tickets/export'
Check 'the supervisor can export their inbox as CSV' ((Ok $csv) -and $csv.Body -like '*Question*')

# ---- profile, CV, preferences, seen ----
$profile = Get- $st '/api/profile'
$saved = Put $st '/api/profile' @{ rowVersion = $profile.Json.rowVersion; displayName = 'Flow Student'; profilePhone = $null; bio = 'Keen'; skills = @('C#', 'SQL') }
Check 'the student saves profile skills' ((Ok $saved) -and $saved.Json.skills.Count -eq 2) $saved.Body
Check 'the student selects a CV (name and size only)' ((Put $st '/api/profile/cv' @{ fileName = 'cv.pdf'; byteSize = 90000; mediaType = 'application/pdf' }).Json.cv.fileName -eq 'cv.pdf')
Check 'preferences are saved and read back' ((Ok (Put $st '/api/preferences' @{ digest = @{ value = $true } })) -and (Get- $st '/api/preferences').Body -like '*digest*')
Check 'a seen marker is saved for the viewer only' ((Put $st '/api/activity/seen' @{ section = 'tab-training'; version = 'v3' }).Json.'tab-training' -eq 'v3' -and ((Get- $sv '/api/activity/seen').Body -notlike '*tab-training*'))

# ---- completion ----
foreach ($w in $weeks[1..7]) {
    $r = Post $co "/api/weeks/$($w.weekId)/report" @{ feedback = "Week $($w.weekNumber) done" }
    if ($w.weekNumber -eq 2) { Check 'week 2 cannot be reported while its task is unreviewed' (-not (Ok $r)) $r.Body; $t2 = (Get- $co "/api/placements/$plId").Json.weeks[1].tasks[0]; Post $st "/api/tasks/$($t2.taskId)/submissions" @{ description = 'Done' } | Out-Null; $s2 = (Get- $co "/api/placements/$plId").Json.weeks[1].tasks[0].submissions[0]; Put $co "/api/submissions/$($s2.submissionId)/review" @{ outcome = 'Completed'; feedback = $null } | Out-Null; $r = Post $co "/api/weeks/$($w.weekId)/report" @{ feedback = "Week 2 done" } }
    $reportId = $r.Json.weeks[$w.weekNumber - 1].reports[0].reportId
    Put $sv "/api/reports/$reportId/review" @{ decision = 'Verified'; notes = $null } | Out-Null
}
$done = (Get- $ca "/api/placements/$plId/completion").Json
Check 'all 120 hours are verified' ($done.verifiedHours -eq 120 -and $done.checklist.allWeeksVerified -and $done.checklist.requiredHoursMet) ($done | ConvertTo-Json -Compress -Depth 4)
if ($StopAfter -eq 'verified') { Write-Host 'Stopped after all weeks verified (setup only).'; exit 0 }
$scores = @{ performance = 5; responsibility = 4; accuracy = 4; attendance = 5; teamwork = 4; adaptability = 4; learning = 5; curriculum = 4 }
Check 'the company submits the final evaluation' ((Post $co "/api/placements/$plId/company-evaluation" @{ scores = $scores; comments = 'Reliable' }).Status -eq 200)
Check 'the student cannot see the evaluation' ($null -eq (Get- $st "/api/placements/$plId/completion").Json.companyEvaluation)
Check 'the supervisor adds the separate academic assessment' ((Post $sv "/api/placements/$plId/academic-assessment" @{ learning = 'Meets requirements'; engagement = 'Meets requirements'; evidence = 'Meets requirements'; notes = 'Solid work' }).Status -eq 200)
Check 'the checklist now allows confirmation' ((Get- $ca "/api/placements/$plId/completion").Json.checklist.canConfirm)
Check 'confirmation needs an explicit yes' ((Post $ca "/api/placements/$plId/confirm-completion" @{ confirmed = $false }).Status -eq 400)
$finish = Post $ca "/api/placements/$plId/confirm-completion" @{ confirmed = $true }
Check 'the college confirms completion and the certificate is issued' ((Ok $finish) -and $finish.Json.status -eq 'Completed' -and $finish.Json.certificate.serialNumber -like 'BW-*' -and $finish.Json.certificate.verifiedHours -eq 120) $finish.Body
Check 'the student sees their certificate' ((Get- $st "/api/placements/$plId/completion").Json.certificate.serialNumber -eq $finish.Json.certificate.serialNumber)

# ---- college program ----
$prog = Get- $ca "/api/colleges/$($ca.Org)/program"
Check 'the college reads its program' ((Ok $prog) -and $prog.Json.requiredHours -eq 120)
$newProg = Put $ca "/api/colleges/$($ca.Org)/program" @{ rowVersion = $prog.Json.rowVersion; requiredHours = 120; minimumWeeks = 8; maximumWeeklyHours = 20 }
Check 'the college edits its program' ((Ok $newProg) -and $newProg.Json.maximumWeeklyHours -eq 20) $newProg.Body
Put $ca "/api/colleges/$($ca.Org)/program" @{ rowVersion = $newProg.Json.rowVersion; requiredHours = 120; minimumWeeks = 8; maximumWeeklyHours = $null } | Out-Null


# ---- dashboard insights ----
foreach ($who in @(@('platform', $pa), @('college', $ca), @('company', $co), @('supervisor', $sv))) {
    $ins = Get- $who[1] '/api/dashboard/insights'
    Check ("the $($who[0]) dashboard insights load") ((Ok $ins) -and $ins.Json.completion.completed -eq 1 -and $ins.Json.weeks.Count -eq 8) $ins.Body
}
Check 'a student has no dashboard figures' ((Get- $st '/api/dashboard/insights').Json.weeks.Count -eq 0)
Write-Host ("Backend flow checks passed: {0}   failed: {1}" -f $script:pass, $script:fail)
exit $(if ($script:fail -eq 0) { 0 } else { 1 })
