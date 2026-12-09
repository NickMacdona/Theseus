# A mirror action that echoes: it reads the payload the board sends for review.mirror-thread and,
# standing in for a pull request host, appends the pr.thread line that host would then report to
# the file the scripted source plays (THESEUS_EVENTS_PLAY). Every comment comes back as the owner's,
# as it does when a host posts with the owner's credentials. The payload is also written to the
# file named by THESEUS_MIRROR_RECORD, when that is set.
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false
$text = (New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)).ReadToEnd()
$payload = ConvertFrom-Json -InputObject $text

if ($env:THESEUS_MIRROR_RECORD) {
    [System.IO.File]::AppendAllText($env:THESEUS_MIRROR_RECORD, $text + "`n", $utf8)
}

$threadId = 900
$comments = @()
$number = 0
foreach ($comment in $payload.comments) {
    $number++
    $comments += @{ id = $number; author = 'Sample Owner'; isOwner = $true; at = $comment.at; text = $comment.text }
}

$line = @{
    v = 1
    type = 'pr.thread'
    pullRequest = @{
        id = $payload.pullRequest.id
        url = $payload.pullRequest.url
        title = 'Add the thing'
        sourceBranch = 'refs/heads/sample/sample-card'
        targetBranch = 'refs/heads/main'
    }
    threadId = $threadId
    status = 'open'
    file = $payload.thread.file
    line = $payload.thread.endLine
    commit = $payload.thread.commit
    comments = $comments
} | ConvertTo-Json -Compress -Depth 6

[System.IO.File]::AppendAllText($env:THESEUS_EVENTS_PLAY, $line + "`n", $utf8)

$result = @{ ok = $true; message = "posted $number"; url = "$($payload.pullRequest.url)#thread-$threadId" } | ConvertTo-Json -Compress
[Console]::Out.Write($result)
exit 0
