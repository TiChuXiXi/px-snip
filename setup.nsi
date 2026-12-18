; px-snip x64 当前用户安装器。受管路径固定，升级保留数据，卸载只移除清单内的文件。
Unicode true
RequestExecutionLevel user
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "Sections.nsh"
!define MUI_ICON "src\px.ico"
!define MUI_UNICON "src\px.ico"
!define Key "Software\Microsoft\Windows\CurrentVersion\Uninstall\px-snip"
Name "px-snip"
BrandingText "px-snip   ·   1.2"
!ifdef TESTROOT
  ; 测试构建的全部写入限制在隔离目录，不写系统快捷方式和注册表。
  OutFile ".build\Setup-Test.exe"
  InstallDir "$EXEDIR\deploy-test\app"
  !define UserData "$INSTDIR\..\data"
!else
  OutFile "release\px-snip-Setup-x64.exe"
  InstallDir "$LOCALAPPDATA\Programs\px-snip"
  !define UserData "$LOCALAPPDATA\px-snip"
!endif
VIProductVersion "1.2.0.0"
VIAddVersionKey "ProductName" "px-snip"
VIAddVersionKey "FileVersion" "1.2.0"
VIAddVersionKey "FileDescription" "px-snip · 安装向导"
VIAddVersionKey "LegalCopyright" "px-snip"
!define MUI_WELCOMEPAGE_TITLE "$(Welcome)"
!define MUI_WELCOMEPAGE_TEXT "$(Info)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\px-snip.exe"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"

; 按 Windows 界面语言选择安装与卸载文案，不额外持久化语言偏好。
LangString Welcome ${LANG_ENGLISH} "Welcome to px-snip"
LangString Welcome ${LANG_SIMPCHINESE} "欢迎使用 px-snip"
LangString Info ${LANG_ENGLISH} "Capture, edit and pin screenshots. All processing stays on your PC.$\r$\n$\r$\nSetup installs for this Windows user. Your library and preferences are kept during upgrades.$\r$\n$\r$\nExit px-snip from the system tray before continuing."
LangString Info ${LANG_SIMPCHINESE} "在工作台上查看可用快捷键，随手截图，贴在桌面。$\r$\n$\r$\n本次安装仅供当前 Windows 用户使用。升级时将保留现有图库和设置。$\r$\n$\r$\n如果 px-snip 正在运行，请先通过系统托盘退出。"
LangString LinkDir ${LANG_ENGLISH} "Linked folders are unsupported. $1"
LangString LinkDir ${LANG_SIMPCHINESE} "出于数据安全考虑，请勿使用链接目录。$1"
LangString Win64 ${LANG_ENGLISH} "Requires 64-bit Windows."
LangString Win64 ${LANG_SIMPCHINESE} "需要 64 位 Windows。"
LangString Portable ${LANG_ENGLISH} "Move the portable copy out of the installation folder first."
LangString Portable ${LANG_SIMPCHINESE} "目标位置已有便携版，请先移走便携版。"
LangString MainTitle ${LANG_ENGLISH} "px-snip (current user)"
LangString MainTitle ${LANG_SIMPCHINESE} "px-snip 主程序（当前用户）"
LangString ShortcutTitle ${LANG_ENGLISH} "Desktop shortcut"
LangString ShortcutTitle ${LANG_SIMPCHINESE} "桌面快捷方式"
LangString DescMain ${LANG_ENGLISH} "Install capture, editor, OCR and local history."
LangString DescMain ${LANG_SIMPCHINESE} "安装截图、编辑、取字与本地图库。"
LangString DescShortcut ${LANG_ENGLISH} "Create a desktop shortcut for this user."
LangString DescShortcut ${LANG_SIMPCHINESE} "为当前用户在桌面放置快捷方式。"
LangString Running ${LANG_ENGLISH} "Quit px-snip from the system tray, then try again."
LangString Running ${LANG_SIMPCHINESE} "请先右键单击托盘中的小幽灵并退出 px-snip，然后重试。"
LangString RemoveApp ${LANG_ENGLISH} "App and system integration"
LangString RemoveApp ${LANG_SIMPCHINESE} "程序与系统集成"
LangString RemovePrefs ${LANG_ENGLISH} "Settings and saved colors"
LangString RemovePrefs ${LANG_SIMPCHINESE} "设置和取色收藏"
LangString RemoveGallery ${LANG_ENGLISH} "History, favorites and attached previews"
LangString RemoveGallery ${LANG_SIMPCHINESE} "历史、收藏和随图保存的预览"
LangString DescRemoveApp ${LANG_ENGLISH} "Remove the app, shortcuts and startup entry."
LangString DescRemoveApp ${LANG_SIMPCHINESE} "移除本次安装、快捷方式与启动项。"
LangString DescRemovePrefs ${LANG_ENGLISH} "Delete preferences. Leave unchecked to keep them for reinstallation."
LangString DescRemovePrefs ${LANG_SIMPCHINESE} "删除本机配置。未勾选时重新安装可继续使用。"
LangString DescRemoveGallery ${LANG_ENGLISH} "Permanently delete saved captures and favorites. Exported images and projects are kept."
LangString DescRemoveGallery ${LANG_SIMPCHINESE} "永久删除本机图库与收藏。另存到外部的图片和工程仍然保留。"

