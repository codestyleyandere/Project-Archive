#include <Arduino.h>
#include "DiagnosticParser.h"

diagnostic::Parser diagnostics;
volatile bool linkActive = false; // Флаг связи можно наблюдать в отладчике.

// Открываем последовательный порт только для диагностики связи.
void setup() {
    Serial.begin(115200);
}

// Проверка тайм-аута выполняется и при отсутствии очередного байта.
void loop() {
    diagnostics.poll(millis());
    linkActive = diagnostics.active();
    if (!Serial.available()) return;
    const int value = Serial.read();
    if (value < 0 || !diagnostics.push(uint8_t(value), millis())) return;
    // На подтверждение не отвечаем, иначе две стороны будут бесконечно подтверждать друг друга.
    if (diagnostics.type() == 5 || Serial.availableForWrite() < 9) return;

    uint8_t receipt[9];
    diagnostics.acknowledgement(receipt);
    Serial.write(receipt, sizeof(receipt));
}
