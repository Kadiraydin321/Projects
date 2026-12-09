Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"

!ifndef VERSION
  !define VERSION "0.7.76"
!endif
!ifndef PAYLOAD
  !define PAYLOAD "..\portable"
!endif
!ifndef SETUP_OUT
  !define SETUP_OUT "PC-Manager-Setup-x86-x64.exe"
!endif

!define PRODUCT "Müdür"
!define ARP_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\PC Manager"
!define NET_KEY "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"

Name "${PRODUCT}"
OutFile "${SETUP_OUT}"
InstallDir "$PROGRAMFILES\PC Manager"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
SetOverwrite on
ShowInstDetails show
ShowUninstDetails show
BrandingText "Müdür ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "Müdür"
VIAddVersionKey "FileDescription" "Müdür Windows x86/x64 kurulumu"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${VERSION}.0"
VIAddVersionKey "LegalCopyright" "Müdür"

!define MUI_ICON "..\ui\Assets\PCManager.ico"
!define MUI_UNICON "..\ui\Assets\PCManager.ico"
!define MUI_ABORTWARNING
!define MUI_UNABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Müdür kurulumu"
!define MUI_WELCOMEPAGE_TEXT "Müdür 32 ve 64 bit Windows için Program Files klasörüne kurulacak. Var olan ayarlar ve ağ yedekleri silinmez."
!define MUI_COMPONENTSPAGE_TEXT_TOP "Masaüstü kısayolunu istersen ekleyebilirsin. Başlat menüsü kısayolu her zaman oluşturulur."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "Turkish"

; An exclusive write is not necessary for the check. A mapped image or a non-writable
; file makes the test fail safely before install/uninstall changes anything.
!macro CheckUnlocked PATH MESSAGE
  ${If} ${FileExists} "${PATH}"
    StrCpy $0 "${PATH}"
    System::Call 'kernel32::CreateFileW(w r0, i 0x40000000, i 7, p 0, i 3, i 0x80, p 0) p .r1'
    ${If} $1 == -1
      MessageBox MB_OK|MB_ICONSTOP "${MESSAGE}" /SD IDOK
      SetErrorLevel 2
      Abort
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r1)'
  ${EndIf}
!macroend

!macro CheckExecutables
  !insertmacro CheckUnlocked "$INSTDIR\PCManager.exe" "Müdür kullanılıyor veya yazılamıyor. Keysight sunucusunu durdur, uygulamayı kapat ve tekrar dene."
  !insertmacro CheckUnlocked "$INSTDIR\pc-manager-backend.exe" "Arka uç dosyası kullanılıyor veya yazılamıyor. Keysight sekmesinden sunucuyu durdur, Müdür'ü kapat ve tekrar dene."
!macroend

; Use only the native Program Files location and registry view on both OS types.
!macro NativeInstallLocation
  ${If} ${RunningX64}
    SetRegView 64
    StrCpy $INSTDIR "$PROGRAMFILES64\PC Manager"
  ${Else}
    SetRegView 32
    StrCpy $INSTDIR "$PROGRAMFILES\PC Manager"
  ${EndIf}
!macroend

Function .onInit
  ${IfNot} ${AtLeastWin7}
    MessageBox MB_OK|MB_ICONSTOP "Windows 7 SP1 veya daha yeni bir Windows sürümü gerekir." /SD IDOK
    SetErrorLevel 3
    Abort
  ${EndIf}
  ${If} ${IsWin7}
  ${AndIfNot} ${AtLeastServicePack} 1
    MessageBox MB_OK|MB_ICONSTOP "Windows 7 için Service Pack 1 gerekir." /SD IDOK
    SetErrorLevel 3
    Abort
  ${EndIf}
  SetShellVarContext all
  ; Only install in the protected, fixed native Program Files path.
  !insertmacro NativeInstallLocation
  ClearErrors
  ReadRegDWORD $0 HKLM "${NET_KEY}" "Release"
  ${If} ${Errors}
    StrCpy $0 0
  ${EndIf}
  ${If} $0 < 461808
    ReadRegStr $1 HKLM "SOFTWARE\Microsoft\Windows NT\CurrentVersion" "CurrentBuildNumber"
    ${If} $1 == "10240"
    ${OrIf} $1 == "10586"
      MessageBox MB_OK|MB_ICONSTOP "Bu eski Windows 10 sürümü .NET Framework 4.7.2’yi desteklemiyor. Önce Windows’u güncelle." /SD IDOK
    ${Else}
      MessageBox MB_OK|MB_ICONSTOP ".NET Framework 4.7.2 veya daha yenisi gerekli. Gerekirse Microsoft’un çevrimdışı çalışma zamanı paketini kur ve tekrar aç.$\r$\nhttps://dotnet.microsoft.com/download/dotnet-framework" /SD IDOK
    ${EndIf}
    SetErrorLevel 3
    Abort
  ${EndIf}
