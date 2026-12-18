# 在独立的多语种路径解压分发包，运行合成图回归，保留测试目录以供独立解析文档和图片。
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Join-Path $PSScriptRoot '..')
$folder=Join-Path (Resolve-Path .build).Path ('国际化 QA – 한글 日本語 résumé '+[guid]::NewGuid().ToString('N'))
if(Test-Path -LiteralPath $folder){throw '验收目录已存在'}
Expand-Archive -LiteralPath 'release/px-snip-Portable-x64.zip' -DestinationPath $folder
Copy-Item -LiteralPath '.build/app/checks.exe' -Destination $folder
# 验证模型和识别工作进程按程序目录定位资源，包括非 ASCII 路径与空格。
$previous=$env:PX_RELEASE_READER
$env:PX_RELEASE_READER='1'
try {
    $test=Join-Path $folder 'checks.exe'
    $log=Join-Path $folder 'checks.log'
    & $test --test | Tee-Object -FilePath $log | Select-Object -Last 3
    $status=$LASTEXITCODE
    if($status -ne 0 -or (Get-Content -LiteralPath $log -Tail 1) -ne 'OK'){throw "Unicode 路径测试失败 $log"}
    $lines=Get-Content -LiteralPath $log -Encoding utf8
    if($env:PX_MODEL_SAMPLES -and !($lines -match '^PASS traditional OCR model')){throw '模型核对未执行'}
    if(!(Test-Path -LiteralPath (Join-Path $lines[0] 'guide.docx'))){throw '跨语言路径文档缺失'}
    Write-Output "PASS Unicode path, spaces, and packaged subprocess, $(($lines -match '^PASS ').Count) assertions"
    Write-Output $lines[0]
}finally{
    # 恢复调用者环境，测试记录仅在本次随机目录。
    $env:PX_RELEASE_READER=$previous
}
