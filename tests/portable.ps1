# 在独立空目录验证真实发行包，测试程序从解压目录加载 DLL，不接触原便携版数据。
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Join-Path $PSScriptRoot '..')
$dir=Join-Path (Resolve-Path .build).Path ('portable-check-'+[Guid]::NewGuid().ToString('N'))
if(Test-Path -LiteralPath $dir){throw '验收目录已存在'}
Expand-Archive -LiteralPath 'release/px-snip-Portable-x64.zip' -DestinationPath $dir
# 单独维护最低运行时清单，防止构建脚本和测试同时遗漏编译内核。
$required=@('px-snip.exe','pxcore.dll','libwebp-7.dll','libsharpyuv-0.dll','zlib1.dll','jxl.dll','jxl_cms.dll','brotlicommon.dll','brotlienc.dll','brotlidec.dll','tesseract50.dll','leptonica-1.82.0.dll','portable.flag','使用指南.txt','Guide.txt')
$required+=Get-ChildItem dependencies -Filter 'NOTICE-*.txt' -File | Select-Object -ExpandProperty Name
if(Compare-Object $required @(Get-ChildItem -LiteralPath $dir -Force | Select-Object -ExpandProperty Name)){throw '便携包内容不完整或包含额外内容'}
foreach($name in $required){
    $expected=Join-Path 'release/px-snip-1.2' $name
    if((Get-FileHash -LiteralPath $expected).Hash -ne (Get-FileHash -LiteralPath (Join-Path $dir $name)).Hash){throw "文件不匹配 $name"}
}
Write-Output "PASS portable archive, $($required.Count) files"
# 测试入口只存在于验证程序。独立执行可以发现缺少 DLL 或本地加载错误。
Copy-Item -LiteralPath .build/app/checks.exe -Destination $dir
$exe=Join-Path $dir 'checks.exe'
Push-Location -LiteralPath $dir
try{
    # 已运行的稳定版可以继续使用原热键，测试实例使用隔离组合。
    if(Get-Process px-snip -ErrorAction SilentlyContinue){& $exe --smoke --alternate-keys}else{& $exe --smoke}
    if($LASTEXITCODE){throw '便携环境启动检查失败'}
    $env:PX_RELEASE_READER='1'
    & $exe --test | Tee-Object -FilePath 'results.txt' | Select-Object -Last 6
    if($LASTEXITCODE){throw '便携环境回归检查失败'}
    Write-Output $dir
}finally{Remove-Item -LiteralPath Env:PX_RELEASE_READER -ErrorAction SilentlyContinue;Pop-Location}