LangString RemoveModels ${LANG_ENGLISH} "Offline language packs"
LangString RemoveModels ${LANG_SIMPCHINESE} "离线识别模型"
LangString DescRemoveModels ${LANG_ENGLISH} "Remove imported and downloaded recognition models."
LangString DescRemoveModels ${LANG_SIMPCHINESE} "移除本程序导入或下载的离线语言包。"

Var eraseHistory
Var erasePins
Var eraseStats
Var eraseCache
Var erasePrefs
Var eraseModels
LangString RemovePins ${LANG_ENGLISH} "Pin recovery copies"
LangString RemovePins ${LANG_SIMPCHINESE} "贴图恢复副本"
LangString RemoveStats ${LANG_ENGLISH} "Local statistics and badges"
LangString RemoveStats ${LANG_SIMPCHINESE} "本地统计和成就"
LangString RemoveCache ${LANG_ENGLISH} "Thumbnails and temporary files"
LangString RemoveCache ${LANG_SIMPCHINESE} "缩略图和临时文件"
LangString EraseAll ${LANG_ENGLISH} "Remove all managed data"
LangString EraseAll ${LANG_SIMPCHINESE} "彻底清理所有自管数据"
LangString EraseFailed ${LANG_ENGLISH} "Cleanup incomplete. Check these locations and retry. $\r$\n$INSTDIR$\r$\n${UserData}"
LangString EraseFailed ${LANG_SIMPCHINESE} "未能完成清理。请检查下列目录后重试。$\r$\n$INSTDIR$\r$\n${UserData}"

; 检查给定目录的重解析标记，仅访问指定路径本身，遇到链接则中止。
!macro CheckDir folder
  StrCpy $1 "${folder}"
  System::Call 'kernel32::GetFileAttributesW(w r1)i.r0'
  IntCmp $0 -1 +5
  IntOp $0 $0 & 0x400
  IntCmp $0 0 +3
  MessageBox MB_ICONSTOP "$(LinkDir)" /SD IDOK
  Abort
!macroend
; 无输入，验证安装架构并锁定当前用户路径，无法安装时退出。
Function .onInit
  !ifndef TESTROOT
    StrCpy $INSTDIR "$LOCALAPPDATA\Programs\px-snip"
  !endif
  !ifndef NSIS_UNICODE
    Abort
  !endif
  !insertmacro CheckDir "$INSTDIR"
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "$(Win64)"
    Abort
  ${EndIf}
  IfFileExists "$INSTDIR\portable.flag" 0 +3
    MessageBox MB_ICONSTOP "$(Portable)"
    Abort
FunctionEnd

