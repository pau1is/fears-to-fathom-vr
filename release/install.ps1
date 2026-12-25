# Fears to Fathom VR: installs the mod into the episodes found in Steam, or removes it (-Uninstall).
# Started by Install.cmd / Uninstall.cmd of the release archive. The mod only adds files; two things change files of the game,
# both keep the originals and Uninstall.cmd puts them back:
#   * Episode 1: Unity's built-in VR is switched on (globalgamemanagers, boot.config)
#   * the Russian translation of Episodes 1 - 3 (only if you say yes; its archives are in the "translation" folder)
#   -Episode 1,2       which episodes; without it you are asked
#   -Game <folder>     the game folder, if it is not found by itself
#   -NoMeta            do not download the libraries for Meta Horizon Link (the mod then needs SteamVR)
#   -Translation ask | yes | no
param([string[]]$Episode, [string]$Game, [switch]$Uninstall, [switch]$NoMeta, [ValidateSet('ask', 'yes', 'no')][string]$Translation = 'ask')
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'    # the progress bar makes downloads many times slower
$Root = Split-Path -Parent $PSScriptRoot
$ListFile = 'BepInEx\plugins\FTFVR\installed.txt'
$BackupDir = 'FTFVR_backup'                 # the game's own files that the translation replaced
$TmpDir = 'FTFVR_tmp'
# in a UTF-8 console PowerShell says "en" whatever the language of Windows is
$Russian = (Get-UICulture).TwoLetterISOLanguageName -eq 'ru' -or ([Console]::OutputEncoding.CodePage -eq 65001 -and (Get-Culture).TwoLetterISOLanguageName -eq 'ru')

function T([string]$en, [string]$ru) { if ($Russian) { $ru } else { $en } }
function Say([string]$en, [string]$ru, [string]$color = 'Gray') { Write-Host (T $en $ru) -ForegroundColor $color }

$Episodes = @(
    @{ Id = 1; Folder = 'Fears to Fathom - Episode 1'; Exe = 'Fears To Fathom'; Title = 'Episode 1 - Home Alone'
       Rus = '27ac27f9dbd3bbc1a4044c3181b7456794c3f2086896477155e0304e06e06406' }
    @{ Id = 2; Folder = 'Fears to Fathom - Episode 2'; Exe = 'Fears To Fathom - Norwood Hitchhike'; Title = 'Episode 2 - Norwood Hitchhike'
       Rus = '27f504b826af12f28d3dbf83125171c114fe2ef2675214ebac843e2e9106734d' }
    @{ Id = 3; Folder = 'Fears to Fathom - Episode 3'; Exe = 'Fears To Fathom - Carson House'; Title = 'Episode 3 - Carson House'
       Rus = '1e1547022ef868328398f5067a8406005b065a27015d88d006dd709a37e99bd2' }
    @{ Id = 4; Folder = 'Fears to Fathom - Ironbark Lookout'; Exe = 'Fears to Fathom - Ironbark Lookout'; Title = 'Episode 4 - Ironbark Lookout' }
)
foreach ($e in $Episodes) { $e.Data = $e.Exe + '_Data' }

