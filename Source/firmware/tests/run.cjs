'use strict';
const { readFileSync } = require('node:fs');
const { CPU, avrInstruction } = require('../../.tools/avr8js');
// Путь к собранному тесту передаёт сценарий сборки. Выполнение целиком идёт в эмуляторе.
const image = readFileSync(process.argv[2]);
const rom = new Uint16Array(16384);
if (image.length > rom.byteLength) throw new Error('Test image too large');
new Uint8Array(rom.buffer).set(image);
const cpu = new CPU(rom, 2560);
// Лимит останавливает ошибочно зациклившийся тест даже без штатного сигнала выхода.
for (let step = 0; step < 2000000; ++step) {
  if (rom[cpu.pc] === 0x9598) { // При остановке на BREAK результат лежит в регистре r24.
    const result = cpu.data[24];
    if (result) throw new Error('AVR diagnostic assertion ' + result + ' failed');
    console.log('AVR parser: 16 checks passed in ' + cpu.cycles + ' emulated cycles');
    process.exit(0);
  }
  avrInstruction(cpu);
  cpu.tick();
}
throw new Error('AVR diagnostic test did not terminate');
