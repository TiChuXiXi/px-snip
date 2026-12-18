# 构建 x64 Windows 客户端，依赖放在 .build，发行目录不会混入测试数据。
param([switch]$Native,[switch]$Package,[switch]$Check)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$sdk=(Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\UnionMetadata\10.*\Windows.winmd' | Sort-Object FullName -Descending | Select-Object -First 1).FullName
$bin='.build/app'
New-Item -Type Directory -Force $bin | Out-Null
if($Native -or !(Test-Path .build/pxcore.dll)){
    # GNU 链接器的非 ASCII 路径兼容处理，仅建立指向本项目编译目录的临时连接。
    $alias=Join-Path $env:TEMP ('px-build-'+[Guid]::NewGuid().ToString('N'))
    New-Item -Type Junction -Path $alias -Target "$pwd\.build" | Out-Null
    try{
        $sys="$alias\rustup\toolchains\stable-x86_64-pc-windows-gnu"
        $env:CARGO_HOME="$alias\cargo"; $env:RUSTUP_HOME="$alias\rustup"; $env:CARGO_TARGET_DIR="$alias\compiled"
        $env:RUSTFLAGS="--sysroot $sys"; $env:RUSTC="$sys\bin\rustc.exe"
        & "$sys\bin\cargo.exe" test --release --locked --manifest-path core/Cargo.toml
        if($LASTEXITCODE){throw 'Rust 测试失败'}
        & "$sys\bin\cargo.exe" build --locked --manifest-path core/Cargo.toml --release
        if($LASTEXITCODE){throw '核心构建失败'}
        Copy-Item .build/compiled/release/pxcore.dll .build/pxcore.dll -Force
    }finally{if((Get-Item $alias).LinkType -eq 'Junction'){[IO.Directory]::Delete($alias)}}
}
Copy-Item .build/pxcore.dll,dependencies/* $bin -Force
$refs=@('WPF/WindowsBase','WPF/PresentationCore','WPF/PresentationFramework','System.Xaml','System.Windows.Forms','System.Drawing','System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime','System.Web.Extensions','System.IO.Compression','System.IO.Compression.FileSystem','System.Xml.Linq','System.ObjectModel','System.Threading.Tasks','System.Collections','System.Runtime.InteropServices','System.Net.Http') | ForEach-Object {"/r:$net/$_.dll"}
$icon=if(Test-Path src/px.ico){'/win32icon:src/px.ico'}
$extra=if($Check){@('/define:CHECKS','tests/*.cs')}
$target=if($Check){'/target:exe'}else{'/target:winexe'}
$output=if($Check){"$bin/checks.exe"}else{"$bin/px-snip.exe"}
& .build/compiler/tasks/net472/csc.exe /nologo /utf8output /codepage:65001 /langversion:latest $target /platform:x64 /optimize+ /win32manifest:src/app.manifest $icon /out:$output @extra @refs "/r:$sdk" src/*.cs
if($LASTEXITCODE){throw 'Windows 程序构建失败'}
Set-Content -Path "$bin/portable.flag" -Value 'px-snip portable' -Encoding ascii
if($Package){
    # 分类清理器只嵌入卸载资源。隔离版本只允许带测试标记的目录。
    foreach($kind in 'real','test'){
        $flags=if($kind -eq 'test'){'/define:TESTROOT'}
        & .build/compiler/tasks/net472/csc.exe /nologo /utf8output /codepage:65001 /langversion:latest /target:winexe /platform:x64 /optimize+ $flags "/out:.build/cleanup-$kind.exe" deployment/Uninstall.cs
        if($LASTEXITCODE){throw '卸载组件编译失败'}
    }
    # 白名单打包，确保开发历史、调试文件都不会被收录。
    $dest='release/px-snip-1.2'
    New-Item -Type Directory -Force $dest | Out-Null
    Copy-Item "$bin/px-snip.exe","$bin/*.dll","$bin/*.txt","$bin/portable.flag",'使用指南.txt','Guide.txt' $dest -Force
    # 路径从源码依赖清单生成，排除用户放入发布目录中的任意附加文件。
    $files=@("$dest/px-snip.exe","$dest/pxcore.dll","$dest/portable.flag","$dest/使用指南.txt","$dest/Guide.txt")
    $files+=Get-ChildItem dependencies -File | ForEach-Object { Join-Path $dest $_.Name }
    Compress-Archive -LiteralPath $files -DestinationPath 'release/px-snip-Portable-x64.zip' -Force
    # 以编译产物为基准逐个核对运行时组件，避免白名单遗漏自编译原生库。
    $archive=[IO.Compression.ZipFile]::OpenRead((Resolve-Path 'release/px-snip-Portable-x64.zip').Path)
    try{
        $required=@('px-snip.exe','portable.flag','使用指南.txt','Guide.txt')+@(Get-ChildItem $bin -File -Filter '*.dll' | Select-Object -ExpandProperty Name)
        foreach($name in $required){
            if(!$archive.GetEntry($name)){throw "便携包缺少运行文件 $name"}
        }
    }finally{$archive.Dispose()}
    & .build/nsis/Bin/makensis.exe /V2 /INPUTCHARSET UTF8 setup.nsi
    if($LASTEXITCODE){throw '安装包生成失败'}
    Get-FileHash 'release/px-snip-Portable-x64.zip','release/px-snip-Setup-x64.exe' -Algorithm SHA256 | ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } | Set-Content 'release/SHA256.txt' -Encoding ascii
}
