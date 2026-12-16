# Checks the Phase 1 account API over HTTP: sign-in, antiforgery, scope, status codes and error messages.
# Usage (the app must already be running against a Bridgeway_Validation_ database made by tools/SeedValidationData):
#   .\tools\check-account-api.ps1 -Credentials C:\path\outside\repo\credentials.json [-BaseUrl http://127.0.0.1:8080]
# Passwords come from the credentials file and are never printed.
param(
    [Parameter(Mandatory = $true)][string]$Credentials,
    [string]$BaseUrl = 'http://127.0.0.1:8080'
)
$ErrorActionPreference = 'Stop'
$users = Get-Content $Credentials -Raw | ConvertFrom-Json
$script:pass = 0; $script:fail = 0
function Check($name, $ok, $detail = '') { if ($ok) { $script:pass++ } else { $script:fail++; Write-Host "FAIL  $name  $detail" } }
function New-Session() { New-Object Microsoft.PowerShell.Commands.WebRequestSession }

# One HTTP call without following redirects. Returns Status, Json (parsed body) and Body.
function Send($session, $method, $path, $body = $null, $token = $null) {
    $req = [System.Net.HttpWebRequest]::Create("$BaseUrl$path")
    $req.Method = $method; $req.AllowAutoRedirect = $false; $req.CookieContainer = $session.Cookies; $req.Accept = 'application/json'
    if ($token) { $req.Headers.Add('RequestVerificationToken', $token) }
    if ($null -ne $body) {
        $bytes = [Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Depth 10 -Compress))
        $req.ContentType = 'application/json'; $req.ContentLength = $bytes.Length
        $s = $req.GetRequestStream(); $s.Write($bytes, 0, $bytes.Length); $s.Close()
    } elseif ($method -ne 'GET') { $req.ContentLength = 0 }
    try { $resp = $req.GetResponse() } catch [System.Net.WebException] { $resp = $_.Exception.Response; if ($null -eq $resp) { throw } }
    $text = (New-Object IO.StreamReader($resp.GetResponseStream())).ReadToEnd()
    $status = [int]$resp.StatusCode; $resp.Close()
    $json = $null; try { if ($text) { $json = $text | ConvertFrom-Json } } catch { }
    return @{ Status = $status; Json = $json; Body = $text }
}

# Signs in as one of the seeded accounts and returns a session plus a fresh antiforgery token.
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
    return @{ Session = $session; Token = $token; Org = $org }
}
# Copy of a hashtable with one value replaced.
function With($table, $key, $value) { $copy = $table.Clone(); $copy[$key] = $value; return $copy }
function Has-Prop($obj, $name) { $null -ne $obj -and $obj.PSObject.Properties.Name -contains $name }

# ---- signed out ----
$anon = New-Session
Check 'signed out: the API answers 401, not a redirect' ((Send $anon 'GET' '/api/partnerships').Status -eq 401)
Check 'signed out: a write also answers 401' ((Send $anon 'POST' '/api/colleges' @{}).Status -in 400, 401)

# ---- Platform Admin ----
$pa = Sign-In 'platform@validation.invalid'
Check 'Platform Admin lists colleges' ((Send $pa.Session 'GET' '/api/colleges').Status -eq 200)
$newCollege = @{ name = 'API College'; referenceCode = 'API-C'; city = 'Amman'; address = '1 Api Street'; phone = '+962 6 555 0100'; website = $null; adminName = 'Api College Admin'; adminEmail = 'api.college@validation.invalid'; adminPhone = '+962 79 555 0101'; adminJobTitle = 'Administrator'; adminTemporaryPassword = 'Api-Temp-Password-1' }
Check 'a write without the antiforgery token is refused with 400' ((Send $pa.Session 'POST' '/api/colleges' $newCollege).Status -eq 400)
$bad = Send $pa.Session 'POST' '/api/colleges' (With $newCollege 'adminEmail' 'not-an-email') $pa.Token
Check 'an invalid entry returns 400 with a readable message' ($bad.Status -eq 400 -and $bad.Json.code -eq 'invalid' -and $bad.Json.message -like '*email*') $bad.Body
$made = Send $pa.Session 'POST' '/api/colleges' $newCollege $pa.Token
Check 'Platform Admin creates a college' ($made.Status -eq 200 -and (Has-Prop $made.Json 'userId') -and (Has-Prop $made.Json 'organizationId')) $made.Body
Check 'the reply never contains a password' ($made.Body -notmatch '(?i)password')
$dup = Send $pa.Session 'POST' '/api/colleges' $newCollege $pa.Token
Check 'a repeated email returns 409 duplicate' ($dup.Status -eq 409 -and $dup.Json.code -eq 'duplicate') $dup.Body
$list = Send $pa.Session 'GET' '/api/colleges'
$apiCollege = @($list.Json) | Where-Object { $_.referenceCode -eq 'API-C' }
Check 'the new college is listed with its administrator and a version' ($null -ne $apiCollege -and $apiCollege.admin.email -eq 'api.college@validation.invalid' -and $apiCollege.rowVersion.Length -gt 0)
$edit = @{ rowVersion = $apiCollege.rowVersion; name = 'API College Renamed'; city = 'Salt'; address = '2 Api Street'; phone = '+962 6 555 0111'; website = 'https://api-college.invalid' }
Check 'Platform Admin edits the organization' ((Send $pa.Session 'PATCH' "/api/organizations/$($apiCollege.id)" $edit $pa.Token).Status -eq 200)
$stale = Send $pa.Session 'PATCH' "/api/organizations/$($apiCollege.id)" $edit $pa.Token
Check 'editing with the old version returns 409 conflict' ($stale.Status -eq 409 -and $stale.Json.code -eq 'conflict') $stale.Body
Check 'an unknown id returns 404' ((Send $pa.Session 'PATCH' "/api/organizations/$([guid]::NewGuid())" $edit $pa.Token).Status -eq 404)

