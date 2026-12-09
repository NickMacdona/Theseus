# Test launcher: marks the session's environment, then starts -ClaudePath with the arguments in
# -ArgsFile (a JSON array of strings) on the inherited console and returns its exit code.
param(
    [Parameter(Mandatory = $true)] [string] $ClaudePath,
    [Parameter(Mandatory = $true)] [string] $ArgsFile
)
$ErrorActionPreference = 'Stop'

# Windows PowerShell 5.1 has no ArgumentList on ProcessStartInfo, so each argument is quoted by hand
# following the CommandLineToArgvW rules.
function Quote([string] $argument) {
    if ($argument.Length -gt 0 -and $argument -notmatch '[\s"]') { return $argument }
    $builder = New-Object System.Text.StringBuilder
    [void] $builder.Append('"')
    $slashes = 0
    foreach ($character in $argument.ToCharArray()) {
        if ($character -eq '\') { $slashes++; continue }
        if ($character -eq '"') { [void] $builder.Append([char] '\', 2 * $slashes + 1) }
        elseif ($slashes -gt 0) { [void] $builder.Append([char] '\', $slashes) }
        $slashes = 0
        [void] $builder.Append($character)
    }
    [void] $builder.Append([char] '\', 2 * $slashes)
    [void] $builder.Append('"')
    return $builder.ToString()
}

$env:THESEUS_TEST_WRAPPED = 'launch-pack'

$parsed = ConvertFrom-Json ([System.IO.File]::ReadAllText($ArgsFile, [System.Text.Encoding]::UTF8))
$arguments = @(($parsed) | ForEach-Object { Quote ([string] $_) })

$startInfo = New-Object System.Diagnostics.ProcessStartInfo
$startInfo.FileName = $ClaudePath
$startInfo.Arguments = $arguments -join ' '
$startInfo.UseShellExecute = $false
$process = [System.Diagnostics.Process]::Start($startInfo)
$process.WaitForExit()
exit $process.ExitCode
