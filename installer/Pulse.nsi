Unicode true
ManifestDPIAware true
RequestExecutionLevel user
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "WordFunc.nsh"
Var QuickUpdate
!include "nsDialogs.nsh"
!include "x64.nsh"
!include "WinVer.nsh"

!define UninstallKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\PulseMonitor"
Name "Pulse"
OutFile "..\artifacts\Pulse-Setup.exe"
BrandingText "Pulse  ${VERSION}   ·   Windows x64"
SetCompressor zlib
SetCompress auto
CRCCheck on
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "Pulse"
VIAddVersionKey "FileDescription" "Pulse — Установка"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "Pulse"

!define MUI_ICON "..\ui\pulse.ico"
!define MUI_UNICON "..\ui\pulse.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "sidebar.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "sidebar.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "header.bmp"
!define MUI_WELCOMEPAGE_TITLE "Установка Pulse"
!define MUI_WELCOMEPAGE_TEXT "Следите за температурой и нагрузкой компьютера в реальном времени.$\r$\n$\r$\nВы сможете выбрать папку установки и расположение ярлыков. Pulse будет доступен вашей учётной записи Windows.$\r$\n$\r$\nПеред обновлением закройте запущенные копии Pulse."
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipOnUpdate
!insertmacro MUI_PAGE_WELCOME
!define MUI_LICENSEPAGE_CHECKBOX
!define MUI_LICENSEPAGE_CHECKBOX_TEXT "Я принимаю условия соглашения"
!insertmacro MUI_PAGE_LICENSE "License.ru.txt"
!define MUI_DIRECTORYPAGE_TEXT_TOP "Для обновления или восстановления оставьте прежнюю папку. Для переноса выберите другую папку с правами записи. Ваши настройки и отчёты сохранятся."
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipOnUpdate
!insertmacro MUI_PAGE_DIRECTORY
Page custom ShortcutsPage SaveOptions
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "Pulse установлен"
!define MUI_FINISHPAGE_TEXT "Приложение готово к работе.$\r$\n$\r$\nЕсли некоторые температуры недоступны, проверьте раздел «Система». Для части датчиков нужен отдельный драйвер PawnIO."
!define MUI_FINISHPAGE_RUN "$INSTDIR\Pulse.exe"
!define MUI_FINISHPAGE_RUN_FUNCTION LaunchPulse
!define MUI_FINISHPAGE_RUN_TEXT "Запустить Pulse от имени администратора"
!insertmacro MUI_PAGE_FINISH

!define MUI_UNCONFIRMPAGE_TEXT_TOP "Удалить Pulse с ПК? Закройте все окна Pulse.$\r$\n$\r$\nБудут удалены приложение, его ярлыки, локальные данные и кэш. Для удаления найденных загрузок потребуется отдельное подтверждение. Отчёты, PawnIO и WebView2 Runtime сохранятся."
!define MUI_PAGE_CUSTOMFUNCTION_PRE un.SkipConfirmed
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "Pulse удалён"
!define MUI_FINISHPAGE_TEXT "Приложение и его ярлыки удалены. Личные документы и общие компоненты Windows сохранены."
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "Russian"

Var DesktopOption
Var MenuOption
Var DesktopBox
Var MenuBox
Var UiMode
Var PreviousFolder

Function .onInit
  SetRegView 64
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "Нужна 64-разрядная версия Windows 10 или 11." /SD IDOK
    SetErrorLevel 1
    Abort
  ${EndIf}
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 461808
    MessageBox MB_OK|MB_ICONSTOP "Для мастера нужен Microsoft .NET Framework 4.7.2 или новее. Обновите Windows и повторите установку." /SD IDOK
    SetErrorLevel 1
    Abort
  ${EndIf}
  ; InstallDirRegKey runs before SetRegView. Read the helper's registry view
  ; explicitly and respect a non-empty /D override supplied by the caller.
  ReadRegStr $PreviousFolder HKCU "${UninstallKey}" "InstallLocation"
  ${If} $INSTDIR == ""
    StrCpy $INSTDIR "$LOCALAPPDATA\Programs\Pulse"
    StrCpy $0 $PreviousFolder 2 1
    ${If} $0 == ":\"
      StrCpy $0 $PreviousFolder 3
      ${If} ${FileExists} "$0*.*"
        StrCpy $INSTDIR "$PreviousFolder"
      ${EndIf}
    ${EndIf}
  ${EndIf}
  ClearErrors
  StrCpy $DesktopOption 1
  StrCpy $MenuOption 1
  ReadRegDWORD $0 HKCU "${UninstallKey}" "Desktop"
  ${IfNot} ${Errors}
    StrCpy $DesktopOption $0
  ${EndIf}
  ClearErrors
  ReadRegDWORD $0 HKCU "${UninstallKey}" "StartMenu"
  ${IfNot} ${Errors}
    StrCpy $MenuOption $0
  ${EndIf}
  ${GetParameters} $0
  ${GetOptions} $0 "/DESKTOP=" $1
  ${If} $1 == "0"
  ${OrIf} $1 == "1"
    StrCpy $DesktopOption $1
  ${EndIf}
  ${GetOptions} $0 "/STARTMENU=" $1
  ${If} $1 == "0"
  ${OrIf} $1 == "1"
    StrCpy $MenuOption $1
  ${EndIf}
  ClearErrors
  StrCpy $QuickUpdate 0
  ${If} $PreviousFolder != ""
  ${AndIf} $PreviousFolder == $INSTDIR
  ${AndIf} ${FileExists} "$INSTDIR\Pulse.exe"
    ReadRegStr $1 HKCU "${UninstallKey}" "DisplayVersion"
    ${If} $1 != ""
      ${VersionCompare} "$1" "${VERSION}" $2
      ${If} $2 == 1
        MessageBox MB_OK|MB_ICONINFORMATION "Уже установлен Pulse $1. Этот установщик содержит более раннюю версию ${VERSION}. Изменения не внесены." /SD IDOK
        SetErrorLevel 2
        Abort
      ${EndIf}
      StrCpy $3 "Обновить Pulse с $1 до ${VERSION}?"
      ${If} $2 == 0
        StrCpy $3 "Pulse ${VERSION} уже установлен. Восстановить программу?"
      ${EndIf}
      MessageBox MB_YESNOCANCEL|MB_ICONQUESTION "$3$\r$\n$INSTDIR$\r$\n$\r$\nСначала закройте Pulse, в том числе в трее.$\r$\n$\r$\nДа — продолжить с прежними ярлыками и настройками.$\r$\nНет — выбрать папку и ярлыки заново.$\r$\nОтмена — выйти." /SD IDYES IDYES quick IDNO custom
      SetErrorLevel 1
      Abort
      quick:
      StrCpy $QuickUpdate 1
      custom:
    ${EndIf}
  ${EndIf}
  ClearErrors
