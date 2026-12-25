# Fears to Fathom VR: installs the mod into Episode 4 (Ironbark Lookout), or removes it (-Uninstall).
# Started by Install.cmd / Uninstall.cmd of the release archive. No game file is changed: files are only added.
#   -Game <folder>   the game folder, if it is not found by itself
#   -NoMeta          do not download the libraries for Meta Horizon Link (the mod then needs SteamVR)
param([string]$Game, [switch]$Uninstall, [switch]$NoMeta)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'    # the progress bar makes downloads many times slower
$Name = 'Fears to Fathom - Ironbark Lookout'
$Data = $Name + '_Data'
$Source = Join-Path (Split-Path -Parent $PSScriptRoot) 'game'
$ListFile = 'BepInEx\plugins\FTFVR\installed.txt'
$Russian = (Get-UICulture).TwoLetterISOLanguageName -eq 'ru'

function T([string]$en, [string]$ru) { if ($Russian) { $ru } else { $en } }

# Unity's package is not in the archive, because its licence does not allow passing it on separately.
# It comes from Unity's own package server and is checked against these SHA-256 sums.
$Packages = @(
    @{ Url = 'https://download.packages.unity.com/com.unity.xr.oculus/-/com.unity.xr.oculus-3.4.1.tgz'; Hash = '7885a5434491c11f97c9091d2331c42360db24c4155e54eb1e3b4cc3b6c2c4e5'
       Files = @{ 'package/Runtime/x64/OculusXRPlugin.dll' = "$Data\Plugins\x86_64\OculusXRPlugin.dll"
                  'package/Runtime/UnitySubsystemsManifest.json' = "$Data\UnitySubsystems\OculusXRPlugin\UnitySubsystemsManifest.json" } },
    # the OVRPlugin.dll of 3.4.1 does not know the Quest 3 controllers
    @{ Url = 'https://download.packages.unity.com/com.unity.xr.oculus/-/com.unity.xr.oculus-4.5.6.tgz'; Hash = '1a1feee7705e6d6bc653c1fd70719594b1ad4c09386daff837cf40a468100b99'
       Files = @{ 'package/Runtime/x64/OVRPlugin.dll' = "$Data\Plugins\x86_64\OVRPlugin.dll" } }
)
$MetaHashes = @{
    "$Data\Plugins\x86_64\OculusXRPlugin.dll" = 'e814d2362a8fc3faa06a3b65781a174117a7eadb861e826f6c68568fe8f27345'
    "$Data\Plugins\x86_64\OVRPlugin.dll" = '60f790a7bac9c332725dd1ead63cc03b3a608c3b0cfa7358a6c53266c8e9c853'
    "$Data\UnitySubsystems\OculusXRPlugin\UnitySubsystemsManifest.json" = 'f6c5e1d41c27267655897918693dab4d75b77bdf3267e1e684f3f357aac7ece7'
}

function Test-Game([string]$dir) { $dir -and (Test-Path -LiteralPath (Join-Path $dir "$Name.exe")) }

function Find-Game {
    $steam = @()
    foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam') {
        $k = Get-ItemProperty -Path $key -ErrorAction SilentlyContinue
        if ($k.SteamPath) { $steam += $k.SteamPath }
        if ($k.InstallPath) { $steam += $k.InstallPath }
    }
    foreach ($s in $steam) {
        $libraries = @($s)
        $vdf = Join-Path $s 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            foreach ($m in [regex]::Matches([IO.File]::ReadAllText($vdf), '"path"\s+"([^"]+)"')) { $libraries += $m.Groups[1].Value.Replace('\\', '\') }
        }
        foreach ($l in $libraries) {
            $dir = [IO.Path]::Combine($l, 'steamapps\common', $Name)    # not Join-Path: it fails for a drive that is not there
            if (Test-Game $dir) { return [IO.Path]::GetFullPath($dir) }
        }
    }
}

function Get-FileHashText([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }

function Copy-ToGame([string]$from, [string]$relative) {
    $to = Join-Path $Game $relative
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $to))
    Copy-Item -LiteralPath $from -Destination $to -Force
    Unblock-File -LiteralPath $to
    [void]$script:Installed.Add($relative)
}