# Unity's packages are not in the archive, because their licence does not allow passing them on separately.
# They come from Unity's own package server and are checked against these SHA-256 sums. Target paths are relative to the game's data folder.
$Unity = 'https://download.packages.unity.com/'
$NewMeta = @(    # Episode 4 (Unity 2021.3.22)
    @{ Url = $Unity + 'com.unity.xr.oculus/-/com.unity.xr.oculus-3.4.1.tgz'; Hash = '7885a5434491c11f97c9091d2331c42360db24c4155e54eb1e3b4cc3b6c2c4e5'; Mb = 25
       Files = @(@{ From = 'package/Runtime/x64/OculusXRPlugin.dll'; To = 'Plugins\x86_64\OculusXRPlugin.dll'; Hash = 'e814d2362a8fc3faa06a3b65781a174117a7eadb861e826f6c68568fe8f27345' }
                 @{ From = 'package/Runtime/UnitySubsystemsManifest.json'; To = 'UnitySubsystems\OculusXRPlugin\UnitySubsystemsManifest.json'; Hash = 'f6c5e1d41c27267655897918693dab4d75b77bdf3267e1e684f3f357aac7ece7' }) }
    # the OVRPlugin.dll of the older versions does not know the Quest 3 controllers
    @{ Url = $Unity + 'com.unity.xr.oculus/-/com.unity.xr.oculus-4.5.6.tgz'; Hash = '1a1feee7705e6d6bc653c1fd70719594b1ad4c09386daff837cf40a468100b99'; Mb = 25
       Files = @(@{ From = 'package/Runtime/x64/OVRPlugin.dll'; To = 'Plugins\x86_64\OVRPlugin.dll'; Hash = '60f790a7bac9c332725dd1ead63cc03b3a608c3b0cfa7358a6c53266c8e9c853' }) }
)
$MidMeta = @(    # Episodes 2 and 3 (Unity 2020.3.20 and 2021.3.3): 3.4.1 finds no display interface in these engines
    @{ Url = $Unity + 'com.unity.xr.oculus/-/com.unity.xr.oculus-1.12.1.tgz'; Hash = 'ebee7224880d1abd49e5c8a3dfbcb826c76f64c9b4302166856bf40132deef64'; Mb = 18
       Files = @(@{ From = 'package/Runtime/x64/OculusXRPlugin.dll'; To = 'Plugins\x86_64\OculusXRPlugin.dll'; Hash = '3566862abf312d0280795e3ef907e5fbd8cea5b3848734b3793ea83dd369bddf' }
                 @{ From = 'package/Runtime/UnitySubsystemsManifest.json'; To = 'UnitySubsystems\OculusXRPlugin\UnitySubsystemsManifest.json'; Hash = 'f6c5e1d41c27267655897918693dab4d75b77bdf3267e1e684f3f357aac7ece7' }) }
    $NewMeta[1]
)
$OldMeta = @(    # for the built-in VR of Unity 2018 (Episode 1)
    @{ Url = $Unity + 'com.unity.xr.oculus.standalone/-/com.unity.xr.oculus.standalone-1.38.4.tgz'; Hash = '5f05f7f8096edc36751e34802992853240d890f7848416eaa23fdd84191866a3'; Mb = 8
       Files = @(@{ From = 'package/Plugins/x86_64/OVRPlugin.dll'; To = 'Plugins\OVRPlugin.dll'; Hash = '86db946b63c18076b17632d63fd3439e97cec7cb94636b9a7065925da8abc264' }) }
)

# ---------------------------------------------------------------- finding the games

function Get-Libraries {
    $steam = @()
    foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam') {
        $k = Get-ItemProperty -Path $key -ErrorAction SilentlyContinue
        if ($k.SteamPath) { $steam += $k.SteamPath }
        if ($k.InstallPath) { $steam += $k.InstallPath }
    }
    foreach ($s in $steam) {
        $s
        $vdf = Join-Path $s 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            foreach ($m in [regex]::Matches([IO.File]::ReadAllText($vdf), '"path"\s+"([^"]+)"')) { $m.Groups[1].Value.Replace('\\', '\') }
        }
    }
}

function Test-Game($e, [string]$dir) { $dir -and (Test-Path -LiteralPath ([IO.Path]::Combine($dir, $e.Exe + '.exe'))) -and (Test-Path -LiteralPath ([IO.Path]::Combine($dir, $e.Data))) }

function Find-Games {
    $libraries = @(Get-Libraries)
    foreach ($e in $Episodes) {
        foreach ($l in $libraries) {
            $dir = [IO.Path]::Combine($l, 'steamapps\common', $e.Folder)    # not Join-Path: it fails for a drive that is not there
            if (Test-Game $e $dir) { $e.Dir = [IO.Path]::GetFullPath($dir); $e; break }
        }
    }
}

