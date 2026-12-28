#requires -Version 7.2
# Ключ -SkipBuild использует уже проверенный выпуск, -WindowsOnly пропускает исходники.
[CmdletBinding()]
param([switch]$SkipBuild, [switch]$WindowsOnly)

# Сборка и обе поставки остаются на этой машине. В комплект Windows берём только
# перечисленные ниже файлы, даже если рядом с приложением есть пользовательская папка Data.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$build = Join-Path $root 'Build'
$app = Join-Path $build 'ArduionoGamepad'
$utf8 = [Text.UTF8Encoding]::new($false)

# Ключ словаря задаёт путь в архиве, значение содержит точные байты соответствующего файла.
function New-ArduionoArchive {
    param([string]$Path, [Collections.IDictionary]$Files)
    $archive = [IO.Compression.ZipFile]::Open($Path, 'Create')
    try {
        foreach ($item in $Files.GetEnumerator()) {
            $entry = $archive.CreateEntry($item.Key, 'Optimal')
            $stream = $entry.Open()
            try { $stream.Write($item.Value, 0, $item.Value.Length) }
            finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }

    # Перед заменой готового ZIP считываем каждую запись и сверяем её с исходными байтами.
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        if ($archive.Entries.Count -ne $Files.Count) { throw "Не все файлы вошли в $Path" }
        foreach ($item in $Files.GetEnumerator()) {
            $entry = $archive.GetEntry($item.Key)
            if (!$entry) { throw "Нет файла $($item.Key)" }
            $stream = $entry.Open()
            try { $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            $wanted = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([byte[]]$item.Value))
            if ($wanted -cne $actual) { throw "Изменилось содержимое $($item.Key)" }
        }
    } finally { $archive.Dispose() }
}

# Адаптируем ссылки в копии руководства к расположению файлов после распаковки.
function Read-ArduionoGuide([string]$FileName) {
    $body = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $FileName))
    $body = $body.Replace('Build/ArduionoGamepad/', '').Replace('Build/Examples/', 'Examples/')
    $body = $body.Replace('Source/Examples/character-snapshot.txt', 'Examples/character-snapshot.txt')
    $body = $body.Replace('Сборка кладёт начальную копию из `Source/Examples/client-profile.jsonc` только при отсутствии своей. ', '')
    $body = $body.Replace('Для локального теста с заменителями функций достаточно выполнить из корня `lua5.1 Source/tests/AddOnTests.lua`.', 'Тест дополнения находится в архиве исходников.')
    $body = $body.Replace('[v1](../SPEC.md)', 'первой версии')
    $body = $body.Replace('[MatchExamples.cs](src/ArduionoGamepad.Core/Logic/Pvp/MatchExamples.cs)', 'учебном сценарии')
    return $body
}

Push-Location -LiteralPath $root
try {
    if (!$SkipBuild) { & (Join-Path $PSScriptRoot 'Build.ps1') -Offline }
    $windows = [ordered]@{}
    foreach ($file in 'ArduionoGamepad.exe', 'ArduionoGamepad.dll', 'ArduionoGamepad.Core.dll',
        'ArduionoGamepad.Rotations.dll', 'ArduionoGamepad.deps.json', 'ArduionoGamepad.runtimeconfig.json', 'OFFSETS.md') {
        $windows[$file] = [IO.File]::ReadAllBytes((Join-Path $app $file))
    }
    foreach ($file in 'ArduionoGamepad.lua', 'ArduionoGamepad.toc') {
        $key = "AddOns/ArduionoGamepad/$file"
        $windows[$key] = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $key))
    }
    foreach ($file in 'character-snapshot.txt', 'support.rotation.json') {
        $windows["Examples/$file"] = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot "Examples/$file"))
    }
    # Берём начальный образец. В рабочей папке Config уже могут быть личные настройки.
    $windows['Config/client-profile.jsonc'] = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'Examples/client-profile.jsonc'))
    $windows['Начало работы.txt'] = $utf8.GetBytes([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'QuickStart.txt')))
    foreach ($name in 'Client.md', 'Rotations.md', 'PvE.md', 'PvP.md', 'Farming.md') {
        $windows["Docs/$name"] = $utf8.GetBytes((Read-ArduionoGuide $name))
    }
    $sets = [ordered]@{ 'ArduionoGamepad-Windows-x64.zip' = $windows }

    if (!$WindowsOnly) {
        # Список Git исключает каталоги пакетов и личные файлы. Берём текущее содержимое
        # исходников, чтобы сохранить русский текст и исходные окончания строк без преобразований.
        if (!(Test-Path -LiteralPath (Join-Path $root '.git'))) {
            throw 'Для архива исходников нужна рабочая копия Git. Для одного ZIP приложения есть ключ -WindowsOnly.'
        }
        $entries = @(git -c core.quotepath=false ls-files -- Source Design .gitignore AGENTS.md ARCH.md CODEX_PVE.md CONTRACTS.md DECISIONS.md DESIGN.md IDEAS.md OFFSETS.md README.md SPEC.md Sirus.html TASKS.md WORKLOG.md)
        if ($LASTEXITCODE -ne 0 -or $entries -notcontains 'Source/ArduionoGamepad.sln') {
            throw 'Не удалось получить список файлов проекта.'
        }
        $code = [ordered]@{}
        foreach ($name in $entries) {
            if ($name -match '(^|/)(\.\.|\.git|Data|Reports|obj|bin|\.tools|\.packages)(/|$)' -or
                [IO.Path]::IsPathRooted($name) -or $name -match '\.(exe|dll|zip|pdb|user)$') {
                throw "В списке появился посторонний файл $name"
            }
            $code[$name] = [IO.File]::ReadAllBytes((Join-Path $root $name))
        }
        $sets['ArduionoGamepad-Source.zip'] = $code
    }
    # Сначала проверяем все временные архивы. Ошибка сборки одного не заменит предыдущие ZIP.
    $suffix = [Guid]::NewGuid().ToString('N')
    foreach ($name in $sets.Keys) {
        New-ArduionoArchive -Path (Join-Path $build "$name.$suffix.tmp") -Files $sets[$name]
    }
    foreach ($name in $sets.Keys) {
        $destination = Join-Path $build $name
        [IO.File]::Move((Join-Path $build "$name.$suffix.tmp"), $destination, $true)
        [pscustomobject]@{ Archive = $name; Entries = $sets[$name].Count; Bytes = (Get-Item -LiteralPath $destination).Length }
    }
} finally {
    Pop-Location
}