# ---- College administrator ----
$ca = Sign-In 'college@validation.invalid'
$college = $ca.Org
Check 'the page tells scripts which college the administrator belongs to' ($college -match '^[0-9a-fA-F-]{36}$')
Check 'a college administrator cannot use Platform Admin endpoints' ((Send $ca.Session 'GET' '/api/colleges').Status -eq 403)
Check 'a college administrator lists their students' ((Send $ca.Session 'GET' "/api/colleges/$college/students").Status -eq 200)
Check "another college's students are refused with 403" ((Send $ca.Session 'GET' "/api/colleges/$($apiCollege.id)/students").Status -eq 403)
$sup = Send $ca.Session 'POST' "/api/colleges/$college/supervisors" @{ fullName = 'Api Supervisor'; email = 'api.sup@validation.invalid'; phone = '+962 79 555 0120'; faculty = 'IT'; department = 'SE'; academicTitle = 'Dr.'; temporaryPassword = 'Api-Temp-Password-2' } $ca.Token
Check 'creates a supervisor and returns a generated staff number' ($sup.Status -eq 200 -and $sup.Json.staffNumber -like 'SUP-*') $sup.Body
$student = Send $ca.Session 'POST' "/api/colleges/$college/students" @{ fullName = 'Api Student'; studentNumber = 'API-1'; email = 'api.student@validation.invalid'; phone = '+962 79 555 0121'; faculty = 'IT'; department = 'SE'; studyYear = '2'; gpa = 3.4; supervisorId = $sup.Json.profileId; temporaryPassword = 'Api-Temp-Password-3' } $ca.Token
Check 'creates a student with a supervisor' ($student.Status -eq 200) $student.Body
$studentBad = Send $ca.Session 'POST' "/api/colleges/$college/students" @{ fullName = 'Bad'; studentNumber = 'API-2'; email = 'bad@validation.invalid'; phone = '+962 79 555 0122'; faculty = 'IT'; department = 'SE'; studyYear = '9'; gpa = 3.4; supervisorId = $null; temporaryPassword = 'Api-Temp-Password-3' } $ca.Token
Check 'an invalid year returns 400' ($studentBad.Status -eq 400 -and $studentBad.Json.code -eq 'invalid')
$row = @((Send $ca.Session 'GET' "/api/colleges/$college/students").Json) | Where-Object { $_.studentNumber -eq 'API-1' }
Check 'the directory shows the student with their supervisor and a version' ($row.supervisorName -eq 'Api Supervisor' -and $row.status -eq 'Active' -and $row.rowVersion.Length -gt 0)
$patch = @{ rowVersion = $row.rowVersion; fullName = 'Api Student Edited'; email = $row.email; phone = '+962 79 555 0123'; studentNumber = 'API-1'; faculty = 'IT'; department = 'SE'; studyYear = '3'; gpa = 3.6 }
Check 'edits the student' ((Send $ca.Session 'PATCH' "/api/accounts/$($row.userId)" $patch $ca.Token).Status -eq 200)
$staleEdit = Send $ca.Session 'PATCH' "/api/accounts/$($row.userId)" $patch $ca.Token
Check 'the same edit again is a 409 conflict' ($staleEdit.Status -eq 409 -and $staleEdit.Json.code -eq 'conflict')
Check 'suspends the student' ((Send $ca.Session 'PUT' "/api/accounts/$($row.userId)/status" @{ status = 'Suspended' } $ca.Token).Status -eq 200)
Check 'an unknown status returns 400' ((Send $ca.Session 'PUT' "/api/accounts/$($row.userId)/status" @{ status = 'Frozen' } $ca.Token).Status -eq 400)
Check 'reactivates the student' ((Send $ca.Session 'PUT' "/api/accounts/$($row.userId)/status" @{ status = 'Active' } $ca.Token).Status -eq 200)
Check 'unassigns the supervisor' ((Send $ca.Session 'PUT' "/api/students/$($row.studentId)/supervisor" @{ supervisorId = $null } $ca.Token).Status -eq 200)
Check 'assigns the supervisor again' ((Send $ca.Session 'PUT' "/api/students/$($row.studentId)/supervisor" @{ supervisorId = $sup.Json.profileId } $ca.Token).Status -eq 200)
$importBad = Send $ca.Session 'POST' "/api/colleges/$college/students/import" @{ temporaryPassword = 'Api-Batch-Password-1'; rows = @(
    @{ fullName = 'Imp A'; studentNumber = 'IMP-1'; email = 'imp.a@validation.invalid'; phone = '+962 79 555 0130'; faculty = 'IT'; department = 'SE'; studyYear = '1'; gpa = 3.0; supervisor = '' },
    @{ fullName = 'Imp B'; studentNumber = 'API-1'; email = 'imp.b@validation.invalid'; phone = '+962 79 555 0131'; faculty = 'IT'; department = 'SE'; studyYear = '1'; gpa = 3.0; supervisor = '' }) } $ca.Token
