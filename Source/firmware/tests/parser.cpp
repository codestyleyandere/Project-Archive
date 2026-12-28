#include "../pro_micro/DiagnosticParser.h"

using diagnostic::Parser;

// Передаём байты по одному, чтобы проверить разбор незавершённых кадров в эмуляторе.
static bool feed(Parser& parser, const uint8_t* input, uint8_t count, uint32_t now) {
    bool complete = false;
    for (uint8_t i = 0; i < count; ++i)
        complete |= parser.push(input[i], now);
    return complete;
}

// Ноль означает успех, остальные значения указывают номер первой нарушенной проверки.
static uint8_t test() {
    const uint8_t heartbeat[] = {0x53,0x52,1,1,0x34,0x12,0,0x9e,0x98};
    const uint8_t press[] = {0x53,0x52,1,2,0x35,0x12,4,1,2,3,4,0x75,0xd4};
    const uint8_t motion[] = {0x53,0x52,1,3,0x36,0x12,8,1,2,3,4,5,6,7,8,0xef,0x89};
    const uint8_t release[] = {0x53,0x52,1,4,0x37,0x12,0,0x8b,0x7d};
    const uint8_t ack[] = {0x53,0x52,1,5,0x38,0x12,0,0x0e,0x27};
    Parser p;
    if (p.active() || feed(p, heartbeat, 5, 0)) return 1;
    if (!feed(p, heartbeat + 5, 4, 1) || !p.active() || p.sequence() != 0x1234) return 2;
    p.poll(500);
    if (!p.active()) return 3;
    p.poll(501);
    if (p.active()) return 4;
    if (!feed(p, press, sizeof(press), 502) || p.type() != 2) return 5;
    if (!feed(p, motion, sizeof(motion), 503) || p.type() != 3) return 6;
    if (!feed(p, release, sizeof(release), 504) || p.active()) return 7;
    if (!feed(p, ack, sizeof(ack), 505)) return 8;
    uint8_t copy[9];
    p.acknowledgement(copy);
    if (memcmp(copy, ack, sizeof(copy))) return 9;
    // Искажаем по одному байту. Повреждённое сообщение не должно продлевать активность.
    for (uint8_t i = 0; i < sizeof(heartbeat); ++i) {
        memcpy(copy, heartbeat, sizeof(copy));
        copy[i] ^= 1;
        if (feed(p, copy, sizeof(copy), 800)) return 10;
    }
    p.poll(1005);
    if (p.active()) return 11;
    feed(p, motion, 7, 1010);
    if (feed(p, motion + 7, 10, 1510)) return 12;
    // Проверяем истечение таймера по обе стороны переполнения счётчика времени.
    const uint32_t nearWrap = 0xffffff00UL;
    if (!feed(p, heartbeat, 9, nearWrap)) return 13;
    p.poll(nearWrap + 499UL);
    if (!p.active()) return 14;
    p.poll(nearWrap + 500UL);
    if (p.active()) return 15;
    const uint8_t noise[] = {0,1,2,0x53,0x52,1,3,0,0,255,0x53};
    feed(p, noise, sizeof(noise), 700);
    if (!feed(p, heartbeat, 9, 700) || p.sequence() != 0x1234) return 16;
    return 0;
}

// Эмулятор в run.cjs считывает результат при остановке тестовой программы.
int main() {
    register uint8_t code asm("r24") = test();
    asm volatile("break" : : "r"(code));
    for (;;) {}
}
