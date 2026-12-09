# Says which process it is, then ignores stdin closing, so only being killed stops it.
$utf8 = New-Object System.Text.UTF8Encoding $false
$writer = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$writer.NewLine = "`n"
$writer.WriteLine('{"v":1,"type":"source.status","state":"ok","message":"process ' + $PID + '"}')
$writer.Flush()
Start-Sleep -Seconds 300
