param([string]$PublishRoot = "publish")
$ErrorActionPreference = "Stop"
$version = "rust-v0.177.4"
$targets = @(
    @{ Rid="win-x64"; Triple="x86_64-pc-windows-msvc"; Hash="a7e945068d6eee4c2f6ffbaf0e7532fb1f2fbee787f87c967c0303d81a19b03b" },
    @{ Rid="win-arm64"; Triple="aarch64-pc-windows-msvc"; Hash="c47721f18544b3b6c55f1a8da2ef9844ed5f7a47ca55882e4e8fb43818e46d43" }
)
foreach ($target in $targets) {
    $directory = Join-Path $PublishRoot "$($target.Rid)/tools"
    New-Item -ItemType Directory -Force $directory | Out-Null
    $binary = Join-Path $directory "codex.exe"
    Invoke-WebRequest "https://github.com/openai/codex/releases/download/$version/codex-$($target.Triple).exe" -OutFile $binary
    if ((Get-FileHash $binary -Algorithm SHA256).Hash.ToLower() -ne $target.Hash) {
        throw "Codex helper checksum mismatch for $($target.Rid)"
    }
    Invoke-WebRequest "https://raw.githubusercontent.com/openai/codex/$version/LICENSE" -OutFile (Join-Path $directory "LICENSE-Codex.txt")
    Invoke-WebRequest "https://raw.githubusercontent.com/openai/codex/$version/NOTICE" -OutFile (Join-Path $directory "NOTICE-Codex.txt")
}
