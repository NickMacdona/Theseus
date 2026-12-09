# Plays the lines a test appends to the file named by THESEUS_EVENTS_PLAY, in order, and appends
# every stdin line it is sent to the file named by THESEUS_EVENTS_RECORD, after a "#started <pid>"
# line of its own. Exits 0 when stdin closes.
#
# A played line starting with '#' is a directive, not output:
#   #exit <code>        exit with that code, every time the line is reached
#   #exit-once <code>   exit with that code the first time only (a marker file beside the play file remembers)
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false
$reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)
$writer = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$writer.NewLine = "`n"
$play = $env:THESEUS_EVENTS_PLAY
$record = $env:THESEUS_EVENTS_RECORD

function Record([string] $line) {
    [System.IO.File]::AppendAllText($record, $line + "`n", $utf8)
}

function CompleteLines() {
    if (-not (Test-Path -LiteralPath $play)) { return @() }
    $stream = [System.IO.File]::Open($play, 'Open', 'Read', 'ReadWrite')
    try {
        $text = (New-Object System.IO.StreamReader($stream, $utf8)).ReadToEnd()
    }
    finally {
        $stream.Dispose()
    }
    $end = $text.LastIndexOf("`n")
    if ($end -lt 0) { return @() }
    return @($text.Substring(0, $end) -split "`n" | ForEach-Object { $_.TrimEnd("`r") })
}

[Console]::Error.WriteLine('scripted source started')
Record "#started $PID"

$played = 0
$pending = $reader.ReadLineAsync()

while ($true) {
    if ($pending.IsCompleted) {
        $line = $pending.Result
        if ($null -eq $line) { exit 0 }
        Record $line
        $pending = $reader.ReadLineAsync()
    }

    $lines = @(CompleteLines)
    while ($played -lt $lines.Count) {
        $line = $lines[$played]
        $played++
        if ($line -match '^#exit (\d+)$') {
            exit [int] $Matches[1]
        }
        if ($line -match '^#exit-once (\d+)$') {
            $marker = "$play.exited"
            if (-not (Test-Path -LiteralPath $marker)) {
                [System.IO.File]::WriteAllText($marker, 'exited')
                exit [int] $Matches[1]
            }
            continue
        }
        if ($line.StartsWith('#') -or $line.Length -eq 0) { continue }
        $writer.WriteLine($line)
        $writer.Flush()
    }

    Start-Sleep -Milliseconds 40
}
