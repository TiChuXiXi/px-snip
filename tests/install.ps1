# 隔离安装测试不创建系统快捷方式、登录项或注册表项，永远不修改真实用户数据库。
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath (Join-Path $PSScriptRoot '..')
$tag=[Guid]::NewGuid().ToString('N')
$folder=Join-Path "$pwd\.build" "test-$tag"
$script=Join-Path $pwd "install-test-$tag.nsi"
if(Test-Path -LiteralPath $folder){throw '测试路径已存在'}
New-Item -ItemType Directory -Path "$folder\data" -Force | Out-Null
New-Item -ItemType Directory -Path "$folder\data\models" -Force | Out-Null
Set-Content -LiteralPath "$folder\data\models\eng.traineddata" -Value 'test model'
Set-Content -LiteralPath "$folder\data\models\personal.keep" -Value 'preserve'
Set-Content -LiteralPath "$folder\data\isolated.flag" -Value 'isolated'
Set-Content -LiteralPath "$folder\data\settings.json" -Value '{}'
Set-Content -LiteralPath "$folder\data\library.db" -Value 'test archive'
Set-Content -LiteralPath "$folder\data\user-photo.keep" -Value 'preserve'
try{
    # 先检查所有独立选项，再用安装器实测默认保留和完整移除。
    python tests/maintenance.py $folder (Resolve-Path .build/cleanup-test.exe).Path
    if($LASTEXITCODE){throw '卸载分类校验失败'}
    foreach($clean in @($false,$true)){
        # 测试版沿用正式脚本，第二轮模拟用户勾选完整清理。
        $text=[IO.File]::ReadAllText((Resolve-Path 'setup.nsi'))
        $text=$text.Replace('.build\Setup-Test.exe',".build\test-$tag\Setup-Test.exe").Replace('$EXEDIR\deploy-test\app','$EXEDIR\app')
        if($clean){$text=$text.Replace('Section /o "un.', 'Section "un.')}
        [IO.File]::WriteAllText($script,$text)
        & .build/nsis/Bin/makensis.exe /V2 /INPUTCHARSET UTF8 /DTESTROOT $script
        if($LASTEXITCODE -or !(Test-Path -LiteralPath "$folder\Setup-Test.exe")){throw '测试安装器构建失败'}
        # 模拟安装与原地升级，校验每一个随包文件，检查已存在的用户文件不受影响。
        foreach($pass in 1..2){
            $p=Start-Process -FilePath "$folder\Setup-Test.exe" -ArgumentList '/S' -Wait -PassThru -WindowStyle Hidden
            if($p.ExitCode -or !(Test-Path -LiteralPath "$folder\app\installed.flag")){throw '安装失败'}
            foreach($file in Get-ChildItem 'release/px-snip-1.2' -File){
                if($file.Name -eq 'portable.flag'){continue}
                $copy=Join-Path "$folder\app" $file.Name
                if((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash){throw "文件校验失败 $copy"}
            }
            Set-Content -LiteralPath "$folder\app\user-photo.keep" -Value 'preserve'
            if((Get-Content -LiteralPath "$folder\data\library.db") -ne 'test archive'){throw '升级覆盖数据'}
        }
        $p=Start-Process -FilePath "$folder\app\Uninstall.exe" -ArgumentList '/S' -Wait -PassThru -WindowStyle Hidden
        Start-Sleep -Milliseconds 600
        if($p.ExitCode -or (Test-Path "$folder\app\px-snip.exe")){throw '卸载失败'}
        if(!(Test-Path "$folder\data\models\personal.keep")){throw '误删未知模型'}
        foreach($file in 'settings.json','library.db','models\eng.traineddata'){
            if((Test-Path -LiteralPath "$folder\data\$file") -eq $clean){throw '数据清理选项不正确'}
        }
        foreach($sub in 'data','app'){
            if((Get-Content -LiteralPath "$folder\$sub\user-photo.keep") -ne 'preserve'){throw '误删未知文件'}
        }
        Write-Output "PASS install, upgrade, uninstall, selected clean=$clean, preserved external files"
    }
}finally{
    # 只移除本次创建的独立脚本，保留测试结果供复核。
    if(Test-Path -LiteralPath $script){Remove-Item -LiteralPath $script}
}
