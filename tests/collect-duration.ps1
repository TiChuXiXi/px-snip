# 从当前工作区采集独立的耐久日志。参数指定存放最终报告的文件；缺失、失败或未完成时中止写入。
param([string]$Output='tests/long-run.txt')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Join-Path $PSScriptRoot '..')
$labels=@(
    'Earlier development build. Archive, project replay, rollback, retention, motion and OCR.',
    'Development build with the additional mesh, JXL, masking and pet checks.',
    'Portable build before standalone preview and component diagnostics.',
    'Final portable package. Standalone preview and component diagnostics included in its matching test build.'
)
$report=@(
    'px-snip 1.2 | 2026-12-18 | isolated Windows 11 x64 test processes',
    'Runs overlap. Durations must not be added together as continuous residence time.',
    'Working sets and handle counts are periodic process observations. The workload pauses between cycles.',
    'Images are synthetic. No user screenshots, text, library contents or absolute user paths are recorded.',
    ''
)
$base=(Resolve-Path -LiteralPath .build).Path
foreach($index in 1..4){
    $suffix=if($index -gt 1){$index.ToString()}else{''}
    $path=Get-Content -LiteralPath ".build/current-soak$suffix.txt" -First 1
    $dir=Get-Item -LiteralPath $path
    if(!$dir.PSIsContainer -or $dir.Parent.FullName -ne $base){throw '意外的测试日志目录'}
    # 旧样本仅供追溯；最后一组必须同时与交付程序、最终测试入口一致。
    $sameChecks=(Get-FileHash -LiteralPath (Join-Path $path 'checks.exe')).Hash -eq (Get-FileHash -LiteralPath '.build/app/checks.exe').Hash
    $releasePath=Join-Path $path 'px-snip.exe'
    $sameRelease=(Test-Path -LiteralPath $releasePath) -and (Get-FileHash -LiteralPath $releasePath).Hash -eq (Get-FileHash -LiteralPath 'release/px-snip-1.2/px-snip.exe').Hash
    if($index -eq 4 -and !($sameChecks -and $sameRelease)){throw '最终长测程序与发行版本不匹配'}
    $data=Get-Content -LiteralPath (Join-Path $path 'summary.log') -Encoding utf8
    $problem=Get-Content -LiteralPath (Join-Path $path 'errors.log') -Encoding utf8
    if($problem -or ($data -match '^FAIL') -or $data[-1] -notmatch '^PASS duration ') { throw "试验 $index 未通过或仍在运行" }
    if(!($data -match '^OCR idle release ') -or ($data -match '^PASS uncommitted ').Count -lt 3){throw "试验 $index 缺少恢复证据"}
    # 只摘录助于复查的固定格式行，不保存路径或操作系统诊断正文。
    $records=$data | Where-Object { $_ -match '^(START |PASS |OCR |[0-9]{2}:[0-9]{2}:[0-9]{2} loops=)' }
    $report+=@("Run $index  "+$labels[$index-1])
    $report+="Matches current binaries by SHA-256   checks=$sameChecks   app=$sameRelease"
    $report+=$records
    $report+=''
    Write-Output "$index $($data[-1])"
}
$report | Set-Content -LiteralPath $Output -Encoding utf8
