'use strict';
const { readFileSync } = require('node:fs');
const { CPU, avrInstruction } = require('../../.tools/avr8js');
const image = readFileSync(process.argv[2]);
const rom = new Uint16Array(16384);
if (image.length > rom.byteLength) throw new Error('Test image too large');
new Uint8Array(rom.buffer).set(image);
const cpu = new CPU(rom, 2560);
for (let step = 0; step < 2000000; ++step) {
  if (rom[cpu.pc] === 0x9598) { // BREAK with the result in r24
    const result = cpu.data[24];
    if (result) throw new Error('AVR diagnostic assertion ' + result + ' failed');
    console.log('AVR parser: 16 checks passed in ' + cpu.cycles + ' emulated cycles');
    process.exit(0);
  }
  avrInstruction(cpu);
  cpu.tick();
}
throw new Error('AVR diagnostic test did not terminate');
