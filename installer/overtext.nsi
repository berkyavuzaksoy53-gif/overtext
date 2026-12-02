Unicode true
; ===================================================================
;  Overtext kurulum programı (NSIS)
;  Derlemek için:  makensis installer/overtext.nsi
; ===================================================================

!define APPNAME   "Overtext"
!define VERSION   "1.3.0"
!define EXE       "Overtext.exe"
!define UNINST    "Kaldir.exe"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Overtext"
!define SETTINGS  "$LOCALAPPDATA\AnlikAltyazi"

Name "${APPNAME}"
OutFile "..\indir\Overtext-Kurulum-${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\Overtext"
InstallDirRegKey HKCU "Software\Overtext" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "Overtext ${VERSION}"
ShowInstDetails nevershow
ShowUninstDetails nevershow

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

; ---------- Görünüm ----------
!define MUI_ICON "overtext.ico"
!define MUI_UNICON "overtext.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "welcome.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "welcome.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "header.bmp"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_NODESC

; ---------- Sayfalar ----------
!define MUI_WELCOMEPAGE_TITLE "Overtext kurulumuna hoş geldiniz"
!define MUI_WELCOMEPAGE_TEXT "Overtext, oyunlardaki İngilizce yazıları okur, Türkçeye çevirir ve oyunun üstünde altyazı olarak gösterir.$\r$\n$\r$\nKurulum yönetici izni istemez; program yalnızca sizin Windows hesabınıza kurulur.$\r$\n$\r$\nDevam etmek için İleri'ye tıklayın."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "Overtext kuruldu"
!define MUI_FINISHPAGE_TEXT "Overtext'i Başlat menüsünden$\r$\n(ve seçtiyseniz masaüstünden) açabilirsiniz.$\r$\n$\r$\nİyi oyunlar!"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Overtext'i şimdi başlat"
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "Turkish"

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=${LANG_TURKISH} "ProductName" "Overtext"
VIAddVersionKey /LANG=${LANG_TURKISH} "FileDescription" "Overtext kurulumu"
VIAddVersionKey /LANG=${LANG_TURKISH} "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=${LANG_TURKISH} "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=${LANG_TURKISH} "LegalCopyright" "Overtext"

; ---------- Kurulum ----------
Section "Overtext (gerekli)" SecMain
  SectionIn RO
  ; Açıksa kapat ki dosya güncellenebilsin
  nsExec::Exec 'taskkill /IM "${EXE}" /F'
  Pop $0
  Sleep 400

  SetOutPath "$INSTDIR"
  File "..\publish-kurulum\${EXE}"
  WriteUninstaller "$INSTDIR\${UNINST}"

  CreateShortCut "$SMPROGRAMS\Overtext.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "Oyun altyazı çevirmeni"

  ; Ayarlar > Uygulamalar listesi
  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayName" "Overtext"
  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr   HKCU "${UNINSTKEY}" "Publisher" "Overtext"
  WriteRegStr   HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr   HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr   HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\${UNINST}"'
  WriteRegStr   HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\${UNINST}" /S'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" "$0"
  WriteRegStr   HKCU "Software\Overtext" "InstallDir" "$INSTDIR"

  Call CheckPrerequisites
SectionEnd

Section "Masaüstüne kısayol koy" SecDesktop
  ; Otomatik güncellemede (sessiz kurulum) kısayolu yalnızca zaten varsa yenile
  ${If} ${Silent}
  ${AndIfNot} ${FileExists} "$DESKTOP\Overtext.lnk"
    Return
  ${EndIf}
  CreateShortCut "$DESKTOP\Overtext.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "Oyun altyazı çevirmeni"
SectionEnd

; Otomatik güncellemeden sonra Overtext'i yeniden aç
Function .onInstSuccess
  ${If} ${Silent}
    Exec '"$INSTDIR\${EXE}"'
  ${EndIf}
FunctionEnd

; .NET Masaüstü Çalışma Zamanı (8 veya üstü) ve WebView2 var mı?
Function CheckPrerequisites
  StrCpy $R0 ""
  ${ForEach} $R1 8 15 + 1
    FindFirst $0 $1 "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\$R1.*"
    FindClose $0
    ${If} $1 != ""
      StrCpy $R0 "ok"
    ${EndIf}
  ${Next}
  ${If} $R0 == ""
    MessageBox MB_YESNO|MB_ICONINFORMATION "Overtext'in çalışması için Microsoft .NET Masaüstü Çalışma Zamanı (8 veya üstü) gerekiyor ve bu bilgisayarda bulunamadı.$\r$\n$\r$\nİndirme sayfası açılsın mı? Sayfada '.NET Desktop Runtime' altındaki 'Windows x64' bağlantısını indirip kurun." /SD IDNO IDNO +2
      ExecShell "open" "https://dotnet.microsoft.com/download/dotnet/8.0"
  ${EndIf}

  ReadRegStr $0 HKLM "SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
  ${If} $0 == ""
  ${OrIf} $0 == "0.0.0.0"
    ReadRegStr $0 HKCU "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
  ${EndIf}
  ${If} $0 == ""
  ${OrIf} $0 == "0.0.0.0"
    MessageBox MB_YESNO|MB_ICONINFORMATION "Overtext'in arayüzü Microsoft Edge WebView2 ile çalışır ve bu bilgisayarda bulunamadı.$\r$\n$\r$\nİndirme sayfası açılsın mı? Sayfada 'Evergreen Bootstrapper'ı indirip kurun." /SD IDNO IDNO +2
      ExecShell "open" "https://developer.microsoft.com/microsoft-edge/webview2/"
  ${EndIf}
FunctionEnd

; ---------- Kaldırma ----------
Section "Uninstall"
  nsExec::Exec 'taskkill /IM "${EXE}" /F'
  Pop $0
  Sleep 400

  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\${UNINST}"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Overtext.lnk"
  Delete "$DESKTOP\Overtext.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
  DeleteRegKey HKCU "Software\Overtext"

  MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Ayarlarınız, oyun profilleriniz, sözlükleriniz ve kayıtlı çeviriler de silinsin mi?$\r$\n$\r$\n(Hayır derseniz, Overtext'i yeniden kurduğunuzda her şey olduğu gibi gelir.)" /SD IDNO IDNO +2
    RMDir /r "${SETTINGS}"
SectionEnd
