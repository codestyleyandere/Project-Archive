#requires -Version 7.4
# Проверка русских пояснений из корня проекта командой ./Source/tests/CheckComments.ps1
# Работает с исходниками и без Git. Ничего не записывает и не заменяет проверку кода человеком.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$source = Split-Path -Parent $PSScriptRoot
$issues = [Collections.Generic.List[string]]::new()
$cyrillic = '[А-Яа-яЁё]'
$extensions = '.cs', '.csproj', '.xaml', '.manifest', '.props', '.ps1', '.cjs', '.lua', '.cpp', '.h', '.ino', '.jsonc'

# Пропускаем восстановленные пакеты, временные результаты и ссылки на сторонние каталоги.
function Get-ProjectSourceFile([string]$Directory) {
    foreach ($entry in Get-ChildItem -LiteralPath $Directory) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        if ($entry.PSIsContainer) {
            if ($entry.Name -notin 'bin', 'obj', 'TestResults', 'node_modules' -and !$entry.Name.StartsWith('.')) {
                Get-ProjectSourceFile $entry.FullName
            }
        } elseif ($entry.Extension -in $extensions) {
            $entry
        }
    }
}

# В C# проверяем комментарии перед объявлением, включая строки до атрибутов теста.
# Поля внутреннего состояния и отдельные константы перечислений описываются в контексте типа.
function Measure-CSharpComments([string]$Name, [string]$Text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    foreach ($diagnostic in $tree.GetDiagnostics()) {
        if ($diagnostic.Severity.ToString() -eq 'Error') {
            $issues.Add("$Name $diagnostic")
        }
    }
    $publicCount = 0
    foreach ($node in $tree.GetRoot().DescendantNodes()) {
        if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]) { continue }
        $kind = $node.Kind().ToString()
        if ($kind -in 'NamespaceDeclaration', 'FileScopedNamespaceDeclaration', 'GlobalStatement', 'EnumMemberDeclaration') {
            continue
        }

        $public = $node.Modifiers.ToString() -match '\b(public|protected)\b' -or
                  $node.Parent.Kind().ToString() -eq 'InterfaceDeclaration'
        if (!$public -and $kind -in 'FieldDeclaration', 'EventFieldDeclaration') { continue }

        $comment = $node.GetLeadingTrivia().ToFullString()
        if ($public) {
            $publicCount++
            if ($comment -match '///\s*<inheritdoc\b') { continue }
            if ($comment -match '(?s)///\s*<summary>.*?[А-Яа-яЁё].*?</summary>') { continue }
            $reason = 'Нет русского XML-описания <summary> или <inheritdoc/>'
        } else {
            if ($comment -match "//[^\r\n]*$cyrillic") { continue }
            $reason = 'Перед объявлением нет русского пояснения'
        }
        $line = $node.GetLocation().GetLineSpan().StartLinePosition.Line + 1
        $issues.Add("$Name($line) $reason")
    }
    return $publicCount
}

# Для скриптов, разметки и точек входа достаточно пояснения назначения файла.
function Test-RussianComment([string]$Extension, [string]$Text) {
    $prefix = switch ($Extension) {
        '.ps1' { '#' }
        '.lua' { '--' }
        { $_ -in '.csproj', '.xaml', '.manifest', '.props' } { '<!--' }
        default { '//' }
    }
    return $Text -match "(?m)^\s*$prefix[^\r\n]*$cyrillic"
}

$fileCount = 0
$csharpCount = 0
$publicCount = 0
foreach ($file in Get-ProjectSourceFile $source) {
    $fileCount++
    $name = [IO.Path]::GetRelativePath($source, $file.FullName)
    $text = [IO.File]::ReadAllText($file.FullName)
    if (!(Test-RussianComment $file.Extension $text)) {
        $issues.Add("$name(1) Нет комментариев на русском языке")
    }
    if ($file.Extension -eq '.cs') {
        $csharpCount++
        $publicCount += Measure-CSharpComments $name $text
    }
}

if (!$csharpCount) { throw 'Не найдены исходники C#. Проверьте расположение сценария в Source/tests.' }
if ($issues.Count) { throw ($issues -join [Environment]::NewLine) }
"Проверено файлов $fileCount. Из них C# $csharpCount. Публичных объявлений с XML-описанием $publicCount."