FunctionEnd

Section "Müdür ve Başlat menüsü kısayolu" Main
  SectionIn RO
  !insertmacro CheckExecutables
  ClearErrors
  SetOutPath "$INSTDIR"
  File "${PAYLOAD}\PCManager.exe"

  IfErrors install_error
  FileOpen $0 "$INSTDIR\.pcmanager-installed" w
  IfErrors install_error
  FileWrite $0 "installed$\r$\n"
  FileClose $0
  IfErrors install_error

  WriteUninstaller "$INSTDIR\Uninstall.exe"
  IfErrors install_error
  CreateShortCut "$SMPROGRAMS\Müdür.lnk" "$INSTDIR\PCManager.exe" "" "$INSTDIR\PCManager.exe" 0
  IfErrors install_error
  WriteRegStr HKLM "${ARP_KEY}" "DisplayName" "Müdür"
  WriteRegStr HKLM "${ARP_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${ARP_KEY}" "Publisher" "Müdür"
  WriteRegStr HKLM "${ARP_KEY}" "DisplayIcon" "$INSTDIR\PCManager.exe"
  WriteRegStr HKLM "${ARP_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${ARP_KEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegStr HKLM "${ARP_KEY}" "QuietUninstallString" '$\"$INSTDIR\Uninstall.exe$\" /S'
  WriteRegDWORD HKLM "${ARP_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${ARP_KEY}" "NoRepair" 1
  IfErrors install_error
  ; Remove the obsolete Rust executable only after the new version is installed.
  Delete "$INSTDIR\pc-manager-backend.exe"
  Delete "$SMPROGRAMS\PC Manager.lnk"
  IfFileExists "$DESKTOP\Müdür.lnk" clean_old_desktop
  ClearErrors
  Rename "$DESKTOP\PC Manager.lnk" "$DESKTOP\Müdür.lnk"
  Goto install_done
  clean_old_desktop:
  Delete "$DESKTOP\PC Manager.lnk"
  Goto install_done
  install_error:
    MessageBox MB_OK|MB_ICONSTOP "Kurulum tamamlanamadı. Müdür ve arka plan sunucusunun kapalı olduğunu ve Program Files'a yazılabildiğini kontrol et." /SD IDOK
    SetErrorLevel 2
    Abort
  install_done:
SectionEnd

Section /o "Masaüstü kısayolu" Desktop
  CreateShortCut "$DESKTOP\Müdür.lnk" "$INSTDIR\PCManager.exe" "" "$INSTDIR\PCManager.exe" 0
SectionEnd

Function un.onInit
  SetShellVarContext all
  ; Ignore a user-supplied uninstaller path; only clean the protected fixed install.
  !insertmacro NativeInstallLocation
FunctionEnd

Section Uninstall
  !insertmacro CheckExecutables
  Delete "$INSTDIR\PCManager.exe"
  Delete "$INSTDIR\pc-manager-backend.exe"
  IfErrors uninstall_error
  Delete "$INSTDIR\.pcmanager-installed"
  Delete "$SMPROGRAMS\Müdür.lnk"
  Delete "$DESKTOP\Müdür.lnk"
  Delete "$SMPROGRAMS\PC Manager.lnk"
  Delete "$DESKTOP\PC Manager.lnk"
  Delete "$INSTDIR\lisanslar\LICENSE-APACHE"
  Delete "$INSTDIR\lisanslar\LICENSE-MIT"
  Delete "$INSTDIR\lisanslar\LLVM-MinGW-LICENSE.txt"
  RMDir "$INSTDIR\lisanslar"
  DeleteRegKey HKLM "${ARP_KEY}"
  Delete "$INSTDIR\Uninstall.exe"
  ; Intentionally not recursive. Ethernet backups in yedekler\ and any extra
  ; files are preserved; per-user Local AppData is not touched either.
  RMDir "$INSTDIR"
  Goto uninstall_done
  uninstall_error:
    MessageBox MB_OK|MB_ICONSTOP "Müdür tamamen kaldırılamadı. Uygulamayı ve sunucuyu kapatıp tekrar dene." /SD IDOK
    SetErrorLevel 2
    Abort
  uninstall_done:
SectionEnd
