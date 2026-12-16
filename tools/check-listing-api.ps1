# Checks the Phase 2 listing API over HTTP: roles, antiforgery, moderation, availability, discovery and versions.
# Usage (the app must already be running against a Bridgeway_Validation_ database made by tools/SeedValidationData):
#   .\tools\check-listing-api.ps1 -Credentials C:\path\outside\repo\credentials.json [-BaseUrl http://127.0.0.1:8080]
param(
    [Parameter(Mandatory = $true)][string]$Credentials,
    [string]$BaseUrl = 'http://127.0.0.1:8080'
)
$ErrorActionPreference = 'Stop'
$users = Get-Content $Credentials -Raw | ConvertFrom-Json
$script:pass = 0; $script:fail = 0
function Check($name, $ok, $detail = '') { if ($ok) { $script:pass++ } else { $script:fail++; Write-Host "FAIL  $name  $detail" } }
function New-Session() { New-Object Microsoft.PowerShell.Commands.WebRequestSession }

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
function With($table, $key, $value) { $copy = $table.Clone(); $copy[$key] = $value; return $copy }

$deadline = (Get-Date).AddDays(30).ToString('yyyy-MM-dd')
$weeks = @(@{ weekNumber = 1; title = 'Orientation'; allocatedHours = 10 }, @{ weekNumber = 2; title = 'First project'; allocatedHours = 20 })
$content = @{ title = 'API Backend Intern'; category = 'software'; categoryLabel = 'Software'; city = 'Amman'; workplaceMode = 'Hybrid'; description = 'Build services.'; capacity = 2; applicationDeadline = $deadline; skills = @('C#'); prerequisites = @('Basics'); questions = @('Why this role?'); schedule = $weeks }

# ---- signed out ----
$anon = New-Session
Check 'signed out: the listing API answers 401' ((Send $anon 'GET' '/api/listings').Status -eq 401)

$co = Sign-In 'company@validation.invalid'
$pa = Sign-In 'platform@validation.invalid'
$ca = Sign-In 'college@validation.invalid'
$st = Sign-In 'student@validation.invalid'

# ---- company ----
Check 'a write without the antiforgery token is refused with 400' ((Send $co.Session 'POST' '/api/listings' $content).Status -eq 400)
$bad = Send $co.Session 'POST' '/api/listings' (With $content 'capacity' 0) $co.Token
Check 'an invalid entry returns 400 with a readable message' ($bad.Status -eq 400 -and $bad.Json.code -eq 'invalid' -and $bad.Json.message -like '*apacity*') $bad.Body
$gap = Send $co.Session 'POST' '/api/listings' (With $content 'schedule' @(@{ weekNumber = 2; title = 'x'; allocatedHours = 5 })) $co.Token
Check 'a schedule that does not start at week 1 is rejected' ($gap.Status -eq 400)
Check 'a college administrator cannot create a listing' ((Send $ca.Session 'POST' '/api/listings' $content $ca.Token).Status -eq 403)
Check 'a student cannot create a listing' ((Send $st.Session 'POST' '/api/listings' $content $st.Token).Status -eq 403)
$made = Send $co.Session 'POST' '/api/listings' $content $co.Token
Check 'a company creates a listing, which starts Pending review' ($made.Status -eq 200 -and $made.Json.status -eq 'Pending review' -and $made.Json.totalHours -eq 30 -and $made.Json.schedule.Count -eq 2) $made.Body
$id = $made.Json.listingId
Check 'the company lists it' (@((Send $co.Session 'GET' '/api/listings').Json | Where-Object { $_.listingId -eq $id }).Count -eq 1)
Check 'a student cannot open a pending listing (404)' ((Send $st.Session 'GET' "/api/listings/$id").Status -eq 404)
Check 'a pending listing is not offered to students' (-not (@((Send $st.Session 'GET' "/api/colleges/$($st.Org)/listings").Json | Where-Object { $_.listingId -eq $id })))

