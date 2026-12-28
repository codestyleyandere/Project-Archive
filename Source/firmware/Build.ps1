# Локальная проверка и сборка диагностического примера без записи на устройство.
[CmdletBinding()]
param([switch]$FetchTools)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$source = Split-Path $PSScriptRoot -Parent
$tools = (New-Item -ItemType Directory -Path "$source/.tools" -Force).FullName
$build = (New-Item -ItemType Directory -Path "$source/../Build/firmware" -Force).FullName
$obj = (New-Item -ItemType Directory -Path "$PSScriptRoot/obj" -Force).FullName

# Только при явном запросе инструментов проверяем контрольную сумму перед распаковкой.
function Get-ArduionoGamepadToolArchive([string]$Uri, [string]$Folder, [string]$Hash) {
    $path = Join-Path $tools ([IO.Path]::GetFileName($Uri))
    if (-not (Test-Path -LiteralPath $path)) {
        Invoke-WebRequest -Uri $Uri -OutFile $path -TimeoutSec 180
    }
    $algorithm = if ($Hash.Length -eq 64) { 'SHA256' } else { 'SHA512' }
    if ((Get-FileHash -LiteralPath $path -Algorithm $algorithm).Hash -ne $Hash) {
        throw "Checksum mismatch: $path"
    }
    $target = (New-Item -ItemType Directory -Path "$tools/$Folder" -Force).FullName
    tar.exe -xf $path -C $target --strip-components 1
    if ($LASTEXITCODE -ne 0) { throw "Cannot unpack $path" }
}

if ($FetchTools) {
    Get-ArduionoGamepadToolArchive 'https://downloads.arduino.cc/cores/staging/avr-1.8.8.tar.bz2' core 'a234c2a43dcd01ce54be665806f183b8e6ec4e966d2e3e0c3358b63023d6390c'
    Get-ArduionoGamepadToolArchive 'https://downloads.arduino.cc/tools/avr-gcc-7.3.0-atmel3.6.1-arduino7-i686-w64-mingw32.zip' gcc 'a54f64755fff4cb792a1495e5defdd789902a2a3503982e81b898299cf39800e'
    Get-ArduionoGamepadToolArchive 'https://registry.npmjs.org/avr8js/-/avr8js-0.21.2.tgz' avr8js 'DF80665AB20C7A724E53F8CFF7938393D7A93CC80D4EC804C9350C210364717B1D342C6EE2ED1083CB44C0763429EB6CA144FFD624F4A1AF83FB29C7C7A37FD0'
}
$bin = "$tools/gcc/bin"
$core = "$tools/core/cores/arduino"
if (-not (Test-Path "$bin/avr-g++.exe") -or -not (Test-Path "$core/Arduino.h") -or
    -not (Test-Path "$tools/avr8js/package.json")) { throw 'Run Build.ps1 -FetchTools first.' }

# Ненулевой код должен прерывать сборку, иначе можно принять старый объект за новый.
function Invoke-AvrCommand([string]$Tool) {
    & "$bin/$Tool.exe" @args
    if ($LASTEXITCODE -ne 0) { throw "$Tool failed with code $LASTEXITCODE" }
}

# В профиле Leonardo заданы ATmega32U4, частота 16 МГц и штатная поддержка последовательного порта.
$board = @{}
Get-Content -LiteralPath "$tools/core/boards.txt" | ForEach-Object {
    if ($_ -match '^leonardo\.build\.(\w+)=(.*)$') { $board[$Matches[1]] = $Matches[2] }
}
$mcu = "-mmcu=$($board.mcu)"
$base = @($mcu, '-Os', '-ffunction-sections', '-fdata-sections', '-flto')
$cpp = @('-std=gnu++11', '-fno-exceptions', '-fno-threadsafe-statics')
$strict = @('-Wall', '-Wextra', '-Werror')
$arduino = @("-DF_CPU=$($board.f_cpu)", '-DARDUINO=10819', '-DARDUINO_ARCH_AVR',
    "-DARDUINO_$($board.board)", "-DUSB_VID=$($board.vid)", "-DUSB_PID=$($board.pid)",
    "-I$core", "-I$tools/core/variants/$($board.variant)")

# Сначала выполняем тест разбора в эмуляторе. Он завершает работу с номером сбойной проверки.
Invoke-AvrCommand 'avr-g++' @base @cpp @strict "$PSScriptRoot/tests/parser.cpp" -o "$obj/parser.elf"
Invoke-AvrCommand 'avr-objcopy' -O binary -R .eeprom "$obj/parser.elf" "$obj/parser.bin"
& node "$PSScriptRoot/tests/run.cjs" "$obj/parser.bin"
if ($LASTEXITCODE -ne 0) { throw 'AVR simulation failed' }

# После тестов собираем отдельный диагностический образ из скетча и стандартного ядра.
$objects = @()
foreach ($unit in (Get-ChildItem -LiteralPath $core -File | Sort-Object Name)) {
    $output = "$obj/$($unit.Name).o"
    switch -CaseSensitive ($unit.Extension) {
        '.cpp' { Invoke-AvrCommand 'avr-g++' @base @cpp @arduino -c $unit.FullName -o $output }
        '.c'   { Invoke-AvrCommand 'avr-gcc' @base @arduino '-std=gnu11' -c $unit.FullName -o $output }
        '.S'   { Invoke-AvrCommand 'avr-gcc' @base @arduino -x assembler-with-cpp -c $unit.FullName -o $output }
        default { continue }
    }
    if ($unit.Extension -cin '.cpp','.c','.S') { $objects += $output }
}
Invoke-AvrCommand 'avr-gcc-ar' rcs "$obj/core.a" @objects
Invoke-AvrCommand 'avr-g++' @base @cpp @strict @arduino -x c++ -c "$PSScriptRoot/pro_micro/pro_micro.ino" -o "$obj/pro_micro.o"
Invoke-AvrCommand 'avr-gcc' @base '-Wl,--gc-sections' "$obj/pro_micro.o" "$obj/core.a" -lm -o "$obj/pro_micro.elf"
Invoke-AvrCommand 'avr-size' "$obj/pro_micro.elf"
Invoke-AvrCommand 'avr-objcopy' -O ihex -R .eeprom "$obj/pro_micro.elf" "$build/pro_micro.diagnostic.hex"
Write-Output "Serial diagnostics only: $build/pro_micro.diagnostic.hex"