Section "$(MainTitle)" Main
  SectionIn RO
  SetOutPath "$INSTDIR"
  SetOverwrite on
  File "release\px-snip-1.2\px-snip.exe"
  File "release\px-snip-1.2\pxcore.dll"
  File "release\px-snip-1.2\libwebp-7.dll"
  File "release\px-snip-1.2\libsharpyuv-0.dll"
  File "release\px-snip-1.2\zlib1.dll"
  File "release\px-snip-1.2\jxl.dll"
  File "release\px-snip-1.2\jxl_cms.dll"
  File "release\px-snip-1.2\brotlicommon.dll"
  File "release\px-snip-1.2\brotlienc.dll"
  File "release\px-snip-1.2\brotlidec.dll"
  File "release\px-snip-1.2\tesseract50.dll"
  File "release\px-snip-1.2\leptonica-1.82.0.dll"
  File "release\px-snip-1.2\NOTICE-*.txt"
  File "release\px-snip-1.2\使用指南.txt"
  File "release\px-snip-1.2\Guide.txt"
  FileOpen $0 "$INSTDIR\installed.flag" w
  FileWrite $0 "px-snip 1.2"
  FileClose $0
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  !ifndef TESTROOT
    CreateShortCut "$SMPROGRAMS\px-snip.lnk" "$INSTDIR\px-snip.exe"
    WriteRegStr HKCU "${Key}" "DisplayName" "px-snip"
    WriteRegStr HKCU "${Key}" "DisplayVersion" "1.2.0"
    WriteRegStr HKCU "${Key}" "DisplayIcon" "$INSTDIR\px-snip.exe"
    WriteRegStr HKCU "${Key}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${Key}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegDWORD HKCU "${Key}" "NoModify" 1
    WriteRegDWORD HKCU "${Key}" "NoRepair" 1
  !endif
SectionEnd
Section "$(ShortcutTitle)" Shortcut
  !ifndef TESTROOT
    CreateShortCut "$DESKTOP\px-snip.lnk" "$INSTDIR\px-snip.exe"
  !endif
SectionEnd
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${Main} "$(DescMain)"
  !insertmacro MUI_DESCRIPTION_TEXT ${Shortcut} "$(DescShortcut)"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; 无输入，仅允许从已标记的受管目录卸载；目录被重定向时拒绝操作。
Function un.onInit
  !ifndef TESTROOT
    StrCmp $INSTDIR "$LOCALAPPDATA\Programs\px-snip" +2
    Abort
  !endif
  !insertmacro CheckDir "$INSTDIR"
  !insertmacro CheckDir "${UserData}"
  !insertmacro CheckDir "${UserData}\models"
  IfFileExists "$INSTDIR\installed.flag" +2
    Abort
  ; 正在运行时不删除任何组件，避免留下不完整安装。
  ClearErrors
  FileOpen $0 "$INSTDIR\px-snip.exe" a
  IfErrors 0 +3
    MessageBox MB_ICONSTOP "$(Running)" /SD IDOK
    Abort
  FileClose $0
FunctionEnd

Section "un.$(RemoveApp)" MainRemove
  SectionIn RO
  ; 所有选择先汇总，再由最后一个隐藏分节执行。默认保留用户数据。
  StrCpy $eraseHistory 0
  StrCpy $erasePins 0
  StrCpy $eraseStats 0
  StrCpy $eraseCache 0
  StrCpy $erasePrefs 0
  StrCpy $eraseModels 0
SectionEnd
Section /o "un.$(RemovePrefs)" Preferences
  StrCpy $erasePrefs 1
SectionEnd
Section /o "un.$(RemoveGallery)" Gallery
  StrCpy $eraseHistory 1
SectionEnd
Section /o "un.$(RemovePins)" PinData
  StrCpy $erasePins 1
SectionEnd
Section /o "un.$(RemoveStats)" Statistics
  StrCpy $eraseStats 1
SectionEnd
Section /o "un.$(RemoveCache)" Cache
  StrCpy $eraseCache 1
SectionEnd
Section /o "un.$(RemoveModels)" RemoveLanguages
  StrCpy $eraseModels 1
SectionEnd
Section /o "un.$(EraseAll)" CompleteErase
  StrCpy $eraseHistory 1
  StrCpy $erasePins 1
  StrCpy $eraseStats 1
  StrCpy $eraseCache 1
  StrCpy $erasePrefs 1
  StrCpy $eraseModels 1