# ---- moderation ----
Check 'a company cannot moderate' ((Send $co.Session 'PUT' "/api/moderation/listings/$id" @{ decision = 'Published' } $co.Token).Status -eq 403)
Check 'a rejection needs a reason (400)' ((Send $pa.Session 'PUT' "/api/moderation/listings/$id" @{ decision = 'Rejected'; reason = '' } $pa.Token).Status -eq 400)
Check 'Platform Admin sees the pending queue' (@((Send $pa.Session 'GET' '/api/moderation/listings?status=Pending%20review').Json | Where-Object { $_.listingId -eq $id }).Count -eq 1)
Check 'a company cannot read the moderation queue' ((Send $co.Session 'GET' '/api/moderation/listings').Status -eq 403)
$pub = Send $pa.Session 'PUT' "/api/moderation/listings/$id" @{ decision = 'Published' } $pa.Token
Check 'Platform Admin publishes it' ($pub.Status -eq 200 -and $pub.Json.status -eq 'Published') $pub.Body
$again = Send $pa.Session 'PUT' "/api/moderation/listings/$id" @{ decision = 'Published' } $pa.Token
Check 'publishing twice is refused (400)' ($again.Status -eq 400)

# ---- discovery and college availability ----
Check 'a student now sees it' (@((Send $st.Session 'GET' "/api/colleges/$($st.Org)/listings").Json | Where-Object { $_.listingId -eq $id }).Count -eq 1)
Check "a student cannot read another college's list" ((Send $st.Session 'GET' "/api/colleges/$([guid]::NewGuid())/listings").Status -eq 403)
Check 'a student cannot pause a listing' ((Send $st.Session 'PUT' "/api/colleges/$($ca.Org)/listings/$id/availability" @{ paused = $true } $st.Token).Status -eq 403)
Check 'the college administrator pauses it for its own students' ((Send $ca.Session 'PUT' "/api/colleges/$($ca.Org)/listings/$id/availability" @{ paused = $true } $ca.Token).Status -eq 200)
Check 'the pause hides it from the college students' (-not (@((Send $st.Session 'GET' "/api/colleges/$($st.Org)/listings").Json | Where-Object { $_.listingId -eq $id })))
Check 'the college administrator still sees it, marked paused' (@((Send $ca.Session 'GET' "/api/colleges/$($ca.Org)/listings").Json | Where-Object { $_.listingId -eq $id -and $_.pausedForCollege -eq $true }).Count -eq 1)
Check 'the college administrator resumes it' ((Send $ca.Session 'PUT' "/api/colleges/$($ca.Org)/listings/$id/availability" @{ paused = $false } $ca.Token).Status -eq 200)
Check 'students see it again' (@((Send $st.Session 'GET' "/api/colleges/$($st.Org)/listings").Json | Where-Object { $_.listingId -eq $id }).Count -eq 1)

# ---- editing ----
$current = (Send $co.Session 'GET' "/api/listings/$id").Json
$edit = Send $co.Session 'PUT' "/api/listings/$id" @{ rowVersion = $current.rowVersion; content = (With $content 'title' 'API Backend Intern II') } $co.Token
Check 'editing returns the listing to review with a new revision' ($edit.Status -eq 200 -and $edit.Json.status -eq 'Pending review' -and $edit.Json.contentRevision -eq 2) $edit.Body
$stale = Send $co.Session 'PUT' "/api/listings/$id" @{ rowVersion = $current.rowVersion; content = $content } $co.Token
Check 'an edit with the old version is a 409 conflict' ($stale.Status -eq 409 -and $stale.Json.code -eq 'conflict') $stale.Body
Check 'the edited listing is hidden from students until it is approved again' (-not (@((Send $st.Session 'GET' "/api/colleges/$($st.Org)/listings").Json | Where-Object { $_.listingId -eq $id })))

# ---- deleting ----
Check 'another role cannot delete it' ((Send $ca.Session 'DELETE' "/api/listings/$id" $null $ca.Token).Status -eq 403)
Check 'the company deletes it' ((Send $co.Session 'DELETE' "/api/listings/$id" $null $co.Token).Status -eq 200)
Check 'a deleted listing is gone for everyone (404)' ((Send $co.Session 'GET' "/api/listings/$id").Status -eq 404 -and (Send $pa.Session 'GET' "/api/listings/$id").Status -eq 404)

Write-Host ("Listing API checks passed: {0}   failed: {1}" -f $script:pass, $script:fail)
exit $(if ($script:fail -eq 0) { 0 } else { 1 })
