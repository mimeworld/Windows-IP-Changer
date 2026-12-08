@echo off
chcp 65001 >nul
setlocal EnableExtensions EnableDelayedExpansion
title IP Changer
rem ============================================================
rem  IP Changer (batch version) - works where unsigned exe files are blocked
rem  Profiles: IPChanger_profiles.txt next to this file
rem  Format:   name|static or dhcp|ip|mask|gateway|dns1|dns2   (- = empty)
rem ============================================================
set "PROFILES=%~dp0IPChanger_profiles.txt"

if /i "%~1"=="/test" goto selftest

rem ---- Administrator check / self-elevation ----
fltmc >nul 2>&1
if errorlevel 1 (
    echo 관리자 권한으로 다시 실행합니다...
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

rem ============================================================
:main
cls
echo ============================================
echo   IP Changer - 네트워크 어댑터 선택
echo ============================================
call :loadadapters
for /l %%i in (1,1,!AN!) do echo   %%i. !anm%%i!  [!ast%%i!]
echo.
echo   R. 새로고침     Q. 종료
echo.
set "SEL="
set /p "SEL=번호 선택: "
if /i "!SEL!"=="q" exit /b
if not defined SEL goto main
echo(!SEL!| findstr /r "^[0-9][0-9]*$" >nul || goto main
if not defined aidx%SEL% goto main
set "IDX=!aidx%SEL%!"
set "NAME=!anm%SEL%!"

rem ============================================================
:adapter
cls
echo ============================================
echo   어댑터: !NAME!   (인덱스 !IDX!)
echo ============================================
netsh interface ipv4 show config name=!IDX!
echo ============================================
echo   1. 고정 IP 설정
echo   2. 자동으로 IP 받기 (DHCP)
echo   3. 저장된 프로필 적용
echo   4. 어댑터 다시 선택
echo   Q. 종료
echo.
set "ACT="
set /p "ACT=선택: "
if "!ACT!"=="1" goto static
if "!ACT!"=="2" goto dhcp
if "!ACT!"=="3" goto profiles
if "!ACT!"=="4" goto main
if /i "!ACT!"=="q" exit /b
goto adapter

rem ============================================================
:static
echo.
set "IP=" & set "MASK=" & set "GW=" & set "DNS1=" & set "DNS2="
set /p "IP=IP 주소            : "
call :validip "!IP!"
if errorlevel 1 ( echo   [오류] IP 주소 형식이 올바르지 않습니다. & pause & goto adapter )
set /p "MASK=서브넷 마스크       (예: 255.255.255.0 또는 24): "
call :normmask "!MASK!"
if errorlevel 1 ( echo   [오류] 서브넷 마스크가 올바르지 않습니다. & pause & goto adapter )
set "MASK=!RESULT!"
set /p "GW=기본 게이트웨이     (없으면 Enter): "
set /p "DNS1=기본 DNS           (없으면 Enter): "
set /p "DNS2=보조 DNS           (없으면 Enter): "
call :checkstatic
if errorlevel 1 ( pause & goto adapter )
set "MODE=static"
goto confirm

:dhcp
set "MODE=dhcp"
set "IP=" & set "MASK=" & set "GW=" & set "DNS1=" & set "DNS2="
goto confirm

rem ============================================================
:confirm
echo.
echo ----------- 적용할 설정 -----------
echo   어댑터      : !NAME!
if "!MODE!"=="dhcp" (
    echo   방식        : DHCP ^(자동^)
) else (
    echo   방식        : 고정 IP
    echo   IP 주소     : !IP!
    echo   서브넷      : !MASK!
    if defined GW   ( echo   게이트웨이  : !GW! ) else ( echo   게이트웨이  : 없음 )
    if defined DNS1 echo   기본 DNS    : !DNS1!
    if defined DNS2 echo   보조 DNS    : !DNS2!
)
echo -----------------------------------
set "YN="
set /p "YN=적용할까요? (Y/N): "
if /i not "!YN!"=="y" goto adapter

set "ERR=0"
echo.
if "!MODE!"=="dhcp" (
    netsh interface ipv4 set address name=!IDX! source=dhcp
    if errorlevel 1 set "ERR=1"
    netsh interface ipv4 set dnsservers name=!IDX! source=dhcp
    if errorlevel 1 set "ERR=1"
) else (
    if defined GW (
        netsh interface ipv4 set address name=!IDX! source=static address=!IP! mask=!MASK! gateway=!GW! gwmetric=1
    ) else (
        netsh interface ipv4 set address name=!IDX! source=static address=!IP! mask=!MASK! gateway=none
    )
    if errorlevel 1 set "ERR=1"
    if defined DNS1 (
        netsh interface ipv4 set dnsservers name=!IDX! source=static address=!DNS1! register=primary validate=no
        if errorlevel 1 set "ERR=1"
        if defined DNS2 (
            netsh interface ipv4 add dnsservers name=!IDX! address=!DNS2! index=2 validate=no
            if errorlevel 1 set "ERR=1"
        )
    ) else (
        netsh interface ipv4 set dnsservers name=!IDX! source=static address=none
        if errorlevel 1 set "ERR=1"
    )
)
echo.
if "!ERR!"=="1" (
    echo   [주의] 일부 명령이 오류를 반환했습니다. 위 메시지를 확인하세요.
    echo          ^(이미 DHCP인 상태에서 DHCP를 다시 켜는 경우 등은 무시해도 됩니다^)
) else (
    echo   적용 완료.
)
echo.
set "PNAME="
set /p "PNAME=이 설정을 프로필로 저장하려면 이름 입력 (건너뛰려면 Enter): "
if defined PNAME call :saveprofile
timeout /t 2 /nobreak >nul
goto adapter

rem ============================================================
:profiles
if not exist "%PROFILES%" ( echo. & echo   저장된 프로필이 없습니다. & pause & goto adapter )
echo.
set "PN=0"
for /f "usebackq eol=; tokens=1-7 delims=|" %%a in ("%PROFILES%") do (
    set /a PN+=1
    set "pname!PN!=%%a" & set "pmode!PN!=%%b" & set "pip!PN!=%%c" & set "pmask!PN!=%%d"
    set "pgw!PN!=%%e" & set "pd1!PN!=%%f" & set "pd2!PN!=%%g"
    if /i "%%b"=="dhcp" ( echo   !PN!. %%a   [DHCP] ) else ( echo   !PN!. %%a   [%%c / %%d  GW %%e] )
)
if "!PN!"=="0" ( echo   저장된 프로필이 없습니다. & pause & goto adapter )
echo.
set "PSEL="
set /p "PSEL=프로필 번호 (취소: Enter): "
if not defined PSEL goto adapter
echo(!PSEL!| findstr /r "^[0-9][0-9]*$" >nul || goto adapter
if not defined pname%PSEL% goto adapter
set "MODE=!pmode%PSEL%!"
set "IP=!pip%PSEL%!" & set "MASK=!pmask%PSEL%!" & set "GW=!pgw%PSEL%!"
set "DNS1=!pd1%PSEL%!" & set "DNS2=!pd2%PSEL%!"
for %%v in (IP MASK GW DNS1 DNS2) do if "!%%v!"=="-" set "%%v="
if /i "!MODE!"=="dhcp" ( set "MODE=dhcp" & goto confirm )
set "MODE=static"
call :validip "!IP!"
if errorlevel 1 ( echo   [오류] 프로필의 IP 주소가 올바르지 않습니다. & pause & goto adapter )
call :normmask "!MASK!"
if errorlevel 1 ( echo   [오류] 프로필의 서브넷 마스크가 올바르지 않습니다. & pause & goto adapter )
set "MASK=!RESULT!"
call :checkstatic
if errorlevel 1 ( pause & goto adapter )
goto confirm

rem ============================================================
rem  Subroutines
rem ============================================================

rem Fills AN, aidxN, anmN, astN with the IPv4 interfaces (loopback excluded).
:loadadapters
set "AN=0"
for /f "tokens=1,4*" %%a in ('netsh interface ipv4 show interfaces') do (
    echo(%%a| findstr /r "^[0-9][0-9]*$" >nul
    if not errorlevel 1 (
        echo(%%c| find /i "Loopback" >nul
        if errorlevel 1 (
            set /a AN+=1
            set "aidx!AN!=%%a"
            set "anm!AN!=%%c"
            set "ast!AN!=%%b"
        )
    )
)
exit /b 0

rem Checks the gateway / DNS fields after IP and MASK are valid. Uses IP, MASK, GW, DNS1, DNS2.
:checkstatic
rem (each valid address is rewritten as O1.O2.O3.O4 to drop leading zeros)
call :validip "!IP!"
if errorlevel 1 ( echo   [오류] IP 주소 형식이 올바르지 않습니다. & exit /b 1 )
set "IP=!O1!.!O2!.!O3!.!O4!"
if defined GW (
    call :validip "!GW!"
    if errorlevel 1 ( echo   [오류] 게이트웨이 형식이 올바르지 않습니다. & exit /b 1 )
    set "GW=!O1!.!O2!.!O3!.!O4!"
)
if defined DNS1 (
    call :validip "!DNS1!"
    if errorlevel 1 ( echo   [오류] 기본 DNS 형식이 올바르지 않습니다. & exit /b 1 )
    set "DNS1=!O1!.!O2!.!O3!.!O4!"
)
if defined DNS2 (
    call :validip "!DNS2!"
    if errorlevel 1 ( echo   [오류] 보조 DNS 형식이 올바르지 않습니다. & exit /b 1 )
    set "DNS2=!O1!.!O2!.!O3!.!O4!"
)
if not defined DNS1 if defined DNS2 ( set "DNS1=!DNS2!" & set "DNS2=" )
if defined GW (
    call :samesubnet "!IP!" "!MASK!" "!GW!"
    if errorlevel 1 (
        echo   [주의] 게이트웨이가 IP와 같은 서브넷에 있지 않습니다.
        set "YN="
        set /p "YN=그래도 계속할까요? (Y/N): "
        if /i not "!YN!"=="y" exit /b 1
    )
)
exit /b 0

rem :validip "a.b.c.d"  -> errorlevel 0 if valid; sets O1..O4 to the octet values.
:validip
set "_ip=%~1"
if not defined _ip exit /b 1
echo(!_ip!| findstr /r "^[0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*$" >nul || exit /b 1
set "_k=0"
for /f "tokens=1-4 delims=." %%a in ("!_ip!") do for %%o in (%%a %%b %%c %%d) do (
    set /a _k+=1
    set "_o=%%o"
    if not "!_o:~3!"=="" exit /b 1
    set "_s=0"
    for /f "tokens=* delims=0" %%z in ("%%o") do set "_s=%%z"
    if not defined _s set "_s=0"
    set /a _v=_s
    if !_v! gtr 255 exit /b 1
    set "O!_k!=!_v!"
)
exit /b 0

rem :normmask "255.255.255.0" or "24" or "/24"  -> RESULT = dotted mask, errorlevel 1 if invalid.
:normmask
set "RESULT="
set "_m=%~1"
if not defined _m exit /b 1
if "!_m:~0,1!"=="/" set "_m=!_m:~1!"
echo(!_m!| findstr /r "^[0-9][0-9]*$" >nul
if not errorlevel 1 (
    if not "!_m:~2!"=="" exit /b 1
    set "_p=0"
    for /f "tokens=* delims=0" %%z in ("!_m!") do set "_p=%%z"
    if not defined _p set "_p=0"
    set /a _p=_p
    if !_p! lss 1 exit /b 1
    if !_p! gtr 32 exit /b 1
    for %%k in (1 2 3 4) do (
        if !_p! geq 8 (
            set /a _o=255, _p-=8
        ) else (
            set /a "_o=(255<<(8-_p))&255, _p=0"
        )
        if defined RESULT ( set "RESULT=!RESULT!.!_o!" ) else ( set "RESULT=!_o!" )
    )
    exit /b 0
)
call :validip "!_m!"
if errorlevel 1 exit /b 1
set /a "_v=(O1<<24)|(O2<<16)|(O3<<8)|O4"
if !_v!==0 exit /b 1
set /a "_inv=~_v"
set /a "_chk=_inv&(_inv+1)"
if not !_chk!==0 exit /b 1
set "RESULT=!O1!.!O2!.!O3!.!O4!"
exit /b 0

rem :samesubnet ip mask gw -> errorlevel 0 if gw is inside ip/mask.
:samesubnet
call :validip "%~1"
set "_i1=!O1!" & set "_i2=!O2!" & set "_i3=!O3!" & set "_i4=!O4!"
call :validip "%~2"
set "_m1=!O1!" & set "_m2=!O2!" & set "_m3=!O3!" & set "_m4=!O4!"
call :validip "%~3"
for %%k in (1 2 3 4) do (
    set /a "_a=_i%%k & _m%%k, _b=O%%k & _m%%k"
    if not !_a!==!_b! exit /b 1
)
exit /b 0

rem Saves the current settings as profile PNAME (replaces one with the same name).
:saveprofile
set "PNAME=!PNAME:|=!"
set "_l=!PNAME!|!MODE!"
for %%v in (IP MASK GW DNS1 DNS2) do (
    if defined %%v ( set "_l=!_l!|!%%v!" ) else ( set "_l=!_l!|-" )
)
rem (findstr mishandles Korean text, so copy every other profile line by hand)
if exist "%PROFILES%" (
    type nul > "%PROFILES%.tmp"
    for /f "usebackq eol=; tokens=1* delims=|" %%a in ("%PROFILES%") do (
        if not "%%a"=="!PNAME!" >>"%PROFILES%.tmp" echo(%%a^|%%b
    )
    move /y "%PROFILES%.tmp" "%PROFILES%" >nul
)
>>"%PROFILES%" echo(!_l!
if errorlevel 1 ( echo   [오류] 프로필을 저장하지 못했습니다. ) else ( echo   프로필 저장: !PNAME! )
exit /b 0

rem ============================================================
rem  /test : checks parsing without changing anything (no admin needed)
rem ============================================================
:selftest
echo [adapters]
call :loadadapters
for /l %%i in (1,1,!AN!) do echo   %%i. idx=!aidx%%i! name=!anm%%i! state=!ast%%i!
echo [validip]
for %%t in (192.168.0.1 10.0.0.255 0.0.0.0 256.1.1.1 1.2.3 1.2.3.4.5 a.b.c.d 010.1.1.1 1234.1.1.1) do (
    call :validip "%%t"
    if errorlevel 1 ( echo   %%t -^> invalid ) else ( echo   %%t -^> ok !O1!.!O2!.!O3!.!O4! )
)
echo [normmask]
for %%t in (24 /16 32 8 25 0 33 255.255.255.0 255.255.255.128 255.255.0.255 0.0.0.0 abc) do (
    call :normmask "%%t"
    if errorlevel 1 ( echo   %%t -^> invalid ) else ( echo   %%t -^> !RESULT! )
)
echo [samesubnet]
call :samesubnet 192.168.0.10 255.255.255.0 192.168.0.1
if errorlevel 1 ( echo   192.168.0.1 -^> different ) else ( echo   192.168.0.1 -^> same )
call :samesubnet 192.168.0.10 255.255.255.0 192.168.1.1
if errorlevel 1 ( echo   192.168.1.1 -^> different ) else ( echo   192.168.1.1 -^> same )
echo [checkstatic]
set "IP=010.001.0.5" & set "MASK=255.255.255.0" & set "GW=10.1.0.001" & set "DNS1=" & set "DNS2=8.8.8.8"
call :checkstatic
echo   IP=!IP! GW=!GW! DNS1=!DNS1! DNS2=!DNS2!
echo [profiles]
set "PROFILES=%TEMP%\IPChanger_selftest_profiles.txt"
if exist "%PROFILES%" del "%PROFILES%"
set "MODE=static" & set "PNAME=사무실" & call :saveprofile
set "MODE=dhcp" & set "IP=" & set "MASK=" & set "GW=" & set "DNS1=" & set "DNS2=" & set "PNAME=집" & call :saveprofile
set "MODE=dhcp" & set "PNAME=사무실" & call :saveprofile
type "%PROFILES%"
del "%PROFILES%"
exit /b 0