FunctionEnd

Function SkipOnUpdate
  ${If} $QuickUpdate == 1
    Abort
  ${EndIf}
FunctionEnd

Function un.SkipConfirmed
  ${GetParameters} $0
  ${If} $0 == "/FROMPULSE"
    Abort
  ${EndIf}
FunctionEnd

Function ShortcutsPage
  ${If} $QuickUpdate == 1
    Abort
  ${EndIf}
  !insertmacro MUI_HEADER_TEXT "Ярлыки Pulse" "Выберите, откуда будет удобно запускать приложение."
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    Abort
  ${EndIf}
  ${NSD_CreateLabel} 0 5u 100% 20u "Можно выбрать оба варианта или не создавать ярлыки."
  Pop $0
  ${NSD_CreateCheckbox} 4u 32u 95% 16u "Создать ярлык на рабочем столе"
  Pop $DesktopBox
  ${NSD_SetState} $DesktopBox $DesktopOption
  ${NSD_CreateCheckbox} 4u 55u 95% 16u "Создать ярлык в меню «Пуск»"
  Pop $MenuBox
  ${NSD_SetState} $MenuBox $MenuOption
  StrCpy $0 "Папка установки"
  ${If} $PreviousFolder == $INSTDIR
    StrCpy $0 "Обновление или восстановление Pulse в папке"
  ${ElseIf} $PreviousFolder != ""
    StrCpy $0 "Новая папка для Pulse"
  ${EndIf}
  ${NSD_CreateLabel} 0 94u 100% 18u "$0"
  Pop $0
  ${NSD_CreateLabel} 0 111u 100% 30u "$INSTDIR"
  Pop $0
  nsDialogs::Show
FunctionEnd

Function SaveOptions
  ${NSD_GetState} $DesktopBox $DesktopOption
  ${NSD_GetState} $MenuBox $MenuOption
  ${If} $PreviousFolder != ""
  ${AndIf} $PreviousFolder != $INSTDIR
    ${If} ${FileExists} "$PreviousFolder\Pulse.exe"
    ${OrIf} ${FileExists} "$PreviousFolder\UninstallPulse.exe"
      MessageBox MB_YESNO|MB_ICONQUESTION "Перенести Pulse в выбранную папку?$\r$\n$\r$\nПрежняя папка: $PreviousFolder$\r$\nНовая папка: $INSTDIR$\r$\n$\r$\nВаши настройки сохранятся. Отчёты и другие личные файлы останутся в прежней папке." IDYES move
      Abort
      move:
    ${EndIf}
  ${EndIf}
FunctionEnd

!macro Support
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File "bin\Release\net472\Pulse.SetupSupport.exe"
  File "bin\Release\net472\Pulse.SetupSupport.exe.config"
  StrCpy $UiMode "interactive"
  ${If} ${Silent}
    StrCpy $UiMode "silent"
  ${EndIf}
!macroend

!macro CheckResult
  ${If} ${Errors}
    MessageBox MB_OK|MB_ICONSTOP "Не удалось запустить помощник установки Pulse." /SD IDOK
    SetErrorLevel 1
    Abort
  ${EndIf}
  ${If} $0 != 0
    SetErrorLevel 1
    Abort
  ${EndIf}
!macroend

Section "Pulse"
  !insertmacro Support
  File "..\artifacts\publish\Pulse.exe"
  WriteUninstaller "$PLUGINSDIR\UninstallPulse.exe"
  DetailPrint "Установка Pulse в $INSTDIR"
  ClearErrors
  ExecWait '"$PLUGINSDIR\Pulse.SetupSupport.exe" install "$INSTDIR\." "$UiMode" "$EXEPATH" "${BUNDLE}" "$DesktopOption" "$MenuOption"' $0
  !insertmacro CheckResult
  ${IfNot} ${Silent}
    DetailPrint "Проверка встроенного драйвера PawnIO…"
    File "..\artifacts\PawnIO_setup.exe"
    ExecWait '"$PLUGINSDIR\Pulse.SetupSupport.exe" pawnio' $0
  ${EndIf}
SectionEnd

Section "Uninstall"
  !insertmacro Support
  DetailPrint "Удаление Pulse"
  ClearErrors
  ExecWait '"$PLUGINSDIR\Pulse.SetupSupport.exe" remove "$INSTDIR" "$UiMode"' $0
  !insertmacro CheckResult
SectionEnd

Function LaunchPulse
  ExecShell "runas" "$INSTDIR\Pulse.exe"
FunctionEnd
