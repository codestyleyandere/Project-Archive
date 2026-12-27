#include <Arduino.h>
#include "DiagnosticParser.h"

diagnostic::Parser diagnostics;
volatile bool linkActive = false; // Diagnostic flag, also visible in a debugger.

void setup() {
    Serial.begin(115200);
}

void loop() {
    diagnostics.poll(millis());
    linkActive = diagnostics.active();
    if (!Serial.available()) return;
    const int value = Serial.read();
    if (value < 0 || !diagnostics.push(uint8_t(value), millis())) return;
    if (diagnostics.type() == 5 || Serial.availableForWrite() < 9) return;

    uint8_t receipt[9];
    diagnostics.acknowledgement(receipt);
    Serial.write(receipt, sizeof(receipt));
}