function Select-Games {
    if ($Game) {
        $dir = [IO.Path]::GetFullPath($Game.Trim().Trim('"')).TrimEnd('\')
        $e = $Episodes | Where-Object { Test-Game $_ $dir } | Select-Object -First 1
        if (-not $e) { throw (T "No Fears to Fathom episode in $dir" "В папке $dir нет игры Fears to Fathom") }
        $e.Dir = $dir
        return $e
    }
    $found = @(Find-Games)
    if ($found.Count -eq 0) {
        Say 'The game was not found. In Steam: right click the game - Manage - Browse local files.' 'Игра не найдена. В Steam: правый щелчок по игре - Управление - Просмотреть локальные файлы.' 'Yellow'
        $script:Game = Read-Host (T 'Paste the folder path (empty = cancel)' 'Вставьте путь к папке (пусто = отмена)')
        if (-not $script:Game) { exit 1 }
        return Select-Games
    }
    if ($Episode) {
        $ids = @($Episode | ForEach-Object { $_ -split '[,; ]+' } | Where-Object { $_ })
        $found = @($found | Where-Object { $ids -contains "$($_.Id)" })
        if ($found.Count -eq 0) { throw (T 'These episodes are not installed.' 'Эти эпизоды не установлены.') }
        return $found
    }
    if ($Uninstall) { $found = @($found | Where-Object { Test-Path -LiteralPath (Join-Path $_.Dir $ListFile) }) }
    if ($found.Count -eq 0) { throw (T 'The mod was not installed with this installer: nothing to remove.' 'Мод не был установлен этим установщиком: удалять нечего.') }
    Say 'Found:' 'Найдены:'
    foreach ($e in $found) { Write-Host "  $($e.Id) - $($e.Title)    $($e.Dir)" }
    if ($found.Count -eq 1) { return $found }
    while ($true) {
        $a = Read-Host $(if ($Uninstall) { T 'Remove the mod from which ones? Enter = all, or numbers, for example: 1 3' 'Из каких удалить мод? Enter = из всех, или номера, например: 1 3' }
                         else { T 'Install the mod into which ones? Enter = all, or numbers, for example: 1 3' 'В какие установить мод? Enter = во все, или номера, например: 1 3' })
        $ids = @($a -split '[,; ]+' | Where-Object { $_ })
        if ($ids.Count -eq 0) { return $found }
        $some = @($found | Where-Object { $ids -contains "$($_.Id)" })
        if ($some.Count -gt 0) { return $some }
    }
}

# ---------------------------------------------------------------- files

function Get-FileHashText([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }

function Copy-ToGame($e, [string]$from, [string]$relative) {
    $to = Join-Path $e.Dir $relative
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $to))
    Copy-Item -LiteralPath $from -Destination $to -Force
    Unblock-File -LiteralPath $to
    [void]$e.Installed.Add($relative)
}

function Read-List($e) {
    $e.Installed = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $path = Join-Path $e.Dir $ListFile
    if (Test-Path -LiteralPath $path) { foreach ($l in [IO.File]::ReadAllLines($path)) { if ($l) { [void]$e.Installed.Add($l) } } }
}

function Save-List($e) {
    $path = Join-Path $e.Dir $ListFile
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $path))
    [IO.File]::WriteAllLines($path, [string[]]($e.Installed | Sort-Object))
}

function Invoke-Tar([string]$dir, [string[]]$arguments) {
    Push-Location -LiteralPath $dir    # relative names: tar gets no path with letters it can't read
    try { $ErrorActionPreference = 'Continue'; & "$env:SystemRoot\System32\tar.exe" @arguments 2>$null; $LASTEXITCODE }
    finally { Pop-Location }
}

# gives up on a download that stands still and tries again
function Invoke-Curl([string]$dir, [string]$url, [string]$file) {
    $curl = "$env:SystemRoot\System32\curl.exe"
    if (-not (Test-Path -LiteralPath $curl)) { return 1 }
    Push-Location -LiteralPath $dir
    try { $ErrorActionPreference = 'Continue'; & $curl --silent --fail --location --connect-timeout 15 --speed-limit 2000 --speed-time 15 --retry 4 --output $file $url 2>$null; $LASTEXITCODE }
    finally { Pop-Location }
}

