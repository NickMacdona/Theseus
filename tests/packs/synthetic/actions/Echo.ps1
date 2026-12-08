$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false
$payload = (New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)).ReadToEnd()
$null = ConvertFrom-Json -InputObject $payload
[Console]::Out.Write('{"ok":true,"message":"echo","url":null}')
exit 0
