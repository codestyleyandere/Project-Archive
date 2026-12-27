#pragma once
#include <stdint.h>
#include <string.h>

namespace diagnostic {

inline uint16_t checksum(const uint8_t* bytes, uint8_t length) {
    uint16_t crc = 0xffff;
    for (uint8_t i = 0; i < length; ++i) {
        crc ^= uint16_t(bytes[i]) << 8;
        for (uint8_t bit = 0; bit < 8; ++bit)
            crc = (crc << 1) ^ ((crc & 0x8000) ? 0x1021 : 0);
    }
    return crc;
}

// This diagnostic endpoint only acknowledges valid records. It has no HID output.
class Parser {
    uint8_t data_[17] = {};
    uint8_t used_ = 0;
    uint32_t lastByte_ = 0, lastValid_ = 0;
    bool active_ = false;
    uint16_t sequence_ = 0;
    uint8_t type_ = 0;

    void discardOne() {
        --used_;
        memmove(data_, data_ + 1, used_);
    }

    static uint8_t payloadSize(uint8_t type) {
        switch (type) {
            case 1: case 4: case 5: return 0;
            case 2: return 4;
            case 3: return 8;
            default: return 0xff;
        }
    }

public:
    static constexpr uint32_t timeoutMs = 500;

    void poll(uint32_t now) {
        // Unsigned subtraction also handles the wrap of millis().
        if (uint32_t(now - lastByte_) >= timeoutMs)
            used_ = 0;
        if (uint32_t(now - lastValid_) >= timeoutMs)
            active_ = false;
    }

    bool push(uint8_t byte, uint32_t now) {
        poll(now);
        lastByte_ = now;
        data_[used_++] = byte;
        while (used_) {
            if (data_[0] != 'S' || (used_ >= 2 && data_[1] != 'R') ||
                (used_ >= 3 && data_[2] != 1)) {
                discardOne();
                continue;
            }
            if (used_ < 7) return false;
            const uint8_t length = payloadSize(data_[3]);
            if (length == 0xff || data_[6] != length) {
                discardOne();
                continue;
            }
            const uint8_t total = 9 + length;
            if (used_ < total) return false;
            const uint16_t expected = data_[total - 2] | (uint16_t(data_[total - 1]) << 8);
            if (checksum(data_, total - 2) != expected) {
                discardOne();
                continue;
            }
            type_ = data_[3];
            sequence_ = data_[4] | (uint16_t(data_[5]) << 8);
            active_ = type_ != 4;
            lastValid_ = now;
            used_ -= total;
            memmove(data_, data_ + total, used_);
            return true;
        }
        return false;
    }

    bool active() const { return active_; }
    uint8_t type() const { return type_; }
    uint16_t sequence() const { return sequence_; }

    void acknowledgement(uint8_t (&out)[9]) const {
        out[0] = 'S'; out[1] = 'R'; out[2] = 1; out[3] = 5;
        out[4] = uint8_t(sequence_); out[5] = uint8_t(sequence_ >> 8); out[6] = 0;
        const uint16_t crc = checksum(out, 7);
        out[7] = uint8_t(crc); out[8] = uint8_t(crc >> 8);
    }
};

} // namespace diagnostic
