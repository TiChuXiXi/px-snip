# 仅用于在新开发机上还原编译工具，不会由 px-snip 运行，也不会修改系统 PATH。
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
New-Item -ItemType Directory -Path .build -Force | Out-Null
# 下载给定 URL 的工具到项目私有目录，校验指定摘要，失败只报错，不执行文件。
function Get-VerifiedBuildTool([string]$Uri,[string]$File,[string]$Digest){
    if(!(Test-Path -LiteralPath $File)){
        curl.exe --fail --silent --show-error --location --retry 2 $Uri --output $File
        if($LASTEXITCODE){throw "下载失败 $File"}
    }
    if((Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -ne $Digest){throw "文件校验失败 $File"}
}
Get-VerifiedBuildTool 'https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers.toolset/4.12.0/microsoft.net.compilers.toolset.4.12.0.nupkg' '.build/compiler.zip' 'FE24EF31A6FFCB7C49383D2FD362763DEE291AD9B9D98CC0C19EF80203B99EBC'
Get-VerifiedBuildTool 'https://github.com/electron-userland/electron-builder-binaries/releases/download/nsis-3.0.4.1/nsis-3.0.4.1.7z' '.build/nsis.7z' '9877DF902530F96357D13A7A31AE2B9DF67F48B11FFC9A1700A7C961574EC5FA'
if(!(Test-Path '.build/compiler/tasks/net472/csc.exe')){Expand-Archive .build/compiler.zip .build/compiler -Force}
if(!(Test-Path '.build/nsis/Bin/makensis.exe')){
    New-Item -Type Directory -Path .build/nsis -Force | Out-Null
    tar.exe -xf .build/nsis.7z -C .build/nsis
    if($LASTEXITCODE){throw 'NSIS 解包失败'}
}
if(!(Test-Path '.build/rustup/toolchains/stable-x86_64-pc-windows-gnu/bin/rustc.exe')){
    $env:RUSTUP_HOME="$pwd/.build/rustup";$env:CARGO_HOME="$pwd/.build/cargo"
    # rustup 引导程序按发布站点校验文件；实际解析的第三方 Rust 包均由 Cargo.lock 固定。
    $uri='https://static.rust-lang.org/rustup/dist/x86_64-pc-windows-msvc/rustup-init.exe'
    $hash=((curl.exe -fsSL "$uri.sha256") -split '\s+')[0]
    if($hash -notmatch '^[0-9a-fA-F]{64}$'){throw '无法核验 Rust 引导程序'}
    Get-VerifiedBuildTool $uri '.build/rustup-init.exe' $hash
    .build/rustup-init.exe -y --no-modify-path --profile minimal --default-host x86_64-pc-windows-gnu --default-toolchain stable
    if($LASTEXITCODE){throw 'Rust 开发环境准备失败'}
}