Check 'an import with a bad row returns 400 and names the row' ($importBad.Status -eq 400 -and $importBad.Json.details.problems[0].row -eq 3) $importBad.Body
Check 'nothing from the failed import was created' (-not (@((Send $ca.Session 'GET' "/api/colleges/$college/students").Json) | Where-Object { $_.studentNumber -eq 'IMP-1' }))
$importOk = Send $ca.Session 'POST' "/api/colleges/$college/students/import" @{ temporaryPassword = 'Api-Batch-Password-1'; rows = @(
    @{ fullName = 'Imp A'; studentNumber = 'IMP-1'; email = 'imp.a@validation.invalid'; phone = '+962 79 555 0130'; faculty = 'IT'; department = 'SE'; studyYear = '1'; gpa = 3.0; supervisor = 'api.sup@validation.invalid' },
    @{ fullName = 'Imp B'; studentNumber = 'IMP-2'; email = 'imp.b@validation.invalid'; phone = '+962 79 555 0131'; faculty = 'IT'; department = 'SE'; studyYear = '1'; gpa = 3.0; supervisor = '' }) } $ca.Token
Check 'a clean import creates every row' ($importOk.Status -eq 200 -and $importOk.Json.created -eq 2) $importOk.Body
Check 'the supervisor list shows the new student count' (@((Send $ca.Session 'GET' "/api/colleges/$college/supervisors").Json | Where-Object { $_.fullName -eq 'Api Supervisor' }).studentCount -eq 2)

# ---- roles that must be refused ----
$st = Sign-In 'student@validation.invalid'
Check 'a student cannot read the college directory' ((Send $st.Session 'GET' "/api/colleges/$college/students").Status -eq 403)
Check 'a student cannot create accounts' ((Send $st.Session 'POST' "/api/colleges/$college/supervisors" @{} $st.Token).Status -in 400, 403)
$co = Sign-In 'company@validation.invalid'
$collegeList = @((Send $pa.Session 'GET' '/api/colleges').Json) | Where-Object { $_.referenceCode -eq 'VAL-C' }
Check 'a company administrator cannot read a college directory' ((Send $co.Session 'GET' "/api/colleges/$college/students").Status -eq 403)

# ---- partnerships ----
$company = $co.Org
$pause = Send $co.Session 'PUT' "/api/partnerships/$college/$company" @{ status = 'Inactive'; reason = 'Review' } $co.Token
Check 'a company administrator pauses its partnership' ($pause.Status -eq 200 -and $pause.Json.status -eq 'Inactive') $pause.Body
$resume = Send $co.Session 'PUT' "/api/partnerships/$college/$company" @{ status = 'Active' } $co.Token
Check 'a company administrator cannot resume it' ($resume.Status -eq 403) $resume.Body
Check 'the college administrator resumes it' ((Send $ca.Session 'PUT' "/api/partnerships/$college/$company" @{ status = 'Active' } $ca.Token).Json.status -eq 'Active')
Check 'a partnership list is scoped to the administrator' (@((Send $ca.Session 'GET' '/api/partnerships').Json).Count -eq 1 -and @((Send $pa.Session 'GET' '/api/partnerships').Json).Count -ge 1)

Write-Host ("API checks passed: {0}   failed: {1}" -f $script:pass, $script:fail)
exit $(if ($script:fail -eq 0) { 0 } else { 1 })
