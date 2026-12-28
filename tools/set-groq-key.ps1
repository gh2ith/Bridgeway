# Run in PowerShell 7. The key goes to .NET development user secrets via standard input.
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../src/Bridgeway.Web/Bridgeway.Web.csproj'
$key = Read-Host 'Groq API key' -MaskInput
try {
    if ([string]::IsNullOrWhiteSpace($key)) { throw 'A Groq API key is required.' }
    @{ 'Groq:ApiKey' = $key.Trim() } | ConvertTo-Json -Compress | dotnet user-secrets set --project $project
    if ($LASTEXITCODE -ne 0) { throw 'Failed to save the development key.' }
    Write-Host 'Groq configured. Refresh the Early warning page. Restart Bridgeway if needed.'
} finally {
    Remove-Variable key
}
