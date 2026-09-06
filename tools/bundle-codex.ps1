param([string]$PublishRoot = "publish")
$ErrorActionPreference = "Stop"
$version = "rust-v0.153.4"
$targets = @(
    @{ Rid="win-x64"; Triple="x86_64-pc-windows-msvc"; Hash="444a3f0008050605cae73cd9b7a2dcac61294062dfaab56dd20430fd6498518b" },
    @{ Rid="win-arm64"; Triple="aarch64-pc-windows-msvc"; Hash="b2e30b58328edf8b7ffec20bef5c4cc87467ec824917e7c67319c6a76b4cac44" }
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
