# Returns ok=false with the payload's reason, which proves the payload arrived.
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false
$payload = (New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)).ReadToEnd() | ConvertFrom-Json
$result = ConvertTo-Json -Compress -InputObject ([ordered] @{ ok = $false; message = [string] $payload.reason; url = 'https://example.invalid/item/1' })
[Console]::Out.Write($result)
exit 0
