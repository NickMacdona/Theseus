# Echoes each stdin line back as JSON. A line {"type":"exit","code":N} makes it exit with N.
$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false
$reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), $utf8)
$writer = New-Object System.IO.StreamWriter([Console]::OpenStandardOutput(), $utf8)
$writer.NewLine = "`n"

function Send([string] $json) {
    $writer.WriteLine($json)
    $writer.Flush()
}

[Console]::Error.WriteLine('echo source started')
Send '{"v":1,"type":"source.status","state":"ok"}'

while ($null -ne ($line = $reader.ReadLine())) {
    if ($line -match '^\{"type":"exit","code":(\d+)\}$') {
        exit [int] $Matches[1]
    }
    $echo = ConvertTo-Json -Compress -InputObject ([ordered] @{ v = 1; type = 'echo'; line = $line })
    Send $echo
}
exit 0