function Save-List {
    $path = Join-Path $Game $ListFile
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $path))
    [IO.File]::WriteAllLines($path, [string[]]($script:Installed | Sort-Object))
}

function Install-Meta {
    $missing = $false
    foreach ($f in $MetaHashes.Keys) {
        $path = Join-Path $Game $f
        if ((Test-Path -LiteralPath $path) -and (Get-FileHashText $path) -eq $MetaHashes[$f]) { [void]$script:Installed.Add($f) } else { $missing = $true }
    }
    if (-not $missing) { return }
    Write-Host (T 'Downloading the libraries for Meta Horizon Link from Unity (50 MB)...' 'Скачиваю библиотеки для Meta Horizon Link с сервера Unity (50 МБ)...')
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('ftfvr-' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($tmp)
    try {
        $n = 0
        foreach ($p in $Packages) {
            $n++
            $dir = Join-Path $tmp "$n"
            [void][IO.Directory]::CreateDirectory($dir)
            $tgz = Join-Path $dir 'p.tgz'
            Invoke-WebRequest -Uri $p.Url -OutFile $tgz -UseBasicParsing
            if ((Get-FileHashText $tgz) -ne $p.Hash) { throw (T "Wrong checksum: $($p.Url)" "Не совпала контрольная сумма: $($p.Url)") }
            Push-Location -LiteralPath $dir    # relative names: tar gets no path with letters it can't read
            try { & "$env:SystemRoot\System32\tar.exe" -xzf p.tgz @($p.Files.Keys); if ($LASTEXITCODE -ne 0) { throw "tar: $LASTEXITCODE" } }
            finally { Pop-Location }
            foreach ($f in $p.Files.Keys) { Copy-ToGame (Join-Path $dir $f) $p.Files[$f] }
        }
    }
    finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

function Install-Mod {
    if (-not (Test-Path -LiteralPath $Source)) { throw (T 'The "game" folder is missing: unpack the whole archive.' 'Нет папки "game": распакуйте архив целиком.') }
    if (Test-Path -LiteralPath (Join-Path $Game 'BepInEx\core\BepInEx.Core.dll')) {
        throw (T 'BepInEx 6 is installed in the game. This mod needs BepInEx 5.' 'В игре стоит BepInEx 6, а моду нужен BepInEx 5.')
    }
    # BepInEx that is already there (for other mods) stays, unless it is older
    $core = Join-Path $Game 'BepInEx\core\BepInEx.dll'
    $loader = $true
    if ((Test-Path -LiteralPath $core) -and (Test-Path -LiteralPath (Join-Path $Game 'winhttp.dll'))) {
        $have = [Reflection.AssemblyName]::GetAssemblyName($core).Version
        $loader = $have -lt [Reflection.AssemblyName]::GetAssemblyName((Join-Path $Source 'BepInEx\core\BepInEx.dll')).Version
    }
    Write-Host (T 'Copying files...' 'Копирую файлы...')
    foreach ($f in Get-ChildItem -LiteralPath $Source -Recurse -File -Force) {
        $relative = $f.FullName.Substring($Source.Length + 1)
        $own = $relative.StartsWith('BepInEx\plugins\') -or $relative.StartsWith("$Data\")
        if ($own -or $loader) { Copy-ToGame $f.FullName $relative }
    }
    Save-List
    $meta = $true
    if ($NoMeta) { $meta = $false }
    else {
        try { Install-Meta }
        catch {
            $meta = $false
            Write-Host (T "Could not get the libraries for Meta Horizon Link: $($_.Exception.Message)" "Не удалось получить библиотеки для Meta Horizon Link: $($_.Exception.Message)") -ForegroundColor Yellow
        }
        Save-List
    }
    Write-Host ''
    Write-Host (T 'Done. The mod is installed.' 'Готово. Мод установлен.') -ForegroundColor Green
    if ($meta) {
        Write-Host (T 'Quest: turn on Link in the headset, leave SteamVR closed and start the game from Steam.' 'Quest: включите Link в шлеме, SteamVR не запускайте, запустите игру из Steam.')
        Write-Host (T 'Other headsets: start SteamVR, then the game.' 'Другие шлемы: запустите SteamVR, затем игру.')
    } else {
        Write-Host (T 'Start SteamVR, then the game.' 'Запустите SteamVR, затем игру.')
        if (-not $NoMeta) { Write-Host (T 'To play on a Quest without SteamVR, start Install.cmd again later.' 'Чтобы играть на Quest без SteamVR, запустите Install.cmd ещё раз позже.') }
    }
}

function Remove-Mod {
    $list = @($script:Installed)
    if ($list.Count -eq 0) { throw (T 'The mod was not installed with this installer: nothing to remove.' 'Мод не был установлен этим установщиком: удалять нечего.') }
    $list += $ListFile, 'BepInEx\config\ftf.vr.cfg', 'BepInEx\vrsim.txt'
    $own = { $_.StartsWith('BepInEx\plugins\FTFVR\') -or $_.StartsWith("$Data\") -or $_ -eq 'BepInEx\config\ftf.vr.cfg' -or $_ -eq 'BepInEx\vrsim.txt' }
    # BepInEx goes too, if this installer brought it and no other mod uses it
    $others = @(foreach ($d in 'BepInEx\plugins', 'BepInEx\patchers') {
        $p = Join-Path $Game $d
        if (Test-Path -LiteralPath $p) { Get-ChildItem -LiteralPath $p -Recurse -File -Force | Where-Object { $_.FullName -notlike '*\BepInEx\plugins\FTFVR\*' } }
    })
    if ($others.Count -gt 0) { $list = @($list | Where-Object $own) }
    elseif ($list -contains 'BepInEx\core\BepInEx.dll') {
        $list += 'BepInEx\LogOutput.log', 'BepInEx\config\BepInEx.cfg'
        $cache = Join-Path $Game 'BepInEx\cache'
        if (Test-Path -LiteralPath $cache) { $list += Get-ChildItem -LiteralPath $cache -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($Game.Length + 1) } }
    }
    $dirs = @{}
    foreach ($f in $list) {
        $path = [IO.Path]::GetFullPath((Join-Path $Game $f))
        if (-not $path.StartsWith("$Game\")) { continue }
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
        for ($d = Split-Path -Parent $path; $d.Length -gt $Game.Length; $d = Split-Path -Parent $d) { $dirs[$d] = 1 }
    }
    if ($others.Count -eq 0 -and $list -contains 'BepInEx\core\BepInEx.dll') { $dirs[(Join-Path $Game 'BepInEx\patchers')] = 1 }
    foreach ($d in $dirs.Keys | Sort-Object Length -Descending) {
        if ((Test-Path -LiteralPath $d) -and -not (Get-ChildItem -LiteralPath $d -Force)) { Remove-Item -LiteralPath $d -Force }
    }
    Write-Host (T 'Done. The mod is removed.' 'Готово. Мод удалён.') -ForegroundColor Green
}

try {
    Write-Host 'Fears to Fathom VR - Ironbark Lookout' -ForegroundColor Cyan
    if ($Game) { $Game = $Game.Trim().Trim('"') } else { $Game = Find-Game }
    while (-not (Test-Game $Game)) {
        Write-Host (T "The game folder was not found. In Steam: right click the game - Manage - Browse local files." "Папка с игрой не найдена. В Steam: правый щелчок по игре - Управление - Просмотреть локальные файлы.")
        $Game = (Read-Host (T "Paste the folder path (empty = cancel)" "Вставьте путь к папке (пусто = отмена)")).Trim().Trim('"')
        if (-not $Game) { exit 1 }
    }
    $Game = [IO.Path]::GetFullPath($Game).TrimEnd('\')
    Write-Host ((T 'Game: ' 'Игра: ') + $Game)
    if (Get-Process -Name $Name -ErrorAction SilentlyContinue) { throw (T 'The game is running. Close it and try again.' 'Игра запущена. Закройте её и попробуйте снова.') }

    $script:Installed = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $path = Join-Path $Game $ListFile
    if (Test-Path -LiteralPath $path) { foreach ($l in [IO.File]::ReadAllLines($path)) { if ($l) { [void]$script:Installed.Add($l) } } }
    if ($Uninstall) { Remove-Mod } else { Install-Mod }
}
catch {
    Write-Host ((T 'Error: ' 'Ошибка: ') + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
