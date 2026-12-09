# A PreToolUse guard: refuses a Bash command holding a marker, by a deny decision or by exit code 2.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Rules.ps1')

$payload = [Console]::In.ReadToEnd() | ConvertFrom-Json
$command = [string] $payload.tool_input.command

if ($command.Contains($DenyMarker)) {
    $reply = @{ hookSpecificOutput = @{ hookEventName = 'PreToolUse'; permissionDecision = 'deny'; permissionDecisionReason = 'Refused by the launch pack guard.' } }
    [Console]::Out.Write(($reply | ConvertTo-Json -Compress -Depth 4))
    exit 0
}

if ($command.Contains($BlockMarker)) {
    [Console]::Error.Write('Blocked by the launch pack guard.')
    exit 2
}

exit 0