SectionEnd

; 先清理用户实际选中的分类，保留所有非受管的相邻文件。
Section "un.-Cleanup"
  InitPluginsDir
  StrCpy $2 "$eraseHistory$erasePins$eraseStats$eraseCache"
  !ifdef TESTROOT
    File /oname=$PLUGINSDIR\maintenance.exe ".build\cleanup-test.exe"
    ExecWait '"$PLUGINSDIR\maintenance.exe" $2 "${UserData}"' $0
  !else
    File /oname=$PLUGINSDIR\maintenance.exe ".build\cleanup-real.exe"
    ExecWait '"$PLUGINSDIR\maintenance.exe" $2' $0
  !endif
  IfErrors failed
  StrCmp $0 "0" +2
    Goto failed
  ClearErrors
  ${If} $erasePrefs == 1
    Delete "${UserData}\settings.json"
  ${EndIf}
  ${If} $eraseModels == 1
    Delete "${UserData}\models\eng.traineddata"
    Delete "${UserData}\models\chi_sim.traineddata"
    Delete "${UserData}\models\chi_tra.traineddata"
  ${EndIf}
  IfErrors failed
  RMDir "${UserData}\models"
  RMDir "${UserData}"
  ClearErrors
  !ifndef TESTROOT
    Delete "$SMPROGRAMS\px-snip.lnk"
    Delete "$DESKTOP\px-snip.lnk"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "px-snip"
    DeleteRegKey HKCU "${Key}"
  !endif
  ClearErrors
  Delete "$INSTDIR\px-snip.exe"
  Delete "$INSTDIR\pxcore.dll"
  Delete "$INSTDIR\libwebp-7.dll"
  Delete "$INSTDIR\libsharpyuv-0.dll"
  Delete "$INSTDIR\zlib1.dll"
  Delete "$INSTDIR\jxl.dll"
  Delete "$INSTDIR\jxl_cms.dll"
  Delete "$INSTDIR\brotlicommon.dll"
  Delete "$INSTDIR\brotlienc.dll"
  Delete "$INSTDIR\brotlidec.dll"
  Delete "$INSTDIR\tesseract50.dll"
  Delete "$INSTDIR\leptonica-1.82.0.dll"
  Delete "$INSTDIR\NOTICE-libjxl.txt"
  Delete "$INSTDIR\NOTICE-Tesseract.txt"
  Delete "$INSTDIR\NOTICE-Leptonica.txt"
  Delete "$INSTDIR\NOTICE-zlib.txt"
  Delete "$INSTDIR\NOTICE-WebP.txt"
  Delete "$INSTDIR\NOTICE-zune-jpegxl.txt"
  Delete "$INSTDIR\NOTICE-zune-core.txt"
  Delete "$INSTDIR\使用指南.txt"
  Delete "$INSTDIR\Guide.txt"
  IfErrors failed
  Delete "$INSTDIR\installed.flag"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Goto done
failed:
  MessageBox MB_ICONSTOP "$(EraseFailed)" /SD IDOK
  SetErrorLevel 9
  Abort
done:
SectionEnd
!insertmacro MUI_UNFUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${RemoveLanguages} "$(DescRemoveModels)"
  !insertmacro MUI_DESCRIPTION_TEXT ${MainRemove} "$(DescRemoveApp)"
  !insertmacro MUI_DESCRIPTION_TEXT ${Preferences} "$(DescRemovePrefs)"
  !insertmacro MUI_DESCRIPTION_TEXT ${Gallery} "$(DescRemoveGallery)"
  !insertmacro MUI_DESCRIPTION_TEXT ${PinData} "$(RemovePins)"
  !insertmacro MUI_DESCRIPTION_TEXT ${Statistics} "$(RemoveStats)"
  !insertmacro MUI_DESCRIPTION_TEXT ${Cache} "$(RemoveCache)"
  !insertmacro MUI_DESCRIPTION_TEXT ${CompleteErase} "$(EraseAll)"
!insertmacro MUI_UNFUNCTION_DESCRIPTION_END
