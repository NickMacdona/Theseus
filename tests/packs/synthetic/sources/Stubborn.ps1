# Ignores stdin closing and keeps a child process alive, so only a process-tree kill stops it.
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false
$writer = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$writer.NewLine = "`n"

$child = Start-Process -FilePath 'powershell' -ArgumentList '-NoProfile', '-NonInteractive', '-Command', 'Start-Sleep -Seconds 300' -WindowStyle Hidden -PassThru
$writer.WriteLine('{"v":1,"type":"child","pid":' + $child.Id + '}')
$writer.Flush()

Start-Sleep -Seconds 300