$Unpacked = @{}      # package -> folder; two episodes use the same ones
function Get-Package($p) {
    if ($Unpacked[$p.Url]) { return $Unpacked[$p.Url] }
    Write-Host (T "Downloading a library for Meta Horizon Link from Unity ($($p.Mb) MB)..." "Скачиваю библиотеку для Meta Horizon Link с сервера Unity ($($p.Mb) МБ)...")
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $dir = Join-Path $script:Temp ([guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($dir)
    $tgz = Join-Path $dir 'p.tgz'
    if ((Invoke-Curl $dir $p.Url 'p.tgz') -ne 0) { Invoke-WebRequest -Uri $p.Url -OutFile $tgz -UseBasicParsing }
    if ((Get-FileHashText $tgz) -ne $p.Hash) { throw (T "Wrong checksum: $($p.Url)" "Не совпала контрольная сумма: $($p.Url)") }
    $code = Invoke-Tar $dir (@('-xzf', 'p.tgz') + @($p.Files | ForEach-Object { $_.From }))
    if ($code -ne 0) { throw "tar: $code" }
    $Unpacked[$p.Url] = $dir
    return $dir
}

function Install-Meta($e) {
    foreach ($p in $(switch ($e.Id) { 1 { $OldMeta } 4 { $NewMeta } default { $MidMeta } })) {
        $missing = $false
        foreach ($f in $p.Files) {
            $relative = "$($e.Data)\$($f.To)"
            $path = Join-Path $e.Dir $relative
            if ((Test-Path -LiteralPath $path) -and (Get-FileHashText $path) -eq $f.Hash) { [void]$e.Installed.Add($relative) } else { $missing = $true }
        }
        if (-not $missing) { continue }
        $dir = Get-Package $p
        foreach ($f in $p.Files) { Copy-ToGame $e (Join-Path $dir $f.From) "$($e.Data)\$($f.To)" }
    }
}

# ---------------------------------------------------------------- Episode 1: Unity's built-in VR

function Enable-BuiltInVR($e) {
    $data = Join-Path $e.Dir $e.Data
    $file = Join-Path $data 'globalgamemanagers'
    $lines = [IO.File]::ReadAllLines((Join-Path $PSScriptRoot 'ep1-vr.txt'))
    $old = $lines[0].Substring(4); $new = $lines[1].Substring(4)
    $hash = Get-FileHashText $file
    if ($hash -ne $new) {
        $source = $file
        if ($hash -ne $old) {
            # patched by an older version of the mod: start again from the game's own file
            $source = "$file.novr.bak"
            if (-not (Test-Path -LiteralPath $source) -or (Get-FileHashText $source) -ne $old) {
                throw (T 'This version of Episode 1 is unknown: VR can not be switched on. In Steam, check the game files (Properties - Installed Files) and try again.' 'Незнакомая версия Эпизода 1: включить VR не получится. Проверьте файлы игры в Steam (Свойства - Установленные файлы) и попробуйте снова.')
            }
        }
        $b = [Collections.Generic.List[byte]][IO.File]::ReadAllBytes($source)
        $insert = $null
        foreach ($l in $lines) {
            $w = $l.Split(' ')
            if ($w[0] -ne 'set' -and $w[0] -ne 'insert') { continue }
            $bytes = [byte[]]@(for ($i = 0; $i -lt $w[2].Length; $i += 2) { [Convert]::ToByte($w[2].Substring($i, 2), 16) })
            if ($w[0] -eq 'insert') { $insert = @{ At = [int]$w[1]; Bytes = $bytes }; continue }
            for ($i = 0; $i -lt $bytes.Length; $i++) { $b[[int]$w[1] + $i] = $bytes[$i] }
        }
        $b.InsertRange($insert.At, $insert.Bytes)
        $tmp = "$file.tmp"
        [IO.File]::WriteAllBytes($tmp, $b.ToArray())
        if ((Get-FileHashText $tmp) -ne $new) { Remove-Item -LiteralPath $tmp -Force; throw 'globalgamemanagers: wrong result' }
        if ($source -eq $file) { Copy-Item -LiteralPath $file -Destination "$file.novr.bak" -Force }
        Move-Item -LiteralPath $tmp -Destination $file -Force
    }
    $boot = Join-Path $data 'boot.config'
    $text = @([IO.File]::ReadAllLines($boot))
    if ($text -notcontains 'vr-enabled=1') {
        Copy-Item -LiteralPath $boot -Destination "$boot.novr.bak" -Force
        [IO.File]::WriteAllText($boot, ((@($text | Where-Object { $_ -and $_ -notlike 'vr-enabled=*' }) + 'vr-enabled=1') -join "`n") + "`n")
    }
}

function Disable-BuiltInVR($e) {
    # after an update by Steam the files are the game's own again: then only the old copies go
    foreach ($n in @('globalgamemanagers', 'OpenVR'), @('boot.config', 'vr-enabled=1')) {
        $file = [IO.Path]::Combine($e.Dir, $e.Data, $n[0])
        if (-not (Test-Path -LiteralPath "$file.novr.bak")) { continue }
        if ((Test-Path -LiteralPath $file) -and -not [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($file)).Contains($n[1])) { Remove-Item -LiteralPath "$file.novr.bak" -Force }
        else { Move-Item -LiteralPath "$file.novr.bak" -Destination $file -Force }
    }
}

# ---------------------------------------------------------------- Russian translation of Episodes 1 - 3

# The archives that players know: "Fears_to_Fathom_EP1_Steam_v.1.7.rar", "FTF_EP2_v1.6_RUS_by_Flenper.rar", "FTF_EP3_v1.6_RUS_by_Flenper.rar"
function Find-Translation($e) {
    $places = @((Join-Path $Root 'translation'), $Root, (Split-Path -Parent $Root), [IO.Path]::Combine($env:USERPROFILE, 'Downloads'), [Environment]::GetFolderPath('Desktop'))
    $shell = Get-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders' -ErrorAction SilentlyContinue
    $downloads = $shell.'{374DE290-123F-4565-9164-39C4925E467B}'     # moved to another drive
    if ($downloads) { $places += [Environment]::ExpandEnvironmentVariables($downloads) }
    $files = @(foreach ($p in $places | Select-Object -Unique) {
        if ($p -and (Test-Path -LiteralPath $p)) {
            Get-ChildItem -LiteralPath $p -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -match '^\.(rar|zip|7z)$' -and $_.Name -match "(ftf|fears).*(ep|episode)[ _.-]?$($e.Id)(?!\d)" }
        }
    })
    foreach ($f in $files) { if ((Get-FileHashText $f.FullName) -eq $e.Rus) { return $f.FullName } }
    if ($files.Count -gt 0) { return $files[0].FullName }
}

function Expand-Translation([string]$archive, [string]$to) {
    [void][IO.Directory]::CreateDirectory($to)
    $link = Join-Path $to 'archive.bin'
    try { [void](New-Item -ItemType HardLink -Path $link -Value $archive) }     # a plain name for tar, without copying
    catch { Copy-Item -LiteralPath $archive -Destination $link }
    try {
        if ((Invoke-Tar $to @('-xf', 'archive.bin')) -eq 0) { return }      # Windows 11 reads rar, zip and 7z
        foreach ($p in "$env:ProgramFiles\7-Zip\7z.exe", "${env:ProgramFiles(x86)}\7-Zip\7z.exe") {
            if (Test-Path -LiteralPath $p) { & $p x -y "-o$to" $archive | Out-Null; if ($LASTEXITCODE -eq 0) { return } }
        }
        foreach ($p in "$env:ProgramFiles\WinRAR\UnRAR.exe", "${env:ProgramFiles(x86)}\WinRAR\UnRAR.exe") {
            if (Test-Path -LiteralPath $p) { & $p x -y $archive "$to\" | Out-Null; if ($LASTEXITCODE -eq 0) { return } }
        }
    }
    finally { Remove-Item -LiteralPath $link -Force -ErrorAction SilentlyContinue }
    throw (T 'Windows can not unpack this archive. Unpack it yourself and give the path of the folder.' 'Windows не может распаковать этот архив. Распакуйте его сами и укажите путь к папке.')
}

function Install-Translation($e) {
    $marker = [IO.Path]::Combine($e.Dir, $BackupDir, 'translation.txt')
    if (Test-Path -LiteralPath $marker) {
        $lines = [IO.File]::ReadAllLines($marker)
        if (@($lines | Where-Object { -not (Test-Translated $e $_) }).Count -eq 0) { Say 'The Russian translation is already installed.' 'Русский перевод уже установлен.'; return }
        Restore-Originals $e $lines      # Steam has updated or repaired some files: start again
    }
    if ($Translation -eq 'no') { return }
    $archive = Find-Translation $e
    if ($Translation -eq 'ask') {
        if (-not $Russian -and -not $archive) { return }
        Write-Host ''
        if ($archive -and -not $archive.StartsWith("$Root\")) { Say "Translation found: $archive" "Найден перевод: $archive" }
        $a = Read-Host (T "Install the Russian translation of $($e.Title)? It replaces the English texts. y = yes, Enter = no" "Установить русский перевод для $($e.Title)? Он заменит английский текст. д = да, Enter = нет")
        if ($a -notmatch '^\s*[yYдДlL]') { return }        # "l": the same key as "д" with the English layout
    }
    $try = $archive
    while ($true) {
        if (-not $try) {
            if ($Translation -eq 'yes') { Say 'The archive with the translation was not found.' 'Архив с переводом не найден.' 'Yellow'; return }
            Say 'There is no usable translation in the "translation" folder. If you have downloaded one:' 'В папке "translation" нет подходящего перевода. Если вы скачали его отдельно:'
            $try = (Read-Host (T 'Paste the path of the archive or of the unpacked folder (Enter = without translation)' 'Вставьте путь к архиву или к распакованной папке (Enter = без перевода)')).Trim().Trim('"')
            if (-not $try) { return }
        }
        try { Copy-Translation $e $try; return }
        catch {
            Say "The translation was not installed: $($_.Exception.Message)" "Перевод не установлен: $($_.Exception.Message)" 'Yellow'
            if ($Translation -eq 'yes') { return }
            $try = $null
        }
    }
}

function Copy-Translation($e, [string]$from) {
    if (-not (Test-Path -LiteralPath $from)) { throw (T "no such file: $from" "нет такого файла: $from") }
    $tmp = Join-Path $e.Dir $TmpDir          # on the game's drive: the files are moved, not copied twice
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force }
    $backup = Join-Path $e.Dir $BackupDir
    try {
        if (Test-Path -LiteralPath $from -PathType Leaf) {
            $known = (Get-FileHashText $from) -eq $e.Rus
            if (-not $known) { Say 'This version of the translation has not been tried with the mod.' 'Эта версия перевода с модом не проверялась.' 'Yellow' }
            $need = 4 * (Get-Item -LiteralPath $from).Length + 200MB
            $free = (New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($e.Dir))).AvailableFreeSpace
            if ($free -lt $need) { throw (T "not enough space on the game's drive: $([int]($need / 1MB)) MB are needed, $([int]($free / 1MB)) MB are free" "мало места на диске с игрой: нужно $([int]($need / 1MB)) МБ, свободно $([int]($free / 1MB)) МБ") }
            Say 'Unpacking the translation...' 'Распаковываю перевод...'
            Expand-Translation $from $tmp
            $source = $tmp
        }
        else { $source = $from }
        # the folder that holds "..._Data", or the data folder itself
        $dataDir = $null
        if ((Split-Path -Leaf $source) -eq $e.Data) { $dataDir = Get-Item -LiteralPath $source }
        else { $dataDir = Get-ChildItem -LiteralPath $source -Recurse -Directory | Where-Object { $_.Name -eq $e.Data } | Select-Object -First 1 }
        if (-not $dataDir) { throw (T "there is no folder `"$($e.Data)`" in it: is it for another episode?" "в нём нет папки `"$($e.Data)`": возможно, он для другого эпизода") }
        $prefix = $dataDir.FullName.Length + 1
        $files = @(Get-ChildItem -LiteralPath $dataDir.FullName -Recurse -File -Force | ForEach-Object { @{ From = $_.FullName; Relative = "$($e.Data)\" + $_.FullName.Substring($prefix) } })
        foreach ($f in $files) {
            if ($f.Relative -match '\\(globalgamemanagers|boot\.config)$') { throw (T "it changes $($f.Relative), the mod can not work with it" "он меняет $($f.Relative), мод с ним работать не сможет") }
            if (-not (Test-Path -LiteralPath (Join-Path $e.Dir $f.Relative) -PathType Leaf)) { throw (T "the game has no file $($f.Relative): it is for another version" "в игре нет файла $($f.Relative): он для другой версии") }
        }
        if ($files.Count -eq 0) { throw (T 'it is empty' 'он пустой') }
        # the same files need no copy
        foreach ($f in $files) { $f.Hash = Get-FileHashText $f.From }
        $files = @($files | Where-Object { (Get-FileHashText (Join-Path $e.Dir $_.Relative)) -ne $_.Hash })
        if ($files.Count -eq 0) { Say 'The game already has this translation.' 'Этот перевод в игре уже есть.'; return }
        # the list comes first: if this is interrupted, the next start puts everything back and begins again
        $lines = [string[]]@($files | ForEach-Object { "$($_.Hash) $($_.Relative)" })
        [void][IO.Directory]::CreateDirectory($backup)
        [IO.File]::WriteAllLines((Join-Path $backup 'translation.txt'), $lines)
        try {
            foreach ($f in $files) {
                $file = Join-Path $e.Dir $f.Relative
                $keep = Join-Path $backup $f.Relative
                [void][IO.Directory]::CreateDirectory((Split-Path -Parent $keep))
                Move-Item -LiteralPath $file -Destination $keep -Force
                if ($source -eq $tmp) { Move-Item -LiteralPath $f.From -Destination $file } else { Copy-Item -LiteralPath $f.From -Destination $file }
            }
        }
        catch { Restore-Originals $e $lines; throw }
        Say 'The Russian translation is installed.' 'Русский перевод установлен.' 'Green'
    }
    finally { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue } }
}

# A line of translation.txt is "<SHA-256 of the translated file> <path>"
function Test-Translated($e, [string]$line) {
    $file = Join-Path $e.Dir $line.Substring(65)
    (Test-Path -LiteralPath $file) -and (Get-FileHashText $file) -eq $line.Substring(0, 64)
}

# Puts the game's own files back. A file that is no longer the translated one is Steam's newer one: it stays.
function Restore-Originals($e, [string[]]$lines) {
    $backup = Join-Path $e.Dir $BackupDir
    foreach ($l in $lines) {
        $file = Join-Path $e.Dir $l.Substring(65)
        $keep = Join-Path $backup $l.Substring(65)
        if (-not (Test-Path -LiteralPath $keep)) { continue }
        if ((Test-Path -LiteralPath $file) -and -not (Test-Translated $e $l)) { Remove-Item -LiteralPath $keep -Force }
        else { Move-Item -LiteralPath $keep -Destination $file -Force }
    }
    Remove-Item -LiteralPath (Join-Path $backup 'translation.txt') -Force -ErrorAction SilentlyContinue
    if ((Test-Path -LiteralPath $backup) -and -not (Get-ChildItem -LiteralPath $backup -Recurse -File -Force)) { Remove-Item -LiteralPath $backup -Recurse -Force }
}

function Remove-Translation($e) {
    $marker = [IO.Path]::Combine($e.Dir, $BackupDir, 'translation.txt')
    if (-not (Test-Path -LiteralPath $marker)) { return }
    if ($Translation -eq 'no') { $a = 'n' } elseif ($Translation -eq 'yes') { $a = 'y' }
    else { $a = Read-Host (T "Remove the Russian translation of $($e.Title) too? y = yes, Enter = keep it" "Убрать и русский перевод для $($e.Title)? д = да, Enter = оставить") }
    if ($a -notmatch '^\s*[yYдДlL]') { return }
    Restore-Originals $e ([IO.File]::ReadAllLines($marker))
    Say 'The English texts are back.' 'Английские тексты возвращены.'
}

# ---------------------------------------------------------------- the mod

function Install-Mod($e) {
    $source = [IO.Path]::Combine($Root, 'game', $e.Title)
    if (-not (Test-Path -LiteralPath $source)) { throw (T 'The "game" folder is missing: unpack the whole archive.' 'Нет папки "game": распакуйте архив целиком.') }
    if (Test-Path -LiteralPath (Join-Path $e.Dir 'BepInEx\core\BepInEx.Core.dll')) {
        throw (T 'BepInEx 6 is installed in the game. This mod needs BepInEx 5.' 'В игре стоит BepInEx 6, а моду нужен BepInEx 5.')
    }
    # BepInEx that is already there (for other mods) stays, unless it is older
    $core = Join-Path $e.Dir 'BepInEx\core\BepInEx.dll'
    $loader = $true
    if ((Test-Path -LiteralPath $core) -and (Test-Path -LiteralPath (Join-Path $e.Dir 'winhttp.dll'))) {
        $have = [Reflection.AssemblyName]::GetAssemblyName($core).Version
        $loader = $have -lt [Reflection.AssemblyName]::GetAssemblyName((Join-Path $source 'BepInEx\core\BepInEx.dll')).Version
    }
    Say 'Copying files...' 'Копирую файлы...'
    foreach ($f in Get-ChildItem -LiteralPath $source -Recurse -File -Force) {
        $relative = $f.FullName.Substring($source.Length + 1)
        $own = $relative.StartsWith('BepInEx\plugins\') -or $relative.StartsWith("$($e.Data)\")
        if ($own -or $loader) { Copy-ToGame $e $f.FullName $relative }
    }
    Save-List $e
    if ($e.Id -eq 1) { Enable-BuiltInVR $e }
    if (-not $NoMeta) {
        try { Install-Meta $e }
        catch {
            $script:MetaFailed = $true
            Say "Could not get the libraries for Meta Horizon Link: $($_.Exception.Message)" "Не удалось получить библиотеки для Meta Horizon Link: $($_.Exception.Message)" 'Yellow'
        }
        Save-List $e
    }
    if ($e.Rus) { Install-Translation $e }
    Say 'The mod is installed.' 'Мод установлен.' 'Green'
}

function Remove-Mod($e) {
    $list = @($e.Installed)
    if ($list.Count -eq 0) { throw (T 'The mod was not installed with this installer: nothing to remove.' 'Мод не был установлен этим установщиком: удалять нечего.') }
    $data = $e.Data
    $list += $ListFile, 'BepInEx\config\ftf.vr.cfg', 'BepInEx\vrsim.txt'
    $own = { $_.StartsWith('BepInEx\plugins\FTFVR\') -or $_.StartsWith("$data\") -or $_ -eq 'BepInEx\config\ftf.vr.cfg' -or $_ -eq 'BepInEx\vrsim.txt' }
    # BepInEx goes too, if this installer brought it and no other mod uses it
    $others = @(foreach ($d in 'BepInEx\plugins', 'BepInEx\patchers') {
        $p = Join-Path $e.Dir $d
        if (Test-Path -LiteralPath $p) { Get-ChildItem -LiteralPath $p -Recurse -File -Force | Where-Object { $_.FullName -notlike '*\BepInEx\plugins\FTFVR\*' } }
    })
    if ($others.Count -gt 0) { $list = @($list | Where-Object $own) }
    elseif ($list -contains 'BepInEx\core\BepInEx.dll') {
        $list += 'BepInEx\LogOutput.log', 'BepInEx\config\BepInEx.cfg'
        $cache = Join-Path $e.Dir 'BepInEx\cache'
        if (Test-Path -LiteralPath $cache) { $list += Get-ChildItem -LiteralPath $cache -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($e.Dir.Length + 1) } }
    }
    if ($e.Id -eq 1) { Disable-BuiltInVR $e }
    $dirs = @{}
    foreach ($f in $list) {
        $path = [IO.Path]::GetFullPath((Join-Path $e.Dir $f))
        if (-not $path.StartsWith("$($e.Dir)\")) { continue }
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
        for ($d = Split-Path -Parent $path; $d.Length -gt $e.Dir.Length; $d = Split-Path -Parent $d) { $dirs[$d] = 1 }
    }
    if ($others.Count -eq 0 -and $list -contains 'BepInEx\core\BepInEx.dll') { $dirs[(Join-Path $e.Dir 'BepInEx\patchers')] = 1 }
    foreach ($d in $dirs.Keys | Sort-Object Length -Descending) {
        if ((Test-Path -LiteralPath $d) -and -not (Get-ChildItem -LiteralPath $d -Force)) { Remove-Item -LiteralPath $d -Force }
    }
    if ($e.Rus) { Remove-Translation $e }
    Say 'The mod is removed.' 'Мод удалён.' 'Green'
}

$Temp = Join-Path ([IO.Path]::GetTempPath()) ('ftfvr-' + [guid]::NewGuid().ToString('N'))
$failed = $false
$MetaFailed = $false
try {
    Write-Host 'Fears to Fathom VR' -ForegroundColor Cyan
    $games = @(Select-Games)
    foreach ($e in $games) {
        Write-Host ''
        Write-Host "$($e.Title)    $($e.Dir)" -ForegroundColor Cyan
        try {
            if (Get-Process -Name $e.Exe -ErrorAction SilentlyContinue) { throw (T 'The game is running. Close it and try again.' 'Игра запущена. Закройте её и попробуйте снова.') }
            Read-List $e
            if ($Uninstall) { Remove-Mod $e } else { Install-Mod $e }
        }
        catch { $failed = $true; Write-Host ((T 'Error: ' 'Ошибка: ') + $_.Exception.Message) -ForegroundColor Red }
    }
    if (-not $Uninstall -and -not $failed) {
        Write-Host ''
        if ($NoMeta) { Say 'Start SteamVR, then the game.' 'Запустите SteamVR, затем игру.' }
        else {
            Say 'Quest: turn on Link in the headset, leave SteamVR closed and start the game from Steam.' 'Quest: включите Link в шлеме, SteamVR не запускайте, запустите игру из Steam.'
            Say 'Other headsets: start SteamVR, then the game.' 'Другие шлемы: запустите SteamVR, затем игру.'
            if ($MetaFailed) { Say 'To play on a Quest without SteamVR, start Install.cmd again later: some libraries are missing.' 'Не все библиотеки скачались. Чтобы играть на Quest без SteamVR, запустите Install.cmd ещё раз позже.' 'Yellow' }
        }
    }
}
catch { $failed = $true; Write-Host ((T 'Error: ' 'Ошибка: ') + $_.Exception.Message) -ForegroundColor Red }
finally { if (Test-Path -LiteralPath $Temp) { Remove-Item -LiteralPath $Temp -Recurse -Force -ErrorAction SilentlyContinue } }
if ($failed) { exit 1 }
