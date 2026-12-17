# Prints how many seconds ago codex and claude last wrote to their session files on this computer.
# Only file times are used; nothing is opened or read.
$ErrorActionPreference = 'Stop'
$folders = @{
    codex  = Join-Path $(if ($env:CODEX_HOME) { $env:CODEX_HOME } else { "$env:USERPROFILE\.codex" }) 'sessions'
    claude = Join-Path $(if ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { "$env:USERPROFILE\.claude" }) 'projects'
}
foreach ($service in 'codex', 'claude') {
    try {
        $newest = [DateTime]::MinValue
        foreach ($file in ([IO.DirectoryInfo]$folders[$service]).EnumerateFiles('*.jsonl', 'AllDirectories')) {
            if ($file.LastWriteTimeUtc -gt $newest) { $newest = $file.LastWriteTimeUtc }
        }
        if ($newest -eq [DateTime]::MinValue) { continue }
        "$service`t$([int64][Math]::Max(0, ([DateTime]::UtcNow - $newest).TotalSeconds))"
    }
    catch { } # No such folder: nothing is known about this one.
}
