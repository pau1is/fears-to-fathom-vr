#!/bin/sh
# Kill Ep2 (if running), build + install the mod, start Ep2.
G="D:/SteamLibrary/steamapps/common/Fears to Fathom - Episode 2"
EXE="Fears To Fathom - Norwood Hitchhike.exe"
PID=$(tasklist //FI "IMAGENAME eq $EXE" //FO CSV //NH | grep -o '^"[^"]*","[0-9]*"' | cut -d'"' -f4)
[ -n "$PID" ] && taskkill //PID $PID //F >/dev/null && sleep 3
cmd //c "d:\\GIT\\FTF_VR\\build.cmd" "D:\\SteamLibrary\\steamapps\\common\\Fears to Fathom - Episode 2" install 2>&1 | iconv -f cp866 -t utf-8
cd "$G" && ( "./$EXE" > /dev/null 2>&1 & )
